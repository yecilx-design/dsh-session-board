using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Web.Script.Serialization;

// DSH 会话浮窗 — 原生 WPF（无 Electron）。
// 读取 Host 写的 state.json；按内容签名变化重建，避免每秒抖动；带出现/状态动效。
public class IslandProgram
{
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    public static string StatePath;
    public static string LogPath;
    public static string ActivateUrl = "";
    public static double Scale = 1.0;
    public static string Position = "top-right";
    public static string SoundMode = "all";
    public static bool Details = true;
    public static int MaxRows = 5;

    public static void LogPublic(string m) { Log(m); }
    static void Log(string m) { try { File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + m + "\n"); } catch { } }

    [STAThread]
    public static void Main(string[] args)
    {
        string dsh = Environment.GetEnvironmentVariable("DSH_HOME");
        if (string.IsNullOrEmpty(dsh)) dsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
        string dir = Path.Combine(dsh, "dsh-session-board");
        StatePath = Path.Combine(dir, "state.json");
        LogPath = Path.Combine(dir, "helper.log");
        foreach (var a in args)
        {
            if (a.StartsWith("--state=")) StatePath = a.Substring(8);
            else if (a.StartsWith("--log=")) LogPath = a.Substring(6);
            else if (a.StartsWith("--activate=")) ActivateUrl = a.Substring(11);
        }
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
        bool created;
        var mutex = new Mutex(true, "Global\\dsh-session-board-helper", out created);
        if (!created) { Log("another instance; exit"); return; }
        Log("start pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + " state=" + StatePath);
        try
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Run(new IslandWindow());
        }
        catch (Exception ex) { Log("fatal " + ex); }
    }
}

public class IslandItem
{
    public string id = "", title = "", detail = "", status = "idle", workspace = "";
    public long since, lastActivity, order;
}

public class IslandWindow : Window
{
    Border root;
    StackPanel list;
    TextBlock header;
    DispatcherTimer timer;
    string lastRaw = "", lastSig = "";
    int rowCount = 0;
    Dictionary<string, string> prevStatus = new Dictionary<string, string>(); // 用于状态动效
    bool collapsed = false;
    Dictionary<string, string> prevSound = new Dictionary<string, string>();  // 用于提示音
    Dictionary<string, TextBlock> timeLabels = new Dictionary<string, TextBlock>();
    Dictionary<string, long> sinceMap = new Dictionary<string, long>();
    Dictionary<string, long> lastActMap = new Dictionary<string, long>();

    static readonly Dictionary<string, Color> StatusColor = new Dictionary<string, Color> {
        { "attention", Color.FromRgb(0xF5,0x9E,0x0B) },
        { "error",     Color.FromRgb(0xEF,0x44,0x44) },
        { "done",      Color.FromRgb(0x22,0xC5,0x5E) },
        { "running",   Color.FromRgb(0x3B,0x82,0xF6) },
        { "stopped",   Color.FromRgb(0x94,0xA3,0xB8) },
        { "idle",      Color.FromRgb(0x64,0x74,0x8B) },
    };

    public IslandWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        SizeToContent = SizeToContent.Manual;
        Width = 340;

