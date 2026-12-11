using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace SessionBoard
{
    /// <summary>完整窗口的内容：标题栏、分组列表、空状态。离屏渲染时不挂在窗口上。</summary>
    sealed class FullView : Grid
    {
        const string SmilePath = "M12 3.5a8.5 8.5 0 1 0 0 17 8.5 8.5 0 0 0 0-17zM8.5 13.5c.9 1.3 2.1 2 3.5 2s2.6-.7 3.5-2M9.25 9.75h.01M14.75 9.75h.01";

        readonly IBoardHost host;
        readonly Window window;
        readonly Palette p;
        readonly StackPanel list;
        readonly ScrollViewer scroller;
        readonly Grid emptyHost;

        Border segThumb;
        Spring segX;
        Spring segW;
        Button segAll;
        Button segStar;
        TextBlock segAllText;
        TextBlock segStarText;
        Border pinFill;
        Grid pinGlyphHost;
        string signature;

        public FullView(IBoardHost host, Window window, Palette palette)
        {
            this.host = host;
            this.window = window;
            p = palette;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextElement.SetFontFamily(this, Ui.Font);
            TextElement.SetFontSize(this, 13);
            TextElement.SetForeground(this, p.Text);

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Children.Add(BuildHeader());

            Grid main = new Grid();
            SetRow(main, 1);
            scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroller.Focusable = false;
            list = new StackPanel();
            list.Margin = new Thickness(14, 6, 12, 16);
            scroller.Content = list;
            main.Children.Add(scroller);
            main.Children.Add(new OverlayScrollBar(scroller, p));
            emptyHost = new Grid();
            emptyHost.Visibility = Visibility.Collapsed;
            main.Children.Add(emptyHost);
            Children.Add(main);
        }

        bool StarredView
        {
            get { return host.Settings.View == "starred"; }
        }

        // ───────────────────────── 标题栏 ─────────────────────────

        UIElement BuildHeader()
        {
            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement spark = Ui.Spark(p.Clay, 17, 2.3);
            spark.Margin = new Thickness(14, 0, 10, 0);
            header.Children.Add(spark);

            UIElement seg = BuildSegmented();
            SetColumn(seg, 1);
            header.Children.Add(seg);

            StackPanel tools = new StackPanel();
            tools.Orientation = Orientation.Horizontal;
            tools.VerticalAlignment = VerticalAlignment.Center;
            tools.Margin = new Thickness(0, 0, 10, 0);
            SetColumn(tools, 3);

            Brush toolInk = p.Text2;
            Button floater = ToolButton("收起为浮窗", Ui.Glyph(24, 16,
                Ui.Line(Ui.RoundRect(3.5, 5, 17, 14, 3.5), toolInk, 1.7),
                Ui.Fill(Ui.RoundRect(11.5, 12, 6.5, 4.5, 1.6), toolInk)), null);
            floater.Click += delegate { host.ShowIsland(); };
            tools.Children.Add(floater);

            pinFill = new Border();
            pinFill.CornerRadius = new CornerRadius(9);
            pinFill.Background = p.SegTrack;
            pinGlyphHost = new Grid();
            Button pin = ToolButton("置顶", pinGlyphHost, pinFill);
            pin.Margin = new Thickness(2, 0, 0, 0);
            pin.Click += delegate { TogglePin(); };
            tools.Children.Add(pin);
            UpdatePin();
            header.Children.Add(tools);

            StackPanel caption = new StackPanel();
            caption.Orientation = Orientation.Horizontal;
            SetColumn(caption, 4);
            Button minimize = CaptionButton("M0 5.5h10", "最小化", false);
            minimize.Click += delegate { if (window != null) window.WindowState = WindowState.Minimized; };
            caption.Children.Add(minimize);
            Button close = CaptionButton("M0.5 0.5l9 9M9.5 0.5l-9 9", "收起为浮窗", true);
            close.Click += delegate { host.ShowIsland(); };
            caption.Children.Add(close);
            header.Children.Add(caption);
            return header;
        }

        Button ToolButton(string tip, UIElement glyph, Border pressedFill)
        {
            Border surface = new Border();
            surface.Width = 30;
            surface.Height = 30;
            surface.CornerRadius = new CornerRadius(9);
            Grid inner = new Grid();
            if (pressedFill != null) inner.Children.Add(pressedFill);
            inner.Children.Add(glyph);
            surface.Child = inner;
            Button b = Ui.Bare(surface);
            b.ToolTip = tip;
            Ui.Hover(b, surface, p.RowHover, p.RowPress, null);
            Ui.Pressable(b);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            return b;
        }

        void TogglePin()
        {
            host.Settings.Pinned = !host.Settings.Pinned;
            host.SaveSettings();
            if (window != null) window.Topmost = host.Settings.Pinned;
            UpdatePin();
        }

        void UpdatePin()
        {
            bool on = host.Settings.Pinned;
            pinFill.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            Brush ink = on ? p.Text : p.Text2;
            pinGlyphHost.Children.Clear();
            pinGlyphHost.Children.Add(Ui.Glyph(24, 16,
                Ui.Line("M9.5 3.5h5l-.8 5 3.3 3.2v1.8H7v-1.8l3.3-3.2z", ink, 1.7),
                Ui.Line("M12 13.5V20", ink, 1.7)));
        }

        Button CaptionButton(string data, string tip, bool isClose)
        {
            SolidColorBrush ink = new SolidColorBrush(((SolidColorBrush)p.Text2).Color);
            System.Windows.Shapes.Path path = Ui.Line(data, ink, 1);
            path.StrokeStartLineCap = PenLineCap.Flat;
            path.StrokeEndLineCap = PenLineCap.Flat;
            Border surface = new Border();
            surface.Width = isClose ? 46 : 44;
            surface.Child = Ui.Glyph(10, 10, path);
            Button b = Ui.Bare(surface);
            b.Cursor = Cursors.Arrow;
            b.ToolTip = tip;
            if (isClose)
            {
                Ui.Hover(b, surface, p.CloseHover, Theme.Rgba(p.CloseHover.R, p.CloseHover.G, p.CloseHover.B, 0.8), null);
                Color rest = ink.Color;
                b.MouseEnter += delegate { Ui.FadeColor(ink, Colors.White, 120); };
                b.MouseLeave += delegate { Ui.FadeColor(ink, rest, 160); };
            }
            else
            {
                Ui.Hover(b, surface, p.RowHover, p.RowPress, null);
            }
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            return b;
        }

        UIElement BuildSegmented()
        {
            Border track = new Border();
            track.CornerRadius = new CornerRadius(10);
            track.Background = p.SegTrack;
            track.BorderBrush = p.Rim;
            track.BorderThickness = new Thickness(1);
            track.Padding = new Thickness(1);
            track.VerticalAlignment = VerticalAlignment.Center;

            Grid inner = new Grid();
            segThumb = new Border();
            segThumb.CornerRadius = new CornerRadius(8);
            segThumb.Background = p.SegThumb;
            segThumb.HorizontalAlignment = HorizontalAlignment.Left;
            segThumb.Effect = Ui.Shadow(p.SegThumbShadow, p.Dark ? 0.35 : 0.14, 4, 1);
            TranslateTransform shift = new TranslateTransform();
            segThumb.RenderTransform = shift;
            segX = new Spring(0, 0.32, 1.0, 0.05, v => shift.X = v);
            segW = new Spring(50, 0.32, 1.0, 0.05, v => segThumb.Width = v);
            inner.Children.Add(segThumb);

            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            segAll = SegButton("全部", out segAllText);
            segAll.Click += delegate { SetView("all"); };
            segStar = SegButton("关注", out segStarText);
            segStar.Click += delegate { SetView("starred"); };
            row.Children.Add(segAll);
            row.Children.Add(segStar);
            inner.Children.Add(row);
            track.Child = inner;

            StyleSegments();
            track.Loaded += delegate { PlaceThumb(false); };
            return track;
        }

        Button SegButton(string label, out TextBlock text)
        {
            text = Ui.Text(label, 12.5, p.Text2, FontWeights.Normal);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            Border surface = new Border();
            surface.Height = 24;
            surface.MinWidth = 50;
            surface.Padding = new Thickness(12, 0, 12, 0);
            surface.Background = Brushes.Transparent;
            surface.Child = text;
            Button b = Ui.Bare(surface);
            Ui.Pressable(b);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            return b;
        }

        void StyleSegments()
        {
            bool starred = StarredView;
            segAllText.Foreground = starred ? p.Text2 : p.Text;
            segAllText.FontWeight = starred ? FontWeights.Normal : FontWeights.SemiBold;
            segStarText.Foreground = starred ? p.Text : p.Text2;
            segStarText.FontWeight = starred ? FontWeights.SemiBold : FontWeights.Normal;
        }

        void PlaceThumb(bool animate)
        {
            bool starred = StarredView;
            double x = starred ? segAll.ActualWidth : 0;
            double w = starred ? segStar.ActualWidth : segAll.ActualWidth;
            if (w <= 0) return;
            if (animate)
            {
                segX.To(x);
                segW.To(w);
            }
            else
            {
                segX.Snap(x);
                segW.Snap(w);
            }
        }

        void SetView(string view)
        {
            if (host.Settings.View == view) return;
            host.Settings.View = view;
            host.SaveSettings();
            StyleSegments();
            // 字重变化会改变按钮宽度，等这一轮布局完成后再移动滑块。
            Dispatcher.BeginInvoke(new Action(delegate { PlaceThumb(true); }), DispatcherPriority.Loaded);
            scroller.ScrollToVerticalOffset(0);
            Refresh();
        }

        // ───────────────────────── 列表 ─────────────────────────

        public void Refresh()
        {
            long now = Clock.Now();
            Snapshot snap = host.Store.Snapshot;
            bool starred = StarredView;
            BoardView view = BoardView.Build(snap, starred, now);
            bool stale = host.Store.IsStale(now);
            string next = Signature(snap, view, starred, stale, now);
            if (next == signature) return;
            signature = next;
            Rebuild(snap, view, starred, stale, now);
        }

        static string Signature(Snapshot snap, BoardView view, bool starred, bool stale, long now)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(snap.Exists).Append('|').Append(snap.Rows.Count).Append('|').Append(starred).Append('|');
            sb.Append(stale ? snap.StaleReason(now) : "fresh").Append('\n');
            foreach (List<Row> rows in new[] { view.Waiting, view.Failed, view.Done, view.Running, view.Stopped })
            {
                foreach (Row r in rows)
                {
                    sb.Append(r.Id).Append('|').Append((int)r.Group).Append('|').Append(r.Title).Append('|')
                      .Append(r.Project).Append('|').Append(r.Starred).Append('|').Append(TimeText.Ago(r.LastActivityAt, now)).Append('\n');
                }
                sb.Append("--\n");
            }
            return sb.ToString();
        }

        void Rebuild(Snapshot snap, BoardView view, bool starred, bool stale, long now)
        {
            list.Children.Clear();
            emptyHost.Children.Clear();
            emptyHost.Visibility = Visibility.Collapsed;

            if (!snap.Exists || snap.Rows.Count == 0)
            {
                ShowEmpty(true, "还没有会话数据", "打开任意一个 Claude 桌面会话，这里就会列出所有项目的会话");
                return;
            }

            if (stale) list.Children.Add(StaleBanner(snap.StaleReason(now)));

            AddSection("等你处理", view.Waiting, Group.Waiting, now);
            AddSection("出错", view.Failed, Group.Failed, now);
            AddSection("完成未读", view.Done, Group.Done, now);
            AddSection("运行中", view.Running, Group.Running, now);
            if (view.Stopped.Count > 0) list.Children.Add(StoppedSection(view.Stopped, starred, now));

            if (view.Visible == 0)
            {
                if (starred) ShowEmpty(false, "还没有关注的会话", "在「全部」里点会话右端的星标");
                else ShowEmpty(false, "24 小时内没有会话活动", null);
            }

            if (list.Children.Count > 0)
            {
                FrameworkElement last = (FrameworkElement)list.Children[list.Children.Count - 1];
                last.Margin = new Thickness(0);
            }
        }

        void ShowEmpty(bool withFigure, string title, string body)
        {
            StackPanel panel = new StackPanel();
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.VerticalAlignment = VerticalAlignment.Center;
            panel.Margin = new Thickness(14, 0, 28, 70);

            if (withFigure)
            {
                Border figure = Ui.Card(p, 60);
                figure.Width = 120;
                figure.Height = 120;
                figure.Margin = new Thickness(0, 0, 0, 24);
                figure.HorizontalAlignment = HorizontalAlignment.Center;
                figure.Child = Ui.Glyph(24, 44, Ui.Line(SmilePath, p.Clay, 1.5));
                panel.Children.Add(figure);
            }

            TextBlock heading = Ui.Text(title, 17, p.Text, FontWeights.SemiBold);
            heading.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(heading);

            if (body != null)
            {
                TextBlock text = Ui.Text(body, 13, p.Text2, FontWeights.Normal);
                text.TextWrapping = TextWrapping.Wrap;
                text.TextTrimming = TextTrimming.None;
                text.TextAlignment = TextAlignment.Center;
                text.MaxWidth = 250;
                text.LineHeight = 20;
                text.Margin = new Thickness(0, 10, 0, 0);
                text.HorizontalAlignment = HorizontalAlignment.Center;
                panel.Children.Add(text);
            }

            emptyHost.Children.Add(panel);
            emptyHost.Visibility = Visibility.Visible;
        }

        UIElement StaleBanner(string reason)
        {
            Border card = Ui.Card(p, 14);
            card.Padding = new Thickness(11, 9, 11, 9);
            card.Margin = new Thickness(0, 0, 0, 18);
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Ui.StaleClock(p));
            TextBlock text = Ui.Text(reason, 12.5, p.Text2, FontWeights.Normal);
            text.TextWrapping = TextWrapping.Wrap;
            text.TextTrimming = TextTrimming.None;
            text.Margin = new Thickness(10, 0, 0, 0);
            SetColumn(text, 1);
            row.Children.Add(text);
            card.Child = row;
            return card;
        }

        UIElement SectionHeader(string label, int count)
        {
            StackPanel head = new StackPanel();
            head.Orientation = Orientation.Horizontal;
            head.Margin = new Thickness(8, 0, 8, 6);
            head.Children.Add(Ui.Text(label, 12.5, p.Text2, FontWeights.SemiBold));
            TextBlock n = Ui.Numeric(count.ToString(), 12.5, p.Text3);
            n.Margin = new Thickness(6, 0, 0, 0);
            head.Children.Add(n);
            return head;
        }

        void AddSection(string label, List<Row> rows, Group group, long now)
        {
            if (rows.Count == 0) return;
            StackPanel section = new StackPanel();
            section.Margin = new Thickness(0, 0, 0, 18);
            section.Children.Add(SectionHeader(label, rows.Count));
            Border card = Ui.Card(p, 14);
            card.Padding = new Thickness(3);
            StackPanel stack = new StackPanel();
            for (int i = 0; i < rows.Count; i++)
            {
                stack.Children.Add(MainRow(rows[i], group, i < rows.Count - 1, now));
            }
            card.Child = stack;
            section.Children.Add(card);
            list.Children.Add(section);
        }

        UIElement MainRow(Row row, Group group, bool separator, long now)
        {
            Grid root = new Grid();
            root.Height = 50;
            Border surface = new Border();
            surface.CornerRadius = new CornerRadius(10);
            root.Children.Add(surface);

            Grid content = new Grid();
            content.Margin = new Thickness(10, 0, 12, 0);
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.Children.Add(Ui.Status(group, p, false));

            StackPanel texts = new StackPanel();
            texts.VerticalAlignment = VerticalAlignment.Center;
            SetColumn(texts, 2);
            TrailPanel titleLine = new TrailPanel();
            titleLine.Gap = 5;
            titleLine.Children.Add(Ui.Text(row.Title, 14, p.Text, group == Group.Waiting ? FontWeights.SemiBold : FontWeights.Medium));
            if (row.Starred) titleLine.Children.Add(Ui.SmallStar(p.Star));
            texts.Children.Add(titleLine);
            string meta = group == Group.Waiting ? row.Project + " · " + TimeText.Waited(row.LastActivityAt, now) : row.Project;
            TextBlock metaText = Ui.Text(meta, 12, p.Text2, FontWeights.Normal);
            metaText.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(metaText);
            content.Children.Add(texts);

            TextBlock time = group == Group.Failed || group == Group.Done
                ? Ui.Numeric(TimeText.Ago(row.LastActivityAt, now), 12, p.Text3) : null;
            Button star = StarButton(row);
            content.Children.Add(RowEnd(time, star));
            root.Children.Add(content);
            if (separator) root.Children.Add(Separator());
            return Clickable(root, surface, row, time, star);
        }

        /// <summary>行的右端：平时是时间（有的话），指针移到行上时换成关注按钮。</summary>
        static Grid RowEnd(TextBlock time, Button star)
        {
            Grid end = new Grid();
            end.Margin = new Thickness(12, 0, 0, 0);
            SetColumn(end, 3);
            if (time != null)
            {
                time.HorizontalAlignment = HorizontalAlignment.Right;
                time.VerticalAlignment = VerticalAlignment.Center;
                end.Children.Add(time);
            }
            end.Children.Add(star);
            return end;
        }

        /// <summary>关注按钮：没关注时是空心星，关注了是实心的关注色。</summary>
        Button StarButton(Row row)
        {
            System.Windows.Shapes.Path glyph = Ui.Line(Ui.StarTool, row.Starred ? p.Star : p.Text2, 1.4);
            if (row.Starred) glyph.Fill = p.Star;
            Border surface = new Border();
            surface.Width = 26;
            surface.Height = 26;
            surface.CornerRadius = new CornerRadius(13);
            surface.Child = Ui.Glyph(16, 14, glyph);
            Button b = Ui.Bare(surface);
            b.HorizontalAlignment = HorizontalAlignment.Right;
            b.VerticalAlignment = VerticalAlignment.Center;
            b.ToolTip = row.Starred ? "取消关注" : "关注";
            Ui.Hover(b, surface, p.RowPress, p.RowPress, null);
            Ui.Pressable(b);
            b.Click += delegate { host.ToggleStar(row); };
            return b;
        }

        UIElement Separator()
        {
            Border line = new Border();
            line.Height = 1;
            line.Background = p.Separator;
            line.Opacity = 0.75;
            line.VerticalAlignment = VerticalAlignment.Bottom;
            line.Margin = new Thickness(40, 0, 10, 0);
            line.IsHitTestVisible = false;
            return line;
        }

        Button Clickable(Grid root, Border surface, Row row, TextBlock time, Button star)
        {
            Button b = Ui.Bare(root);
            b.Click += (sender, e) =>
            {
                // 关注按钮也在这一行里；它冒泡过来的 Click 不代表点击了整行。
                if (e.OriginalSource == b) host.OpenSession(row);
            };
            Ui.Hover(b, surface, p.RowHover, p.RowPress, p.RowHoverHi);
            // 指针在行上时，右端的时间换成关注按钮。点了关注整个列表会重建，新的这一行建好时指针已经在上面，直接显示按钮。
            star.Opacity = 0;
            star.IsHitTestVisible = false;
            Action<bool, double> showStar = (on, ms) =>
            {
                star.IsHitTestVisible = on;
                Ui.FadeOpacity(star, on ? 1 : 0, ms);
                if (time != null) Ui.FadeOpacity(time, on ? 0 : 1, ms);
            };
            b.MouseEnter += delegate { showStar(true, 140); };
            b.MouseLeave += delegate { showStar(false, 180); };
            b.Loaded += delegate { if (b.IsMouseOver) showStar(true, 0); };
            ContextMenu menu = Ui.Menu(p);
            menu.Items.Add(Ui.MenuEntry(row.Starred ? "取消关注" : "关注", delegate { host.ToggleStar(row); }));
            menu.Items.Add(Ui.MenuEntry("打开会话", delegate { host.OpenSession(row); }));
            b.ContextMenu = menu;
            return b;
        }

        UIElement StoppedSection(List<Row> rows, bool starred, long now)
        {
            StackPanel section = new StackPanel();
            section.Margin = new Thickness(0, 0, 0, 18);

            FrameworkElement chevron = Ui.Glyph(24, 12, Ui.Line("M9 6l6 6-6 6", p.Text2, 2.6));
            RotateTransform turn = new RotateTransform();
            chevron.RenderTransform = turn;
            chevron.RenderTransformOrigin = new Point(0.5, 0.5);
            bool open = host.Settings.IdleOpen;
            Spring turnSpring = new Spring(open ? 90 : 0, 0.3, 1.0, 0.2, v => turn.Angle = v);

            StackPanel label = new StackPanel();
            label.Orientation = Orientation.Horizontal;
            label.Children.Add(chevron);
            TextBlock title = Ui.Text(starred ? "已停下" : "已停下 · 24 小时内", 12.5, p.Text2, FontWeights.SemiBold);
            title.Margin = new Thickness(6, 0, 0, 0);
            label.Children.Add(title);
            TextBlock n = Ui.Numeric(rows.Count.ToString(), 12.5, p.Text3);
            n.Margin = new Thickness(6, 0, 0, 0);
            label.Children.Add(n);

            Border surface = new Border();
            surface.Height = 24;
            surface.CornerRadius = new CornerRadius(7);
            surface.Padding = new Thickness(4, 0, 8, 0);
            surface.Child = label;
            Button toggle = Ui.Bare(surface);
            toggle.HorizontalAlignment = HorizontalAlignment.Left;
            Ui.Hover(toggle, surface, p.RowHover, p.RowPress, null);
            Ui.Pressable(toggle);
            section.Children.Add(toggle);

            Border card = Ui.Card(p, 14);
            card.Padding = new Thickness(3);
            card.Margin = new Thickness(0, 6, 0, 0);
            card.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            StackPanel stack = new StackPanel();
            for (int i = 0; i < rows.Count; i++)
            {
                stack.Children.Add(StoppedRow(rows[i], i < rows.Count - 1, now));
            }
            card.Child = stack;
            section.Children.Add(card);

            toggle.Click += delegate
            {
                bool next = !host.Settings.IdleOpen;
                host.Settings.IdleOpen = next;
                host.SaveSettings();
                card.Visibility = next ? Visibility.Visible : Visibility.Collapsed;
                turnSpring.To(next ? 90 : 0);
            };
            return section;
        }

        UIElement StoppedRow(Row row, bool separator, long now)
        {
            Grid root = new Grid();
            root.Height = 40;
            Border surface = new Border();
            surface.CornerRadius = new CornerRadius(10);
            root.Children.Add(surface);

            Grid content = new Grid();
            content.Margin = new Thickness(10, 0, 12, 0);
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.Children.Add(Ui.Status(Group.Stopped, p, false));

            TrailPanel line = new TrailPanel();
            line.Gap = 8;
            line.AlignBottom = true;
            line.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = Ui.Text(row.Title, 13.5, p.Text, FontWeights.Normal);
            line.Children.Add(title);
            if (row.Starred)
            {
                TrailPanel withStar = new TrailPanel();
                withStar.Gap = 5;
                line.Children.Clear();
                withStar.Children.Add(title);
                withStar.Children.Add(Ui.SmallStar(p.Star));
                line.Children.Add(withStar);
            }
            TextBlock project = Ui.Text(row.Project, 12, p.Text2, FontWeights.Normal);
            project.MaxWidth = 120;
            project.Margin = new Thickness(0, 0, 0, 1);
            line.Children.Add(project);
            SetColumn(line, 2);
            content.Children.Add(line);

            TextBlock time = Ui.Numeric(TimeText.Ago(row.LastActivityAt, now), 12, p.Text3);
            Button star = StarButton(row);
            content.Children.Add(RowEnd(time, star));

            root.Children.Add(content);
            if (separator) root.Children.Add(Separator());
            return Clickable(root, surface, row, time, star);
        }
    }

    /// <summary>完整窗口：系统亚克力背景 + 自绘标题栏。</summary>
    sealed class MainWindow : Window
    {
        readonly IBoardHost host;
        readonly Grid root = new Grid();
        FullView view;
        bool acrylic;

        public MainWindow(IBoardHost host)
        {
            this.host = host;
            Settings s = host.Settings;
            Title = "会话看板";
            Width = s.FullWidth;
            Height = s.FullHeight;
            MinWidth = 320;
            MinHeight = 360;
            // 上次的位置是物理像素，窗口建好后再挪过去：到了缩放比例不同的显示器上，WPF 会按那块屏的比例重排。
            bool placed = OnScreen(s.FullX, s.FullY, s.FullWidth * Native.ScaleAt(new Point(s.FullX, s.FullY)));
            WindowStartupLocation = placed ? WindowStartupLocation.Manual : WindowStartupLocation.CenterScreen;
            Topmost = s.Pinned;
            Background = Brushes.Transparent;

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 46;
            chrome.GlassFrameThickness = new Thickness(-1);
            chrome.ResizeBorderThickness = new Thickness(6);
            chrome.UseAeroCaptionButtons = false;
            chrome.CornerRadius = new CornerRadius(0);
            WindowChrome.SetWindowChrome(this, chrome);

            Content = root;
            SourceInitialized += delegate
            {
                IntPtr handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (placed) Native.MoveWindow(handle, (int)Math.Round(s.FullX), (int)Math.Round(s.FullY));
                SpinLayers.Attach(this, handle, host.Note);
                Native.UseOwnCaptionButtons(this);
                acrylic = Native.UseAcrylic(this, Theme.Current.Dark);
                ApplyTheme();
            };
            Loaded += delegate { FitToWorkArea(); };
            Deactivated += delegate { RememberBounds(); };
            Closing += OnClosing;
        }

        /// <summary>
        /// 整个窗口放进所在显示器的工作区：笔记本屏幕小、缩放比例大时，默认 700 高的窗口下面会被任务栏挡住，
        /// 上次在大显示器上存下的大小也可能放不下。
        /// </summary>
        void FitToWorkArea()
        {
            PresentationSource source = PresentationSource.FromVisual(this);
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (source == null || source.CompositionTarget == null || handle == IntPtr.Zero) return;
            double s = source.CompositionTarget.TransformToDevice.M11;
            Native.NativeRect work = Native.WorkArea(handle);
            Rect area = new Rect(work.Left / s, work.Top / s, (work.Right - work.Left) / s, (work.Bottom - work.Top) / s);
            if (Width > area.Width) Width = area.Width;
            if (Height > area.Height) Height = area.Height;
            Left = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
            Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
        }

        /// <summary>窗口左上角在 (x, y)、宽 width 时（都是物理像素），标题栏有没有一块落在某块显示器上：有才拖得回来。</summary>
        public static bool OnScreen(double x, double y, double width)
        {
            if (double.IsNaN(x) || double.IsNaN(y)) return false;
            Native.NativeRect strip = new Native.NativeRect
            {
                Left = (int)Math.Round(x + 40),
                Top = (int)Math.Round(y),
                Right = (int)Math.Round(x + Math.Max(80, width - 40)),
                Bottom = (int)Math.Round(y + 30),
            };
            return Native.OnAnyScreen(strip);
        }

        public void ApplyTheme()
        {
            Palette p = Theme.Current;
            root.Background = acrylic ? p.WindowTint : p.WindowSolid;
            Native.SetDark(this, p.Dark);
            view = new FullView(host, this, p);
            root.Children.Clear();
            root.Children.Add(view);
            view.Refresh();
        }

        public void Refresh()
        {
            if (view != null) view.Refresh();
        }

        public void RememberBounds()
        {
            if (WindowState != WindowState.Normal || !IsLoaded) return;
            Settings s = host.Settings;
            Point at = Native.WindowPosition(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            s.FullX = at.X;
            s.FullY = at.Y;
            s.FullWidth = ActualWidth;
            s.FullHeight = ActualHeight;
            host.SaveSettings();
        }

        void OnClosing(object sender, CancelEventArgs e)
        {
            RememberBounds();
            // 关闭（含 Alt+F4）改为收起为右上角浮窗，而不是退出进程（退出由 DSH 托管）
            if (!host.Quitting)
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke(new Action(host.ShowIsland));
            }
        }
    }
}

