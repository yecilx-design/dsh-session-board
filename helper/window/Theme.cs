using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace SessionBoard
{
    /// <summary>
    /// 一套配色，数值来自设计稿 v4。浮窗玻璃有两套：背后有系统模糊时用半透明的 Glass，
    /// 系统关掉了透明效果（或模糊不可用）时用接近不透明的 SolidGlass。
    /// </summary>
    sealed class Palette
    {
        public bool Dark;

        public Brush Text, Text2, Text3;
        public Brush WindowTint, WindowSolid;
        public Brush Card, Rim, Separator;
        public Color RowHover, RowHoverHi, RowPress;
        public Brush SegTrack, SegThumb;
        public Color SegThumbShadow;
        public Brush Clay, Star;
        public Color Focus, CloseHover;

        public Color Waiting, Failed, Done, Idle, Running, RunningTrack, Halo;

        public Color ThumbScroll, ThumbHover, ThumbDrag;
        public Brush Lane;

        public Brush Glass, GlassSoft, SolidGlass, SolidGlassSoft, Sheen;
        /// <summary>
        /// 系统给的背景模糊程度是固定的，而且很重，背后的字完全糊掉。模糊层只以这个不透明度画出来，
        /// 剩下的让清晰的桌面直接透过来，再叠上 Glass 的着色，就是一块薄玻璃。
        /// </summary>
        public double BackdropMix;
        public Brush IslandRim, Badge, IslandSep, IslandTrack, AlertRing;
        /// <summary>液态玻璃的边：外圈细线、往里渐淡的白光（乘 GlassGlowLevel）、下沿里面的暗边。</summary>
        public Brush GlassLine, GlassGlow, GlassShade;
        public double GlassGlowLevel;
        public Color IslandHover;
        public Color WaitingText, FailedText, DoneText;
        public Color Shadow, Glow;
        public double ShadowOpacity, GlowOpacity;

        public Brush MenuBackground, MenuBorder;
        public Color MenuHover;

        public Color StatusColor(Group g)
        {
            switch (g)
            {
                case Group.Waiting: return Waiting;
                case Group.Failed: return Failed;
                case Group.Done: return Done;
                case Group.Running: return Running;
                default: return Idle;
            }
        }

        public Color StatusTextColor(Group g)
        {
            switch (g)
            {
                case Group.Waiting: return WaitingText;
                case Group.Failed: return FailedText;
                default: return DoneText;
            }
        }
    }

    static class Theme
    {
        static bool? forced;

        public static Palette Current { get; private set; }

        /// <summary>系统“透明效果”开关。关掉时浮窗不用模糊玻璃。</summary>
        public static bool Transparency { get; private set; }

        public static event EventHandler Changed;

        /// <summary>系统设置里关闭了动画效果时为 true；弹簧动画直接跳到终点，转圈放慢。</summary>
        public static bool ReducedMotion
        {
            get { return !SystemParameters.ClientAreaAnimation; }
        }

        public static void Init(bool? forceDark)
        {
            forced = forceDark;
            Current = For(forced ?? SystemDark());
            Transparency = SystemTransparency();
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        }

        static void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            Application app = Application.Current;
            if (app == null) return;
            app.Dispatcher.BeginInvoke(new Action(delegate
            {
                bool dark = forced ?? SystemDark();
                bool transparency = SystemTransparency();
                if (dark == Current.Dark && transparency == Transparency) return;
                if (dark != Current.Dark) Current = For(dark);
                Transparency = transparency;
                EventHandler handler = Changed;
                if (handler != null) handler(null, EventArgs.Empty);
            }));
        }

        public static bool SystemDark()
        {
            return PersonalizeFlag("AppsUseLightTheme", 1) == 0;
        }

        static bool SystemTransparency()
        {
            return PersonalizeFlag("EnableTransparency", 1) != 0;
        }

        static int PersonalizeFlag(string name, int fallback)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object value = key == null ? null : key.GetValue(name);
                    if (value is int) return (int)value;
                }
            }
            catch (Exception) { }
            return fallback;
        }

        public static Color Hex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        public static Color Rgba(byte r, byte g, byte b, double a)
        {
            return Color.FromArgb((byte)Math.Round(a * 255), r, g, b);
        }

        public static SolidColorBrush Solid(Color c)
        {
            SolidColorBrush brush = new SolidColorBrush(c);
            brush.Freeze();
            return brush;
        }

        public static Color Clear(Color c)
        {
            return Color.FromArgb(0, c.R, c.G, c.B);
        }

        /// <summary>CSS linear-gradient(160deg, …) 的白色描边：左上亮、右下回光。</summary>
        static Brush RimBrush(double a0, double a1, double a2, double a3, double s1, double s2)
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0.33, 0.03);
            brush.EndPoint = new Point(0.67, 0.97);
            brush.GradientStops.Add(new GradientStop(Rgba(255, 255, 255, a0), 0));
            brush.GradientStops.Add(new GradientStop(Rgba(255, 255, 255, a1), s1));
            brush.GradientStops.Add(new GradientStop(Rgba(255, 255, 255, a2), s2));
            brush.GradientStops.Add(new GradientStop(Rgba(255, 255, 255, a3), 1));
            brush.Freeze();
            return brush;
        }

        static Brush Vertical(Color top, Color bottom)
        {
            LinearGradientBrush brush = new LinearGradientBrush(top, bottom, 90);
            brush.Freeze();
            return brush;
        }

        /// <summary>只在下半部出现的颜色：上半透明，往下沿渐深。</summary>
        static Brush Shade(Color clear, Color deep)
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0.5, 0);
            brush.EndPoint = new Point(0.5, 1);
            brush.GradientStops.Add(new GradientStop(clear, 0));
            brush.GradientStops.Add(new GradientStop(clear, 0.5));
            brush.GradientStops.Add(new GradientStop(deep, 1));
            brush.Freeze();
            return brush;
        }

        /// <summary>玻璃上半部的一层白色高光，往下渐隐，让平面看起来有弧度。</summary>
        static Brush SheenBrush(double alpha)
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0.5, 0);
            brush.EndPoint = new Point(0.5, 1);
            brush.GradientStops.Add(new GradientStop(Rgba(255, 255, 255, alpha), 0));
            brush.GradientStops.Add(new GradientStop(Rgba(255, 255, 255, alpha * 0.35), 0.45));
            brush.GradientStops.Add(new GradientStop(Rgba(255, 255, 255, 0), 1));
            brush.Freeze();
            return brush;
        }

        public static Palette For(bool dark)
        {
            return dark ? DarkPalette() : LightPalette();
        }

        static Palette LightPalette()
        {
            Palette p = new Palette();
            p.Dark = false;
            p.Text = Solid(Hex("#141413"));
            p.Text2 = Solid(Hex("#5E5D59"));
            p.Text3 = Solid(Hex("#73726C"));
            // 系统亚克力自带模糊和底色，这里只叠一层暖色，让它接近设计稿的象牙白。
            p.WindowTint = Vertical(Rgba(250, 249, 245, 0.50), Rgba(250, 249, 245, 0.32));
            p.WindowSolid = Solid(Hex("#F4F2EC"));
            p.Card = Solid(Rgba(255, 255, 255, 0.45));
            p.Rim = RimBrush(0.95, 0.40, 0.14, 0.60, 0.30, 0.62);
            p.Separator = Solid(Rgba(31, 30, 29, 0.08));
            p.RowHover = Rgba(255, 255, 255, 0.55);
            p.RowHoverHi = Rgba(255, 255, 255, 0.80);
            p.RowPress = Rgba(20, 20, 19, 0.06);
            p.SegTrack = Solid(Rgba(120, 110, 95, 0.10));
            p.SegThumb = Solid(Rgba(255, 255, 255, 0.92));
            p.SegThumbShadow = Rgba(31, 30, 29, 1);
            p.Clay = Solid(Hex("#D97757"));
            p.Star = Solid(Hex("#C66A47"));
            p.Focus = Hex("#B85A3A");
            p.CloseHover = Hex("#C42B1C");

            p.Waiting = Hex("#D97757");
            p.Failed = Hex("#E0483E");
            p.Done = Hex("#2E9E4F");
            p.Idle = Hex("#B0AEA5");
            p.Running = Hex("#2A78D6");
            p.RunningTrack = Rgba(42, 120, 214, 0.16);
            p.Halo = Rgba(217, 119, 87, 0.22);

            p.ThumbScroll = Rgba(20, 20, 19, 0.28);
            p.ThumbHover = Rgba(20, 20, 19, 0.45);
            p.ThumbDrag = Rgba(217, 119, 87, 0.90);
            p.Lane = Solid(Rgba(255, 255, 255, 0.35));

            // 薄玻璃：模糊层只画一部分，着色也淡，背后的字淡淡地透出来（清晰的桌面约透出 0.45 × 0.50）。
            p.BackdropMix = 0.55;
            p.Glass = Solid(Rgba(252, 251, 248, 0.50));
            p.GlassSoft = Solid(Rgba(252, 251, 248, 0.42));
            p.SolidGlass = Solid(Rgba(251, 250, 247, 0.95));
            p.SolidGlassSoft = Solid(Rgba(251, 250, 247, 0.92));
            p.Sheen = SheenBrush(0.30);
            p.IslandRim = RimBrush(0.95, 0.45, 0.16, 0.70, 0.30, 0.62);
            p.GlassLine = Solid(Rgba(31, 30, 29, 0.10));
            p.GlassGlow = RimBrush(1.0, 0.50, 0.28, 0.90, 0.30, 0.66);
            p.GlassGlowLevel = 1.0;
            p.GlassShade = Shade(Rgba(70, 60, 50, 0), Rgba(70, 60, 50, 0.16));
            p.Badge = Solid(Hex("#FFFFFF"));
            p.IslandSep = Solid(Rgba(31, 30, 29, 0.14));
            p.IslandTrack = Solid(Rgba(120, 110, 95, 0.14));
            p.AlertRing = Solid(Rgba(217, 119, 87, 0.60));
            p.IslandHover = Rgba(20, 20, 19, 0.06);
            p.WaitingText = Hex("#B85A3A");
            p.FailedText = Hex("#B83A31");
            p.DoneText = Hex("#247A3D");
            p.Shadow = Hex("#1F1E1D");
            p.ShadowOpacity = 0.22;
            p.Glow = Hex("#B85A3A");
            p.GlowOpacity = 0.30;

            p.MenuBackground = Solid(Hex("#FBFAF7"));
            p.MenuBorder = Solid(Rgba(31, 30, 29, 0.12));
            p.MenuHover = Rgba(20, 20, 19, 0.06);
            return p;
        }

        static Palette DarkPalette()
        {
            Palette p = new Palette();
            p.Dark = true;
            p.Text = Solid(Hex("#F5F4ED"));
            p.Text2 = Solid(Hex("#B0AEA5"));
            p.Text3 = Solid(Hex("#9C9A92"));
            p.WindowTint = Vertical(Rgba(42, 41, 39, 0.50), Rgba(24, 23, 22, 0.40));
            p.WindowSolid = Solid(Hex("#232220"));
            p.Card = Solid(Rgba(255, 255, 255, 0.06));
            p.Rim = RimBrush(0.30, 0.08, 0.03, 0.14, 0.32, 0.64);
            p.Separator = Solid(Rgba(255, 255, 255, 0.08));
            p.RowHover = Rgba(255, 255, 255, 0.10);
            p.RowHoverHi = Rgba(255, 255, 255, 0.14);
            p.RowPress = Rgba(255, 255, 255, 0.05);
            p.SegTrack = Solid(Rgba(255, 255, 255, 0.07));
            p.SegThumb = Solid(Rgba(255, 255, 255, 0.16));
            p.SegThumbShadow = Rgba(0, 0, 0, 1);
            p.Clay = Solid(Hex("#D97757"));
            p.Star = Solid(Hex("#E8957A"));
            p.Focus = Hex("#E08A6C");
            p.CloseHover = Hex("#C42B1C");

            p.Waiting = Hex("#E08A6C");
            p.Failed = Hex("#F06A60");
            p.Done = Hex("#3DBE63");
            p.Idle = Hex("#6E6D67");
            p.Running = Hex("#6AA8F0");
            p.RunningTrack = Rgba(106, 168, 240, 0.22);
            p.Halo = Rgba(224, 138, 108, 0.26);

            p.ThumbScroll = Rgba(250, 249, 245, 0.30);
            p.ThumbHover = Rgba(250, 249, 245, 0.50);
            p.ThumbDrag = Rgba(224, 138, 108, 0.90);
            p.Lane = Solid(Rgba(255, 255, 255, 0.06));

            // 深色界面背后多是白字，和玻璃上的白色图标同色，透出来就和图标搅在一起。
            // 所以模糊层画得更浓、着色也更重，清晰的桌面只透出约 0.20 × 0.38，背后的字认不出，颜色还透得过来。
            p.BackdropMix = 0.80;
            p.Glass = Solid(Rgba(36, 35, 33, 0.62));
            p.GlassSoft = Solid(Rgba(36, 35, 33, 0.52));
            p.SolidGlass = Solid(Rgba(38, 37, 35, 0.96));
            p.SolidGlassSoft = Solid(Rgba(38, 37, 35, 0.92));
            p.Sheen = SheenBrush(0.08);
            // 中段也要有 0.26 左右：在全黑的背景上只有这圈亮边勾出形状，中段太暗时上下两条边从中间断开。
            p.IslandRim = RimBrush(0.50, 0.30, 0.26, 0.36, 0.32, 0.64);
            p.GlassLine = Solid(Rgba(0, 0, 0, 0.40));
            p.GlassGlow = RimBrush(1.0, 0.50, 0.28, 0.90, 0.30, 0.66);
            p.GlassGlowLevel = 0.32;
            p.GlassShade = Shade(Rgba(0, 0, 0, 0), Rgba(0, 0, 0, 0.32));
            p.Badge = Solid(Hex("#3A3936"));
            p.IslandSep = Solid(Rgba(255, 255, 255, 0.14));
            p.IslandTrack = Solid(Rgba(255, 255, 255, 0.10));
            p.AlertRing = Solid(Rgba(224, 138, 108, 0.70));
            p.IslandHover = Rgba(255, 255, 255, 0.10);
            p.WaitingText = Hex("#E8957A");
            p.FailedText = Hex("#F28A82");
            p.DoneText = Hex("#5FCC7E");
            p.Shadow = Hex("#000000");
            p.ShadowOpacity = 0.50;
            p.Glow = Hex("#D97757");
            p.GlowOpacity = 0.28;

            p.MenuBackground = Solid(Hex("#2B2A28"));
            p.MenuBorder = Solid(Rgba(255, 255, 255, 0.10));
            p.MenuHover = Rgba(255, 255, 255, 0.08);
            return p;
        }
    }
}

