using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SessionBoard
{
    /// <summary>两边窗口共用的小部件：文字、图标、状态符号、悬停效果、菜单。</summary>
    static class Ui
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI, Microsoft YaHei UI");

        /// <summary>
        /// 火花：从中心出发的 8 道光，横竖四道长、斜的四道短。小到 13px 也分得清每一道，不糊成一团；
        /// 横竖的光正好落在像素上，画的尺寸用奇数，中心落在像素正中。
        /// </summary>
        public const string SparkPath = "M12 12V2.2M12 12L17.09 6.91M12 12H21.8M12 12L17.09 17.09M12 12V21.8M12 12L6.91 17.09M12 12H2.2M12 12L6.91 6.91";
    public const string WhalePath = "M48.8354 10.0479C48.3232 9.79199 48.1025 10.2798 47.8032 10.5278C47.7007 10.6079 47.6143 10.7119 47.5273 10.8076C46.7793 11.624 45.9048 12.1597 44.7622 12.0957C43.0923 12 41.666 12.5356 40.4058 13.8398C40.1377 12.2319 39.2476 11.272 37.8926 10.6558C37.1836 10.3359 36.4668 10.0156 35.9702 9.31982C35.6235 8.82373 35.5293 8.27197 35.356 7.72754C35.2456 7.3999 35.1353 7.06396 34.7651 7.00781C34.3633 6.94385 34.2056 7.2876 34.0479 7.57568C33.418 8.75195 33.1733 10.0479 33.1973 11.3599C33.2524 14.312 34.4736 16.6641 36.8999 18.3359C37.1758 18.5278 37.2466 18.7197 37.1597 19C36.9946 19.5757 36.7974 20.1357 36.624 20.7119C36.5137 21.0801 36.3486 21.1597 35.9624 21C34.6309 20.4321 33.481 19.5918 32.4644 18.5757C30.7393 16.8721 29.1792 14.9917 27.2334 13.52C26.7764 13.1758 26.3193 12.856 25.8467 12.5518C23.8618 10.584 26.1069 8.96777 26.627 8.77588C27.1704 8.57568 26.8159 7.8877 25.0591 7.896C23.3022 7.90381 21.6953 8.50391 19.647 9.30371C19.3477 9.42383 19.0322 9.51172 18.7095 9.58398C16.8501 9.22363 14.9199 9.14355 12.9033 9.37598C9.10596 9.80762 6.07275 11.6396 3.84326 14.7681C1.16455 18.5278 0.53418 22.7998 1.30664 27.2559C2.11768 31.9521 4.46582 35.8398 8.07373 38.8799C11.8159 42.0322 16.1255 43.5762 21.041 43.2803C24.0269 43.104 27.3516 42.6963 31.1016 39.4561C32.0469 39.936 33.0396 40.1279 34.686 40.272C35.9546 40.3921 37.1758 40.208 38.1211 40.0078C39.6021 39.688 39.4995 38.2881 38.9639 38.0322C34.623 35.9678 35.5762 36.8081 34.71 36.1279C36.9155 33.4639 40.2402 30.6958 41.54 21.728C41.6426 21.0161 41.5557 20.5679 41.54 19.9917C41.5322 19.6396 41.6108 19.5039 42.0049 19.4639C43.0923 19.3359 44.1479 19.0317 45.1167 18.4878C47.9292 16.9199 49.064 14.3438 49.3315 11.2559C49.3711 10.7837 49.3237 10.2959 48.8354 10.0479ZM24.3262 37.8398C20.1196 34.4639 18.0791 33.3521 17.2358 33.3999C16.4482 33.4482 16.5898 34.3682 16.7632 34.9678C16.9443 35.5601 17.1812 35.9683 17.5117 36.4878C17.7402 36.832 17.8979 37.3442 17.2832 37.728C15.9282 38.584 13.5728 37.4399 13.4624 37.3838C10.7207 35.7358 8.42822 33.5601 6.81348 30.584C5.25342 27.7197 4.34766 24.6479 4.19775 21.3677C4.1582 20.5757 4.38672 20.2959 5.15869 20.1519C6.17529 19.96 7.22314 19.9199 8.23926 20.0718C12.5327 20.7119 16.1885 22.6719 19.2529 25.7759C21.002 27.5439 22.3252 29.6558 23.6885 31.7202C25.1377 33.9121 26.6978 36 28.6831 37.7119C29.3843 38.312 29.9434 38.7681 30.479 39.104C28.8643 39.2881 26.1699 39.3281 24.3262 37.8398ZM26.3433 24.6001C26.3433 24.248 26.6191 23.9678 26.9658 23.9678C27.0444 23.9678 27.1152 23.9839 27.1782 24.0078C27.2651 24.04 27.3438 24.0879 27.4067 24.1602C27.5171 24.272 27.5801 24.4321 27.5801 24.6001C27.5801 24.9521 27.3042 25.2319 26.9575 25.2319C26.6108 25.2319 26.3433 24.9521 26.3433 24.6001ZM32.6064 27.8799C32.2046 28.0479 31.8027 28.1919 31.4165 28.208C30.8179 28.2397 30.1641 27.9922 29.8096 27.688C29.2583 27.2158 28.8643 26.9521 28.6987 26.1279C28.6279 25.7759 28.6675 25.2319 28.7305 24.9199C28.8721 24.248 28.7144 23.8159 28.2495 23.4238C27.8716 23.104 27.3911 23.0161 26.8633 23.0161C26.666 23.0161 26.4849 22.9277 26.3511 22.856C26.1304 22.7441 25.9492 22.4639 26.1226 22.1201C26.1777 22.0078 26.4458 21.7358 26.5088 21.688C27.2256 21.272 28.0527 21.4077 28.8169 21.7197C29.5259 22.0161 30.0615 22.5601 30.834 23.3281C31.6216 24.2559 31.7632 24.5117 32.2124 25.208C32.5669 25.752 32.8901 26.312 33.1104 26.9521C33.2446 27.3521 33.0713 27.6802 32.6064 27.8799Z";
        public const string StarSmall = "M8 1.2l2.1 4.3 4.7.7-3.4 3.3.8 4.7L8 12l-4.2 2.2.8-4.7L1.2 6.2l4.7-.7z";
        public const string StarTool = "M8 1.8l1.9 3.9 4.3.6-3.1 3 .7 4.3L8 11.6l-3.8 2 .7-4.3-3.1-3 4.3-.6z";
        public const string Cross = "M6 6l12 12M18 6L6 18";

        const string MarkWaiting = "M10 5.4v5.4M10 14.3h.01";
        const string MarkFailed = "M7.1 7.1l5.8 5.8M12.9 7.1l-5.8 5.8";
        const string MarkCheck = "M5.9 10.3l2.8 2.8 5.4-5.6";

        static ControlTemplate bareButton;
        static readonly System.Collections.Generic.Dictionary<Palette, MenuLook> menuLooks = new System.Collections.Generic.Dictionary<Palette, MenuLook>();

        /// <summary>一套配色下右键菜单的外观，建一次反复用。</summary>
        sealed class MenuLook
        {
            public ControlTemplate Menu;
            public Style Item;
        }

        public static TextBlock Text(string text, double size, Brush color, FontWeight weight)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontSize = size;
            t.Foreground = color;
            t.FontWeight = weight;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.TextWrapping = TextWrapping.NoWrap;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        public static TextBlock Numeric(string text, double size, Brush color)
        {
            TextBlock t = Text(text, size, color, FontWeights.Normal);
            Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
            t.TextTrimming = TextTrimming.None;
            return t;
        }

        public static Path Line(Geometry geometry, Brush stroke, double width)
        {
            Path path = new Path();
            path.Data = geometry;
            path.Stroke = stroke;
            path.StrokeThickness = width;
            path.StrokeStartLineCap = PenLineCap.Round;
            path.StrokeEndLineCap = PenLineCap.Round;
            path.StrokeLineJoin = PenLineJoin.Round;
            return path;
        }

        public static Path Line(string data, Brush stroke, double width)
        {
            return Line(Geometry.Parse(data), stroke, width);
        }

        public static Path Fill(Geometry geometry, Brush fill)
        {
            Path path = new Path();
            path.Data = geometry;
            path.Fill = fill;
            return path;
        }

        public static Geometry RoundRect(double x, double y, double w, double h, double r)
        {
            return new RectangleGeometry(new Rect(x, y, w, h), r, r);
        }

        /// <summary>把按 SVG viewBox 画的图形缩放到指定像素尺寸，线宽一起缩放，和 SVG 一致。</summary>
        public static FrameworkElement Glyph(double box, double size, params UIElement[] parts)
        {
            Canvas canvas = new Canvas();
            canvas.Width = box;
            canvas.Height = box;
            foreach (UIElement part in parts) canvas.Children.Add(part);
            Viewbox view = new Viewbox();
            view.Width = size;
            view.Height = size;
            view.Stretch = Stretch.Uniform;
            view.Child = canvas;
            view.VerticalAlignment = VerticalAlignment.Center;
            view.HorizontalAlignment = HorizontalAlignment.Center;
            return view;
        }

        public static FrameworkElement Spark(Brush color, double size, double width)
        {
            // 用 DeepSeek 鲸鱼标志替换原来的星芒；品牌蓝，填色
            var brand = new SolidColorBrush(Color.FromRgb(0x4D, 0x6B, 0xFE));
            FrameworkElement glyph = Glyph(50, size, Fill(Geometry.Parse(WhalePath), brand));
            glyph.UseLayoutRounding = true;
            return glyph;
        }

        public static FrameworkElement SmallStar(Brush color)
        {
            return Glyph(16, 10, Fill(Geometry.Parse(StarSmall), color));
        }

        /// <summary>状态符号：等你处理带一圈光晕，运行中是转圈，其余是实心圆加白色记号。</summary>
        public static FrameworkElement Status(Group group, Palette p, bool island)
        {
            if (group == Group.Running) return Spinner(p, island);
            string mark = group == Group.Waiting ? MarkWaiting : group == Group.Failed ? MarkFailed : MarkCheck;
            FrameworkElement icon = Glyph(20, 18,
                Fill(new EllipseGeometry(new Point(10, 10), 9, 9), Theme.Solid(p.StatusColor(group))),
                Line(mark, Brushes.White, 2.1));
            return group == Group.Waiting ? Haloed(icon, p, 3.5) : icon;
        }

        public static FrameworkElement Haloed(FrameworkElement icon, Palette p, double spread)
        {
            Grid host = new Grid();
            host.Width = 18;
            host.Height = 18;
            host.VerticalAlignment = VerticalAlignment.Center;
            Ellipse halo = new Ellipse();
            halo.Width = 18 + spread * 2;
            halo.Height = 18 + spread * 2;
            halo.Margin = new Thickness(-spread);
            halo.Fill = Theme.Solid(p.Halo);
            host.Children.Add(halo);
            host.Children.Add(icon);
            return host;
        }

        public static FrameworkElement StaleClock(Palette p)
        {
            return Glyph(20, 18,
                Fill(new EllipseGeometry(new Point(10, 10), 9, 9), Theme.Solid(p.Idle)),
                Line("M10 5.8V10l2.8 1.8", Brushes.White, 1.9));
        }

        public static FrameworkElement Spinner(Palette p, bool island)
        {
            return new Spinner(p, island);
        }

        /// <summary>只显示内容的按钮：保留按下、松开才触发的点击语义，不带系统外观。</summary>
        public static Button Bare(UIElement content)
        {
            if (bareButton == null)
            {
                bareButton = new ControlTemplate(typeof(Button));
                bareButton.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
                bareButton.Seal();
            }
            Button b = new Button();
            b.Template = bareButton;
            b.Content = content;
            b.Focusable = false;
            b.Cursor = Cursors.Hand;
            return b;
        }

        // 淡入淡出也走帧时钟（Tween），不用 WPF 的属性动画：WPF 的动画一启动，它就改按自己的节拍出帧，
        // 同时在动的弹簧隔一帧才显示一次。每个画刷、每个元素各有一个 Tween，新的淡入淡出从现在的值接着走。

        sealed class ColorFade
        {
            public Color From;
            public Color To;
            public Tween Tween;
        }

        sealed class OpacityFade
        {
            public double From;
            public double To;
            public Action Done;
            public Tween Tween;
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SolidColorBrush, ColorFade> colorFades
            = new System.Runtime.CompilerServices.ConditionalWeakTable<SolidColorBrush, ColorFade>();
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, OpacityFade> opacityFades
            = new System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, OpacityFade>();

        /// <summary>先快后慢（三次方缓出）。</summary>
        public static double EaseOut(double t)
        {
            double r = 1 - t;
            return 1 - r * r * r;
        }

        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (byte)Math.Round(a.A + (b.A - a.A) * t),
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static void FadeColor(SolidColorBrush brush, Color to, double ms)
        {
            ColorFade fade = colorFades.GetValue(brush, b =>
            {
                ColorFade f = new ColorFade();
                f.Tween = new Tween(t => b.Color = Mix(f.From, f.To, EaseOut(t)));
                return f;
            });
            fade.From = brush.Color;
            fade.To = to;
            fade.Tween.Play(ms);
        }

        public static void FadeOpacity(UIElement el, double to, double ms)
        {
            FadeOpacity(el, to, ms, null);
        }

        /// <summary>淡入淡出；done 在淡完时调用（被新的淡入淡出接替时不调用）。</summary>
        public static void FadeOpacity(UIElement el, double to, double ms, Action done)
        {
            OpacityFade fade = opacityFades.GetValue(el, e =>
            {
                OpacityFade f = new OpacityFade();
                f.Tween = new Tween(t => e.Opacity = f.From + (f.To - f.From) * EaseOut(t));
                f.Tween.Done += delegate { if (f.Done != null) f.Done(); };
                return f;
            });
            fade.From = el.Opacity;
            fade.To = to;
            fade.Done = done;
            fade.Tween.Play(ms);
        }

        /// <summary>直接改不透明度：正在淡入淡出的就地停下。</summary>
        public static void SetOpacity(UIElement el, double value)
        {
            OpacityFade fade;
            if (opacityFades.TryGetValue(el, out fade)) fade.Tween.Stop();
            el.Opacity = value;
        }

        /// <summary>
        /// 悬停变亮、按下变暗。highlight 不为空时顶部多一条 1px 内高光（玻璃边缘反光）。
        /// trigger 是接收鼠标的元素，surface 是变色的那层。
        /// </summary>
        public static void Hover(UIElement trigger, Border surface, Color hover, Color press, Color? highlight)
        {
            SolidColorBrush fill = new SolidColorBrush(Theme.Clear(hover));
            surface.Background = fill;
            SolidColorBrush edge = null;
            Color hi = highlight ?? Colors.Transparent;
            if (highlight.HasValue)
            {
                edge = new SolidColorBrush(Theme.Clear(hi));
                surface.BorderBrush = edge;
                surface.BorderThickness = new Thickness(0, 1, 0, 0);
            }
            trigger.MouseEnter += delegate
            {
                FadeColor(fill, hover, 160);
                if (edge != null) FadeColor(edge, hi, 160);
            };
            trigger.MouseLeave += delegate
            {
                FadeColor(fill, Theme.Clear(hover), 200);
                if (edge != null) FadeColor(edge, Theme.Clear(hi), 200);
            };
            trigger.PreviewMouseLeftButtonDown += delegate
            {
                FadeColor(fill, press, 60);
                if (edge != null) FadeColor(edge, Theme.Clear(hi), 60);
            };
            trigger.PreviewMouseLeftButtonUp += delegate
            {
                bool over = trigger.IsMouseOver;
                FadeColor(fill, over ? hover : Theme.Clear(hover), 140);
                if (edge != null) FadeColor(edge, over ? hi : Theme.Clear(hi), 140);
            };
        }

        /// <summary>按下时缩到 0.97，松开弹回；反馈出现在按下的那一刻。</summary>
        public static void Pressable(UIElement el)
        {
            ScaleTransform scale = new ScaleTransform(1, 1);
            el.RenderTransform = scale;
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            Spring spring = new Spring(1, 0.18, 1.0, v => { scale.ScaleX = v; scale.ScaleY = v; });
            el.PreviewMouseLeftButtonDown += delegate { spring.To(0.97); };
            el.PreviewMouseLeftButtonUp += delegate { spring.To(1); };
            el.MouseLeave += delegate { spring.To(1); };
        }

        public static Border Card(Palette p, double radius)
        {
            Border card = new Border();
            card.Background = p.Card;
            card.BorderBrush = p.Rim;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(radius);
            return card;
        }

        public static DropShadowEffect Shadow(Color color, double opacity, double blur, double depth)
        {
            DropShadowEffect fx = new DropShadowEffect();
            fx.Color = color;
            fx.Opacity = opacity;
            fx.BlurRadius = blur;
            fx.ShadowDepth = depth;
            fx.Direction = 270;
            fx.RenderingBias = RenderingBias.Performance;
            return fx;
        }

        public static ContextMenu Menu(Palette p)
        {
            MenuLook look = Look(p);
            ContextMenu menu = new ContextMenu();
            menu.Template = look.Menu;
            menu.HasDropShadow = false;
            menu.Background = p.MenuBackground;
            menu.BorderBrush = p.MenuBorder;
            menu.Foreground = p.Text;
            menu.FontFamily = Font;
            menu.FontSize = 13;
            TextOptions.SetTextFormattingMode(menu, TextFormattingMode.Display);
            menu.Resources.Add(typeof(MenuItem), look.Item);
            return menu;
        }

        static MenuLook Look(Palette p)
        {
            MenuLook look;
            if (menuLooks.TryGetValue(p, out look)) return look;

            FrameworkElementFactory frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            frame.SetValue(Border.PaddingProperty, new Thickness(4));
            frame.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 12));
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 14;
            shadow.ShadowDepth = 4;
            shadow.Direction = 270;
            shadow.Opacity = p.Dark ? 0.45 : 0.16;
            shadow.Freeze();
            frame.SetValue(UIElement.EffectProperty, shadow);
            FrameworkElementFactory items = new FrameworkElementFactory(typeof(StackPanel));
            items.SetValue(Panel.IsItemsHostProperty, true);
            items.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            frame.AppendChild(items);
            ControlTemplate menu = new ControlTemplate(typeof(ContextMenu));
            menu.VisualTree = frame;
            menu.Seal();

            FrameworkElementFactory row = new FrameworkElementFactory(typeof(Border), "Bd");
            row.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            row.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            row.SetValue(Border.PaddingProperty, new Thickness(10, 6, 22, 6));
            row.SetValue(FrameworkElement.MinWidthProperty, 120.0);
            FrameworkElementFactory header = new FrameworkElementFactory(typeof(ContentPresenter));
            header.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(HeaderedItemsControl.HeaderProperty));
            header.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            row.AppendChild(header);
            ControlTemplate item = new ControlTemplate(typeof(MenuItem));
            item.VisualTree = row;
            Trigger lit = new Trigger();
            lit.Property = MenuItem.IsHighlightedProperty;
            lit.Value = true;
            lit.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Solid(p.MenuHover), "Bd"));
            item.Triggers.Add(lit);
            item.Seal();
            Style style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(Control.TemplateProperty, item));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            style.Seal();

            look = new MenuLook();
            look.Menu = menu;
            look.Item = style;
            menuLooks[p] = look;
            return look;
        }

        public static MenuItem MenuEntry(string header, Action action)
        {
            MenuItem item = new MenuItem();
            item.Header = header;
            item.Click += delegate { action(); };
            return item;
        }
    }

    /// <summary>
    /// 运行中的转圈（20×20 的 viewBox 缩放到占位大小）。所在窗口有合成层时，这里只占位置，
    /// 转圈由合成层画、系统合成器旋转，进程每帧不用做事；没有合成层时（离屏渲染、系统不支持）自己画，
    /// 用 WPF 动画旋转，而且只在看得见时转。
    /// </summary>
    sealed class Spinner : Viewbox
    {
        public readonly Color Arc;
        public readonly Color Track;
        readonly bool island;
        readonly Canvas drawing;
        ISpinLayer layer;
        bool spinning;

        public Spinner(Palette p, bool island)
        {
            Arc = p.Running;
            Track = p.RunningTrack;
            this.island = island;
            Width = 18;
            Height = 18;
            VerticalAlignment = VerticalAlignment.Center;
            drawing = new Canvas();
            drawing.Width = 20;
            drawing.Height = 20;
            System.Windows.Shapes.Path ring = new System.Windows.Shapes.Path();
            ring.Data = new EllipseGeometry(new Point(10, 10), 7.6, 7.6);
            ring.Stroke = Theme.Solid(Track);
            ring.StrokeThickness = 2.4;
            drawing.Children.Add(ring);
            drawing.Children.Add(Ui.Line("M10 2.4a7.6 7.6 0 0 1 7.6 7.6", Theme.Solid(Arc), 2.4));
            drawing.RenderTransform = WpfSpin.Transform(island);
            Child = drawing;
            IsVisibleChanged += delegate { Refresh(); };
            Loaded += delegate { Refresh(); };
            Unloaded += delegate { Refresh(); };
        }

        /// <summary>按现在是否看得见、所在窗口有没有合成层，决定由谁来画、要不要转。</summary>
        public void Refresh()
        {
            bool active = IsVisible;
            ISpinLayer next = active ? SpinLayers.For(this) : null;
            if (next != layer)
            {
                if (layer != null) layer.Remove(this);
                layer = next;
                if (layer != null) layer.Add(this);
            }
            drawing.Visibility = layer != null ? Visibility.Hidden : Visibility.Visible;
            bool spin = active && layer == null;
            SpinLayers.Wait(this, spin);
            if (spin == spinning) return;
            spinning = spin;
            WpfSpin.Use(island, spin);
        }
    }

    /// <summary>
    /// 没有合成层时转圈用的旋转：同一种转圈共用一个旋转变换，列表重建时不会从头转起。
    /// 只在有看得见的转圈时跟着帧时钟转，否则停在当前角度，WPF 就不用每帧重画。
    /// 浮窗是分层窗口，每帧都要整窗回读，所以它的转圈一秒只转 30 步。
    /// </summary>
    static class WpfSpin
    {
        sealed class Turner : IAnimated
        {
            public readonly RotateTransform Spin = new RotateTransform(0, 10, 10);
            public bool Slow;
            public int Users;
            double pending;

            public void Step(double dt)
            {
                pending += dt;
                if (Slow && pending < 1.0 / 31) return;
                Spin.Angle = (Spin.Angle + 360 * pending / (Theme.ReducedMotion ? 2.4 : 0.9)) % 360;
                pending = 0;
            }
        }

        static readonly Turner fast = new Turner();
        static readonly Turner slow = new Turner { Slow = true };

        public static RotateTransform Transform(bool island)
        {
            return (island ? slow : fast).Spin;
        }

        public static void Use(bool island, bool on)
        {
            Turner turner = island ? slow : fast;
            turner.Users += on ? 1 : -1;
            if (on && turner.Users == 1) Frames.Run(turner);
            else if (!on && turner.Users == 0) Frames.Stop(turner);
        }
    }

    /// <summary>
    /// 所有动画共用的帧时钟：弹簧每帧在这里统一推进一次，推进完通知一次 Changed。
    /// 节拍来自系统合成器（DWM）的垂直同步：一个后台线程等每一次屏幕刷新，再让界面线程推进一帧，
    /// 改完属性 WPF 当场重画，下一次合成就带上这一帧。
    /// 不用 WPF 自己的帧回调（CompositionTarget.Rendering）：它从空闲起步的头几帧节拍不稳，
    /// 两三毫秒里连着回调两次、接着又隔二十多毫秒，屏幕上就是重复一帧、再跳一帧，每次动画一开头都卡一下。
    /// 没有动画在跑时后台线程停着等，进程不被唤醒。
    /// </summary>
    static class Frames
    {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmFlush();

        static readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        static readonly List<IAnimated> running = new List<IAnimated>();
        static readonly System.Threading.AutoResetEvent wake = new System.Threading.AutoResetEvent(false);
        static readonly Action<double> onTick = Tick;
        static Dispatcher ui;
        static System.Threading.Thread pump;
        /// <summary>界面线程要不要节拍；后台线程每次刷新后看它。</summary>
        static volatile bool ticking;
        /// <summary>已经交给界面线程、还没处理的节拍数（0 或 1）：界面线程忙不过来时不排队，下一拍按实际过去的帧数补上。</summary>
        static int queued;
        /// <summary>上一拍的屏幕刷新时刻（毫秒）；帧时钟刚启动时是 NaN。</summary>
        static double lastAt = double.NaN;
        /// <summary>最近几次屏幕刷新的间隔（毫秒），中位数就是屏幕一帧的长度，换了刷新率的屏幕很快跟上。第一次量到间隔时整个填满。</summary>
        static readonly double[] recent = new double[11];
        static readonly double[] sorted = new double[11];
        static int recentAt = -1;

        /// <summary>
        /// 动画改了界面之后触发：这一帧的动画都推进完通知一次，弹簧直接到位时立即一次。
        /// 跟着界面位置和透明度走的模糊层、转圈合成层靠它同步。
        /// </summary>
        public static event Action Changed;

        public static void Notify()
        {
            Action handler = Changed;
            if (handler != null) handler();
        }

        /// <summary>从下一帧起每帧推进它，直到 Stop。</summary>
        internal static void Run(IAnimated item)
        {
            running.Add(item);
            Start();
        }

        internal static void Stop(IAnimated item)
        {
            running.Remove(item);
        }

        static void Start()
        {
            if (ticking) return;
            ticking = true;
            lastAt = double.NaN;
            if (pump == null)
            {
                ui = Dispatcher.CurrentDispatcher;
                pump = new System.Threading.Thread(Pump);
                pump.IsBackground = true;
                pump.Name = "帧时钟";
                pump.Start();
            }
            wake.Set();
        }

        /// <summary>后台线程：有动画时等每一次屏幕刷新，把刷新的时刻交给界面线程。</summary>
        static void Pump()
        {
            while (true)
            {
                if (!ticking) wake.WaitOne();
                double before = watch.Elapsed.TotalMilliseconds;
                int hr = DwmFlush();
                double at = watch.Elapsed.TotalMilliseconds;
                // 合成器不可用（远程会话、系统关掉了合成）时 DwmFlush 立刻返回：按 60Hz 自己等。
                if (hr != 0 || at - before < 1)
                {
                    System.Threading.Thread.Sleep(Math.Max(1, (int)(1000.0 / 60 - (at - before))));
                    at = watch.Elapsed.TotalMilliseconds;
                }
                if (!ticking) continue;
                if (System.Threading.Interlocked.Exchange(ref queued, 1) == 0)
                {
                    // 比 WPF 的重画优先：这一拍改完属性，紧接着的重画就带上它。
                    ui.BeginInvoke(DispatcherPriority.Normal, onTick, at);
                }
            }
        }

        static void Tick(double at)
        {
            queued = 0;
            if (!ticking) return;
            double dt = Step(at) / 1000;
            if (running.Count == 0)
            {
                ticking = false;
                return;
            }
            // 推进中动画可能停下、也可能接着启动别的动画：按这一帧开始时的名单推进，新启动的下一帧再动。
            foreach (IAnimated item in running.ToArray()) item.Step(dt);
            Notify();
        }

        /// <summary>
        /// 这一拍动画推进多少毫秒：两拍之间过了几次屏幕刷新就推进几帧。界面线程卡住漏掉的拍子按实际帧数补上，
        /// 动画不会变慢；卡了很久的最多补三帧，不往前蹿。
        /// </summary>
        static double Step(double at)
        {
            double gap = at - lastAt;
            lastAt = at;
            if (double.IsNaN(gap)) return Frame();
            Measure(gap);
            double frame = Frame();
            return Math.Min(Math.Max(1, Math.Round(gap / frame)), 3) * frame;
        }

        static void Measure(double ms)
        {
            if (ms <= 2 || ms > 100) return;
            if (recentAt < 0)
            {
                for (int i = 0; i < recent.Length; i++) recent[i] = ms;
                recentAt = 0;
                return;
            }
            recent[recentAt] = ms;
            recentAt = (recentAt + 1) % recent.Length;
        }

        /// <summary>屏幕一帧的长度（毫秒）。还没量到时按 60Hz。</summary>
        static double Frame()
        {
            if (recentAt < 0) return 1000.0 / 60;
            Array.Copy(recent, sorted, recent.Length);
            Array.Sort(sorted);
            return sorted[sorted.Length / 2];
        }
    }

    /// <summary>帧时钟每帧推进一次的东西。</summary>
    interface IAnimated
    {
        /// <summary>dt 是距上一帧的秒数。已经停下的不用理会。</summary>
        void Step(double dt);
    }

    /// <summary>
    /// 定时长的动画：每帧把进度（0 到 1，按时间匀速）交给 apply，缓动由 apply 自己算。
    /// 再 Play 一次就从头计时；离屏渲染没有帧循环，直接到终点。
    /// </summary>
    sealed class Tween : IAnimated
    {
        readonly Action<double> apply;
        double duration;
        double elapsed;
        bool running;

        /// <summary>走完时调用；中途 Stop 或重新 Play 的不调用。</summary>
        public event Action Done;

        public Tween(Action<double> apply)
        {
            this.apply = apply;
        }

        public bool IsRunning { get { return running; } }

        public void Play(double ms)
        {
            elapsed = 0;
            duration = ms;
            if (Spring.Instant || ms <= 0)
            {
                Stop();
                apply(1);
                Frames.Notify();
                RaiseDone();
                return;
            }
            if (running) return;
            running = true;
            Frames.Run(this);
        }

        /// <summary>停在现在的值。</summary>
        public void Stop()
        {
            if (!running) return;
            running = false;
            Frames.Stop(this);
        }

        public void Step(double dt)
        {
            if (!running) return;
            elapsed += dt * 1000;
            double t = Math.Min(1, elapsed / duration);
            if (t >= 1) Stop();
            apply(t);
            if (t >= 1) RaiseDone();
        }

        void RaiseDone()
        {
            Action handler = Done;
            if (handler != null) handler();
        }
    }

    /// <summary>
    /// 弹簧动画（阻尼比 + 响应时间），每帧从当前值出发，随时可以改目标，
    /// 不会因为中途打断而跳一下。
    /// </summary>
    sealed class Spring : IAnimated
    {
        /// <summary>离屏渲染时没有帧循环，所有弹簧直接到终点。</summary>
        public static bool Instant;

        readonly double stiffness;
        readonly double friction;
        readonly double epsilon;
        readonly Action<double> apply;
        double value;
        double velocity;
        double target;
        bool running;

        public event Action Settled;

        public Spring(double initial, double response, double dampingRatio, Action<double> apply)
            : this(initial, response, dampingRatio, 0.004, apply)
        {
        }

        public Spring(double initial, double response, double dampingRatio, double epsilon, Action<double> apply)
        {
            stiffness = Math.Pow(2 * Math.PI / response, 2);
            friction = 4 * Math.PI * dampingRatio / response;
            this.epsilon = epsilon;
            this.apply = apply;
            value = initial;
            target = initial;
            apply(initial);
        }

        public double Value { get { return value; } }
        public double Target { get { return target; } }
        public double Velocity { get { return velocity; } }
        public bool IsRunning { get { return running; } }

        public void To(double next)
        {
            target = next;
            if (Instant || Theme.ReducedMotion)
            {
                Snap(next);
                return;
            }
            if (running) return;
            if (Math.Abs(value - target) < epsilon && Math.Abs(velocity) < epsilon) return;
            running = true;
            Frames.Run(this);
        }

        /// <summary>
        /// 从 from 出发、带着初速度 velocity（单位每秒）去 next，松手的速度接着动下去，没有接缝。
        /// 不立即通知，下一帧开始动；减少动态效果时直接到位。
        /// </summary>
        public void Throw(double from, double next, double velocity)
        {
            if (Instant || Theme.ReducedMotion)
            {
                Snap(next);
                return;
            }
            value = from;
            this.velocity = velocity;
            To(next);
        }

        /// <summary>停在当前值，不通知：手又抓住了正在动的东西时用。</summary>
        public void Halt()
        {
            target = value;
            velocity = 0;
            Stop();
        }

        /// <summary>立即到位并通知。</summary>
        public void Snap(double v)
        {
            value = v;
            target = v;
            velocity = 0;
            Stop();
            apply(v);
            Frames.Notify();
            RaiseSettled();
        }

        /// <summary>只改内部值，不触发界面更新：外部已经把属性改到这个值时用。</summary>
        public void Sync(double v)
        {
            if (running) return;
            value = v;
            target = v;
            velocity = 0;
        }

        void Stop()
        {
            if (!running) return;
            running = false;
            Frames.Stop(this);
        }

        /// <summary>帧时钟每帧调用一次，dt 是距上一帧的秒数。</summary>
        public void Step(double dt)
        {
            // 同一帧里先推进的弹簧可能已经让它停下了。
            if (!running) return;
            int steps = (int)Math.Ceiling(dt / (1.0 / 240));
            double h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                double accel = -stiffness * (value - target) - friction * velocity;
                velocity += accel * h;
                value += velocity * h;
            }
            if (Math.Abs(value - target) < epsilon && Math.Abs(velocity) < epsilon * 10)
            {
                value = target;
                velocity = 0;
                Stop();
                apply(value);
                RaiseSettled();
                return;
            }
            apply(value);
        }

        void RaiseSettled()
        {
            Action handler = Settled;
            if (handler != null) handler();
        }
    }

    /// <summary>
    /// 一行里“可截断的文字 + 紧跟其后的小元素”（标题后面的星标、标题后面的项目名）：
    /// 先量后面的元素，剩下的宽度给文字，文字太长时截断文字而不是挤掉后面的元素。
    /// </summary>
    sealed class TrailPanel : Panel
    {
        public double Gap = 5;
        public bool AlignBottom;

        protected override Size MeasureOverride(Size available)
        {
            if (Children.Count == 0) return new Size();
            UIElement first = Children[0];
            UIElement trail = Children.Count > 1 ? Children[1] : null;
            double trailWidth = 0;
            double height = 0;
            if (trail != null && trail.Visibility != Visibility.Collapsed)
            {
                trail.Measure(new Size(double.PositiveInfinity, available.Height));
                trailWidth = trail.DesiredSize.Width + Gap;
                height = trail.DesiredSize.Height;
            }
            double room = double.IsInfinity(available.Width) ? double.PositiveInfinity : Math.Max(0, available.Width - trailWidth);
            first.Measure(new Size(room, available.Height));
            return new Size(first.DesiredSize.Width + trailWidth, Math.Max(height, first.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size final)
        {
            if (Children.Count == 0) return final;
            UIElement first = Children[0];
            UIElement trail = Children.Count > 1 ? Children[1] : null;
            double trailWidth = trail != null && trail.Visibility != Visibility.Collapsed ? trail.DesiredSize.Width + Gap : 0;
            double width = Math.Min(first.DesiredSize.Width, Math.Max(0, final.Width - trailWidth));
            first.Arrange(new Rect(0, 0, width, final.Height));
            if (trailWidth > 0)
            {
                Size t = trail.DesiredSize;
                double y = AlignBottom ? final.Height - t.Height : (final.Height - t.Height) / 2;
                trail.Arrange(new Rect(width + Gap, y, t.Width, t.Height));
            }
            return final;
        }
    }

    /// <summary>
    /// 覆盖式滚动条：静止时隐藏；滚动时出现 4px 细条；指针移到右侧 12px 内加宽到 8px；
    /// 拖动时变陶土色。停止滚动 1 秒后淡出。滚轮滚动用弹簧过渡。
    /// </summary>
    sealed class OverlayScrollBar : Grid
    {
        const double Inset = 3;
        const double MinThumb = 32;
        const double WheelStep = 72;

        readonly ScrollViewer viewer;
        readonly Palette palette;
        readonly Border lane;
        readonly Border thumb;
        readonly SolidColorBrush thumbFill;
        readonly TranslateTransform shift = new TranslateTransform();
        readonly DispatcherTimer idle;
        readonly Spring smooth;
        readonly Tween widen;
        double widthFrom;
        double widthTo;
        bool hover;
        bool dragging;
        double dragStartY;
        double dragStartOffset;

        public OverlayScrollBar(ScrollViewer viewer, Palette palette)
        {
            this.viewer = viewer;
            this.palette = palette;
            Width = 12;
            HorizontalAlignment = HorizontalAlignment.Right;
            Background = Brushes.Transparent;
            Opacity = 0;

            lane = new Border();
            lane.Background = palette.Lane;
            lane.Opacity = 0;
            Children.Add(lane);

            thumbFill = new SolidColorBrush(palette.ThumbScroll);
            thumb = new Border();
            thumb.Width = 4;
            thumb.HorizontalAlignment = HorizontalAlignment.Right;
            thumb.VerticalAlignment = VerticalAlignment.Top;
            thumb.Margin = new Thickness(0, 0, 2, 0);
            thumb.CornerRadius = new CornerRadius(4);
            thumb.Background = thumbFill;
            thumb.RenderTransform = shift;
            Children.Add(thumb);

            idle = new DispatcherTimer();
            idle.Interval = TimeSpan.FromSeconds(1);
            idle.Tick += delegate
            {
                idle.Stop();
                if (!hover && !dragging) Ui.FadeOpacity(this, 0, 300);
            };

            smooth = new Spring(0, 0.22, 1.0, 0.2, v => viewer.ScrollToVerticalOffset(v));
            widen = new Tween(t => thumb.Width = widthFrom + (widthTo - widthFrom) * Ui.EaseOut(t));

            viewer.ScrollChanged += (s, e) =>
            {
                Place();
                if (e.VerticalChange != 0) Reveal();
            };
            viewer.PreviewMouseWheel += OnWheel;
            SizeChanged += delegate { Place(); };
            MouseEnter += delegate { hover = true; Reveal(); Restyle(); };
            MouseLeave += delegate { hover = false; Restyle(); ScheduleHide(); };
            MouseLeftButtonDown += OnDown;
            MouseMove += OnMove;
            MouseLeftButtonUp += OnUp;
            LostMouseCapture += delegate { if (dragging) { dragging = false; Restyle(); ScheduleHide(); } };
            MouseWheel += OnWheel;
        }

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (viewer.ScrollableHeight <= 0) return;
            e.Handled = true;
            smooth.Sync(viewer.VerticalOffset);
            double from = smooth.IsRunning ? smooth.Target : viewer.VerticalOffset;
            double next = Math.Max(0, Math.Min(viewer.ScrollableHeight, from - e.Delta / 120.0 * WheelStep));
            smooth.To(next);
        }

        void Place()
        {
            double extent = viewer.ExtentHeight;
            double viewport = viewer.ViewportHeight;
            if (extent <= viewport + 0.5 || ActualHeight <= 0)
            {
                Visibility = Visibility.Collapsed;
                return;
            }
            Visibility = Visibility.Visible;
            double track = Math.Max(0, ActualHeight - Inset * 2);
            double length = Math.Min(track, Math.Max(MinThumb, track * viewport / extent));
            double scrollable = extent - viewport;
            double ratio = scrollable > 0 ? viewer.VerticalOffset / scrollable : 0;
            thumb.Height = length;
            shift.Y = Inset + (track - length) * Math.Max(0, Math.Min(1, ratio));
        }

        void Reveal()
        {
            Ui.FadeOpacity(this, 1, 150);
            ScheduleHide();
        }

        void ScheduleHide()
        {
            idle.Stop();
            idle.Start();
        }

        void Restyle()
        {
            bool wide = hover || dragging;
            widthFrom = thumb.Width;
            widthTo = wide ? 8 : 4;
            if (widthTo != widthFrom) widen.Play(150);
            Ui.FadeColor(thumbFill, dragging ? palette.ThumbDrag : hover ? palette.ThumbHover : palette.ThumbScroll, 120);
            Ui.FadeOpacity(lane, wide ? 1 : 0, 150);
        }

        void OnDown(object sender, MouseButtonEventArgs e)
        {
            double y = e.GetPosition(this).Y;
            e.Handled = true;
            if (y >= shift.Y && y <= shift.Y + thumb.Height)
            {
                dragging = true;
                dragStartY = y;
                dragStartOffset = viewer.VerticalOffset;
                CaptureMouse();
                Restyle();
                return;
            }
            double page = viewer.ViewportHeight * 0.9;
            double next = y < shift.Y ? viewer.VerticalOffset - page : viewer.VerticalOffset + page;
            smooth.Sync(viewer.VerticalOffset);
            smooth.To(Math.Max(0, Math.Min(viewer.ScrollableHeight, next)));
        }

        void OnMove(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            double track = Math.Max(1, ActualHeight - Inset * 2 - thumb.Height);
            double dy = e.GetPosition(this).Y - dragStartY;
            viewer.ScrollToVerticalOffset(dragStartOffset + dy * viewer.ScrollableHeight / track);
        }

        void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            ReleaseMouseCapture();
            Restyle();
            ScheduleHide();
        }
    }
}

