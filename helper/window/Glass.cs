using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using WinComp = Windows.UI.Composition;

namespace SessionBoard
{
    /// <summary>浮窗里的一块玻璃：相对浮窗左上角的位置（DIP）、圆角，和模糊层在这块上画出的不透明度。</summary>
    struct GlassShape
    {
        public Rect Bounds;
        public double Radius;
        public double Opacity;
    }

    /// <summary>
    /// 浮窗玻璃背后的模糊层。
    /// 浮窗是透明分层窗口，系统给它的模糊只能铺满整个窗口矩形，不能只铺在玻璃块上；
    /// 所以另开一个普通窗口排在浮窗正下方（浮窗归它所有），只在玻璃块的位置画出背后桌面的模糊。
    /// 浮窗自己画着色、高光、描边和文字。
    /// </summary>
    interface IGlassPlate
    {
        Window Window { get; }
        IntPtr Handle { get; }

        /// <summary>按浮窗当前的玻璃块重画模糊层。scale 是 DIP 到物理像素的倍数。</summary>
        void Update(IList<GlassShape> shapes, double scale);
    }

    static class GlassPlates
    {
        /// <summary>建不出来（系统太旧、缺组件）时返回 null，并给出原因；浮窗退回不透明的玻璃色。</summary>
        public static IGlassPlate TryCreate(out string error)
        {
            error = null;
            try
            {
                return Create();
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return null;
            }
        }

        // 单独一个方法：缺少 Windows.UI.Composition 时，类型加载失败发生在这里，能被上面接住。
        [MethodImpl(MethodImplOptions.NoInlining)]
        static IGlassPlate Create()
        {
            return new CompositionPlate();
        }
    }

    /// <summary>用 Windows.UI.Composition 的宿主背景画刷实现的模糊层，圆角是抗锯齿的，任意半径。</summary>
    sealed class CompositionPlate : IGlassPlate
    {
        sealed class Pane
        {
            public WinComp.SpriteVisual Visual;
            public WinComp.CompositionRoundedRectangleGeometry Shape;
            // 上次设下去的值。没变的不再设：每设一次合成器就要提交一次，系统也要为它多合成一帧。
            public bool Shown;
            public Vector3 Offset;
            public Vector2 Size;
            public float Radius = -1;
            public float Opacity = -1;
        }

        readonly Window window;
        readonly IntPtr hwnd;
        readonly WinComp.Compositor compositor;
        readonly WinComp.CompositionTarget target;
        readonly WinComp.ContainerVisual root;
        readonly WinComp.CompositionBrush backdrop;
        readonly List<Pane> panes = new List<Pane>();
        string region = "";

        public CompositionPlate()
        {
            window = new Window();
            window.Title = "会话看板浮窗玻璃";
            window.WindowStyle = WindowStyle.None;
            window.ResizeMode = ResizeMode.NoResize;
            window.ShowInTaskbar = false;
            window.ShowActivated = false;
            window.Topmost = true;
            window.Focusable = false;
            window.Background = Brushes.Transparent;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -32000;
            window.Top = -32000;
            window.Width = 1;
            window.Height = 1;
            hwnd = new WindowInteropHelper(window).EnsureHandle();
            Native.PrepareGlassPlate(hwnd);

            compositor = Composition.Compositor;
            target = Composition.Attach(hwnd, false);
            root = compositor.CreateContainerVisual();
            target.Root = root;
            backdrop = compositor.CreateHostBackdropBrush();
        }

        public Window Window
        {
            get { return window; }
        }

        public IntPtr Handle
        {
            get { return hwnd; }
        }

        Pane NewPane()
        {
            Pane pane = new Pane();
            pane.Visual = compositor.CreateSpriteVisual();
            pane.Visual.Brush = backdrop;
            pane.Shape = compositor.CreateRoundedRectangleGeometry();
            pane.Visual.Clip = compositor.CreateGeometricClip(pane.Shape);
            root.Children.InsertAtTop(pane.Visual);
            return pane;
        }

        public void Update(IList<GlassShape> shapes, double scale)
        {
            while (panes.Count < shapes.Count) panes.Add(NewPane());
            Native.NativeRect[] rects = new Native.NativeRect[shapes.Count];
            StringBuilder signature = new StringBuilder();
            for (int i = 0; i < panes.Count; i++)
            {
                Pane pane = panes[i];
                if (i >= shapes.Count)
                {
                    if (pane.Shown)
                    {
                        pane.Shown = false;
                        pane.Visual.IsVisible = false;
                    }
                    continue;
                }
                GlassShape s = shapes[i];
                float x = (float)(s.Bounds.X * scale);
                float y = (float)(s.Bounds.Y * scale);
                float w = (float)(s.Bounds.Width * scale);
                float h = (float)(s.Bounds.Height * scale);
                float r = (float)Math.Min(s.Radius * scale, Math.Min(w, h) / 2);
                float opacity = (float)Math.Max(0, Math.Min(1, s.Opacity));
                Vector3 offset = new Vector3(x, y, 0);
                Vector2 size = new Vector2(w, h);
                if (!pane.Shown)
                {
                    pane.Shown = true;
                    pane.Visual.IsVisible = true;
                }
                if (offset != pane.Offset)
                {
                    pane.Offset = offset;
                    pane.Visual.Offset = offset;
                }
                if (size != pane.Size)
                {
                    pane.Size = size;
                    pane.Visual.Size = size;
                    pane.Shape.Size = size;
                }
                if (r != pane.Radius)
                {
                    pane.Radius = r;
                    pane.Shape.CornerRadius = new Vector2(r, r);
                }
                if (opacity != pane.Opacity)
                {
                    pane.Opacity = opacity;
                    pane.Visual.Opacity = opacity;
                }

                // 窗口区域只要盖住玻璃块（多留 1 像素），区域外的点击直接穿到后面的窗口。
                Native.NativeRect rect = new Native.NativeRect();
                rect.Left = (int)Math.Floor(x) - 1;
                rect.Top = (int)Math.Floor(y) - 1;
                rect.Right = (int)Math.Ceiling(x + w) + 1;
                rect.Bottom = (int)Math.Ceiling(y + h) + 1;
                rects[i] = rect;
                signature.Append(rect.Left).Append(',').Append(rect.Top).Append(',').Append(rect.Right).Append(',').Append(rect.Bottom).Append(';');
            }
            string next = signature.ToString();
            if (next == region) return;
            region = next;
            Native.SetRegion(hwnd, rects);
        }
    }
}

