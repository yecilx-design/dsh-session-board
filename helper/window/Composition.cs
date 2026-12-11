using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinComp = Windows.UI.Composition;

namespace SessionBoard
{
    /// <summary>
    /// 进程里共用的 Windows.UI.Composition 合成器。挂在窗口上的视觉树由系统合成（DWM）直接显示，
    /// 上面的动画也由系统逐帧推进，进程自己不用每帧醒来。
    /// 用到 Windows 运行时类型的代码都放在单独的方法里，缺组件时类型加载失败能被调用方接住。
    /// </summary>
    static class Composition
    {
        [StructLayout(LayoutKind.Sequential)]
        struct DispatcherQueueOptions
        {
            public int Size;
            public int ThreadType;
            public int ApartmentType;
        }

        [DllImport("CoreMessaging.dll")]
        static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);

        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompositorDesktopInterop
        {
            void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool isTopmost, out IntPtr target);
        }

        const int ThreadCurrent = 2;
        const int ApartmentSta = 2;

        // 合成器要求所在线程有 DispatcherQueue；整个进程建一次，不释放。
        static IntPtr queueController;
        static WinComp.Compositor compositor;

        public static WinComp.Compositor Compositor
        {
            get
            {
                if (compositor != null) return compositor;
                if (queueController == IntPtr.Zero)
                {
                    DispatcherQueueOptions options = new DispatcherQueueOptions();
                    options.Size = Marshal.SizeOf(typeof(DispatcherQueueOptions));
                    options.ThreadType = ThreadCurrent;
                    options.ApartmentType = ApartmentSta;
                    Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out queueController));
                }
                compositor = new WinComp.Compositor();
                return compositor;
            }
        }

        /// <summary>把一棵视觉树挂到窗口上。topmost 为 true 时盖在窗口自己画的内容上面，否则垫在下面。</summary>
        public static WinComp.CompositionTarget Attach(IntPtr hwnd, bool topmost)
        {
            IntPtr raw;
            ((ICompositorDesktopInterop)(object)Compositor).CreateDesktopWindowTarget(hwnd, topmost, out raw);
            try
            {
                return (WinComp.CompositionTarget)Marshal.GetObjectForIUnknown(raw);
            }
            finally
            {
                Marshal.Release(raw);
            }
        }
    }

    /// <summary>窗口上画转圈的那一层：转圈的占位出现、消失时登记和注销。</summary>
    interface ISpinLayer
    {
        void Add(Spinner spinner);
        void Remove(Spinner spinner);
    }

    /// <summary>每个窗口一层，按窗口找。建不起来的窗口没有这一层，转圈退回 WPF 自己画。</summary>
    static class SpinLayers
    {
        static readonly Dictionary<Window, ISpinLayer> layers = new Dictionary<Window, ISpinLayer>();
        /// <summary>看得见、但所在窗口还没有合成层的转圈：WPF 会在窗口句柄建好之前就让内容可见。</summary>
        static readonly HashSet<Spinner> waiting = new HashSet<Spinner>();
        static bool reported;

        /// <summary>窗口有了句柄之后调用。已经显示出来的转圈随即搬到合成层上。</summary>
        public static void Attach(Window window, IntPtr hwnd, Action<string> note)
        {
            if (hwnd == IntPtr.Zero || layers.ContainsKey(window)) return;
            try
            {
                layers[window] = Create(window, hwnd);
                window.Closed += delegate { layers.Remove(window); };
            }
            catch (Exception e)
            {
                if (reported) return;
                reported = true;
                note("转圈改由窗口自己画（合成层不可用）：" + e.GetType().Name + ": " + e.Message);
                return;
            }
            foreach (Spinner spinner in new List<Spinner>(waiting))
            {
                if (Window.GetWindow(spinner) == window) spinner.Refresh();
            }
        }

        /// <summary>转圈自己画着、在等合成层时登记；有了合成层或不再显示时注销。</summary>
        public static void Wait(Spinner spinner, bool on)
        {
            if (on) waiting.Add(spinner);
            else waiting.Remove(spinner);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static ISpinLayer Create(Window window, IntPtr hwnd)
        {
            return new CompositionSpinLayer(window, hwnd);
        }

        public static ISpinLayer For(DependencyObject element)
        {
            Window window = Window.GetWindow(element);
            ISpinLayer layer;
            return window != null && layers.TryGetValue(window, out layer) ? layer : null;
        }
    }

    /// <summary>
    /// 转圈画在窗口最上面的合成层上，旋转由系统合成器推进：有会话在运行时，进程也不用每帧重画窗口。
    /// WPF 里留着同样大小的占位（Spinner），这一层跟着占位摆位置、缩放、透明度和裁剪，
    /// 只在占位可能动了的时候（布局、弹簧、淡入淡出）同步一次。
    /// 所有窗口的转圈共用一个角度，步调一致；一个看得见的转圈都没有时角度停下，系统也不用为它合成新的帧。
    /// </summary>
    sealed class CompositionSpinLayer : ISpinLayer
    {
        /// <summary>转圈图形按 20×20 的 viewBox 画，和 WPF 版一致。</summary>
        const float Box = 20;

        sealed class Entry
        {
            public WinComp.ContainerVisual Holder;
            public WinComp.ShapeVisual Shape;
            public WinComp.InsetClip Clip;
            public bool Shown;
            public Vector3 Offset;
            public float Scale;
            public float Opacity = -1;
            public Vector4 Insets;
        }

        static WinComp.CompositionPropertySet clock;
        static WinComp.ScalarKeyFrameAnimation turn;
        static int shownTotal;

        readonly Window window;
        readonly WinComp.Compositor compositor;
        readonly WinComp.CompositionTarget target;
        readonly WinComp.ContainerVisual root;
        readonly Dictionary<Spinner, Entry> entries = new Dictionary<Spinner, Entry>();
        readonly EventHandler onLayout;
        readonly Action onMotion;
        bool hooked;
        bool pending;

        public CompositionSpinLayer(Window window, IntPtr hwnd)
        {
            this.window = window;
            compositor = Composition.Compositor;
            target = Composition.Attach(hwnd, true);
            root = compositor.CreateContainerVisual();
            target.Root = root;
            onLayout = delegate { Schedule(); };
            onMotion = Schedule;
            if (clock == null)
            {
                clock = compositor.CreatePropertySet();
                clock.InsertScalar("Angle", 0);
                turn = compositor.CreateScalarKeyFrameAnimation();
                turn.InsertKeyFrame(0, 0);
                turn.InsertKeyFrame(1, 360, compositor.CreateLinearEasingFunction());
                turn.IterationBehavior = WinComp.AnimationIterationBehavior.Forever;
            }
        }

        public void Add(Spinner spinner)
        {
            if (entries.ContainsKey(spinner)) return;
            Entry e = new Entry();
            e.Holder = compositor.CreateContainerVisual();
            e.Holder.Size = new Vector2(Box, Box);
            e.Holder.IsVisible = false;
            e.Clip = compositor.CreateInsetClip();
            e.Holder.Clip = e.Clip;
            e.Shape = compositor.CreateShapeVisual();
            e.Shape.Size = new Vector2(Box, Box);
            e.Shape.CenterPoint = new Vector3(Box / 2, Box / 2, 0);
            e.Shape.Shapes.Add(Ring(spinner.Track, 1));
            e.Shape.Shapes.Add(Ring(spinner.Arc, 0.25f));
            e.Holder.Children.InsertAtTop(e.Shape);
            root.Children.InsertAtTop(e.Holder);
            entries[spinner] = e;
            Hook(true);
            Schedule();
        }

        public void Remove(Spinner spinner)
        {
            Entry e;
            if (!entries.TryGetValue(spinner, out e)) return;
            entries.Remove(spinner);
            SetShown(e, false);
            root.Children.Remove(e.Holder);
            e.Shape.Dispose();
            e.Clip.Dispose();
            e.Holder.Dispose();
            if (entries.Count == 0) Hook(false);
        }

        /// <summary>半径 7.6、线宽 2.4 的圆环；length 小于 1 时只画这么长的一段弧，两头圆角。</summary>
        WinComp.CompositionSpriteShape Ring(Color color, float length)
        {
            WinComp.CompositionEllipseGeometry circle = compositor.CreateEllipseGeometry();
            circle.Center = new Vector2(Box / 2, Box / 2);
            circle.Radius = new Vector2(7.6f, 7.6f);
            if (length < 1) circle.TrimEnd = length;
            WinComp.CompositionSpriteShape shape = compositor.CreateSpriteShape(circle);
            shape.StrokeBrush = compositor.CreateColorBrush(Windows.UI.Color.FromArgb(color.A, color.R, color.G, color.B));
            shape.StrokeThickness = 2.4f;
            shape.StrokeStartCap = WinComp.CompositionStrokeCap.Round;
            shape.StrokeEndCap = WinComp.CompositionStrokeCap.Round;
            return shape;
        }

        void Hook(bool on)
        {
            if (on == hooked) return;
            hooked = on;
            if (on)
            {
                window.LayoutUpdated += onLayout;
                Frames.Changed += onMotion;
            }
            else
            {
                window.LayoutUpdated -= onLayout;
                Frames.Changed -= onMotion;
            }
        }

        /// <summary>同一帧里的多次通知合成一次，等这一帧的布局和渲染做完再量位置。</summary>
        void Schedule()
        {
            if (pending) return;
            pending = true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Sync));
        }

        void Sync()
        {
            pending = false;
            if (entries.Count == 0) return;
            HwndSource source = PresentationSource.FromVisual(window) as HwndSource;
            Visual top = source != null ? source.RootVisual : null;
            if (top == null || source.CompositionTarget == null) return;
            double dpi = source.CompositionTarget.TransformToDevice.M11;
            foreach (KeyValuePair<Spinner, Entry> pair in entries) Place(pair.Key, pair.Value, top, dpi);
        }

        void Place(Spinner spinner, Entry e, Visual top, double dpi)
        {
            Rect bounds;
            Rect visible;
            double opacity;
            if (!Measure(spinner, top, out bounds, out visible, out opacity) || opacity < 0.005)
            {
                SetShown(e, false);
                return;
            }
            float scale = (float)(bounds.Width * dpi / Box);
            Vector3 offset = new Vector3((float)(bounds.X * dpi), (float)(bounds.Y * dpi), 0);
            double unit = Box / bounds.Width;
            Vector4 insets = new Vector4(
                (float)((visible.Left - bounds.Left) * unit),
                (float)((visible.Top - bounds.Top) * unit),
                (float)((bounds.Right - visible.Right) * unit),
                (float)((bounds.Bottom - visible.Bottom) * unit));
            if (!Near(offset, e.Offset))
            {
                e.Offset = offset;
                e.Holder.Offset = offset;
            }
            if (Math.Abs(scale - e.Scale) > 0.0005f)
            {
                e.Scale = scale;
                e.Holder.Scale = new Vector3(scale, scale, 1);
            }
            float alpha = (float)Math.Min(1, opacity);
            if (Math.Abs(alpha - e.Opacity) > 0.002f)
            {
                e.Opacity = alpha;
                e.Holder.Opacity = alpha;
            }
            if (!Near(insets, e.Insets))
            {
                e.Insets = insets;
                e.Clip.LeftInset = insets.X;
                e.Clip.TopInset = insets.Y;
                e.Clip.RightInset = insets.Z;
                e.Clip.BottomInset = insets.W;
            }
            SetShown(e, true);
        }

        static bool Near(Vector3 a, Vector3 b)
        {
            return Math.Abs(a.X - b.X) < 0.01f && Math.Abs(a.Y - b.Y) < 0.01f;
        }

        static bool Near(Vector4 a, Vector4 b)
        {
            return Math.Abs(a.X - b.X) < 0.01f && Math.Abs(a.Y - b.Y) < 0.01f
                && Math.Abs(a.Z - b.Z) < 0.01f && Math.Abs(a.W - b.W) < 0.01f;
        }

        /// <summary>
        /// 占位在窗口里的位置（DIP）、裁剪后真正露出来的部分和沿途不透明度的乘积。
        /// 一路往上到窗口根：哪一层不可见就不显示；哪一层有裁剪（滚动区、胶囊圆角、叠起时被前面卡片挡住的部分）就扣掉。
        /// </summary>
        static bool Measure(Spinner spinner, Visual top, out Rect bounds, out Rect visible, out double opacity)
        {
            bounds = Rect.Empty;
            visible = Rect.Empty;
            opacity = 1;
            if (spinner.ActualWidth <= 0 || spinner.ActualHeight <= 0) return false;
            try
            {
                bounds = spinner.TransformToAncestor(top).TransformBounds(new Rect(0, 0, spinner.ActualWidth, spinner.ActualHeight));
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            if (bounds.Width < 0.5 || bounds.Height < 0.5) return false;
            visible = bounds;
            DependencyObject d = spinner;
            while (d != null)
            {
                UIElement u = d as UIElement;
                if (u != null)
                {
                    if (u.Visibility != Visibility.Visible) return false;
                    opacity *= u.Opacity;
                }
                Visual v = d as Visual;
                if (v != null && d != spinner)
                {
                    Geometry clip = VisualTreeHelper.GetClip(v);
                    if (clip != null && !Clip(clip, v, top, ref visible)) return false;
                }
                if (d == top) return opacity > 0;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        /// <summary>把 v 的裁剪换到窗口坐标，和 visible 相交；完全被裁掉时返回 false。</summary>
        static bool Clip(Geometry clip, Visual v, Visual top, ref Rect visible)
        {
            Transform toTop;
            try
            {
                toTop = v == top ? Transform.Identity : v.TransformToAncestor(top) as Transform;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
            if (toTop == null) return true;
            GeometryGroup placed = new GeometryGroup();
            placed.Children.Add(clip);
            placed.Transform = toTop;
            RectangleGeometry area = new RectangleGeometry(visible);
            IntersectionDetail detail = placed.FillContainsWithDetail(area);
            if (detail == IntersectionDetail.FullyContains) return true;
            if (detail == IntersectionDetail.Empty) return false;
            Rect left = Geometry.Combine(placed, area, GeometryCombineMode.Intersect, null).Bounds;
            if (left.IsEmpty || left.Width < 0.25 || left.Height < 0.25) return false;
            visible = left;
            return true;
        }

        /// <summary>显示时接上共用的角度并在需要时让它转起来；隐藏时断开，一个都不显示了就让角度停下。</summary>
        void SetShown(Entry e, bool shown)
        {
            if (e.Shown == shown) return;
            e.Shown = shown;
            e.Holder.IsVisible = shown;
            if (shown)
            {
                if (shownTotal++ == 0)
                {
                    turn.Duration = TimeSpan.FromSeconds(Theme.ReducedMotion ? 2.4 : 0.9);
                    clock.StartAnimation("Angle", turn);
                }
                WinComp.ExpressionAnimation follow = compositor.CreateExpressionAnimation("clock.Angle");
                follow.SetReferenceParameter("clock", clock);
                e.Shape.StartAnimation("RotationAngleInDegrees", follow);
            }
            else
            {
                e.Shape.StopAnimation("RotationAngleInDegrees");
                if (--shownTotal == 0) clock.StopAnimation("Angle");
            }
        }
    }
}