        root = new Border
        {
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)),
            Background = new SolidColorBrush(Color.FromArgb(236, 250, 250, 252)),
            Padding = new Thickness(12)
        };
        var outer = new StackPanel();
        header = new TextBlock
        {
            Text = "DSH 会话",
            Foreground = new SolidColorBrush(Color.FromArgb(235, 34, 38, 46)),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(2, 0, 2, 8)
        };
        outer.Children.Add(header);
        list = new StackPanel();
        outer.Children.Add(list);
        root.Child = outer;
        Content = root;

        MouseLeftButtonDown += (s, e) =>
        {
            try
            {
                if (e.ClickCount == 2) { ToggleCollapse(); return; }
                DragMove();
                if (Top < 40) Top = 12;
            }
            catch { }
        };
        Loaded += (s, e) => { ApplyPosition(); TimerStart(); };
        Closed += (s, e) => { if (timer != null) timer.Stop(); };
    }

    void TimerStart()
    {
        timer = new DispatcherTimer();
        timer.Interval = TimeSpan.FromMilliseconds(400);
        timer.Tick += (s, e) => Tick();
        timer.Start();
        Tick();
    }

    static long ToLong(Dictionary<string, object> d, string k)
    { object v; if (d != null && d.TryGetValue(k, out v) && v != null) { try { return Convert.ToInt64(v); } catch { return 0; } } return 0; }
    static string ToStr(Dictionary<string, object> d, string k)
    { object v; if (d != null && d.TryGetValue(k, out v) && v != null) return Convert.ToString(v); return ""; }
    static string Elapsed(long since, long now)
    {
        if (since <= 0) return "";
        long s = (now - since) / 1000; if (s < 0) s = 0;
        if (s < 60) return s + "秒";
        if (s < 3600) return (s / 60) + "分钟";
        if (s < 86400) return (s / 3600) + "小时";
        return (s / 86400) + "天";
    }

    void Tick()
    {
        string raw;
        try { raw = File.ReadAllText(IslandProgram.StatePath); }
        catch { if (rowCount != 0) ShowEmpty("等待 DSH…"); return; }
        if (raw == lastRaw) return;
        lastRaw = raw;
        try { OnData(raw); }
        catch (Exception ex) { IslandProgram.LogPublic("render " + ex.Message); }
    }

    void OnData(string raw)
    {
        var ser = new JavaScriptSerializer();
        var data = ser.Deserialize<Dictionary<string, object>>(raw);
        long at = ToLong(data, "at");
        Dictionary<string, object> settings = null;
        object sv; if (data.TryGetValue("settings", out sv)) settings = sv as Dictionary<string, object>;
        if (settings != null)
        {
            var pos = ToStr(settings, "position"); if (pos.Length > 0) IslandProgram.Position = pos;
            var sz = ToStr(settings, "size"); IslandProgram.Scale = sz == "small" ? 0.85 : (sz == "large" ? 1.15 : 1.0);
            var snd = ToStr(settings, "sound"); if (snd.Length > 0) IslandProgram.SoundMode = snd;
            object dv; if (settings.TryGetValue("details", out dv)) IslandProgram.Details = !(dv is bool) || (bool)dv;
            long mr = ToLong(settings, "maxRows"); if (mr > 0) IslandProgram.MaxRows = (int)mr;
        }
        long maxAgeHours = 24;
        if (settings != null && settings.ContainsKey("maxAgeHours")) { try { maxAgeHours = Convert.ToInt64(settings["maxAgeHours"]); } catch { } }

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        bool expired = at > 0 && (now - at) > 5000;

        // 解析 + 过滤
        var items = new List<IslandItem>();
        var seen = new HashSet<string>();
        object arr;
        if (data.TryGetValue("sessions", out arr) && arr is System.Collections.IEnumerable && !(arr is string))
        {
            foreach (var o in (System.Collections.IEnumerable)arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                var it = new IslandItem
                {
                    id = ToStr(d, "id"), title = ToStr(d, "title"), detail = ToStr(d, "detail"),
                    status = ToStr(d, "status"), workspace = ToStr(d, "workspace"),
                    since = ToLong(d, "since"), lastActivity = ToLong(d, "lastActivity"), order = ToLong(d, "order")
                };
                if (it.id.StartsWith("mnemon-review-owner")) continue;
                if (it.status == "idle" && it.title.Length == 0) continue;
                bool active = it.status == "running" || it.status == "attention";
                if (!active && maxAgeHours > 0 && (it.lastActivity <= 0 || (now - it.lastActivity) > maxAgeHours * 3600 * 1000)) continue;
                if (it.title.Length == 0) it.title = "未命名会话";
                if (!seen.Add(it.id)) continue;
                items.Add(it);
            }
        }

        // 按最后活动时间排序：最近的放最前
        items.Sort((a, b) =>
        {
            long ta = a.lastActivity > 0 ? a.lastActivity : ((a.status == "running" || a.status == "attention") ? now : 0);
            long tb = b.lastActivity > 0 ? b.lastActivity : ((b.status == "running" || b.status == "attention") ? now : 0);
            return tb.CompareTo(ta);
        });

        // 内容签名（不含时间/at）——只在结构变化时重建，避免动画抖动
        var sb = new StringBuilder();
        sb.Append(IslandProgram.Position).Append('|').Append(IslandProgram.Scale).Append('|').Append(IslandProgram.SoundMode)
          .Append('|').Append(IslandProgram.Details ? 1 : 0).Append('|').Append(IslandProgram.MaxRows).Append('|').Append(maxAgeHours);
        int maxRows = IslandProgram.MaxRows <= 0 ? items.Count : Math.Min(IslandProgram.MaxRows, items.Count);
        for (int i = 0; i < maxRows; i++)
        {
            var it = items[i];
            sb.Append('#').Append(it.id).Append(':').Append(it.status).Append(':').Append(it.title).Append(':').Append(it.detail).Append(':').Append(it.workspace).Append(':').Append(it.order);
        }
        string sig = sb.ToString();

        if (expired)
        {
            if (sig != lastSig || rowCount != 0) { lastSig = sig; ShowEmpty("数据过期"); }
            return;
        }

        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild(items, maxRows, now);
        }
        UpdateTimes(items, maxRows, now);
        ApplyPosition();
    }

    void Rebuild(List<IslandItem> items, int maxRows, long now)
    {
        list.Children.Clear();
        timeLabels.Clear();
        sinceMap.Clear();
        lastActMap.Clear();

        if (collapsed)
        {
            rowCount = 0;
            header.Text = "DSH 会话 · " + maxRows + "（双击展开）";
            Dispatcher.BeginInvoke(new Action(ApplyPosition), DispatcherPriority.Loaded);
            return;
        }

        if (maxRows == 0) { ShowEmpty("暂无进行中会话"); return; }

        for (int i = 0; i < maxRows; i++)
        {
            var it = items[i];
            string prev; bool hasPrev = prevStatus.TryGetValue(it.id, out prev);
            var row = BuildRow(it, now, !hasPrev, hasPrev ? prev : null, i);
            list.Children.Add(row);
            sinceMap[it.id] = it.since;
            lastActMap[it.id] = it.lastActivity;
        }
        for (int i = 0; i < maxRows; i++) prevStatus[items[i].id] = items[i].status;
        rowCount = maxRows;
        header.Text = "DSH 会话 · " + maxRows;
        Dispatcher.BeginInvoke(new Action(ApplyPosition), DispatcherPriority.Loaded);
    }

    void UpdateTimes(List<IslandItem> items, int maxRows, long now)
    {
        for (int i = 0; i < maxRows; i++)
        {
            var it = items[i];
            TextBlock tb;
            if (!timeLabels.TryGetValue(it.id, out tb)) continue;
            bool active = it.status == "running" || it.status == "attention";
            tb.Text = active ? Elapsed(it.since, now) : (it.lastActivity > 0 ? Elapsed(it.lastActivity, now) : "");
        }
    }

    FrameworkElement BuildIcon(string status)
    {
        double d = 18;
        if (status == "running")
        {
            var g = new Grid { Width = d, Height = d, VerticalAlignment = VerticalAlignment.Center };
            var ring = new System.Windows.Shapes.Ellipse
            {
                Width = d - 3, Height = d - 3,
                Stroke = new SolidColorBrush(StatusColor["running"]), StrokeThickness = 2.2,
                StrokeDashArray = new DoubleCollection { 1.6, 1.2 },
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            ring.RenderTransformOrigin = new Point(0.5, 0.5);
            var rt = new RotateTransform(0);
            ring.RenderTransform = rt;
            var spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(900))) { RepeatBehavior = RepeatBehavior.Forever };
            rt.BeginAnimation(RotateTransform.AngleProperty, spin);
            g.Children.Add(ring);
            return g;
        }
        Color c = StatusColor.ContainsKey(status) ? StatusColor[status] : StatusColor["idle"];
        string glyph = status == "attention" ? "!" : status == "error" ? "✕" : status == "done" ? "✓" : "";
        var bd = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), Background = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center };
        if (glyph.Length > 0)
        {
            bd.Child = new TextBlock { Text = glyph, Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        return bd;
    }

    FrameworkElement BuildRow(IslandItem it, long now, bool isNew, string prevStatus, int index)
    {
        var row = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(26, 24, 28, 36)),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 6),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        var tt = new TranslateTransform(0, isNew ? -10 : 0);
        var st = new ScaleTransform(1, 1);
        var tg = new TransformGroup(); tg.Children.Add(st); tg.Children.Add(tt);
        row.RenderTransform = tg;
        row.RenderTransformOrigin = new Point(0.5, 0.5);
        row.Opacity = 1;   // 不做淡入（避免动画把 Opacity 卡在 0 导致整行不可见）
        row.MinHeight = 30;
        if (isNew)
        {
            var delay = TimeSpan.FromMilliseconds(Math.Min(index, 8) * 45);
            var slide = new DoubleAnimation(-12, 0, new Duration(TimeSpan.FromMilliseconds(340))) { BeginTime = delay, EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 } };
            tt.BeginAnimation(TranslateTransform.YProperty, slide);
            var sx = new DoubleAnimation(0.96, 1, new Duration(TimeSpan.FromMilliseconds(340))) { BeginTime = delay, EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } };
            var sy = new DoubleAnimation(0.96, 1, new Duration(TimeSpan.FromMilliseconds(340))) { BeginTime = delay, EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = BuildIcon(it.status);
        icon.Margin = new Thickness(0, 1, 10, 0);
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);

        var sp = new StackPanel();
        Grid.SetColumn(sp, 1);
        sp.Children.Add(new TextBlock { Text = it.title, Foreground = new SolidColorBrush(Color.FromArgb(240, 28, 32, 40)), FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        string sub = IslandProgram.Details ? (it.detail.Length > 0 ? it.detail : it.workspace) : it.workspace;
        if (sub.Length > 0)
            sp.Children.Add(new TextBlock { Text = sub, Foreground = new SolidColorBrush(Color.FromArgb(170, 58, 64, 74)), FontSize = 11, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        grid.Children.Add(sp);

        bool active = it.status == "running" || it.status == "attention";
        var tb = new TextBlock
        {
            Text = active ? Elapsed(it.since, now) : (it.lastActivity > 0 ? Elapsed(it.lastActivity, now) : ""),
            Foreground = new SolidColorBrush(Color.FromArgb(160, 92, 98, 108)),
            FontSize = 11,
            Margin = new Thickness(8, 1, 2, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(tb, 2);
        grid.Children.Add(tb);
        timeLabels[it.id] = tb;
        row.Child = grid;   // ← 之前漏了这句，导致只画了背景条、内容不显示

        // 状态动效
        string changed = (prevStatus != null && prevStatus != it.status) ? it.status : null;
        if (changed == "done")
        {
            var pop = new DoubleAnimationUsingKeyFrames();
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
            st.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            var pop2 = new DoubleAnimationUsingKeyFrames();
            pop2.KeyFrames.Add(new EasingDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            pop2.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
            pop2.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
            st.BeginAnimation(ScaleTransform.ScaleYProperty, pop2);
        }
        else if (changed == "error")
        {
            var shake = new DoubleAnimationUsingKeyFrames();
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(-5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(-4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(280))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(340))));
            tt.BeginAnimation(TranslateTransform.XProperty, shake);
        }
        else if (changed == "attention")
        {
            var pulse = new DoubleAnimation(1, 0.4, new Duration(TimeSpan.FromMilliseconds(650))) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
            icon.BeginAnimation(UIElement.OpacityProperty, pulse);
        }

        row.MouseEnter += (s, e) => { try { row.Background = new SolidColorBrush(Color.FromArgb(46, 24, 28, 36)); tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2, new Duration(TimeSpan.FromMilliseconds(120)))); } catch { } };
        row.MouseLeave += (s, e) => { try { row.Background = new SolidColorBrush(Color.FromArgb(26, 24, 28, 36)); tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, new Duration(TimeSpan.FromMilliseconds(160)))); } catch { } };

        string sid = it.id;
        row.MouseLeftButtonUp += (s, e) => { Activate(sid); };
        return row;
    }

    void ShowEmpty(string text)
    {
        rowCount = 0;
        list.Children.Clear();
        timeLabels.Clear();
        list.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush(Color.FromArgb(160, 60, 66, 76)),
            FontSize = 12,
            Margin = new Thickness(2, 2, 2, 2)
        });
        header.Text = "DSH 会话";
        Dispatcher.BeginInvoke(new Action(ApplyPosition), DispatcherPriority.Loaded);
    }

    void Activate(string id)
    {
        if (string.IsNullOrEmpty(IslandProgram.ActivateUrl)) return;
        try
        {
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.ContentType] = "application/json";
                wc.UploadString(IslandProgram.ActivateUrl, "POST", "{\"id\":\"" + id.Replace("\"", "") + "\"}");
            }
            IslandProgram.LogPublic("activate " + id);
        }
        catch (Exception ex) { IslandProgram.LogPublic("activate fail " + ex.Message); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AccentPolicy { public int AccentState; public int AccentFlags; public int GradientColor; public int AnimationId; }
    [StructLayout(LayoutKind.Sequential)]
    struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }
    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    // 用圆角区域裁剪整个窗口，让亚克力模糊也呈圆角（Win10 系统不会自动做）
    void ApplyRoundedRegion()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            double sx = dpi.DpiScaleX, sy = dpi.DpiScaleY;
            double w = Width, h = Height;
            if (double.IsNaN(w) || w <= 0) w = 340;
            if (double.IsNaN(h) || h <= 0) h = 60;
            int pw = (int)Math.Round(w * sx), ph = (int)Math.Round(h * sy);
            int r = (int)Math.Round(16 * Math.Min(sx, sy));
            IntPtr rgn = CreateRoundRectRgn(0, 0, pw + 1, ph + 1, r * 2, r * 2);
            SetWindowRgn(hwnd, rgn, true);
        }
        catch { }
    }

    // Win10 分层窗口上亚克力会把圆角变矩形，这里停用，改用 WPF 圆角半透明卡片。
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
    }

    void ToggleCollapse()
    {
        collapsed = !collapsed;
        lastSig = "";
        lastRaw = "";
        Tick();
    }

    void ApplyPosition()
    {
        try
        {
            var wa = SystemParameters.WorkArea;
            Width = 340 * IslandProgram.Scale;
            const double HEADER = 26, ROW_H = 46, GAP = 6, PAD = 24;
            int r = rowCount;
            double content = r > 0 ? (r * ROW_H + (r - 1) * GAP) : 42;
            Height = PAD + HEADER + content;
            switch (IslandProgram.Position)
            {
                case "bottom-right": Left = wa.Right - Width - 16; Top = wa.Bottom - Height - 16; break;
                case "top-left": Left = wa.Left + 16; Top = wa.Top + 12; break;
                case "bottom-left": Left = wa.Left + 16; Top = wa.Bottom - Height - 16; break;
                default: Left = wa.Right - Width - 16; Top = wa.Top + 12; break;
            }
        }
        catch { }
    }
}
