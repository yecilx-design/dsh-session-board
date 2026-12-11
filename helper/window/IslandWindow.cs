using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SessionBoard
{
    /// <summary>浮窗吸在哪条屏幕边上。</summary>
    enum DockEdge { None, Top, Left, Right }

    /// <summary>
    /// 一块悬浮玻璃：投影只画在形状外面（半透明的玻璃底下不能有阴影），上面依次是着色和描边、
    /// 上半部的高光、内容。圆角可以随时改，胶囊变形时用。模糊层按这些块的位置、圆角和透明度画背景模糊。
    /// </summary>
    sealed class GlassBox : Grid
    {
        // 边缘往里一圈圈变淡的白光，像玻璃边缘的厚度把光折进来。每圈 1px，(内缩距离, 不透明度)。
        static readonly double[] GlowInset = { 1.5, 2.5, 3.5, 4.5, 5.5, 6.5, 7.5 };
        static readonly double[] GlowLevel = { 0.55, 0.34, 0.21, 0.13, 0.07, 0.035, 0.015 };

        readonly Grid shadowHost;
        readonly Border caster;
        readonly Border tint;
        readonly Grid decor;
        readonly Border sheen;
        readonly Border line;
        readonly Border rim;
        readonly Border shade;
        readonly Border[] glow = new Border[GlowInset.Length];
        public readonly Border Content;
        double radius;
        bool clipContent;

        public GlassBox(Palette p, double radius, Brush fill, DropShadowEffect shadow)
        {
            shadowHost = new Grid();
            shadowHost.IsHitTestVisible = false;
            caster = new Border();
            caster.Background = Brushes.Black;
            // 往里收 1.5px，裁掉形状后边缘不会留下一圈黑边。
            caster.Margin = new Thickness(1.5);
            // 玻璃块自己不对齐整像素时（变形中的胶囊），投影的位置照常对齐，和其他玻璃块的投影一样。
            caster.UseLayoutRounding = true;
            caster.Effect = shadow;
            shadowHost.Children.Add(caster);
            Children.Add(shadowHost);

            tint = new Border();
            tint.Background = fill;
            Children.Add(tint);

            // 玻璃块本身对齐整像素，边上这几层不对齐：亮边和一圈圈白光按小数像素的位置画，叠成平滑的渐变。
            // 对齐了的话相邻两圈会凑到同一个像素上，中间空一行，看起来是一道道条纹。
            decor = new Grid();
            decor.UseLayoutRounding = false;
            decor.IsHitTestVisible = false;
            Children.Add(decor);

            sheen = Layer(new Thickness(1));
            sheen.Background = p.Sheen;

            // 下沿里面一道暗边：玻璃底边把背后的光折走了。
            shade = Layer(new Thickness(1.5));
            shade.BorderBrush = p.GlassShade;
            shade.BorderThickness = new Thickness(1.5);

            for (int i = 0; i < glow.Length; i++)
            {
                Border ring = Layer(new Thickness(GlowInset[i]));
                ring.BorderBrush = p.GlassGlow;
                ring.BorderThickness = new Thickness(1);
                ring.Opacity = GlowLevel[i] * p.GlassGlowLevel;
                glow[i] = ring;
            }

            // 外面一圈细线勾出形状，里面紧贴一圈亮边：左上最亮，右下回光。
            line = Layer(new Thickness(0));
            line.BorderBrush = p.GlassLine;
            line.BorderThickness = new Thickness(1);
            rim = Layer(new Thickness(1));
            rim.BorderBrush = p.IslandRim;
            rim.BorderThickness = new Thickness(1.2);

            Content = new Border();
            Children.Add(Content);
            SizeChanged += delegate { Reshape(); };
            SetRadius(radius);
        }

        Border Layer(Thickness inset)
        {
            Border b = new Border();
            b.Margin = inset;
            b.IsHitTestVisible = false;
            decor.Children.Add(b);
            return b;
        }

        public double Radius
        {
            get { return radius; }
            set { if (value != radius) SetRadius(value); }
        }

        /// <summary>投影深浅，0 到 1。叠起时前面的卡片投影要淡，不然后面那张露出的边会被压成一道灰条。</summary>
        public double ShadowLevel
        {
            set { shadowHost.Opacity = Math.Max(0, Math.Min(1, value)); }
        }

        /// <summary>内容按圆角裁剪：胶囊变窄时，里面放不下的部分不露出去。</summary>
        public bool ClipContent
        {
            set
            {
                clipContent = value;
                Reshape();
            }
        }

        void SetRadius(double r)
        {
            radius = r;
            caster.CornerRadius = new CornerRadius(r);
            tint.CornerRadius = new CornerRadius(r);
            line.CornerRadius = new CornerRadius(r);
            sheen.CornerRadius = Inset(r, 1);
            rim.CornerRadius = Inset(r, 1);
            shade.CornerRadius = Inset(r, 1.5);
            for (int i = 0; i < glow.Length; i++) glow[i].CornerRadius = Inset(r, GlowInset[i]);
            Reshape();
        }

        static CornerRadius Inset(double r, double by)
        {
            return new CornerRadius(Math.Max(0, r - by));
        }

        void Reshape()
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            double r = Math.Min(radius, Math.Min(w, h) / 2);
            shadowHost.Clip = new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(-80, -80, w + 160, h + 160)),
                new RectangleGeometry(new Rect(0, 0, w, h), r, r));
            Content.Clip = clipContent ? new RectangleGeometry(new Rect(0, 0, w, h), r, r) : null;
        }
    }

    /// <summary>一行文字：内容变了时新的一行从下面淡入，旧的一行往上淡出，只动这一行。</summary>
    sealed class TextSwap : Grid
    {
        readonly TextBlock[] lines = new TextBlock[2];
        readonly TranslateTransform[] shifts = new TranslateTransform[2];
        int front;
        Spring swap;
        string text;
        Brush brush;
        FontWeight weight;

        public TextSwap(double size)
        {
            ClipToBounds = true;
            for (int i = 0; i < 2; i++)
            {
                TextBlock t = Ui.Text("", size, null, FontWeights.Normal);
                shifts[i] = new TranslateTransform();
                t.RenderTransform = shifts[i];
                t.Opacity = i == 0 ? 1 : 0;
                lines[i] = t;
                Children.Add(t);
            }
        }

        public void Set(string value, Brush color, FontWeight w, bool animate)
        {
            if (value == text && SameBrush(color, brush) && w == weight) return;
            bool sameText = value == text;
            text = value;
            brush = color;
            weight = w;
            if (swap != null && swap.IsRunning) swap.Snap(1);
            if (!animate || sameText || Spring.Instant || Theme.ReducedMotion)
            {
                Fill(lines[front]);
                lines[front].Opacity = 1;
                shifts[front].Y = 0;
                lines[1 - front].Opacity = 0;
                return;
            }
            int next = 1 - front;
            TextBlock incoming = lines[next];
            TextBlock outgoing = lines[front];
            TranslateTransform inShift = shifts[next];
            TranslateTransform outShift = shifts[front];
            Fill(incoming);
            front = next;
            swap = new Spring(0, 0.3, 1.0, 0.01, v =>
            {
                double t = Math.Max(0, Math.Min(1, v));
                incoming.Opacity = t;
                inShift.Y = 6 * (1 - v);
                outgoing.Opacity = 1 - t;
                outShift.Y = -6 * v;
            });
            // 换完清掉旧的一行，宽度跟着新的一行走（工具条上的状态字要靠它收窄）。
            swap.Settled += delegate { outgoing.Text = ""; };
            swap.To(1);
        }

        void Fill(TextBlock t)
        {
            t.Text = text;
            t.Foreground = brush;
            t.FontWeight = weight;
        }

        static bool SameBrush(Brush a, Brush b)
        {
            if (a == b) return true;
            SolidColorBrush x = a as SolidColorBrush;
            SolidColorBrush y = b as SolidColorBrush;
            return x != null && y != null && x.Color == y.Color;
        }
    }

    /// <summary>左上角的小图标：平时是火花，有会话在运行时换成转圈，数据过期时是钟。换的时候淡入淡出。</summary>
    sealed class Indicator : Grid
    {
        public enum Kind { Idle, Running, Stale }

        readonly FrameworkElement spark;
        readonly FrameworkElement spinner;
        readonly FrameworkElement clock;
        Kind kind = (Kind)(-1);

        public Indicator(Palette p, double size)
        {
            Width = size + 3;
            Height = size + 3;
            // 火花按奇数尺寸画，中心落在像素正中，横竖的光是实的一道。
            spark = Ui.Spark(p.Clay, size % 2 == 0 ? size - 1 : size, 2.5);
            spinner = Ui.Spinner(p, true);
            spinner.Width = size;
            spinner.Height = size;
            clock = Ui.StaleClock(p);
            clock.Width = size;
            clock.Height = size;
            foreach (FrameworkElement e in new[] { spark, spinner, clock })
            {
                e.HorizontalAlignment = HorizontalAlignment.Center;
                e.VerticalAlignment = VerticalAlignment.Center;
                e.Opacity = 0;
                e.Visibility = Visibility.Hidden;
                Children.Add(e);
            }
        }

        public void Set(Kind next, bool animate)
        {
            if (next == kind) return;
            kind = next;
            Show(spark, next == Kind.Idle, animate);
            Show(spinner, next == Kind.Running, animate);
            Show(clock, next == Kind.Stale, animate);
        }

        /// <summary>淡完的图标隐藏起来：看不见的转圈不占合成层，也不让动画空转。</summary>
        static void Show(UIElement e, bool on, bool animate)
        {
            if (on) e.Visibility = Visibility.Visible;
            double to = on ? 1 : 0;
            if (animate && !Spring.Instant)
            {
                Ui.FadeOpacity(e, to, 220, on ? null : (Action)delegate { if (e.Opacity < 0.01) e.Visibility = Visibility.Hidden; });
            }
            else
            {
                Ui.SetOpacity(e, to);
                if (!on) e.Visibility = Visibility.Hidden;
            }
        }
    }

    /// <summary>橙色的数字角标。数字变大时弹一下。</summary>
    sealed class Badge : Border
    {
        readonly TextBlock number;
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly Spring pop;
        int count = -1;

        public Badge(Palette p, double size)
        {
            Height = size;
            MinWidth = size;
            CornerRadius = new CornerRadius(size / 2);
            Background = p.Clay;
            Padding = new Thickness(size * 0.28, 0, size * 0.28, 0);
            number = Ui.Numeric("", size * 0.66, Brushes.White);
            number.FontWeight = FontWeights.Bold;
            number.HorizontalAlignment = HorizontalAlignment.Center;
            Child = number;
            RenderTransform = scale;
            RenderTransformOrigin = new Point(0.5, 0.5);
            IsHitTestVisible = false;
            pop = new Spring(1, 0.32, 0.55, 0.002, v =>
            {
                scale.ScaleX = v;
                scale.ScaleY = v;
            });
        }

        /// <summary>按现在的数字算出的宽度。不等下一次排版，改完数字马上就能用。</summary>
        public double Extent { get; private set; }

        /// <summary>改数字；数字变了返回 true。</summary>
        public bool Set(int n, bool animate)
        {
            if (n == count) return false;
            bool grew = count >= 0 && n > count;
            count = n;
            if (n > 0)
            {
                number.Text = n > 99 ? "99+" : n.ToString();
                number.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Extent = Math.Max(MinWidth, number.DesiredSize.Width + Padding.Left + Padding.Right);
            }
            Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (grew && animate)
            {
                pop.Snap(1.4);
                pop.To(1);
            }
            return true;
        }
    }

    /// <summary>
    /// 浮窗里一个会话的卡片：状态、标题、正在做什么。卡片跟着会话一直在，数据变了只改变了的部分。
    /// 位置、缩放、透明度各由一个弹簧带着，目标由 Tray 定。
    /// </summary>
    sealed class SessionCard : Grid
    {
        public const double Radius = 16;

        public readonly string Id;
        public Row Row;
        public readonly Spring Y;
        public readonly Spring Scale;
        public readonly Spring Show;
        public readonly Spring Face;
        public readonly Spring Lift;
        /// <summary>刚建出来，还没定过位置。</summary>
        public bool Fresh = true;
        public bool Leaving;
        public Action Moved;
        public Action Rested;

        readonly IslandView view;
        readonly Palette p;
        readonly GlassBox glass;
        readonly Grid face;
        readonly Border statusHost;
        readonly TextBlock title;
        readonly FrameworkElement star;
        readonly TextSwap line;
        readonly TextBlock time;
        readonly FrameworkElement actions;
        readonly Button follow;
        readonly System.Windows.Shapes.Path followGlyph;
        readonly Button open;
        readonly Button stop;
        readonly Button dismiss;
        readonly Spring hover;
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly TranslateTransform shift = new TranslateTransform();
        Group shownGroup = (Group)(-1);
        bool hovered;

        public SessionCard(IslandView view, Palette p, Brush fill, Row row, long now)
        {
            this.view = view;
            this.p = p;
            Id = row.Id;
            Row = row;
            Width = IslandView.CardWidth;
            // 先以底边中点为原点缩放，再挪到卡片区给的位置（见 Top）。
            TransformGroup motion = new TransformGroup();
            motion.Children.Add(scale);
            motion.Children.Add(shift);
            RenderTransform = motion;
            RenderTransformOrigin = new Point(0.5, 1);

            glass = new GlassBox(p, Radius, fill, view.FloatShadow());
            glass.Content.Padding = new Thickness(12, 9, 9, 9);
            face = new Grid();
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // 右端平时是时间，指针移上去换成按钮，宽度按按钮算：正在跑、能停止的会话多一个按钮。
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            statusHost = new Border();
            statusHost.VerticalAlignment = VerticalAlignment.Center;
            face.Children.Add(statusHost);

            StackPanel lines = new StackPanel();
            lines.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(lines, 2);
            TrailPanel head = new TrailPanel();
            head.Gap = 4;
            title = Ui.Text(row.Title, 13, p.Text, FontWeights.SemiBold);
            head.Children.Add(title);
            star = Ui.SmallStar(p.Star);
            head.Children.Add(star);
            lines.Children.Add(head);
            line = new TextSwap(12);
            line.Margin = new Thickness(0, 1, 0, 0);
            lines.Children.Add(line);
            face.Children.Add(lines);

            Grid right = new Grid();
            Grid.SetColumn(right, 3);
            time = Ui.Numeric("", 11.5, p.Text3);
            time.HorizontalAlignment = HorizontalAlignment.Right;
            right.Children.Add(time);
            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.VerticalAlignment = VerticalAlignment.Center;
            buttons.Margin = new Thickness(8, 0, 0, 0);
            followGlyph = Ui.Line(Ui.StarTool, p.Text, 1.4);
            follow = ActionButton("关注", Ui.Glyph(16, 13, followGlyph));
            follow.Click += delegate { view.ToggleStar(this); };
            buttons.Children.Add(follow);
            Button reply = ActionButton("回到会话里回复", Ui.Glyph(24, 12,
                Ui.Line("M9 14L4 9l5-5M4 9h10.5a5.5 5.5 0 0 1 5.5 5.5V20", p.Text, 2.4)));
            reply.Margin = new Thickness(4, 0, 0, 0);
            reply.Click += delegate { view.Reply(this); };
            buttons.Children.Add(reply);
            stop = ActionButton("停止这一轮", Ui.Glyph(24, 10, Ui.Fill(Ui.RoundRect(5, 5, 14, 14, 3), p.Text)));
            stop.Margin = new Thickness(4, 0, 0, 0);
            stop.Click += delegate { view.Stop(this); };
            buttons.Children.Add(stop);
            actions = buttons;
            right.Children.Add(buttons);
            face.Children.Add(right);
            glass.Content.Child = face;

            open = Ui.Bare(glass);
            Ui.Pressable(open);
            open.Click += (sender, e) =>
            {
                // 关注、回复和停止各自处理点击，不再顺带打开或展开整张卡片。
                if (e.OriginalSource == open) view.CardClicked(this);
            };
            open.ContextMenu = Ui.Menu(p);
            open.ContextMenuOpening += delegate { FillMenu(); };
            Children.Add(open);

            dismiss = view.DismissBadge("从浮窗移除，状态变化时再出现");
            dismiss.Click += delegate { view.Dismiss(this); };
            Children.Add(dismiss);
            ScaleTransform badgeScale = new ScaleTransform(0.6, 0.6);
            dismiss.RenderTransform = badgeScale;
            dismiss.RenderTransformOrigin = new Point(0.5, 0.5);
            dismiss.IsHitTestVisible = false;
            actions.IsHitTestVisible = false;
            hover = new Spring(0, 0.22, 1.0, 0.004, v =>
            {
                double t = Math.Max(0, Math.Min(1, v));
                dismiss.Opacity = t;
                badgeScale.ScaleX = 0.6 + 0.4 * v;
                badgeScale.ScaleY = 0.6 + 0.4 * v;
                actions.Opacity = t;
                time.Opacity = 1 - t;
            });
            MouseEnter += delegate
            {
                hovered = true;
                UpdateHover();
            };
            MouseLeave += delegate
            {
                hovered = false;
                UpdateHover();
            };

            Y = new Spring(0, 0.4, 0.9, 0.05, v => Changed());
            Scale = new Spring(1, 0.4, 0.9, 0.0005, v =>
            {
                scale.ScaleX = v;
                scale.ScaleY = v;
                Changed();
            });
            Show = new Spring(1, 0.3, 1.0, 0.004, v =>
            {
                Opacity = Math.Max(0, Math.Min(1, v));
                Changed();
            });
            Face = new Spring(1, 0.3, 1.0, 0.004, v => face.Opacity = Math.Max(0, Math.Min(1, v)));
            Lift = new Spring(1, 0.3, 1.0, 0.004, v => glass.ShadowLevel = v);
            Y.Settled += RaiseRested;
            Scale.Settled += RaiseRested;
            Show.Settled += RaiseRested;

            Update(row, now, false);
        }

        public bool IsMoving
        {
            get { return Y.IsRunning || Scale.IsRunning || Show.IsRunning; }
        }

        /// <summary>卡片在卡片区里的纵向位置（DIP），可以是小数。</summary>
        public double Top
        {
            set { shift.Y = value; }
        }

        void Changed()
        {
            if (Moved != null) Moved();
        }

        void RaiseRested()
        {
            if (Rested != null) Rested();
        }

        Button ActionButton(string tip, UIElement glyph)
        {
            Border disk = new Border();
            disk.Width = 24;
            disk.Height = 24;
            disk.CornerRadius = new CornerRadius(12);
            disk.Background = p.IslandTrack;
            Border surface = new Border();
            surface.CornerRadius = new CornerRadius(12);
            surface.Child = glyph;
            disk.Child = surface;
            Button b = Ui.Bare(disk);
            b.ToolTip = tip;
            Ui.Hover(b, surface, p.IslandHover, p.IslandHover, null);
            Ui.Pressable(b);
            return b;
        }

        void FillMenu()
        {
            ContextMenu menu = open.ContextMenu;
            menu.Items.Clear();
            Row row = Row;
            menu.Items.Add(Ui.MenuEntry(row.Starred ? "取消关注" : "关注", delegate { view.ToggleStar(this); }));
            menu.Items.Add(Ui.MenuEntry("打开会话", delegate { view.Reply(this); }));
            if (row.CanStop) menu.Items.Add(Ui.MenuEntry("停止这一轮", delegate { view.Stop(this); }));
        }

        /// <summary>指针在卡片上、并且这张卡片能操作（展开了，或叠起时最前面那张）时，出现 ×、关注、回复和停止。</summary>
        public void UpdateHover()
        {
            bool on = hovered && !Leaving && view.CardHoverable(this);
            dismiss.IsHitTestVisible = on;
            actions.IsHitTestVisible = on;
            hover.To(on ? 1 : 0);
        }

        /// <summary>离屏渲染用：直接画成指针停在上面的样子。</summary>
        public void ForceHover()
        {
            hover.Snap(1);
        }

        public void Update(Row row, long now, bool animate)
        {
            Row = row;
            Group g = row.Group;
            if (g != shownGroup)
            {
                shownGroup = g;
                FrameworkElement icon = Ui.Status(g, p, true);
                statusHost.Child = icon;
                if (animate && !Spring.Instant)
                {
                    icon.Opacity = 0;
                    Ui.FadeOpacity(icon, 1, 220);
                }
            }
            if (title.Text != row.Title) title.Text = row.Title;
            star.Visibility = row.Starred ? Visibility.Visible : Visibility.Collapsed;
            followGlyph.Stroke = row.Starred ? p.Star : p.Text;
            followGlyph.Fill = row.Starred ? p.Star : null;
            follow.ToolTip = row.Starred ? "取消关注" : "关注";
            Brush brush;
            FontWeight weight;
            string text = IslandView.LineOf(row, p, out brush, out weight);
            line.Set(text, brush, weight, animate);
            string ago = g == Group.Running ? "" : TimeText.Short(row.LastActivityAt, now);
            if (time.Text != ago) time.Text = ago;
            // 只有装了新版插件、这一轮正在跑的会话才能从这里停止。
            stop.Visibility = row.PeerAlive && row.TurnRunning ? Visibility.Visible : Visibility.Collapsed;
            stop.IsEnabled = row.CanStop;
            stop.Opacity = row.Stopping ? 0.4 : 1;
            stop.ToolTip = row.Stopping ? "正在停止" : "停止这一轮";
            open.ToolTip = row.Project;
            // 菜单在打开时才填；开着的时候数据变了，跟着换。
            if (open.ContextMenu.IsOpen) FillMenu();
        }
    }

    /// <summary>
    /// 卡片区。叠起时只看得到最前面一张，后面最多两张缩小一点、从底下各露出一条边；展开后排成一列。
    /// 每张卡片自己的弹簧带着它去目标位置：叠起和展开、新卡片进来、旧卡片离开、换顺序，都是同一套动作。
    /// 动画期间按起止两种布局里较高的那个占位，停稳后再收成实际高度，窗口高度不会每帧变。
    /// </summary>
    sealed class Tray : Panel
    {
        public const double Gap = 8;
        const double Peek = 8;
        const double HintPeek = 4;
        const double Shrink = 0.05;
        const int Layers = 2;

        readonly List<SessionCard> active = new List<SessionCard>();
        readonly Spring footerShow;
        UIElement footer;
        bool footerSpreadOnly;
        bool spread;
        bool hinting;
        double reserved;

        public Tray()
        {
            footerShow = new Spring(0, 0.3, 1.0, 0.004, v => InvalidateArrange());
            // 指针停在叠起的卡片堆上时，后面几张往下多露一点，提示可以点开。
            MouseEnter += delegate
            {
                if (spread || active.Count < 2) return;
                hinting = true;
                Relayout(true);
            };
            MouseLeave += delegate
            {
                if (!hinting) return;
                hinting = false;
                Relayout(true);
            };
        }

        public int Count
        {
            get { return active.Count; }
        }

        public bool Spread
        {
            get { return spread; }
        }

        public int IndexOf(SessionCard card)
        {
            return active.IndexOf(card);
        }

        public IEnumerable<SessionCard> Cards
        {
            get { return active; }
        }

        public void SetSpread(bool on, bool animate)
        {
            if (spread == on) return;
            spread = on;
            hinting = false;
            Relayout(animate);
        }

        public void SetCards(List<SessionCard> next, bool animate)
        {
            foreach (SessionCard c in active)
            {
                if (!next.Contains(c)) Leave(c, animate);
            }
            foreach (SessionCard c in next)
            {
                if (c.Parent != this)
                {
                    Children.Add(c);
                    c.Moved = InvalidateArrange;
                    c.Rested = OnRested;
                }
                if (c.Leaving)
                {
                    c.Leaving = false;
                    c.UpdateHover();
                }
            }
            active.Clear();
            active.AddRange(next);
            Relayout(animate);
        }

        public void SetFooter(UIElement element, bool spreadOnly)
        {
            if (footer != element)
            {
                if (footer != null) Children.Remove(footer);
                footer = element;
                if (element != null) Children.Add(element);
            }
            footerSpreadOnly = spreadOnly;
            InvalidateMeasure();
        }

        void Leave(SessionCard c, bool animate)
        {
            c.Leaving = true;
            c.UpdateHover();
            if (!animate)
            {
                Children.Remove(c);
                return;
            }
            c.Show.To(0);
            c.Scale.To(c.Scale.Target * 0.96);
        }

        void OnRested()
        {
            foreach (SessionCard c in Children.OfType<SessionCard>().Where(c => c.Leaving && !c.Show.IsRunning && c.Show.Value < 0.01).ToList())
            {
                Children.Remove(c);
            }
            InvalidateMeasure();
        }

        double CardHeight(int i)
        {
            return active[i].DesiredSize.Height;
        }

        double FoldedBottom(double peek)
        {
            int n = active.Count;
            return n == 0 ? 0 : CardHeight(0) + Math.Min(n - 1, Layers) * peek;
        }

        double SpreadBottom()
        {
            double y = -Gap;
            for (int i = 0; i < active.Count; i++) y += CardHeight(i) + Gap;
            return Math.Max(0, y);
        }

        /// <summary>按当前的叠起 / 展开状态给每张卡片定目标。animate 为 false 时直接到位。</summary>
        void Relayout(bool animate)
        {
            double w = double.IsNaN(Width) ? IslandView.CardWidth : Width;
            foreach (SessionCard c in active) c.Measure(new Size(w, double.PositiveInfinity));
            int n = active.Count;
            double peek = Peek + (hinting ? HintPeek : 0);
            double h0 = n > 0 ? CardHeight(0) : 0;
            double y = 0;
            for (int i = 0; i < n; i++)
            {
                SessionCard c = active[i];
                double h = CardHeight(i);
                double ty, ts, tf, show, lift;
                if (spread)
                {
                    ty = y;
                    ts = 1;
                    tf = 1;
                    show = 1;
                    lift = 1;
                    y += h + Gap;
                }
                else
                {
                    // 叠起时每张卡片的底边比前一张低 peek，以底边中点为原点缩小。
                    // 后面还压着卡片的，投影调淡，最底下那张保留完整投影。
                    int layer = Math.Min(i, Layers);
                    ty = h0 + layer * peek - h;
                    ts = 1 - Shrink * layer;
                    tf = i == 0 ? 1 : 0;
                    show = i <= Layers ? 1 : 0;
                    lift = i < Math.Min(n - 1, Layers) ? 0.2 : 1;
                }
                if (c.Fresh)
                {
                    // 新卡片从目标位置上方一点淡入。
                    c.Fresh = false;
                    c.Y.Snap(animate ? ty - 10 : ty);
                    c.Scale.Snap(animate ? ts * 0.97 : ts);
                    c.Face.Snap(tf);
                    c.Lift.Snap(lift);
                    c.Show.Snap(animate ? 0 : show);
                }
                if (animate)
                {
                    c.Y.To(ty);
                    c.Scale.To(ts);
                    c.Face.To(tf);
                    c.Lift.To(lift);
                    c.Show.To(show);
                }
                else
                {
                    c.Y.Snap(ty);
                    c.Scale.Snap(ts);
                    c.Face.Snap(tf);
                    c.Lift.Snap(lift);
                    c.Show.Snap(show);
                }
                c.UpdateHover();
            }
            if (animate) footerShow.To(spread ? 1 : 0);
            else footerShow.Snap(spread ? 1 : 0);
            InvalidateMeasure();
            InvalidateArrange();
        }

        /// <summary>现在这个样子（叠起或展开）要多高。</summary>
        public double ShownHeight
        {
            get
            {
                int n = active.Count;
                double fh = footer != null ? footer.DesiredSize.Height : 0;
                if (n == 0) return fh;
                if (spread) return SpreadBottom() + (footer != null ? Gap + fh : 0);
                return FoldedBottom(Peek + HintPeek) + (footer != null && !footerSpreadOnly ? Gap + fh : 0);
            }
        }

        /// <summary>这些卡片最高能到多高：展开成列表的样子，总不比叠起矮。</summary>
        double ReachHeight()
        {
            double fh = footer != null ? footer.DesiredSize.Height : 0;
            if (active.Count == 0) return fh;
            return Math.Max(ShownHeight, SpreadBottom() + (footer != null ? Gap + fh : 0));
        }

        bool AnyMoving()
        {
            foreach (UIElement e in InternalChildren)
            {
                SessionCard c = e as SessionCard;
                if (c != null && c.IsMoving) return true;
            }
            return false;
        }

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsNaN(Width) ? IslandView.CardWidth : Width;
            foreach (UIElement c in InternalChildren) c.Measure(new Size(w, double.PositiveInfinity));
            // 总是占着展开成列表的高度：叠起、展开、悬停露出后面几张都不改窗口大小（见 IslandView 里的说明）。
            // 有卡片在动（离开的还没淡完）时只增不减，停稳了再按现在的卡片收。
            double target = ReachHeight();
            reserved = AnyMoving() ? Math.Max(reserved, target) : target;
            return new Size(w, reserved);
        }

        protected override Size ArrangeOverride(Size size)
        {
            double w = size.Width;
            List<SessionCard> order = new List<SessionCard>(active);
            foreach (UIElement e in InternalChildren)
            {
                SessionCard c = e as SessionCard;
                if (c != null && c.Leaving) order.Add(c);
            }
            int n = active.Count;
            List<Rect> fronts = new List<Rect>();
            List<double> frontScales = new List<double>();
            for (int k = 0; k < order.Count; k++)
            {
                SessionCard c = order[k];
                double h = c.DesiredSize.Height;
                double top = c.Y.Value;
                double s = Math.Max(0.01, c.Scale.Value);
                // 排版位置固定在顶上，纵向位置交给位移变换：排版会对齐到整像素，
                // 慢慢移的几个像素（指针停到卡片堆上时后面几张往下多露一点、每次移动快停下的那一段）会一格一格地跳。
                // 停稳时的位置是排版量出来的卡片高度和固定间距相加，本身就对齐整像素。
                c.Arrange(new Rect(0, 0, w, h));
                c.Top = top;
                int z = c.Leaving ? 0 : n - k + 1;
                if (GetZIndex(c) != z) SetZIndex(c, z);
                Rect seen = new Rect(w / 2 - w * s / 2, top + h - h * s, w * s, h * s);
                c.Clip = c.Leaving ? null : Behind(fronts, frontScales, seen, s, w, h, top);
                c.IsHitTestVisible = !c.Leaving && (spread || k <= Layers);
                fronts.Add(seen);
                frontScales.Add(s);
            }

            if (footer != null)
            {
                double fh = footer.DesiredSize.Height;
                double ftop = n == 0 ? 0 : (spread ? SpreadBottom() : FoldedBottom(Peek)) + Gap;
                footer.Arrange(new Rect(0, ftop, w, fh));
                double o = footerSpreadOnly && n > 0 ? Math.Max(0, Math.Min(1, footerShow.Value * 2 - 1)) : 1;
                footer.Opacity = o;
                footer.IsHitTestVisible = o > 0.5;
            }
            return size;
        }

        /// <summary>
        /// 后面卡片的裁剪：去掉被前面卡片挡住的部分。玻璃是半透明的，不裁掉的话前面卡片里会透出后面卡片的轮廓。
        /// 坐标换算到这张卡片自己的坐标系（缩放前，缩放原点在底边中点）。没有重叠时不裁剪。
        /// </summary>
        static Geometry Behind(List<Rect> fronts, List<double> frontScales, Rect seen, double s, double w, double h, double top)
        {
            GeometryGroup front = null;
            for (int j = 0; j < fronts.Count; j++)
            {
                Rect r = fronts[j];
                if (!r.IntersectsWith(seen) || r.Width < 1 || r.Height < 1) continue;
                Rect overlap = Rect.Intersect(r, seen);
                if (overlap.Width < 0.5 || overlap.Height < 0.5) continue;
                if (front == null)
                {
                    front = new GeometryGroup();
                    front.FillRule = FillRule.Nonzero;
                }
                double x = w / 2 + (r.X - w / 2) / s;
                double y = h + (r.Y - top - h) / s;
                double radius = SessionCard.Radius * frontScales[j] / s;
                front.Children.Add(new RectangleGeometry(new Rect(x, y, r.Width / s, r.Height / s), radius, radius));
            }
            if (front == null) return null;
            return new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-80, -80, w + 160, h + 160)), front);
        }
    }

    /// <summary>
    /// 浮窗内容：上面是一条工具条（玻璃胶囊），下面是会话卡片。
    /// 平时只有工具条，铃铛上的角标是要你处理的会话数；点铃铛，卡片叠成一摞出现在工具条下面，铃铛变成收起箭头；
    /// 点这摞卡片展开成列表。吸在屏幕顶边或左右边上时，工具条平时缩成边上的一小块，指针移上去再展开；
    /// 吸在左右边上时小块是竖的，状态图标和待处理数上下排，展开的工具条和卡片靠那条边。
    /// 动画都只动发生变化的那部分：卡片区、单张卡片、卡片里的一行字、铃铛、胶囊本身。
    /// </summary>
    sealed class IslandView : Grid
    {
        public const double CardWidth = 316;
        public const double ViewWidth = CardWidth + 60;
        public const double TopMargin = 14;
        public const double CapsuleHeight = 36;
        /// <summary>卡片列两边留给阴影的空。</summary>
        public const double SideMargin = (ViewWidth - CardWidth) / 2;
        const double BottomMargin = 36;
        const double FullRadius = 18;
        const double CompactRadius = 13;
        /// <summary>吸边时，小块有这么宽（DIP）的一截藏在屏幕外，露出来的是带圆角的另一截。</summary>
        public const double DockHide = 13;
        /// <summary>吸边、展开时，工具条离屏幕边 6px：比收起时往屏幕里多移这么多。</summary>
        public const double DockDrop = DockHide + 6;
        /// <summary>吸在顶边时，窗口上边在屏幕顶边上方这么远。</summary>
        public const double DockOffset = TopMargin + DockHide;
        const int MaxCards = 6;
        const int RetractMs = 650;
        /// <summary>提醒卡片停留多久；指针移开后再留一会儿。</summary>
        const int AlertMs = 6500;
        const int AlertLingerMs = 2500;

        const double ToolWidth = 34;
        const double ToolHeight = 30;
        const double ToolGap = 2;
        /// <summary>
        /// 铃铛角标左端那个圆的圆心，在铃铛按钮里的位置：压在铃铛右上肩上。
        /// 工具条右边留出 ToolbarEnd，一位数的角标整个落在胶囊右端的半圆里，不被圆角裁掉；
        /// 数字多、角标变宽时往右伸，铃铛按钮右边多留出同样的宽度，工具条跟着变宽，铃铛不被盖住。
        /// </summary>
        const double BellBadgeSize = 14;
        const double BellBadgeX = 27;
        const double BellBadgeY = 8;
        /// <summary>铃铛在角标周围让出的一圈空。</summary>
        const double BellBadgeGap = 1.5;
        const double ToolbarEnd = 6;
        /// <summary>小块里状态图标和待处理数之间的空：横排（吸顶边）和竖排（吸左右边）。</summary>
        const double CompactGapTop = 6;
        const double CompactGapSide = 4;

        const string BellPath = "M18 8.5a6 6 0 0 0-12 0c0 6.5-2.5 8.5-2.5 8.5h17s-2.5-2-2.5-8.5";
        const string BellClapper = "M13.7 20.5a2 2 0 0 1-3.4 0";
        const string ChevronUp = "M6 14.5l6-6 6 6";
        static readonly double[] RingAngles = { 0, -16, 14, -10, 7, -4, 2, 0 };
        const double RingBeatMs = 110;

        readonly IBoardHost host;
        readonly IslandWindow window;
        readonly Palette p;
        readonly bool blurred;
        readonly StackPanel column;
        readonly Grid slot;
        readonly Grid body;
        readonly GlassBox capsule;
        readonly TranslateTransform capsuleShift = new TranslateTransform();
        readonly Grid compactLayer;
        readonly Grid fullLayer;
        readonly StackPanel compactRow;
        readonly StackPanel fullRow;
        readonly Spring fullWidth;
        readonly Indicator compactIndicator;
        readonly Indicator fullIndicator;
        readonly FrameworkElement statusArea;
        readonly TextSwap statusLabel;
        readonly Grid alertSlot;
        readonly TranslateTransform alertShift = new TranslateTransform();
        readonly ScaleTransform alertScale = new ScaleTransform(1, 1);
        readonly Spring alertReveal;
        readonly DispatcherTimer alertTimer;
        SessionCard alertCard;
        readonly FrameworkElement bell;
        readonly FrameworkElement chevron;
        readonly Border bellBadgeHost;
        readonly GeometryDrawing bellKeep = new GeometryDrawing(Brushes.Black, null, Geometry.Empty);
        readonly SolidColorBrush bellHoleFill = new SolidColorBrush(Colors.Black);
        readonly GeometryDrawing bellHole = new GeometryDrawing(null, null, Geometry.Empty);
        readonly RotateTransform bellSwing = new RotateTransform(0);
        readonly ScaleTransform bellScale = new ScaleTransform(1, 1);
        readonly ScaleTransform chevronScale = new ScaleTransform(1, 1);
        readonly Badge compactBadge;
        readonly Badge bellBadge;
        readonly Button bellButton;
        readonly Border starPressed;
        readonly System.Windows.Shapes.Path starGlyph;
        readonly Tray tray;
        readonly TranslateTransform trayShift = new TranslateTransform();
        readonly Spring awake;
        readonly Spring reveal;
        readonly Spring bellMorph;
        readonly Tween ring;
        readonly DispatcherTimer retract;
        readonly Border edgeBridge;
        readonly Dictionary<string, SessionCard> cards = new Dictionary<string, SessionCard>();
        readonly Dictionary<string, Group> dismissed;
        Dictionary<string, Group> lastGroups = new Dictionary<string, Group>();
        bool primed;
        bool open;
        bool spreadOpen;
        bool pinned;
        DispatcherTimer hoverOpen;
        DispatcherTimer hoverClose;
        DispatcherTimer emptyHide;
        bool emptyHiding;
        DockEdge dock;
        bool dragging;
        bool peeking;
        /// <summary>吸在顶边时的小块：横排，宽度随待处理数变。</summary>
        Size topCompact = new Size(64, CapsuleHeight);
        /// <summary>吸在左右边上时的小块：竖排，有一截藏在屏幕外。</summary>
        Size sideCompact = new Size(CapsuleHeight, CapsuleHeight);
        /// <summary>这块屏上 1 DIP 是几个物理像素。胶囊自己算位置和大小，靠它把停稳时的边对齐到整像素。</summary>
        double pixel = 1;
        string footerKey;
        string measuredStatus;

        public IslandView(IBoardHost host, IslandWindow window, Palette palette, bool blurred, IslandView previous)
        {
            this.host = host;
            this.window = window;
            this.blurred = blurred;
            p = palette;
            dismissed = previous != null ? previous.dismissed : new Dictionary<string, Group>();
            Width = ViewWidth;
            // 排版对齐到整像素：居中的图标、角标、胶囊不会落在半个像素上发虚。
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextElement.SetFontFamily(this, Ui.Font);
            TextElement.SetFontSize(this, 13);
            TextElement.SetForeground(this, p.Text);

            column = new StackPanel();
            column.Width = CardWidth;
            column.HorizontalAlignment = HorizontalAlignment.Center;
            column.VerticalAlignment = VerticalAlignment.Top;
            column.Margin = new Thickness(SideMargin, TopMargin, SideMargin, BottomMargin);
            Children.Add(column);

            // ── 工具条胶囊：完整的一条和吸边时的小块是同一块玻璃，宽度、圆角、位置连续变化。
            slot = new Grid();
            slot.Height = CapsuleHeight;
            column.Children.Add(slot);
            // 吸边展开时工具条往屏幕里滑开，和屏幕边隔着一截。指针顶在屏幕边上时，这一截也算在浮窗上，
            // 不然工具条一滑开指针就“离开”了，收回的小块又碰到指针再展开，来回跳。
            // 底色几乎透明但不是全透明：分层窗口在全透明的地方不接收鼠标。
            edgeBridge = new Border();
            edgeBridge.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            edgeBridge.VerticalAlignment = VerticalAlignment.Top;
            edgeBridge.Visibility = Visibility.Collapsed;
            slot.Children.Add(edgeBridge);
            // 胶囊的位置和大小每帧都在变，不让排版把它们取整到整像素：取整后变形慢下来的那一段，
            // 左右两边轮流一格一格地跳，居中的图标跟着左右晃。收起、展开两头的位置由 ShapeAt 对齐到整像素，中间是小数。
            // 里面两层内容各有固定的大小、在胶囊里居中，同样不取整；内容自己（fullRow、compactRow）照常对齐整像素。
            capsule = new GlassBox(p, FullRadius, GlassFill, FloatShadow());
            capsule.UseLayoutRounding = false;
            capsule.HorizontalAlignment = HorizontalAlignment.Left;
            capsule.VerticalAlignment = VerticalAlignment.Top;
            capsule.Height = CapsuleHeight;
            capsule.ClipContent = true;
            capsule.RenderTransform = capsuleShift;
            Grid layers = new Grid();
            layers.Background = Brushes.Transparent;
            capsule.Content.Child = layers;
            slot.Children.Add(capsule);

            StackPanel full = new StackPanel();
            fullRow = full;
            full.UseLayoutRounding = true;
            full.Orientation = Orientation.Horizontal;
            full.Margin = new Thickness(11, 0, ToolbarEnd, 0);
            full.VerticalAlignment = VerticalAlignment.Center;
            full.HorizontalAlignment = HorizontalAlignment.Center;
            // 左边是状态图标；数据停了时后面写停在什么时候。
            StackPanel status = new StackPanel();
            status.Orientation = Orientation.Horizontal;
            status.VerticalAlignment = VerticalAlignment.Center;
            status.Background = Brushes.Transparent;
            fullIndicator = new Indicator(p, 15);
            status.Children.Add(fullIndicator);
            statusLabel = new TextSwap(12.5);
            statusLabel.VerticalAlignment = VerticalAlignment.Center;
            statusLabel.Margin = new Thickness(6, 0, 8, 0);
            status.Children.Add(statusLabel);
            ToolTipService.SetInitialShowDelay(status, 250);
            statusArea = status;
            full.Children.Add(status);
            Border divider = new Border();
            divider.Width = 1;
            divider.Height = 16;
            divider.Opacity = 0.6;
            divider.Background = p.IslandSep;
            divider.Margin = new Thickness(0, 0, 3, 0);
            divider.VerticalAlignment = VerticalAlignment.Center;
            full.Children.Add(divider);

            Button fullButton = ToolButton("打开完整窗口", Ui.Glyph(24, 16,
                Ui.Line(Ui.RoundRect(3.5, 4.5, 17, 15, 3.5), p.Text, 1.7),
                Ui.Line("M7.5 9h9M7.5 12.5h9M7.5 16h5", p.Text, 1.7)), null);
            fullButton.Click += delegate { host.ShowFull(); };
            full.Children.Add(fullButton);

            starPressed = new Border();
            starPressed.CornerRadius = new CornerRadius(15);
            starPressed.Background = p.IslandTrack;
            starGlyph = Ui.Line(Ui.StarTool, p.Text, 1.3);
            Button starButton = ToolButton("只看关注", Ui.Glyph(16, 16, starGlyph), starPressed);
            starButton.Click += delegate
            {
                host.Settings.IslandStarred = !host.Settings.IslandStarred;
                host.SaveSettings();
                primed = false;
                Refresh();
            };
            full.Children.Add(starButton);

            Grid bellGlyphs = new Grid();
            bell = Ui.Glyph(24, 17, Ui.Line(BellPath, p.Text, 1.8), Ui.Line(BellClapper, p.Text, 1.8));
            TransformGroup bellTransform = new TransformGroup();
            bellTransform.Children.Add(bellScale);
            bellTransform.Children.Add(bellSwing);
            bell.RenderTransform = bellTransform;
            bell.RenderTransformOrigin = new Point(0.5, 0.12);
            bellGlyphs.Children.Add(bell);
            chevron = Ui.Glyph(24, 14, Ui.Line(ChevronUp, p.Text, 2.2));
            chevron.RenderTransform = chevronScale;
            chevron.RenderTransformOrigin = new Point(0.5, 0.5);
            bellGlyphs.Children.Add(chevron);
            bellBadge = new Badge(p, BellBadgeSize);
            // 角标比按钮里剩下的地方宽，放在 Canvas 上按原本的宽度画，不被按钮的格子挤窄、裁掉。
            bellBadgeHost = new Border();
            bellBadgeHost.Child = bellBadge;
            Canvas.SetLeft(bellBadgeHost, BellBadgeX - BellBadgeSize / 2);
            Canvas.SetTop(bellBadgeHost, BellBadgeY - BellBadgeSize / 2);
            Canvas bellBadgeLayer = new Canvas();
            bellBadgeLayer.IsHitTestVisible = false;
            bellBadgeLayer.Children.Add(bellBadgeHost);
            // 铃铛和收起箭头按遮罩画：角标所在的地方挖空，铃铛摇动时空的地方不动，角标始终不贴着铃铛的线。
            bellHole.Brush = bellHoleFill;
            DrawingGroup bellMask = new DrawingGroup();
            bellMask.Children.Add(bellKeep);
            bellMask.Children.Add(bellHole);
            DrawingBrush bellMaskBrush = new DrawingBrush(bellMask);
            bellMaskBrush.ViewboxUnits = BrushMappingMode.Absolute;
            bellMaskBrush.Viewbox = new Rect(0, 0, ToolWidth, ToolHeight);
            bellMaskBrush.Stretch = Stretch.Fill;
            bellGlyphs.OpacityMask = bellMaskBrush;
            bellButton = ToolButton("会话", bellGlyphs, null);
            ((Grid)((Border)bellButton.Content).Child).Children.Add(bellBadgeLayer);
            FitBellBadge();
            bellButton.Click += delegate
            {
                // 点击 = 固定 / 取消固定（固定后移开也不收起）
                if (pinned) { pinned = false; Close(); }
                else { pinned = true; Open(); }
            };
            // 悬停在“会话图标(铃铛)”上 1 秒才临时展开；离开图标即取消待展开
            hoverOpen = new DispatcherTimer(DispatcherPriority.Normal);
            hoverOpen.Interval = TimeSpan.FromMilliseconds(500);
            hoverOpen.Tick += delegate { hoverOpen.Stop(); if (!pinned && !open) Open(); };
            bellButton.MouseEnter += delegate { hoverOpen.Stop(); hoverOpen.Start(); hoverClose.Stop(); };
            bellButton.MouseLeave += delegate { hoverOpen.Stop(); hoverClose.Stop(); hoverClose.Start(); };
            // 移开整个灵动岛 0.3 秒后才收起临时预览
            hoverClose = new DispatcherTimer(DispatcherPriority.Normal);
            hoverClose.Interval = TimeSpan.FromMilliseconds(1000);
            hoverClose.Tick += delegate
            {
                hoverClose.Stop();
                if (!pinned && open && !dragging) Close();
                if (Docked && !dragging) retract.Start();
            };
            // 空状态（“都处理完了”）展开后 1 秒自动收起——即使点了铃铛/固定也一样
            emptyHide = new DispatcherTimer(DispatcherPriority.Normal);
            emptyHide.Interval = TimeSpan.FromMilliseconds(1000);
            emptyHide.Tick += delegate
            {
                emptyHide.Stop(); emptyHiding = false;
                if (open) { pinned = false; Close(); }
            };
            full.Children.Add(bellButton);

            // 状态字变了，工具条的宽度跟着弹过去；内容在胶囊里居中，胶囊按圆角裁掉放不下的部分。
            // Spring 建的时候就回调一次，那时胶囊的其他部分还没建好。
            fullWidth = new Spring(0, 0.32, 1.0, 0.3, v => { if (awake != null) ApplyAwake(awake.Value); });
            fullLayer = new Grid();
            fullLayer.HorizontalAlignment = HorizontalAlignment.Center;
            fullLayer.VerticalAlignment = VerticalAlignment.Center;
            fullLayer.Children.Add(full);
            layers.Children.Add(fullLayer);

            compactLayer = new Grid();
            compactLayer.HorizontalAlignment = HorizontalAlignment.Center;
            compactLayer.VerticalAlignment = VerticalAlignment.Center;
            compactLayer.IsHitTestVisible = false;
            compactRow = new StackPanel();
            compactRow.UseLayoutRounding = true;
            compactRow.Margin = new Thickness(0, DockHide, 0, 0);
            compactRow.Orientation = Orientation.Horizontal;
            compactRow.HorizontalAlignment = HorizontalAlignment.Center;
            compactRow.VerticalAlignment = VerticalAlignment.Center;
            compactIndicator = new Indicator(p, 14);
            compactRow.Children.Add(compactIndicator);
            compactBadge = new Badge(p, 14);
            compactBadge.Margin = new Thickness(CompactGapTop, 0, 0, 0);
            compactRow.Children.Add(compactBadge);
            compactLayer.Children.Add(compactRow);
            layers.Children.Add(compactLayer);

            capsule.ContextMenu = Ui.Menu(p);
            FillMenu(capsule.ContextMenu);
            capsule.ContextMenuOpening += delegate { FillMenu(capsule.ContextMenu); };

            // ── 工具条下面一格，提醒和卡片区叠在里面：提醒只在卡片区收着时出现。
            // 卡片区收起时也占着位置，这一格总是卡片区展开成列表的高度，浮窗窗口跟着内容定高：
            // 打开卡片区、展开列表、落下提醒都不改窗口大小。改一次窗口大小 WPF 要停一帧等它，动画一开头就卡一下。
            // 多出来的地方全透明，分层窗口在那里不接收鼠标，点得到下面的东西。
            body = new Grid();
            column.Children.Add(body);

            // ── 提醒：有会话刚做完、在等你或出错时，那张卡片从工具条下面落下来，停几秒再收回去。
            alertSlot = new Grid();
            alertSlot.Width = CardWidth;
            alertSlot.Margin = new Thickness(0, 8, 0, 0);
            alertSlot.VerticalAlignment = VerticalAlignment.Top;
            alertSlot.Visibility = Visibility.Collapsed;
            TransformGroup alertMotion = new TransformGroup();
            alertMotion.Children.Add(alertScale);
            alertMotion.Children.Add(alertShift);
            alertSlot.RenderTransform = alertMotion;
            alertSlot.RenderTransformOrigin = new Point(0.5, 0);
            alertSlot.MouseEnter += delegate { alertTimer.Stop(); };
            alertSlot.MouseLeave += delegate
            {
                // 拖动时浮窗抓着指针，卡片也算指针离开；松手后再按指针在不在上面决定。
                if (!dragging) LingerAlert();
            };
            alertReveal = new Spring(0, 0.32, 0.86, 0.002, ApplyAlert);
            alertReveal.Settled += delegate
            {
                if (alertReveal.Target > 0) return;
                alertSlot.Children.Clear();
                alertSlot.Visibility = Visibility.Collapsed;
                alertCard = null;
            };
            alertTimer = new DispatcherTimer(DispatcherPriority.Normal);
            alertTimer.Tick += delegate { HideAlert(true); };

            // ── 卡片区
            tray = new Tray();
            tray.Width = CardWidth;
            tray.Margin = new Thickness(0, 8, 0, 0);
            tray.VerticalAlignment = VerticalAlignment.Top;
            tray.RenderTransform = trayShift;
            tray.Visibility = Visibility.Hidden;
            // 移到临时展开的卡片上：取消收起计时（不隐藏）；离开卡片区再开始计时
            tray.MouseEnter += delegate { if (hoverClose != null) hoverClose.Stop(); };
            tray.MouseLeave += delegate { if (hoverClose != null && !pinned && !dragging) { hoverClose.Stop(); hoverClose.Start(); } };
            // 打开卡片区时提醒正在收回，两张同样的卡片在同一个位置一个淡出、一个淡入。
            body.Children.Add(tray);
            body.Children.Add(alertSlot);

            pixel = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Loaded += delegate { SetPixel(VisualTreeHelper.GetDpi(this).DpiScaleX); };
            awake = new Spring(1, 0.36, 0.84, 0.002, ApplyAwake);
            reveal = new Spring(0, 0.3, 1.0, 0.002, ApplyReveal);
            reveal.Settled += delegate
            {
                if (open) return;
                // 卡片区收好后藏起来（位置还留着）；下次打开从叠起的样子开始。
                tray.Visibility = Visibility.Hidden;
                spreadOpen = false;
                tray.SetSpread(false, false);
            };
            bellMorph = new Spring(0, 0.28, 1.0, 0.002, ApplyBellMorph);
            ring = new Tween(ApplyRing);

            retract = new DispatcherTimer(DispatcherPriority.Normal);
            retract.Interval = TimeSpan.FromMilliseconds(RetractMs);
            retract.Tick += delegate
            {
                retract.Stop();
                Retract();
            };
            MouseEnter += delegate
            {
                retract.Stop();
                if (Docked) awake.To(1);
                if (hoverClose != null) hoverClose.Stop();
            };
            MouseLeave += delegate
            {
                if (Docked && !dragging) retract.Start();
                if (hoverClose != null && !pinned && !dragging) { hoverClose.Stop(); hoverClose.Start(); }
            };
            WireDrag();

            if (previous != null)
            {
                SetDocked(previous.dock, true);
                if (previous.open)
                {
                    open = true;
                    tray.Visibility = Visibility.Visible;
                    reveal.Snap(1);
                    bellMorph.Snap(1);
                    spreadOpen = previous.spreadOpen;
                }
            }
            Refresh();
            if (spreadOpen) tray.SetSpread(true, false);
        }

        public IBoardHost Host
        {
            get { return host; }
        }

        public bool Docked
        {
            get { return dock != DockEdge.None; }
        }

        public DockEdge Dock
        {
            get { return dock; }
        }

        static bool IsSide(DockEdge edge)
        {
            return edge == DockEdge.Left || edge == DockEdge.Right;
        }

        bool StarredOnly
        {
            get { return host.Settings.IslandStarred; }
        }

        Brush GlassFill
        {
            // Win10 无系统模糊：强制用近不透明玻璃，避免半透明叠加发灰
            get { return p.SolidGlass; }
        }

        Brush GlassSoftFill
        {
            get { return p.SolidGlassSoft; }
        }

        bool Animating
        {
            get { return !Spring.Instant && IsVisible; }
        }

        // ───────────────────────── 胶囊：吸边小块 ⇄ 完整工具条 ─────────────────────────

        /// <summary>胶囊在放它的那一格里的位置和大小（DIP），和它往屏幕里移开的量。</summary>
        struct CapsuleShape
        {
            public double Left;
            public double Width;
            public double Height;
            public Vector Shift;
            /// <summary>收起的小块、整条工具条各自的大小：里面两层内容按它们定大小。</summary>
            public Size Compact;
            public Size Full;
        }

        Size CompactSize(DockEdge edge)
        {
            return IsSide(edge) ? sideCompact : topCompact;
        }

        /// <summary>对齐到最近的物理像素（DIP 进、DIP 出）。</summary>
        double Px(double dip)
        {
            return Math.Round(dip * pixel) / pixel;
        }

        /// <summary>往大对齐到整个物理像素：大小用它，内容不会被挤掉不到一个像素的一条。</summary>
        double PxUp(double dip)
        {
            return Math.Ceiling(dip * pixel - 0.001) / pixel;
        }

        void SetPixel(double scale)
        {
            if (scale <= 0 || scale == pixel) return;
            pixel = scale;
            if (awake != null) ApplyAwake(awake.Value);
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            SetPixel(newDpi.DpiScaleX);
        }

        /// <summary>宽 width 的胶囊吸在 edge 边上时左边在哪：吸左右边时靠那条边，否则居中。</summary>
        double CapsuleLeft(DockEdge edge, double width)
        {
            if (edge == DockEdge.Left) return 0;
            if (edge == DockEdge.Right) return CardWidth - width;
            return Px((CardWidth - width) / 2);
        }

        /// <summary>
        /// 吸在 edge 边上、展开程度为 v 时胶囊的样子。收起（v=0）和展开（v=1）两头的边都落在整像素上，
        /// 中间左右两边各自按 v 走，是小数；竖的小块比工具条高，展开时上边不动，变回工具条的高度。
        /// 工具条的宽度在变（状态字出现、消失）时，宽度离目标还差多少就照样差多少，到了目标正好是整像素。
        /// </summary>
        CapsuleShape ShapeAt(DockEdge edge, double v)
        {
            double t = Math.Max(0, Math.Min(1, v));
            double grow = Math.Max(0, v);
            Size compact = CompactSize(edge);
            double bar = Px(CapsuleHeight);
            CapsuleShape shape = new CapsuleShape();
            shape.Compact = new Size(PxUp(compact.Width), Math.Max(bar, PxUp(compact.Height)));
            double rest = Math.Max(shape.Compact.Width, PxUp(fullWidth.Target));
            shape.Full = new Size(rest, bar);
            double wide = Math.Max(shape.Compact.Width, rest + fullWidth.Value - fullWidth.Target);
            double from = CapsuleLeft(edge, shape.Compact.Width);
            double to = edge == DockEdge.Left ? 0
                : edge == DockEdge.Right ? CardWidth - wide
                : CapsuleLeft(edge, rest) - (wide - rest) / 2;
            shape.Width = shape.Compact.Width + (wide - shape.Compact.Width) * grow;
            shape.Left = from + (to - from) * grow;
            shape.Height = bar + (shape.Compact.Height - bar) * (1 - t);
            double drop = Px(DockDrop) * v;
            switch (edge)
            {
                case DockEdge.Top: shape.Shift = new Vector(0, drop); break;
                case DockEdge.Left: shape.Shift = new Vector(drop, 0); break;
                case DockEdge.Right: shape.Shift = new Vector(-drop, 0); break;
            }
            return shape;
        }

        void ApplyAwake(double v)
        {
            double t = Math.Max(0, Math.Min(1, v));
            CapsuleShape shape = ShapeAt(dock, v);
            capsule.Width = shape.Width;
            capsule.Height = shape.Height;
            // 竖的小块比放它的格子高，往下伸出去，格子的高度（下面卡片的位置）不变。
            capsule.Margin = new Thickness(shape.Left, 0, 0, shape.Full.Height - shape.Height);
            capsule.Radius = CompactRadius + (FullRadius - CompactRadius) * t;
            fullLayer.Width = shape.Full.Width;
            fullLayer.Height = shape.Full.Height;
            compactLayer.Width = shape.Compact.Width;
            compactLayer.Height = shape.Compact.Height;
            capsuleShift.X = shape.Shift.X;
            capsuleShift.Y = shape.Shift.Y;
            // 吸在左右边上时，卡片跟着工具条一起离开屏幕边。
            trayShift.X = shape.Shift.X;
            alertShift.X = shape.Shift.X;
            PlaceBridge(shape.Shift);
            compactLayer.Opacity = Math.Max(0, Math.Min(1, 1 - v * 2.2));
            fullLayer.Opacity = Math.Max(0, Math.Min(1, v * 2 - 1));
            fullLayer.IsHitTestVisible = v > 0.5;
        }

        /// <summary>
        /// 屏幕边和展开的工具条之间那一截。吸在左右边上时它和竖的小块一样高：
        /// 指针停在屏幕边上小块的范围里，工具条展开后指针还在浮窗上。
        /// </summary>
        void PlaceBridge(Vector shift)
        {
            double reach = Math.Abs(shift.X) + Math.Abs(shift.Y);
            edgeBridge.Visibility = reach > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (reach <= 0) return;
            if (dock == DockEdge.Top)
            {
                edgeBridge.HorizontalAlignment = HorizontalAlignment.Center;
                edgeBridge.Width = capsule.Width;
                edgeBridge.Height = reach + CapsuleHeight / 2;
                edgeBridge.Margin = new Thickness(0);
                return;
            }
            double h = Math.Max(CapsuleHeight, sideCompact.Height);
            edgeBridge.HorizontalAlignment = dock == DockEdge.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            edgeBridge.Width = reach + capsule.Width / 2;
            edgeBridge.Height = h;
            edgeBridge.Margin = new Thickness(0, 0, 0, CapsuleHeight - h);
        }

        /// <summary>
        /// 工具条中心在浮窗里的位置（DIP），按吸在 edge 上、现在的展开程度算；不吸边时总是展开的。
        /// 窗口换吸边状态时按前后的差挪自己，工具条看起来不动。
        /// </summary>
        public Vector CapsuleCenter(DockEdge edge)
        {
            CapsuleShape shape = ShapeAt(edge, edge == DockEdge.None ? 1 : awake.Value);
            return new Vector(SideMargin + shape.Left + shape.Width / 2 + shape.Shift.X, TopMargin + CapsuleHeight / 2 + shape.Shift.Y);
        }

        /// <summary>不吸边时整条工具条的宽度（DIP）。</summary>
        public double ToolbarWidth
        {
            get { return ShapeAt(DockEdge.None, 1).Width; }
        }

        /// <summary>吸在左右边上时竖的小块的高度（DIP）。</summary>
        public double SideCompactHeight
        {
            get { return sideCompact.Height; }
        }

        /// <summary>
        /// 看得见的内容（工具条、提醒、卡片区）下沿离浮窗上边多远（DIP），按它们要到的样子算，
        /// 不算卡片区收着时留的位置，也不算下面留给投影的空。
        /// </summary>
        public double ContentBottom
        {
            get
            {
                double below = 0;
                if (open) below = tray.Margin.Top + tray.ShownHeight;
                if (alertCard != null && alertReveal.Target > 0) below = Math.Max(below, alertSlot.Margin.Top + alertSlot.DesiredSize.Height);
                return TopMargin + Math.Max(slot.Height + below, IsSide(dock) ? sideCompact.Height : 0);
            }
        }

        /// <summary>小块里的状态图标和待处理数：吸顶边时横排、在下面露出来的那截里；吸左右边时竖排、在屏幕里的那截里。</summary>
        void LayoutCompact()
        {
            bool side = IsSide(dock);
            compactRow.Orientation = side ? Orientation.Vertical : Orientation.Horizontal;
            compactBadge.Margin = side ? new Thickness(0, CompactGapSide, 0, 0) : new Thickness(CompactGapTop, 0, 0, 0);
            compactRow.Margin = dock == DockEdge.Left ? new Thickness(DockHide, 0, 0, 0)
                : dock == DockEdge.Right ? new Thickness(0, 0, DockHide, 0)
                : new Thickness(0, DockHide, 0, 0);
        }

        /// <summary>按待处理数算出两种小块的大小，变了就重新摆胶囊。</summary>
        void FitCompact()
        {
            double icon = compactIndicator.Width;
            bool badge = compactBadge.Visibility == Visibility.Visible && compactBadge.Extent > 0;
            double b = badge ? compactBadge.Extent : 0;
            Size top = new Size(Math.Max(64, Math.Ceiling(icon + (badge ? CompactGapTop + b : 0)) + 30), CapsuleHeight);
            Size side = new Size(
                DockHide + Math.Max(CapsuleHeight - DockHide, Math.Ceiling(Math.Max(icon, b)) + 8),
                badge ? Math.Ceiling(icon + CompactGapSide + compactBadge.Height) + 20 : CapsuleHeight);
            if (top == topCompact && side == sideCompact) return;
            topCompact = top;
            sideCompact = side;
            FitColumn();
            ApplyAwake(awake.Value);
        }

        /// <summary>竖的小块往下伸出格子，下面多留出同样的高度给它的阴影。</summary>
        void FitColumn()
        {
            double extra = IsSide(dock) ? Math.Max(0, sideCompact.Height - CapsuleHeight) : 0;
            column.Margin = new Thickness(SideMargin, TopMargin, SideMargin, BottomMargin + extra);
        }

        /// <summary>
        /// 吸到某条屏幕边上或离开。吸顶边时工具条的位置要往下多留 DockDrop：展开的胶囊在那里，收起的小块在最上面、
        /// 上半截在屏幕外；吸左右边时胶囊靠那条边，竖的小块有一截在屏幕外。窗口自己负责挪位置，让胶囊看起来没动。
        /// </summary>
        public void SetDocked(DockEdge edge, bool instant)
        {
            dock = edge;
            slot.Height = edge == DockEdge.Top ? CapsuleHeight + DockDrop : CapsuleHeight;
            LayoutCompact();
            FitColumn();
            retract.Stop();
            if (edge == DockEdge.None)
            {
                peeking = false;
                awake.Snap(1);
                return;
            }
            if (instant) awake.Snap(IsMouseOver || open ? 1 : 0);
            else ApplyAwake(awake.Value);
            if (!IsMouseOver && !dragging) retract.Start();
        }

        /// <summary>吸边时，指针离开后收起：先收起卡片，胶囊缩回边上的小块。</summary>
        void Retract()
        {
            if (!Docked || IsMouseOver || dragging || peeking) return;
            Close();
            awake.To(0);
        }

        // ───────────────────────── 提醒 ─────────────────────────

        void ApplyAlert(double v)
        {
            double t = Math.Max(0, Math.Min(1, v));
            alertSlot.Opacity = t;
            alertShift.Y = -10 * (1 - v);
            alertScale.ScaleX = 0.94 + 0.06 * v;
            alertScale.ScaleY = 0.94 + 0.06 * v;
        }

        /// <summary>
        /// 这个会话刚做完、在等你或出错：卡片从工具条下面落下来，停几秒再收回去，指针停在上面时不收。
        /// 卡片区开着时不另外提醒，列表里就有它。吸边收着时胶囊先展开，提醒收回后再缩回去。
        /// </summary>
        void ShowAlert(Row row, long now)
        {
            if (open) return;
            bool animate = Animating;
            if (alertCard != null && alertCard.Id == row.Id) alertCard.Update(row, now, animate);
            else
            {
                alertCard = new SessionCard(this, p, GlassFill, row, now);
                alertSlot.Children.Clear();
                alertSlot.Children.Add(alertCard);
                // 换成另一张时从头落一次。
                if (animate && alertReveal.Value > 0.01) alertReveal.Snap(0.4);
            }
            alertSlot.Visibility = Visibility.Visible;
            if (animate) alertReveal.To(1);
            else alertReveal.Snap(1);
            alertTimer.Stop();
            alertTimer.Interval = TimeSpan.FromMilliseconds(AlertMs);
            if (!alertSlot.IsMouseOver) alertTimer.Start();
            if (Docked)
            {
                peeking = true;
                retract.Stop();
                awake.To(1);
            }
        }

        void HideAlert(bool animate)
        {
            alertTimer.Stop();
            peeking = false;
            if (alertCard == null) return;
            if (animate && Animating) alertReveal.To(0);
            else
            {
                alertReveal.Snap(0);
                alertSlot.Children.Clear();
                alertSlot.Visibility = Visibility.Collapsed;
                alertCard = null;
            }
            if (Docked && !IsMouseOver && !dragging) retract.Start();
        }

        /// <summary>指针离开提醒卡片后，再停一会儿收回。</summary>
        void LingerAlert()
        {
            if (alertCard == null || alertReveal.Target < 1 || alertSlot.IsMouseOver || alertTimer.IsEnabled) return;
            alertTimer.Interval = TimeSpan.FromMilliseconds(AlertLingerMs);
            alertTimer.Start();
        }

        void DragStarted()
        {
            dragging = true;
            retract.Stop();
        }

        void DragEnded()
        {
            dragging = false;
            if (Docked && !IsMouseOver) retract.Start();
            LingerAlert();
        }

        // ───────────────────────── 卡片区 ─────────────────────────

        void ApplyReveal(double v)
        {
            tray.Opacity = Math.Max(0, Math.Min(1, v));
            trayShift.Y = -10 * (1 - v);
        }

        void ApplyBellMorph(double v)
        {
            double t = Math.Max(0, Math.Min(1, v));
            bell.Opacity = 1 - t;
            bellScale.ScaleX = 1 - 0.35 * t;
            bellScale.ScaleY = 1 - 0.35 * t;
            chevron.Opacity = t;
            chevronScale.ScaleX = 0.65 + 0.35 * t;
            chevronScale.ScaleY = 0.65 + 0.35 * t;
            bellBadgeHost.Opacity = 1 - t;
            bellHoleFill.Opacity = t;
        }

        /// <summary>
        /// 按角标现在的宽度：铃铛按钮右边让出角标比一位数多出的宽度；铃铛上挖出角标的位置，四周多留 BellBadgeGap。
        /// 没有角标时不让也不挖。
        /// </summary>
        void FitBellBadge()
        {
            Geometry hole = Geometry.Empty;
            double extra = 0;
            if (bellBadge.Visibility == Visibility.Visible && bellBadge.Extent > 0)
            {
                double badge = bellBadge.Extent;
                extra = Math.Max(0, badge - BellBadgeSize);
                double h = BellBadgeSize + 2 * BellBadgeGap;
                hole = new RectangleGeometry(new Rect(BellBadgeX - h / 2, BellBadgeY - h / 2, badge + 2 * BellBadgeGap, h), h / 2, h / 2);
            }
            Thickness m = bellButton.Margin;
            bellButton.Margin = new Thickness(m.Left, m.Top, ToolGap + extra, m.Bottom);
            bellKeep.Geometry = new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(0, 0, ToolWidth, ToolHeight)), hole);
            bellHole.Geometry = hole;
        }

        public void Open()
        {
            if (open) return;
            open = true;
            HideAlert(true);
            bellButton.ToolTip = "收起";
            tray.Visibility = Visibility.Visible;
            if (Docked) awake.To(1);
            Refresh();
            reveal.To(1);
            bellMorph.To(1);
            // 多会话：直接铺成列表，不再叠成卡片栈、也不用再点一下
            if (tray.Count > 1) SpreadStack();
        }

        public void Close()
        {
            if (!open) return;
            open = false;
            bellButton.ToolTip = "会话";
            reveal.To(0);
            bellMorph.To(0);
        }

        void SpreadStack()
        {
            if (spreadOpen || tray.Count < 2) return;
            spreadOpen = true;
            tray.SetSpread(true, Animating);
        }

        public bool CardHoverable(SessionCard card)
        {
            return card == alertCard || spreadOpen || tray.Count < 2 || tray.IndexOf(card) == 0;
        }

        public void CardClicked(SessionCard card)
        {
            if (card == alertCard)
            {
                host.OpenSession(card.Row);
                HideAlert(true);
            }
            else if (!spreadOpen && tray.Count > 1) SpreadStack();
            else host.OpenSession(card.Row);
        }

        public void Reply(SessionCard card)
        {
            host.OpenSession(card.Row);
            if (card == alertCard) HideAlert(true);
        }

        public void Stop(SessionCard card)
        {
            host.StopSession(card.Row);
        }

        public void ToggleStar(SessionCard card)
        {
            host.ToggleStar(card.Row);
        }

        public void Dismiss(SessionCard card)
        {
            if (card == alertCard)
            {
                HideAlert(true);
                return;
            }
            dismissed[card.Id] = card.Row.Group;
            Refresh();
        }

        /// <summary>重新显示浮窗时调用：隐藏期间的变化不再补发提醒。</summary>
        public void ResetAlerts()
        {
            primed = false;
            HideAlert(false);
        }

        /// <summary>离屏渲染用：直接画成某个状态。</summary>
        public void Preview(string state)
        {
            // docked、docked-left、docked-right，后面加 -open 是展开、打开卡片区的样子。
            if (state.StartsWith("docked"))
            {
                bool expanded = state.EndsWith("-open");
                string edge = expanded ? state.Substring(0, state.Length - 5) : state;
                SetDocked(edge == "docked-left" ? DockEdge.Left : edge == "docked-right" ? DockEdge.Right : DockEdge.Top, true);
                awake.Snap(expanded ? 1 : 0);
                if (expanded) Open();
                return;
            }
            switch (state)
            {
                case "toolbar":
                    break;
                case "spread":
                    Open();
                    SpreadStack();
                    break;
                case "hover":
                    Open();
                    SpreadStack();
                    SessionCard first = tray.Cards.FirstOrDefault();
                    if (first != null) first.ForceHover();
                    break;
                case "alert":
                    Row done = host.Store.Snapshot.Rows.FirstOrDefault(r => r.Group == Group.Done)
                        ?? host.Store.Snapshot.Rows.FirstOrDefault(r => r.Group == Group.Waiting);
                    if (done != null) ShowAlert(done, Clock.Now());
                    break;
                default:
                    Open();
                    break;
            }
        }

        // ───────────────────────── 数据 ─────────────────────────

        public void Refresh()
        {
            long now = Clock.Now();
            Snapshot snap = host.Store.Snapshot;
            BoardView board = BoardView.Build(snap, StarredOnly, now);
            TrackTransitions(snap, now);
            bool stale = host.Store.IsStale(now);

            // 卡片顺序和完整窗口的分组一致：在等你、出错、做完未读、正在跑的。要你处理的排在前面。
            List<Row> rows = new List<Row>();
            int attention = 0;
            foreach (List<Row> list in new[] { board.Waiting, board.Failed, board.Done, board.Running })
            {
                foreach (Row r in list)
                {
                    Group hidden;
                    if (dismissed.TryGetValue(r.Id, out hidden) && hidden == r.Group && (r.Group == Group.Done || r.Group == Group.Stopped)) continue;
                    rows.Add(r);
                    if (r.Group != Group.Running) attention++;
                }
            }

            bool animate = Animating;
            int running = board.Running.Count;
            bool noData = !snap.Exists || stale;
            Indicator.Kind kind = noData ? Indicator.Kind.Stale
                : running > 0 ? Indicator.Kind.Running : Indicator.Kind.Idle;
            fullIndicator.Set(kind, animate);
            compactIndicator.Set(kind, animate);
            ShowStatus(snap, noData, running, now, animate);
            if (bellBadge.Set(attention, animate))
            {
                FitBellBadge();
                FitToolbar(animate);
            }
            if (compactBadge.Set(attention, animate)) FitCompact();
            starGlyph.Stroke = StarredOnly ? p.Star : p.Text;
            starGlyph.Fill = StarredOnly ? p.Star : null;
            starPressed.Visibility = StarredOnly ? Visibility.Visible : Visibility.Hidden;

            // 提醒卡片跟着这个会话的最新状态走；又跑起来了或者不在列表里了就收回去。
            if (alertCard != null && alertReveal.Target > 0)
            {
                Row latest = snap.Rows.FirstOrDefault(r => r.Id == alertCard.Id);
                if (latest == null || latest.Group == Group.Running || latest.Group == Group.Stopped) HideAlert(true);
                else alertCard.Update(latest, now, animate);
            }

            UpdateTray(rows, snap, stale, now, animate && open && reveal.Value > 0.01);
            // 已展开且有多个会话时，保持铺成列表（不叠卡、不用再点）
            if (open && !spreadOpen && tray.Count > 1) SpreadStack();
            // 空状态：没有任何可显示会话时，展开 1 秒后自动收起
            if (tray.Count == 0)
            {
                if (open && !emptyHiding) { emptyHiding = true; emptyHide.Stop(); emptyHide.Start(); }
            }
            else { emptyHide.Stop(); emptyHiding = false; }
        }

        /// <summary>
        /// 工具条左边：转圈表示有会话在运行，火花表示空闲，只用图标；指针停在上面时说明详情。
        /// 只有数据停了才写字（停在什么时候），字出现、消失时工具条的宽度跟着弹过去，只动这一处。
        /// </summary>
        void ShowStatus(Snapshot snap, bool noData, int running, long now, bool animate)
        {
            string text = "";
            Brush brush = p.Text2;
            string tip;
            if (noData)
            {
                text = !snap.Exists || snap.WrittenAt == 0 ? "无数据" : "停在 " + TimeText.Ago(snap.WrittenAt, now);
                tip = snap.StaleReason(now);
            }
            else tip = running > 0 ? running + " 个会话正在运行" : "没有会话在运行";
            statusLabel.Set(text, brush, FontWeights.Normal, animate);
            statusLabel.Margin = text.Length > 0 ? new Thickness(6, 0, 8, 0) : new Thickness(0, 0, 6, 0);
            if (!Equals(statusArea.ToolTip, tip)) statusArea.ToolTip = tip;
            // 字没变，宽度也不变；量宽度要排一遍工具条，只在字变了（或还没量过）时做。
            if (text == measuredStatus && fullWidth.Value > 0) return;
            measuredStatus = text;
            FitToolbar(animate);
        }

        /// <summary>按状态字和铃铛角标量出工具条的宽度，宽度变了就弹过去。</summary>
        void FitToolbar(bool animate)
        {
            // 新的一行要量出宽度：TextSwap 里旧的一行在换完之前还占着位置，这里按新字单独量。
            TextBlock probe = Ui.Text(measuredStatus ?? "", 12.5, p.Text2, FontWeights.Normal);
            probe.FontFamily = Ui.Font;
            TextOptions.SetTextFormattingMode(probe, TextFormattingMode.Display);
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            statusArea.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            // 铃铛按钮右边让出的宽度变了时，先量它，量出的大小变了整条才会重新量。
            bellButton.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            fullRow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double labelNow = statusLabel.DesiredSize.Width - statusLabel.Margin.Left - statusLabel.Margin.Right;
            double target = Math.Ceiling(fullRow.DesiredSize.Width - Math.Max(0, labelNow) + probe.DesiredSize.Width);
            if (fullWidth.Value <= 0 || !animate) fullWidth.Snap(target);
            else if (target != fullWidth.Target)
            {
                fullWidth.To(target);
                // 内容那一层马上按新的宽度排，胶囊的宽度由弹簧带过去。
                ApplyAwake(awake.Value);
            }
        }

        void UpdateTray(List<Row> rows, Snapshot snap, bool stale, long now, bool animate)
        {
            int shown = Math.Min(MaxCards, rows.Count);
            List<SessionCard> list = new List<SessionCard>();
            HashSet<string> keep = new HashSet<string>();
            for (int i = 0; i < shown; i++)
            {
                Row r = rows[i];
                SessionCard card;
                if (cards.TryGetValue(r.Id, out card)) card.Update(r, now, animate);
                else
                {
                    card = new SessionCard(this, p, GlassFill, r, now);
                    cards[r.Id] = card;
                }
                list.Add(card);
                keep.Add(r.Id);
            }
            foreach (string id in cards.Keys.ToList())
            {
                if (!keep.Contains(id)) cards.Remove(id);
            }
            if (shown < 2 && spreadOpen)
            {
                spreadOpen = false;
                tray.SetSpread(false, animate);
            }
            tray.SetCards(list, animate);

            string key;
            bool noData = !snap.Exists || stale;
            if (noData)
            {
                // 数据停了：不管有没有卡片，都说明为什么（卡片是停之前的样子）。
                string text = snap.StaleReason(now);
                key = "stale|" + text;
                if (key != footerKey) tray.SetFooter(QuietCard(text, true), false);
            }
            else if (shown == 0)
            {
                string text = StarredOnly ? "关注的会话都处理完了" : "都处理完了";
                key = "quiet|" + text;
                if (key != footerKey) tray.SetFooter(QuietCard(text, false), false);
            }
            else if (rows.Count > shown)
            {
                key = "more|" + (rows.Count - shown);
                if (key != footerKey) tray.SetFooter(MorePill(rows.Count - shown), true);
            }
            else
            {
                key = null;
                tray.SetFooter(null, false);
            }
            footerKey = key;
        }

        /// <summary>
        /// 找出刚进入“等你处理”“出错”“完成未读”的会话（第一次读数据时不算）：铃铛摇一摇，
        /// 最要紧的那一个弹出提醒卡片。刚出现在列表里就是已完成的会话不算（列表只取最近的会话，可能是挤进来的旧会话）。
        /// 被 × 移走的卡片，状态一变就重新出现。
        /// </summary>
        void TrackTransitions(Snapshot snap, long now)
        {
            Dictionary<string, Group> groups = new Dictionary<string, Group>();
            Row alert = null;
            int alertRank = int.MaxValue;
            foreach (Row row in snap.Rows)
            {
                if (StarredOnly && !row.Starred) continue;
                groups[row.Id] = row.Group;
                if (!primed) continue;
                int rank = AlertRank(row.Group);
                if (rank < 0) continue;
                Group before;
                bool known = lastGroups.TryGetValue(row.Id, out before);
                if (known && before == row.Group) continue;
                if (!known && row.Group == Group.Done) continue;
                if (rank < alertRank || (rank == alertRank && row.LastActivityAt > alert.LastActivityAt))
                {
                    alert = row;
                    alertRank = rank;
                }
            }
            foreach (string id in dismissed.Keys.ToList())
            {
                Group current;
                if (!groups.TryGetValue(id, out current) || current != dismissed[id]) dismissed.Remove(id);
            }
            lastGroups = groups;
            bool wasPrimed = primed;
            primed = true;
            if (alert != null && wasPrimed)
            {
                Ring();
                ShowAlert(alert, now);
            }
        }

        /// <summary>提醒的先后：在等你最要紧，其次出错，再次做完了；其他状态不提醒。</summary>
        static int AlertRank(Group g)
        {
            switch (g)
            {
                case Group.Waiting: return 0;
                case Group.Failed: return 1;
                case Group.Done: return 2;
                default: return -1;
            }
        }

        /// <summary>铃铛摇一摇：左右摆 7 下，一下比一下小，每一下慢起慢停。</summary>
        void Ring()
        {
            if (!Animating || Theme.ReducedMotion) return;
            ring.Play((RingAngles.Length - 1) * RingBeatMs);
        }

        void ApplyRing(double t)
        {
            double at = t * (RingAngles.Length - 1);
            int i = Math.Min(RingAngles.Length - 2, (int)at);
            double ease = (1 - Math.Cos(Math.PI * (at - i))) / 2;
            bellSwing.Angle = RingAngles[i] + (RingAngles[i + 1] - RingAngles[i]) * ease;
        }

        // ───────────────────────── 玻璃 ─────────────────────────

        /// <summary>各块玻璃相对 root 的位置、圆角，和模糊层在那里该画多浓（玻璃本身的不透明度乘配色的 BackdropMix）；看不见的不算。</summary>
        public List<GlassShape> GlassShapes(Visual root)
        {
            List<GlassShape> list = new List<GlassShape>();
            Collect(this, root, list);
            for (int i = 0; i < list.Count; i++)
            {
                GlassShape s = list[i];
                s.Opacity *= p.BackdropMix;
                list[i] = s;
            }
            return list;
        }

        static void Collect(DependencyObject d, Visual root, List<GlassShape> list)
        {
            UIElement u = d as UIElement;
            if (u != null && (u.Visibility != Visibility.Visible || u.Opacity < 0.01)) return;
            GlassBox glass = d as GlassBox;
            if (glass != null)
            {
                AddShape(glass, root, list);
                return;
            }
            int count = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < count; i++) Collect(VisualTreeHelper.GetChild(d, i), root, list);
        }

        static void AddShape(GlassBox e, Visual root, List<GlassShape> list)
        {
            if (e.ActualWidth < 1 || e.ActualHeight < 1) return;
            double opacity;
            if (!Shown(e, root, out opacity) || opacity < 0.01) return;
            Rect r;
            try
            {
                r = e.TransformToAncestor(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
            }
            catch (InvalidOperationException)
            {
                return;
            }
            GlassShape shape = new GlassShape();
            shape.Bounds = r;
            shape.Radius = Math.Min(e.Radius, Math.Min(e.ActualWidth, e.ActualHeight) / 2) * r.Width / e.ActualWidth;
            shape.Opacity = Math.Min(1, opacity);
            list.Add(shape);
        }

        /// <summary>从元素一直往上到 root 都可见时为 true，并算出沿途不透明度的乘积。</summary>
        static bool Shown(DependencyObject element, Visual root, out double opacity)
        {
            opacity = 1;
            DependencyObject d = element;
            while (d != null)
            {
                UIElement u = d as UIElement;
                if (u != null)
                {
                    if (u.Visibility != Visibility.Visible) return false;
                    opacity *= u.Opacity;
                }
                if (d == root) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        // ───────────────────────── 小部件 ─────────────────────────

        /// <summary>卡片第二行：在等你、出错时写状态；运行中写正在做什么；完成了写回复的第一行。</summary>
        public static string LineOf(Row row, Palette p, out Brush brush, out FontWeight weight)
        {
            brush = p.Text2;
            weight = FontWeights.Normal;
            switch (row.Group)
            {
                case Group.Waiting:
                    brush = Theme.Solid(p.WaitingText);
                    weight = FontWeights.SemiBold;
                    return "等你回复";
                case Group.Failed:
                    brush = Theme.Solid(p.FailedText);
                    weight = FontWeights.SemiBold;
                    return "出错了";
                case Group.Done:
                    if (row.Answer.Length > 0) return row.Answer;
                    brush = Theme.Solid(p.DoneText);
                    weight = FontWeights.SemiBold;
                    return "已完成";
                case Group.Running:
                    if (row.Stopping) return "正在停止…";
                    return row.Activity.Length > 0 ? row.Activity : "运行中";
                default:
                    return row.Answer.Length > 0 ? row.Answer : "已停下";
            }
        }

        public DropShadowEffect FloatShadow()
        {
            return Ui.Shadow(p.Shadow, p.ShadowOpacity, 26, 8);
        }

        DropShadowEffect SoftShadow()
        {
            return Ui.Shadow(p.Shadow, p.ShadowOpacity * 0.55, 16, 5);
        }

        public Button DismissBadge(string tip)
        {
            Border surface = new Border();
            surface.Width = 20;
            surface.Height = 20;
            surface.CornerRadius = new CornerRadius(10);
            surface.Background = p.Badge;
            surface.Effect = Ui.Shadow(p.Shadow, p.Dark ? 0.45 : 0.18, 6, 2);
            surface.Child = Ui.Glyph(24, 7, Ui.Line(Ui.Cross, p.Text2, 3.6));
            Button b = Ui.Bare(surface);
            b.ToolTip = tip;
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.VerticalAlignment = VerticalAlignment.Top;
            b.Margin = new Thickness(-6, -6, 0, 0);
            b.Opacity = 0;
            return b;
        }

        Button ToolButton(string tip, UIElement glyph, Border pressedFill)
        {
            Border surface = new Border();
            surface.Width = ToolWidth;
            surface.Height = ToolHeight;
            surface.CornerRadius = new CornerRadius(ToolHeight / 2);
            Grid inner = new Grid();
            if (pressedFill != null) inner.Children.Add(pressedFill);
            inner.Children.Add(glyph);
            surface.Child = inner;
            Button b = Ui.Bare(surface);
            b.ToolTip = tip;
            b.Margin = new Thickness(0, 0, ToolGap, 0);
            Ui.Hover(b, surface, p.IslandHover, p.IslandHover, null);
            Ui.Pressable(b);
            return b;
        }

        UIElement QuietCard(string text, bool stale)
        {
            GlassBox card = new GlassBox(p, SessionCard.Radius, GlassFill, FloatShadow());
            card.Content.Padding = new Thickness(12, 11, 12, 11);
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement icon = stale ? Ui.StaleClock(p) : Ui.Status(Group.Done, p, true);
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 1, 0, 0);
            row.Children.Add(icon);
            // 过期原因可能很长（带着读失败的报错），换行显示。
            TextBlock label = Ui.Text(text, stale ? 12.5 : 13, p.Text, stale ? FontWeights.Normal : FontWeights.SemiBold);
            label.TextWrapping = TextWrapping.Wrap;
            label.TextTrimming = TextTrimming.None;
            label.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
            card.Content.Child = row;
            return card;
        }

        UIElement MorePill(int count)
        {
            GlassBox pill = new GlassBox(p, 12, GlassSoftFill, SoftShadow());
            Border surface = new Border();
            surface.CornerRadius = new CornerRadius(11);
            surface.Height = 24;
            surface.Padding = new Thickness(11, 0, 11, 0);
            surface.Child = Ui.Text("还有 " + count + " 个，打开完整窗口", 12, p.Text2, FontWeights.Normal);
            pill.Content.Child = surface;
            Button b = Ui.Bare(pill);
            b.HorizontalAlignment = HorizontalAlignment.Center;
            Ui.Hover(b, surface, p.IslandHover, p.IslandHover, null);
            Ui.Pressable(b);
            b.Click += delegate { host.ShowFull(); };
            return b;
        }

        void FillMenu(ContextMenu menu)
        {
            menu.Items.Clear();
            menu.Items.Add(Ui.MenuEntry("打开完整窗口", delegate { host.ShowFull(); }));
            if (window != null)
            {
                foreach (DockEdge edge in new[] { DockEdge.Top, DockEdge.Left, DockEdge.Right })
                {
                    DockEdge target = edge;
                    string name = edge == DockEdge.Top ? "顶边" : edge == DockEdge.Left ? "左边" : "右边";
                    menu.Items.Add(Ui.MenuEntry((dock == edge ? "离开屏幕" : "吸到屏幕") + name, delegate { window.ToggleDock(target); }));
                }
            }
            menu.Items.Add(Ui.MenuEntry("退出会话看板", delegate { host.Quit(); }));
        }

        /// <summary>
        /// 在工具条或卡片的任何地方按下去拖都能拖动浮窗，按钮上也行。按下时先交给下面的按钮（按下的反馈照常），
        /// 指针移动超过系统的拖动阈值才算拖动：浮窗抓住指针，按钮失去它，松手时不会触发点击。
        /// 用的是隧道事件，比按钮自己的事件先到。
        /// </summary>
        void WireDrag()
        {
            Point start = new Point();
            bool pressed = false;
            bool moving = false;
            PreviewMouseLeftButtonDown += (s, e) =>
            {
                pressed = true;
                moving = false;
                start = e.GetPosition(this);
            };
            PreviewMouseMove += (s, e) =>
            {
                if (!pressed || window == null) return;
                if (moving)
                {
                    window.DragUpdate();
                    e.Handled = true;
                    return;
                }
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    pressed = false;
                    return;
                }
                Vector moved = e.GetPosition(this) - start;
                if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                // 先记下抓住的位置再抓指针：抓指针时 WPF 会当场补发一次移动事件。
                DragStarted();
                window.DragBegin(moved);
                moving = true;
                CaptureMouse();
                e.Handled = true;
            };
            PreviewMouseLeftButtonUp += (s, e) =>
            {
                pressed = false;
                if (!moving) return;
                moving = false;
                ReleaseMouseCapture();
                window.DragEnd();
                DragEnded();
                e.Handled = true;
            };
            // 拖到一半被别的窗口抢走了指针（比如弹出了系统对话框）：就地松手。
            // 这个事件会冒泡：开始拖动时按钮失去指针也会传到这里，只认浮窗自己的。
            LostMouseCapture += (s, e) =>
            {
                if (!moving || e.OriginalSource != this) return;
                moving = false;
                pressed = false;
                window.DragEnd();
                DragEnded();
            };
        }
    }

    /// <summary>
    /// 浮窗：始终置顶的透明分层窗口，宽度固定，高度随内容变化，顶边位置不动。
    /// 背后有一个模糊层窗口（浮窗归它所有，所以总在它上面），两者一起移动。
    /// 拖动时窗口紧跟指针；松手时按指针的速度往前滑一段再停（甩出去），停的地方收进屏幕。
    /// 工具条停在屏幕顶边或左右边附近（包括甩到那里）就吸在那条边上，吸顶边时靠近中间就吸到正中。
    /// 吸着时沿着边拖动；往屏幕里拉先带着阻力跟一点，拉开一段或往里甩就离开那条边。
    /// </summary>
    sealed class IslandWindow : Window
    {
        /// <summary>松手（按甩出去的落点算）时工具条离屏幕顶边或左右边不到这么远（DIP）就吸上去。</summary>
        const double DockSnap = 28;
        /// <summary>吸着时往屏幕里拉这么远（DIP）就离开那条边。</summary>
        const double UndockPull = 30;
        /// <summary>吸在左右边上时，工具条上下离工作区边缘至少这么远（DIP）。</summary>
        const double SideInset = 8;
        /// <summary>吸着时往屏幕里拉的阻力：越拉越跟不上，这个值越小阻力越大（DIP）。</summary>
        const double PullGive = 100;
        /// <summary>吸边时离屏幕水平中线这么近（DIP）就吸到正中。</summary>
        const double CenterMagnet = 56;
        /// <summary>窗口左右各有这么宽（DIP）的透明边留给投影，可以伸出屏幕。</summary>
        const double Side = (IslandView.ViewWidth - IslandView.CardWidth) / 2;
        /// <summary>按松手前这么长时间（秒）里指针走的距离算速度；这段时间里没动就是放下，不是甩。</summary>
        const double VelocityWindow = 0.06;
        /// <summary>甩出去的速度上限（DIP/秒）。</summary>
        const double MaxThrow = 5000;

        struct Trace
        {
            public double Time;
            public Point At;
        }

        readonly IBoardHost host;
        readonly Spring glideX;
        readonly Spring glideY;
        readonly Spring catchUp;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        readonly List<Trace> trace = new List<Trace>();
        IslandView view;
        IGlassPlate plate;
        bool plateFailed;
        DockEdge dock;
        /// <summary>
        /// 浮窗本来停的纵坐标（物理像素）。卡片区展开、提醒落下时看得见的内容变高，下面出了工作区就往上挪；
        /// 变矮后回到这里。NaN 表示没挪过，就在现在的位置。
        /// </summary>
        double homeY = double.NaN;
        /// <summary>上次排版后看得见的内容下沿（DIP），变了就重新看浮窗出没出屏幕。</summary>
        double contentBottom;
        /// <summary>catchUp 收拢的方向：刚离开的那条边往屏幕里的方向。</summary>
        Vector catchDir = new Vector(0, 1);
        bool holdGlide;
        bool dragActive;
        Point dragWindow;
        Point dragCursor;
        /// <summary>窗口建好后先去的位置（物理像素）：上次的位置，或者主显示器顶边正中。</summary>
        Point start;
        const int WmDpiChanged = 0x02E0;

        public IslandWindow(IBoardHost host)
        {
            this.host = host;
            Title = "会话看板浮窗";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Width = IslandView.ViewWidth;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.Manual;

            // 第一次打开时吸在主屏幕顶边正中。上次停在顶边附近的（包括有吸边之前存下的位置）也吸上去，和拖到顶边松手是同一条规则。
            // 位置按物理像素和那块显示器的缩放比例算。窗口建好后先挪到 start，到了缩放比例不同的显示器上 WPF 会换比例重排；
            // 吸着边的再按所在显示器的工作区摆正。
            Settings s = host.Settings;
            Point saved = new Point(s.IslandX, s.IslandY);
            double sc = double.IsNaN(saved.X) || double.IsNaN(saved.Y) ? Native.PrimaryScale() : Native.ScaleAt(saved);
            bool placed = MainWindow.OnScreen(saved.X, saved.Y + IslandView.TopMargin * sc, Width * sc);
            Native.NativeRect work = placed ? Native.WorkAreaAt(CapsuleCenter(saved, sc)) : Native.PrimaryWorkArea();
            bool nearTop = placed && s.IslandDock == DockEdge.None
                && saved.Y >= work.Top - (IslandView.DockOffset + 1) * sc
                && saved.Y + IslandView.TopMargin * sc - work.Top < DockSnap * sc;
            dock = !placed || nearTop ? DockEdge.Top : s.IslandDock;
            start = placed ? saved : new Point(work.Left + (work.Right - work.Left - Width * sc) / 2, work.Top);
            Left = start.X / sc;
            Top = start.Y / sc;

            // 横竖两个方向各一个弹簧（物理像素），两个方向的速度不同也不会互相拖累。
            glideX = new Spring(0, 0.36, 0.84, 0.5, v => ApplyGlide());
            glideY = new Spring(0, 0.36, 0.84, 0.5, v => ApplyGlide());
            glideX.Settled += GlideSettled;
            glideY.Settled += GlideSettled;
            // 拉离边的那一刻工具条比指针落后一点（阻力），这段差距很快收拢，不跳。
            catchUp = new Spring(0, 0.2, 1.0, 0.5, v => { if (dragActive) DragUpdate(); });
            SourceInitialized += delegate
            {
                Native.MakeToolWindow(this);
                SpinLayers.Attach(this, Handle, host.Note);
                // 模糊层跟着浮窗窗口真实的位置和大小走。WPF 的 SizeChanged 在布局时就触发，
                // 那时窗口还是旧尺寸，跟着它会落后一步。
                HwndSource.FromHwnd(Handle).AddHook(FollowWindow);
                MoveNow(start.X, start.Y);
                // 吸边的位置按浮窗所在显示器的工作区算。
                if (dock != DockEdge.None) Dock(false);
            };
            // IsVisibleChanged 在 Show() 建窗口的中途就触发，这时窗口还没定下大小；
            // 此刻去显示模糊层（浮窗的所有者）会让系统把半成品的浮窗压成模糊层的尺寸。显示等这次 Show 做完，隐藏立刻跟上。
            IsVisibleChanged += delegate
            {
                if (IsVisible) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ShowPlate));
                else ShowPlate();
            };
            SizeChanged += delegate
            {
                SyncGlass();
                // 等这次排版和窗口改完大小再看下面有没有出屏幕。
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(FitOnScreen));
            };
            // 模糊层只在排版之后同步：动画改了玻璃块的位置或透明度时让这一帧排一次版，
            // 一帧里不管动了多少个弹簧，模糊层都只按排好的结果同步一次。
            LayoutUpdated += delegate
            {
                SyncGlass();
                // 打开、收起卡片区，落下、收回提醒都不改窗口大小（见 IslandView），看得见的内容变了也要看看下面出没出屏幕。
                double bottom = view != null ? view.ContentBottom : 0;
                if (bottom == contentBottom) return;
                contentBottom = bottom;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(FitOnScreen));
            };
            Frames.Changed += InvalidateArrange;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            Closed += delegate
            {
                Frames.Changed -= InvalidateArrange;
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            };
            ApplyTheme();
        }

        bool GlassOn
        {
            get { return plate != null && Theme.Transparency; }
        }

        IntPtr Handle
        {
            get { return new WindowInteropHelper(this).Handle; }
        }

        double Scale
        {
            get
            {
                PresentationSource source = PresentationSource.FromVisual(this);
                return source != null && source.CompositionTarget != null ? source.CompositionTarget.TransformToDevice.M11 : 1;
            }
        }

        IntPtr Follower
        {
            get { return plate != null && plate.Window.IsVisible ? plate.Handle : IntPtr.Zero; }
        }

        public void ApplyTheme()
        {
            if (Theme.Transparency && plate == null && !plateFailed)
            {
                string error;
                plate = GlassPlates.TryCreate(out error);
                if (plate == null)
                {
                    plateFailed = true;
                    host.Note("浮窗的背景模糊不可用，改用不透明玻璃：" + error);
                }
                else
                {
                    // 浮窗归模糊层所有，才能保证一直叠在它上面。设所有者只要求模糊层已有窗口句柄；
                    // 什么时候显示由 ShowPlate 跟着浮窗决定。
                    Owner = plate.Window;
                    HwndSource.FromHwnd(plate.Handle).AddHook(PlateDpi);
                }
            }
            IslandView previous = view;
            view = new IslandView(host, this, Theme.Current, GlassOn, previous);
            if (previous == null) view.SetDocked(dock, true);
            Content = view;
            view.Refresh();
            ShowPlate();
        }

        public void Refresh()
        {
            view.Refresh();
        }

        public void ResetAlerts()
        {
            view.ResetAlerts();
        }

        public void RememberPosition()
        {
            if (Handle == IntPtr.Zero) return;
            Point at = Native.WindowPosition(Handle);
            host.Settings.IslandDock = dock;
            host.Settings.IslandX = at.X;
            // 为了让卡片放得下临时往上挪的，记本来的位置。
            host.Settings.IslandY = double.IsNaN(homeY) ? at.Y : homeY;
            host.SaveSettings();
        }

        void ShowPlate()
        {
            if (plate == null) return;
            if (IsVisible && Theme.Transparency)
            {
                if (!plate.Window.IsVisible) plate.Window.Show();
                FollowPlate();
                SyncGlass();
            }
            else if (plate.Window.IsVisible)
            {
                plate.Window.Hide();
            }
        }

        IntPtr FollowWindow(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WmWindowPosChanged = 0x0047;
            if (msg == WmWindowPosChanged) FollowPlate();
            else if (msg == WmDpiChanged) Rescale(wParam, lParam);
            return IntPtr.Zero;
        }

        /// <summary>模糊层到了缩放比例不同的显示器上：不按系统建议的大小改，和浮窗保持一样的位置和大小。</summary>
        IntPtr PlateDpi(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmDpiChanged && Handle != IntPtr.Zero) Native.WriteRect(lParam, Native.WindowRect(Handle));
            return IntPtr.Zero;
        }

        /// <summary>
        /// 浮窗到了缩放比例不同的显示器上（或这块显示器改了缩放）。这个钩子比 WPF 先收到消息：WPF 接着按新的比例重排，
        /// 并把窗口放到 lParam 给的位置和大小。大小用系统建议的，位置在这里定：
        /// 拖着的时候，指针抓住的那一点留在指针下，同时窗口中心要在新显示器上，否则大半个窗口又回到旧显示器，比例会来回跳；
        /// 滑动中的左上角不动，照常滑向目标，目标已按那块屏的比例算好；
        /// 停着的胶囊中心不动（吸在顶边正中的还在正中），等 WPF 重排完再按新的比例吸边或收进屏幕。
        /// </summary>
        void Rescale(IntPtr wParam, IntPtr lParam)
        {
            double old = Scale;
            double now = (wParam.ToInt64() & 0xFFFF) / 96.0;
            if (now <= 0 || Math.Abs(now - old) < 0.001) return;
            Native.NativeRect suggested = Native.ReadRect(lParam);
            int w = suggested.Right - suggested.Left;
            int h = suggested.Bottom - suggested.Top;
            Point at = Native.WindowPosition(Handle);
            if (dragActive)
            {
                Point cursor = Native.CursorPosition();
                at = cursor - (cursor - at) / old * now;
                Native.NativeRect screen = Native.MonitorArea(Handle);
                at.X = Math.Max(screen.Left - w / 2.0 + 1, Math.Min(screen.Right - w / 2.0 - 1, at.X));
                at.Y = Math.Max(screen.Top - h / 2.0 + 1, Math.Min(screen.Bottom - h / 2.0 - 1, at.Y));
                at = Regrab(at, cursor - dragCursor, now);
            }
            else if (!glideX.IsRunning && !glideY.IsRunning)
            {
                at += CapsuleCenter(new Point(), old) - CapsuleCenter(new Point(), now);
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Settle));
            }
            int x = (int)Math.Round(at.X);
            int y = (int)Math.Round(at.Y);
            Native.WriteRect(lParam, new Native.NativeRect { Left = x, Top = y, Right = x + w, Bottom = y + h });
        }

        /// <summary>拖着换了缩放比例，窗口要到 at：倒推拖动的起点，之后照常跟着指针。吸着边的贴回新显示器的边上。返回窗口该在的位置。</summary>
        Point Regrab(Point at, Vector moved, double s)
        {
            if (dock == DockEdge.None)
            {
                dragWindow = at - moved - catchDir * catchUp.Value;
                return at;
            }
            Point spot = DockSpot(dock, Native.WorkArea(Handle), at, s);
            dragWindow = dock == DockEdge.Top ? new Point(at.X - moved.X, spot.Y) : new Point(spot.X, at.Y - moved.Y);
            return DragPlace(moved, s);
        }

        /// <summary>换了缩放比例、WPF 按新比例重排完以后：吸着的摆回边上，没吸的收进屏幕。</summary>
        void Settle()
        {
            if (Handle == IntPtr.Zero || dragActive || glideX.IsRunning || glideY.IsRunning) return;
            if (dock != DockEdge.None)
            {
                Dock(false);
                return;
            }
            double s = Scale;
            Native.NativeRect work = Native.WorkArea(Handle);
            Point at = Native.WindowPosition(Handle);
            if (!double.IsNaN(homeY)) at.Y = homeY;
            Point free = Lifted(Keep(at, work, s), work, s);
            MoveTo(free.X, free.Y, false);
        }

        void FollowPlate()
        {
            if (plate == null || !plate.Window.IsVisible || Handle == IntPtr.Zero) return;
            Native.MatchBounds(plate.Handle, Handle);
        }

        void SyncGlass()
        {
            if (!GlassOn || !IsVisible || view == null) return;
            PresentationSource source = PresentationSource.FromVisual(this);
            if (source == null || source.CompositionTarget == null) return;
            plate.Update(view.GlassShapes(this), source.CompositionTarget.TransformToDevice.M11);
        }

        // ───────────────────────── 移动与吸边 ─────────────────────────

        void MoveNow(double x, double y)
        {
            Native.MoveTogether(Handle, Follower, (int)Math.Round(x), (int)Math.Round(y));
        }

        void MoveTo(double x, double y, bool animate)
        {
            if (!animate || Spring.Instant || Theme.ReducedMotion)
            {
                HaltGlide();
                MoveNow(x, y);
                RememberPosition();
                return;
            }
            // 正在滑的话保留现在的速度改道过去。
            GlideTo(x, y, new Vector(glideX.Velocity, glideY.Velocity));
        }

        /// <summary>从窗口现在的位置滑到 (x, y)，初速度 velocity 是物理像素/秒。</summary>
        void GlideTo(double x, double y, Vector velocity)
        {
            Point from = Native.WindowPosition(Handle);
            // 两个弹簧都设好再动窗口，否则先设的那个会带着另一个方向的旧值把窗口挪过去。
            holdGlide = true;
            glideX.Throw(from.X, x, velocity.X);
            glideY.Throw(from.Y, y, velocity.Y);
            holdGlide = false;
            if (glideX.IsRunning || glideY.IsRunning) return;
            MoveNow(x, y);
            RememberPosition();
        }

        void HaltGlide()
        {
            glideX.Halt();
            glideY.Halt();
        }

        void ApplyGlide()
        {
            // 弹簧建的时候就回调一次，那时另一个还没建好。
            if (holdGlide || glideX == null || glideY == null || Handle == IntPtr.Zero) return;
            MoveNow(glideX.Value, glideY.Value);
        }

        void GlideSettled()
        {
            if (holdGlide || glideX.IsRunning || glideY.IsRunning) return;
            RememberPosition();
        }

        /// <summary>窗口在 at 时胶囊中心的屏幕坐标：按它找所在的显示器。</summary>
        Point CapsuleCenter(Point at, double s)
        {
            return new Point(at.X + Width * s / 2, at.Y + (IslandView.TopMargin + IslandView.CapsuleHeight / 2) * s);
        }

        /// <summary>
        /// 窗口在 at（按现在的比例 s 算）时胶囊所在显示器的工作区，scale 是那块屏的缩放比例。
        /// 还在窗口现在这块屏上就用窗口自己的比例：WPF 换比例的那一刻，以它为准。
        /// </summary>
        Native.NativeRect ScreenAt(Point at, double s, out double scale)
        {
            Point center = CapsuleCenter(at, s);
            scale = Native.MonitorAt(center) == Native.MonitorOf(Handle) ? s : Native.ScaleAt(center);
            return Native.WorkAreaAt(center);
        }

        /// <summary>
        /// 吸在 work 这块工作区的 edge 边上时窗口的位置（物理像素）。at 是想去的位置：
        /// 吸顶边时取它的横坐标，靠近中间时对齐正中，左右不出屏幕；吸左右边时取它的纵坐标，工具条上下不出工作区。
        /// </summary>
        Point DockSpot(DockEdge edge, Native.NativeRect work, Point at, double s)
        {
            double w = Width * s;
            if (edge == DockEdge.Top)
            {
                double x = at.X;
                double center = work.Left + (work.Right - work.Left - w) / 2;
                if (Math.Abs(x - center) < CenterMagnet * s) x = center;
                x = Math.Max(work.Left - Side * s, Math.Min(work.Right - w + Side * s, x));
                return new Point(x, work.Top - IslandView.DockOffset * s);
            }
            double left = edge == DockEdge.Left
                ? work.Left - (Side + IslandView.DockHide) * s
                : work.Right - (Side + IslandView.CardWidth - IslandView.DockHide) * s;
            double tall = Math.Max(IslandView.CapsuleHeight, view.SideCompactHeight);
            double top = at.Y + IslandView.TopMargin * s;
            top = Math.Max(work.Top + SideInset * s, Math.Min(work.Bottom - (tall + SideInset) * s, top));
            return new Point(left, top - IslandView.TopMargin * s);
        }

        /// <summary>
        /// 窗口落在 land 时（不吸边的样子）该吸到哪条边：工具条离顶边、左边或右边不到 DockSnap 的，取最近的一条。
        /// 边外面紧挨着另一块显示器的不吸。work 是工具条所在显示器的工作区，ts 是那块屏的缩放比例。
        /// </summary>
        DockEdge SnapEdge(Point land, double s, out Native.NativeRect work, out double ts)
        {
            Point center = CapsuleCenter(land, s);
            work = ScreenAt(land, s, out ts);
            double half = view.ToolbarWidth / 2 * s;
            double snap = DockSnap * ts;
            DockEdge best = DockEdge.None;
            double nearest = double.MaxValue;
            foreach (DockEdge edge in new[] { DockEdge.Top, DockEdge.Left, DockEdge.Right })
            {
                double gap = edge == DockEdge.Top ? land.Y + IslandView.TopMargin * s - work.Top
                    : edge == DockEdge.Left ? center.X - half - work.Left
                    : work.Right - (center.X + half);
                if (gap >= snap || gap >= nearest) continue;
                if (Native.BordersOtherScreen(work, edge, edge == DockEdge.Top ? center.X : center.Y)) continue;
                best = edge;
                nearest = gap;
            }
            return best;
        }

        /// <summary>不吸边时把窗口收进工作区：卡片那一列左右不出屏幕，工具条不出底边，离顶边比吸边范围再远 10 DIP，下次打开不会吸回去。</summary>
        Point Keep(Point at, Native.NativeRect work, double s)
        {
            double w = Width * s;
            double x = Math.Max(work.Left - Side * s, Math.Min(work.Right - w + Side * s, at.X));
            double top = work.Top + (DockSnap + 10 - IslandView.TopMargin) * s;
            double bottom = work.Bottom - (IslandView.TopMargin + IslandView.CapsuleHeight + 8) * s;
            return new Point(x, Math.Max(top, Math.Min(bottom, at.Y)));
        }

        /// <summary>
        /// 窗口要去 at（物理像素）：看得见的内容下沿出了工作区就往上挪，最多挪到不吸边时的顶边范围外（吸左右边时到工作区上沿）。
        /// 挪了就记下 at 的纵坐标，内容变矮后回去。吸顶边时不挪：窗口就在最上面。
        /// </summary>
        Point Lifted(Point at, Native.NativeRect work, double s)
        {
            homeY = double.NaN;
            if (dock == DockEdge.Top) return at;
            double lowest = work.Bottom - (view.ContentBottom + SideInset) * s;
            double highest = work.Top + ((dock == DockEdge.None ? DockSnap + 10 : SideInset) - IslandView.TopMargin) * s;
            double y = Math.Max(highest, Math.Min(at.Y, lowest));
            if (y < at.Y) homeY = at.Y;
            return new Point(at.X, y);
        }

        /// <summary>浮窗变高或变矮后：下面出了工作区就往上挪，变矮了就回到本来的位置。正在滑的按滑到的地方算。</summary>
        void FitOnScreen()
        {
            if (Handle == IntPtr.Zero || dragActive || view == null || !IsVisible) return;
            bool gliding = glideX.IsRunning || glideY.IsRunning;
            Point target = gliding ? new Point(glideX.Target, glideY.Target) : Native.WindowPosition(Handle);
            Point want = new Point(target.X, double.IsNaN(homeY) ? target.Y : homeY);
            double ts;
            Native.NativeRect work = ScreenAt(want, Scale, out ts);
            Point fit = Lifted(want, work, ts);
            if (Math.Abs(fit.Y - target.Y) < 1) return;
            MoveTo(fit.X, fit.Y, true);
        }

        /// <summary>从吸着的边往屏幕里的方向。</summary>
        static Vector Inward(DockEdge edge)
        {
            switch (edge)
            {
                case DockEdge.Top: return new Vector(0, 1);
                case DockEdge.Left: return new Vector(1, 0);
                case DockEdge.Right: return new Vector(-1, 0);
                default: return new Vector();
            }
        }

        /// <summary>
        /// 换吸边状态。工具条在窗口里的位置跟着变，返回窗口要挪多少（DIP）才能让工具条看起来不动；调用方乘上比例去挪。
        /// </summary>
        Vector ChangeDock(DockEdge edge)
        {
            Vector before = view.CapsuleCenter(dock);
            dock = edge;
            view.SetDocked(edge, false);
            return before - view.CapsuleCenter(edge);
        }

        /// <summary>按所在显示器的工作区把窗口放到吸着的边上。</summary>
        void Dock(bool animate)
        {
            if (Handle == IntPtr.Zero || dock == DockEdge.None) return;
            double s = Scale;
            Native.NativeRect work = Native.WorkArea(Handle);
            Point at = Native.WindowPosition(Handle);
            if (!double.IsNaN(homeY)) at.Y = homeY;
            Point spot = Lifted(DockSpot(dock, work, at, s), work, s);
            MoveTo(spot.X, spot.Y, animate);
        }

        /// <summary>
        /// 右键菜单：吸到 edge 边上，已经吸在那里就离开。工具条在窗口里换了位置，窗口先挪同样多，工具条看起来不动，再滑过去。
        /// </summary>
        public void ToggleDock(DockEdge edge)
        {
            double s = Scale;
            Point pos = Native.WindowPosition(Handle);
            Native.NativeRect work = Native.WorkArea(Handle);
            pos += ChangeDock(dock == edge ? DockEdge.None : edge) * s;
            MoveNow(pos.X, pos.Y);
            if (dock != DockEdge.None)
            {
                Dock(true);
                return;
            }
            Point free = Lifted(Keep(pos, work, s), work, s);
            MoveTo(free.X, free.Y, true);
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate { Dock(false); }));
        }

        /// <summary>
        /// 开始拖动。moved 是按下之后指针已经移动的距离（DIP），这段距离也算进去。
        /// 正在滑的窗口就在当前位置被抓住。
        /// </summary>
        public void DragBegin(Vector moved)
        {
            HaltGlide();
            double s = Scale;
            Point cursor = Native.CursorPosition();
            dragCursor = new Point(cursor.X - moved.X * s, cursor.Y - moved.Y * s);
            dragWindow = Native.WindowPosition(Handle);
            trace.Clear();
            catchUp.Snap(0);
            dragActive = true;
            // 拖到哪里，哪里就是本来的位置。
            homeY = double.NaN;
            DragUpdate();
        }

        /// <summary>窗口跟着指针走；吸着时往屏幕里拉开一段就离开那条边。</summary>
        public void DragUpdate()
        {
            if (!dragActive) return;
            Point cursor = Native.CursorPosition();
            Record(cursor);
            double s = Scale;
            Vector moved = cursor - dragCursor;
            Point at = DragPlace(moved, s);
            if (dock != DockEdge.None && moved * Inward(dock) > UndockPull * s)
            {
                // 拉离边：工具条在窗口里换了位置，窗口跟着挪，工具条不动；
                // 它因为阻力落后于指针的那段距离交给 catchUp 收拢（catchUp 每一帧再调这里）。
                Vector inward = Inward(dock);
                Vector shift = ChangeDock(DockEdge.None) * s;
                dragWindow += shift;
                catchDir = inward;
                catchUp.Snap((at + shift - (dragWindow + moved)) * inward);
                catchUp.To(0);
                return;
            }
            MoveNow(at.X, at.Y);
        }

        /// <summary>拖了 moved（物理像素）时窗口的位置：没吸边时跟着指针；吸着时沿边照常跟，往屏幕里拉带阻力。</summary>
        Point DragPlace(Vector moved, double s)
        {
            if (dock == DockEdge.None) return dragWindow + moved + catchDir * catchUp.Value;
            Vector inward = Inward(dock);
            double pull = moved * inward;
            return dragWindow + (moved - inward * pull) + inward * Rubber(pull, PullGive * s);
        }

        /// <summary>
        /// 松手：按松手前的速度算出甩到哪里（落点），再带着这个速度滑过去。
        /// 落点在顶边或左右边附近就吸上去；吸着时往屏幕里拉开或甩够远就离开那条边，否则弹回去。
        /// </summary>
        public void DragEnd()
        {
            dragActive = false;
            catchUp.Snap(0);
            if (Handle == IntPtr.Zero) return;
            double s = Scale;
            Vector v = ReleaseVelocity(s);
            Vector toss = new Vector(Project(v.X), Project(v.Y));
            Point pos = Native.WindowPosition(Handle);
            if (dock != DockEdge.None)
            {
                // 按指针拉了多远算，不按带阻力的窗口。
                Vector inward = Inward(dock);
                Vector moved = Native.CursorPosition() - dragCursor + toss;
                double pull = moved * inward;
                if (pull <= UndockPull * s)
                {
                    Native.NativeRect edgeWork = Native.WorkArea(Handle);
                    Point spot = Lifted(DockSpot(dock, edgeWork, dragWindow + (moved - inward * pull), s), edgeWork, s);
                    GlideTo(spot.X, spot.Y, v - inward * (v * inward));
                    return;
                }
                Vector shift = ChangeDock(DockEdge.None) * s;
                pos += shift;
                MoveNow(pos.X, pos.Y);
                Point free = dragWindow + shift + moved;
                double fs;
                Native.NativeRect freeWork = ScreenAt(free, s, out fs);
                free = Lifted(Keep(free, freeWork, fs), freeWork, fs);
                GlideTo(free.X, free.Y, v);
                return;
            }
            // 落点的位置、吸边和收进屏幕都按落点那块屏的缩放比例算：滑过去的路上换了比例，窗口照样停在算好的地方。
            Point land = pos + toss;
            Native.NativeRect work;
            double ts;
            DockEdge edge = SnapEdge(land, s, out work, out ts);
            if (edge != DockEdge.None)
            {
                Vector shift = ChangeDock(edge);
                pos += shift * s;
                MoveNow(pos.X, pos.Y);
                Point spot = Lifted(DockSpot(edge, work, land + shift * s, ts), work, ts);
                GlideTo(spot.X, spot.Y, v);
                return;
            }
            land = Lifted(Keep(land, work, ts), work, ts);
            GlideTo(land.X, land.Y, v);
        }

        /// <summary>记下指针位置和时间，只留最近 VelocityWindow 秒的，外加最后一个。</summary>
        void Record(Point cursor)
        {
            double now = clock.Elapsed.TotalSeconds;
            trace.Add(new Trace { Time = now, At = cursor });
            int old = 0;
            while (old < trace.Count - 1 && now - trace[old].Time > VelocityWindow) old++;
            if (old > 0) trace.RemoveRange(0, old);
        }

        /// <summary>松手时指针的速度（物理像素/秒）。松手前停住了就是 0。</summary>
        Vector ReleaseVelocity(double s)
        {
            Record(Native.CursorPosition());
            Trace first = trace[0];
            Trace last = trace[trace.Count - 1];
            double span = last.Time - first.Time;
            if (span < 0.01) return new Vector();
            Vector v = (last.At - first.At) / span;
            double max = MaxThrow * s;
            if (v.Length > max) v *= max / v.Length;
            return v;
        }

        /// <summary>按初速度（每秒）滑下去、每毫秒保留 0.99 的速度，最后滑出多远。和 iOS 滚动减速是同一个公式。</summary>
        static double Project(double velocity)
        {
            const double rate = 0.99;
            return velocity / 1000 * rate / (1 - rate);
        }

        /// <summary>越界 overshoot 时实际跟上的距离：越往外越跟不上，但不会突然停住。dimension 越小阻力越大。</summary>
        static double Rubber(double overshoot, double dimension)
        {
            const double c = 0.55;
            return overshoot * dimension * c / (dimension + c * Math.Abs(overshoot));
        }
    }
}

