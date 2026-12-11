using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SessionBoard
{
    interface IBoardHost
    {
        BoardStore Store { get; }
        Settings Settings { get; }
        bool Quitting { get; }
        void SaveSettings();
        void OpenSession(Row row);
        void ToggleStar(Row row);
        /// <summary>请那个会话停下正在跑的这一轮（由它自己的插件执行）。</summary>
        void StopSession(Row row);
        void ShowFull();
        void ShowIsland();
        void Quit();

        /// <summary>记一行日志（window.log），给排查问题用。</summary>
        void Note(string text);
    }

    sealed class Options
    {
        public bool Launch;
        public string Data;
        public string Render;
        public string Mode = "full";
        public bool? Dark;
        public string Island = "open";
        public string View = "all";
        public bool IdleOpen;
        public double Scale = 2;
        public double Height = 440;

        public static Options Parse(string[] args)
        {
            Options o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (a)
                {
                    case "--launch": o.Launch = true; break;
                    case "--idle-open": o.IdleOpen = true; break;
                    case "--data": o.Data = next; i++; break;
                    case "--render": o.Render = next; i++; break;
                    case "--mode": o.Mode = next; i++; break;
                    case "--theme": o.Dark = next == "dark"; i++; break;
                    case "--island": o.Island = next; i++; break;
                    case "--view": o.View = next; i++; break;
                    case "--scale": o.Scale = double.Parse(next, System.Globalization.CultureInfo.InvariantCulture); i++; break;
                    case "--height": o.Height = double.Parse(next, System.Globalization.CultureInfo.InvariantCulture); i++; break;
                }
            }
            if (string.IsNullOrEmpty(o.Data))
            {
                o.Data = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".claude", "plugins", "data", "session-board-session-board");
            }
            o.Data = System.IO.Path.GetFullPath(o.Data);
            return o;
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // 清单里声明了按每块显示器的缩放比例画；没有目标框架信息的程序，WPF 默认不跟着换比例，要在用到 WPF 之前打开。
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            Options o;
            try
            {
                o = Options.Parse(args);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("参数有误：" + e.Message);
                return 2;
            }

            if (o.Launch) return Relaunch(o);
            if (o.Render != null) return Render.Run(o);
            return RunApp(o);
        }

        /// <summary>
        /// 插件调用时会等进程退出、等输出管道关闭，所以这里另起一个不继承句柄的副本，
        /// 自己马上返回 0。
        /// </summary>
        static int Relaunch(Options o)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--data \"" + o.Data + "\"");
                info.UseShellExecute = true;
                info.WorkingDirectory = o.Data;
                Native.AllowAnyForeground();
                Process.Start(info);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("启动看板窗口失败：" + e.Message);
                return 1;
            }
        }

        static string InstanceKey(string data)
        {
            uint hash = 2166136261;
            foreach (char c in data.ToLowerInvariant())
            {
                hash ^= c;
                hash *= 16777619;
            }
            return @"Local\SessionBoard." + hash.ToString("x8");
        }

        static int RunApp(Options o)
        {
            string key = InstanceKey(o.Data);
            bool created;
            Mutex mutex = new Mutex(true, key + ".lock", out created);
            EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".show");
            EventWaitHandle quit = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".quit");
            if (!created)
            {
                // 插件更新后会编译出新的 exe（文件名带源码哈希）。旧版本还在跑就让它退出，由新版本接手；
                // 同一个版本在跑就只把它叫到前台。
                string self = Process.GetCurrentProcess().ProcessName;
                bool older = Process.GetProcesses().Any(pr =>
                {
                    try { return pr.ProcessName.StartsWith("SessionBoard-", StringComparison.OrdinalIgnoreCase) && pr.ProcessName != self; }
                    catch (Exception) { return false; }
                });
                if (!older)
                {
                    show.Set();
                    return 0;
                }
                quit.Set();
                bool acquired;
                try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(5)); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) return 0;
            }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Write(o.Data, e.Exception.ToString());
                e.Handled = true;
            };
            Theme.Init(o.Dark);
            Controller controller = new Controller(o.Data, app.Dispatcher);

            Thread listener = new Thread(delegate ()
            {
                WaitHandle[] handles = { show, quit };
                while (true)
                {
                    int which = WaitHandle.WaitAny(handles);
                    if (which == 0) app.Dispatcher.BeginInvoke(new Action(controller.Reveal));
                    else
                    {
                        app.Dispatcher.BeginInvoke(new Action(controller.Quit));
                        return;
                    }
                }
            });
            listener.IsBackground = true;
            listener.Start();

            app.Dispatcher.BeginInvoke(new Action(controller.Start));
            app.Run();
            try { mutex.ReleaseMutex(); } catch (Exception) { }
            return 0;
        }
    }

    static class Log
    {
        public static void Write(string data, string text)
        {
            try
            {
                string dir = System.IO.Path.Combine(data, "window");
                Directory.CreateDirectory(dir);
                File.AppendAllText(System.IO.Path.Combine(dir, "window.log"), DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }

    /// <summary>管两个窗口、数据和偏好；窗口只通过 IBoardHost 和它说话。</summary>
    sealed class Controller : IBoardHost
    {
        readonly string data;
        readonly Dispatcher dispatcher;
        readonly BoardStore store;
        readonly Settings settings;
        MainWindow full;
        IslandWindow island;
        DispatcherTimer tick;
        bool quitting;

        public Controller(string data, Dispatcher dispatcher)
        {
            this.data = data;
            this.dispatcher = dispatcher;
            store = new BoardStore(data, dispatcher);
            settings = Settings.Load(data);
        }

        public BoardStore Store { get { return store; } }
        public Settings Settings { get { return settings; } }
        public bool Quitting { get { return quitting; } }

        public void Start()
        {
            store.Changed += delegate { RefreshVisible(); };
            store.Start();
            // 相对时间（“3 分钟前”）和“数据停在…”需要随时间更新。
            tick = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, delegate { RefreshVisible(); }, dispatcher);
            Theme.Changed += delegate
            {
                if (full != null) full.ApplyTheme();
                if (island != null) island.ApplyTheme();
            };
            if (settings.Mode == "island") ShowIsland(); else ShowFull();
        }

        void RefreshVisible()
        {
            if (full != null && full.IsVisible) full.Refresh();
            if (island != null && island.IsVisible) island.Refresh();
        }

        /// <summary>另一个实例请求显示：把当前形态的窗口叫出来。</summary>
        public void Reveal()
        {
            if (settings.Mode == "island") ShowIsland();
            else ShowFull();
        }

        public void ShowFull()
        {
            if (island != null && island.IsVisible)
            {
                try
                {
                    Native.NativeRect ir = Native.WindowRect(new System.Windows.Interop.WindowInteropHelper(island).Handle);
                    settings.FullX = ir.Left; settings.FullY = ir.Top;
                }
                catch (Exception) { }
                FadeOutHide(island, delegate { ShowFullCore(); });            }
            else
            {
                ShowFullCore();
            }
        }

        void ShowFullCore()
        {
            if (full == null) full = new MainWindow(this);
            if (!full.IsVisible) { full.Show(); FadeIn(full); }
            if (full.WindowState == WindowState.Minimized) full.WindowState = WindowState.Normal;
            // 整窗在浮窗当前位置展开，并钳制到屏幕工作区内（贴边不被裁）
            if (!double.IsNaN(settings.FullX) && !double.IsNaN(settings.FullY))
            {
                try
                {
                    IntPtr fh = new System.Windows.Interop.WindowInteropHelper(full).Handle;
                    Native.MoveWindow(fh, (int)Math.Round(settings.FullX), (int)Math.Round(settings.FullY));
                    Native.NativeRect area = Native.WorkArea(fh);
                    Native.NativeRect wr = Native.WindowRect(fh);
                    int w = wr.Right - wr.Left, h = wr.Bottom - wr.Top;
                    int nx = wr.Left, ny = wr.Top;
                    if (nx < area.Left) nx = area.Left;
                    if (nx + w > area.Right) nx = Math.Max(area.Left, area.Right - w);
                    if (ny < area.Top) ny = area.Top;
                    if (ny + h > area.Bottom) ny = Math.Max(area.Top, area.Bottom - h);
                    if (nx != wr.Left || ny != wr.Top) Native.MoveWindow(fh, nx, ny);
                    settings.FullX = nx; settings.FullY = ny;
                }
                catch (Exception) { }
            }
            full.Refresh();
            full.Activate();
            Native.BringToFront(full);
            settings.Mode = "full";
            SaveSettings();
        }

        public void ShowIsland()
        {
            if (full != null && full.IsVisible)
            {
                full.RememberBounds();
                ShrinkOutHide(full, 0.9, delegate { ShowIslandCore(); });
            }
            else
            {
                ShowIslandCore();
            }
        }

        void ShowIslandCore()
        {
            if (island == null) island = new IslandWindow(this);
            else island.ResetAlerts();
            if (!island.IsVisible) { island.Show(); FadeIn(island); }
            island.Refresh();
            settings.Mode = "island";
            SaveSettings();
        }

        public void SaveSettings()
        {
            settings.Save();
        }

        // 整窗 / 浮窗切换的淡入淡出过渡（避免瞬间切换生硬）
        static void ShrinkOutHide(System.Windows.Window w, double toScale, System.Action onDone)
        {
            System.Windows.FrameworkElement content = null;
            try
            {
                content = w.Content as System.Windows.FrameworkElement;
                if (content != null)
                {
                    var st = new System.Windows.Media.ScaleTransform(1, 1);
                    content.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
                    content.RenderTransform = st;
                    var sx = new System.Windows.Media.Animation.DoubleAnimation(1, toScale, TimeSpan.FromMilliseconds(220));
                    sx.EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
                    var sy = new System.Windows.Media.Animation.DoubleAnimation(1, toScale, TimeSpan.FromMilliseconds(220));
                    sy.EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
                    st.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, sx);
                    st.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, sy);
                }
                var a = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220));
                a.EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
                a.Completed += delegate
                {
                    try { w.BeginAnimation(System.Windows.UIElement.OpacityProperty, null); w.Opacity = 1; if (content != null) content.RenderTransform = null; w.Hide(); }
                    catch (Exception) { try { w.Hide(); } catch (Exception) { } }
                    try { if (onDone != null) onDone(); } catch (Exception) { }
                };
                w.BeginAnimation(System.Windows.UIElement.OpacityProperty, a);
            }
            catch (Exception) { try { if (content != null) content.RenderTransform = null; w.Hide(); } catch (Exception) { } try { if (onDone != null) onDone(); } catch (Exception) { } }
        }

        static void FadeIn(System.Windows.Window w)
        {
            try
            {
                w.Opacity = 0;
                var a = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240));
                a.EasingFunction = new System.Windows.Media.Animation.QuarticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                w.BeginAnimation(System.Windows.UIElement.OpacityProperty, a);
            }
            catch (Exception) { try { w.Opacity = 1; } catch (Exception) { } }
        }
        static void FadeOutHide(System.Windows.Window w, System.Action onDone)
        {            try
            {
                var a = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
                a.EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut };
                a.Completed += delegate
                {
                    try { w.BeginAnimation(System.Windows.UIElement.OpacityProperty, null); w.Opacity = 1; w.Hide(); }
                    catch (Exception) { try { w.Hide(); } catch (Exception) { } }
                    try { if (onDone != null) onDone(); } catch (Exception) { }
                };
                w.BeginAnimation(System.Windows.UIElement.OpacityProperty, a);
            }
            catch (Exception) { try { w.Hide(); } catch (Exception) { } try { if (onDone != null) onDone(); } catch (Exception) { } }
        }

        public void Note(string text)
        {
            Log.Write(data, text);
        }

        public void OpenSession(Row row)
        {
            if (row == null || string.IsNullOrEmpty(row.Id)) return;
            try
            {
                // DSH：写激活请求文件，交给 DSH Host 打开发起该会话
                long at = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                System.IO.File.WriteAllText(System.IO.Path.Combine(data, "activate-request.json"),
                    "{\"id\":\"" + row.Id.Replace("\"", "") + "\",\"at\":" + at + "}");
            }
            catch (Exception e) { Log.Write(data, "写激活请求失败：" + e.Message); }
            try
            {
                if (!string.IsNullOrEmpty(row.Link) && row.Link.StartsWith("claude://", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo(row.Link) { UseShellExecute = true });
            }
            catch (Exception e) { Log.Write(data, "打开会话失败：" + e.Message); }
        }

        public void ToggleStar(Row row)
        {
            try
            {
                store.ToggleStar(row.Id);
            }
            catch (Exception e)
            {
                Log.Write(data, "写 stars.json 失败：" + e.Message);
            }
        }

        public void StopSession(Row row)
        {
            try
            {
                store.RequestStop(row);
            }
            catch (Exception e)
            {
                Log.Write(data, "写停止请求失败：" + e.Message);
            }
        }

        public void Quit()
        {
            if (quitting) return;
            quitting = true;
            if (full != null && full.IsVisible) full.RememberBounds();
            SaveSettings();
            store.Dispose();
            if (tick != null) tick.Stop();
            Application.Current.Shutdown();
        }
    }

    /// <summary>离屏渲染：把界面画在设计稿同款壁纸上存成 PNG，用来自查布局。</summary>
    static class Render
    {
        sealed class Host : IBoardHost
        {
            readonly BoardStore store;
            readonly Settings settings;

            public Host(BoardStore store, Settings settings)
            {
                this.store = store;
                this.settings = settings;
            }

            public BoardStore Store { get { return store; } }
            public Settings Settings { get { return settings; } }
            public bool Quitting { get { return false; } }
            public void SaveSettings() { }
            public void OpenSession(Row row) { }
            public void ToggleStar(Row row) { }
            public void StopSession(Row row) { }
            public void ShowFull() { }
            public void ShowIsland() { }
            public void Quit() { }
            public void Note(string text) { Console.Error.WriteLine(text); }
        }

        public static int Run(Options o)
        {
            try
            {
                Spring.Instant = true;
                Theme.Init(o.Dark ?? false);
                Palette p = Theme.Current;
                BoardStore store = new BoardStore(o.Data, Dispatcher.CurrentDispatcher);
                Settings settings = new Settings();
                settings.View = o.View;
                settings.IdleOpen = o.IdleOpen;
                settings.IslandStarred = o.View == "starred";
                Host host = new Host(store, settings);

                double width = 460;
                double height = o.Mode == "island" ? o.Height : 800;
                Canvas scene = new Canvas();
                scene.Width = width;
                scene.Height = height;
                scene.Background = Theme.Solid(Theme.Hex(p.Dark ? "#121211" : "#EFE9DD"));
                Canvas wallpaper = Wallpaper(p.Dark, o.Mode == "island");
                scene.Children.Add(wallpaper);

                IslandView island = null;
                if (o.Mode == "island")
                {
                    island = new IslandView(host, null, p, true, null);
                    island.Refresh();
                    island.Preview(o.Island);
                    // 场景的边就是屏幕的边：吸边时浮窗窗口有一截在屏幕外面，和真实窗口吸边时的位置一样。
                    double left = (width - IslandView.ViewWidth) / 2;
                    double top = 2;
                    switch (island.Dock)
                    {
                        case DockEdge.Top:
                            top = -IslandView.DockOffset;
                            break;
                        case DockEdge.Left:
                            left = -(IslandView.SideMargin + IslandView.DockHide);
                            top = 40;
                            break;
                        case DockEdge.Right:
                            left = width + IslandView.DockHide - IslandView.SideMargin - IslandView.CardWidth;
                            top = 40;
                            break;
                    }
                    Canvas.SetLeft(island, left);
                    Canvas.SetTop(island, top);
                    scene.Children.Add(island);
                }
                else
                {
                    Rect frame = new Rect(40, 50, 380, 700);
                    Border shadow = new Border();
                    shadow.Width = frame.Width;
                    shadow.Height = frame.Height;
                    shadow.CornerRadius = new CornerRadius(8);
                    shadow.Background = scene.Background;
                    shadow.Effect = Ui.Shadow(Theme.Hex("#1F1E1D"), p.Dark ? 0.55 : 0.22, 50, 20);
                    Canvas.SetLeft(shadow, frame.X);
                    Canvas.SetTop(shadow, frame.Y);
                    scene.Children.Add(shadow);

                    Grid window = new Grid();
                    window.Width = frame.Width;
                    window.Height = frame.Height;
                    window.Clip = new RectangleGeometry(new Rect(0, 0, frame.Width, frame.Height), 8, 8);
                    // 近似系统亚克力：同一张壁纸模糊后叠一层半透明底色。
                    Canvas blurred = Wallpaper(p.Dark, false);
                    blurred.Margin = new Thickness(-frame.X, -frame.Y, 0, 0);
                    blurred.Effect = new BlurEffect { Radius = 60, RenderingBias = RenderingBias.Quality };
                    window.Children.Add(blurred);
                    Border acrylic = new Border();
                    acrylic.Background = Theme.Solid(p.Dark ? Theme.Rgba(32, 32, 32, 0.62) : Theme.Rgba(243, 243, 243, 0.55));
                    window.Children.Add(acrylic);
                    Grid tint = new Grid();
                    tint.Background = p.WindowTint;
                    FullView view = new FullView(host, null, p);
                    tint.Children.Add(view);
                    window.Children.Add(tint);
                    Border rim = new Border();
                    rim.CornerRadius = new CornerRadius(8);
                    rim.BorderThickness = new Thickness(1);
                    rim.BorderBrush = p.Rim;
                    rim.IsHitTestVisible = false;
                    window.Children.Add(rim);
                    Canvas.SetLeft(window, frame.X);
                    Canvas.SetTop(window, frame.Y);
                    scene.Children.Add(window);
                    view.Refresh();
                }

                Size size = new Size(width, height);
                Layout(scene, size);
                if (island != null)
                {
                    // 模拟浮窗背后的模糊层：每块玻璃底下垫一块同形状的模糊壁纸，和真窗口一样只盖一部分。
                    int at = scene.Children.IndexOf(island);
                    foreach (GlassShape shape in island.GlassShapes(scene))
                    {
                        Canvas blurred = Wallpaper(p.Dark, true);
                        blurred.Effect = new BlurEffect { Radius = 48, RenderingBias = RenderingBias.Quality };
                        blurred.Clip = new RectangleGeometry(shape.Bounds, shape.Radius, shape.Radius);
                        blurred.Opacity = shape.Opacity;
                        scene.Children.Insert(at++, blurred);
                    }
                    Layout(scene, size);
                }

                RenderTargetBitmap bitmap = new RenderTargetBitmap((int)(width * o.Scale), (int)(height * o.Scale), 96 * o.Scale, 96 * o.Scale, PixelFormats.Pbgra32);
                bitmap.Render(scene);
                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(o.Render)));
                using (FileStream fs = File.Create(o.Render)) encoder.Save(fs);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.ToString());
                return 1;
            }
        }

        static void Layout(Canvas scene, Size size)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                // 先量排版队列里变了的元素：量出的大小变了会通知父元素重新量。直接从根 Arrange 的话，
                // 祖先都没变的元素要到 Arrange 时才量，父元素收不到通知，还按旧大小给它留位置。真窗口的排版也是先量队列。
                scene.UpdateLayout();
                scene.Measure(size);
                scene.Arrange(new Rect(size));
                scene.UpdateLayout();
                Flush();
            }
        }

        static void Flush()
        {
            DispatcherFrame frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate { frame.Continue = false; }));
            Dispatcher.PushFrame(frame);
        }

        static Canvas Wallpaper(bool dark, bool island)
        {
            Canvas c = new Canvas();
            c.Width = 460;
            c.Height = 800;
            if (island)
            {
                Blob(c, dark ? "#8A4630" : "#E59A7C", -90, -60, 280);
                Blob(c, dark ? "#7A3F57" : "#D58FA8", 340, 40, 160);
                Blob(c, dark ? "#2F4F72" : "#8DB5DD", 250, 230, 260);
                Blob(c, dark ? "#4A5A36" : "#A3B587", -40, 300, 220);
            }
            else
            {
                Blob(c, dark ? "#8A4630" : "#E59A7C", -110, -10, 320);
                Blob(c, dark ? "#7A3F57" : "#D58FA8", 330, 60, 150);
                Blob(c, dark ? "#2F4F72" : "#8DB5DD", 280, 330, 280);
                Blob(c, dark ? "#4A5A36" : "#A3B587", -60, 560, 260);
                Blob(c, dark ? "#6B5236" : "#E2BD93", 170, 690, 220);
            }
            return c;
        }

        static void Blob(Canvas c, string color, double x, double y, double size)
        {
            Ellipse e = new Ellipse();
            e.Width = size;
            e.Height = size;
            e.Fill = Theme.Solid(Theme.Hex(color));
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            c.Children.Add(e);
        }
    }
}

