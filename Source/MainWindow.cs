using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace LittleCountdown
{
    public sealed partial class MainWindow : Window
    {
        private readonly StorageService _storage;
        private readonly CountdownData _data;
        private readonly DesktopHost _desktopHost;
        private readonly GameEventService _gameEvents;
        private readonly DispatcherTimer _timer;
        private Forms.NotifyIcon _notifyIcon;
        private Forms.ToolStripMenuItem _trayShowItem;
        private Forms.ToolStripMenuItem _traySettingsItem;
        private Forms.ToolStripMenuItem _trayDesktopItem;
        private Forms.ToolStripMenuItem _trayAutoStartItem;
        private Border _cardBorder;
        private StackPanel _itemsPanel;
        private TextBlock _emptyText;
        private TextBlock _footerText;
        private TextBlock _periodText;
        private Button _lockButton;
        private readonly List<Thumb> _resizeThumbs = new List<Thumb>();
        private bool _reallyExit;
        private bool _initializing;
        private bool _dragCandidate;
        private Point _dragStart;
        private DateTime _lastRenderedMinute;
        private GameEventSyncSnapshot _gameEventSnapshot;
        private bool _gameEventSyncInFlight;
        private readonly string _codexCachePath;
        private CodexDeadlineSnapshot _codexSnapshot;
        private bool _codexUsingCache;
        private DateTime _nextCodexReadUtc;
        private bool _codexReadInFlight;
        private bool _codexReadFailed;
        private Button _dayModeButton;
        private Button _weekModeButton;
        private Button _monthModeButton;
        private Button _deadlineSortButton;
        private Button _personalButton;
        private Button _archiveButton;
        private StackPanel _titlePanel;
        private ScrollViewer _scroll;
        private bool _personalOnly;
        private bool _dark;
        private readonly HashSet<string> _collapsedGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);


        public MainWindow()
        {
            _initializing = true;
            _storage = new StorageService();
            _data = LoadCountdownData(_storage);
            _calendars = new IcsSubscriptions(_storage.DataDirectoryPath);
            _calendars.Changed += RefreshList;
            _codexCachePath = Path.Combine(_storage.DataDirectoryPath, "codex-deadlines.json");
            if (_data.Settings.ShowCodexDeadlines)
            {
                _codexSnapshot = CodexDeadlines.LoadCache(_codexCachePath);
                _codexUsingCache = _codexSnapshot != null;
                if (_codexUsingCache) AppDiagnostics.Log("Codex deadlines cache loaded: " + _codexSnapshot.Items.Count);
            }
            _desktopHost = new DesktopHost();
            _gameEvents = new GameEventService(_storage);
            _gameEventSnapshot = _gameEvents.GetSnapshotForDisplay(_data.Settings.EnabledGames, _data.Settings.GameServers, _data.Settings.GameEventSources);
            _lastRenderedMinute = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, DateTime.Now.Hour, DateTime.Now.Minute, 0);

            Title = "小倒数";
            Width = _data.Settings.Width;
            Height = _data.Settings.Height;
            MinWidth = 320;
            MinHeight = 260;
            MaxWidth = 900;
            MaxHeight = 1000;
            Left = SafeLeft(_data.Settings.Left, Width);
            Top = SafeTop(_data.Settings.Top, Height);
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = !_data.Settings.IsEmbedded && _data.Settings.AlwaysOnTop;
            FontFamily = UiFactory.MainFont;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            BuildUi();

            SourceInitialized += delegate { _desktopHost.PrepareWindow(this); };
            Loaded += WindowLoaded;
            Closing += WindowClosing;
            LocationChanged += SaveWindowPlacement;
            SizeChanged += SaveWindowPlacement;
            KeyDown += WindowKeyDown;
            PreviewMouseLeftButtonDown += WindowPreviewMouseLeftButtonDown;
            PreviewMouseLeftButtonUp += WindowPreviewMouseLeftButtonUp;
            PreviewMouseMove += WindowPreviewMouseMove;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _timer.Tick += TimerTick;
        }

        private static double SafeLeft(double left, double width)
        {
            double min = SystemParameters.VirtualScreenLeft;
            double max = min + SystemParameters.VirtualScreenWidth - Math.Min(width, 100);
            if (double.IsNaN(left) || left < min - width + 100 || left > max) return min + 80;
            return left;
        }

        private static double SafeTop(double top, double height)
        {
            double min = SystemParameters.VirtualScreenTop;
            double max = min + SystemParameters.VirtualScreenHeight - Math.Min(height, 100);
            if (double.IsNaN(top) || top < min - height + 100 || top > max) return min + 80;
            return top;
        }

        private void BuildUi()
        {
            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _cardBorder = new Border
            {
                CornerRadius = new CornerRadius(16),
                Margin = new Thickness(4),
                BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 18,
                    ShadowDepth = 3,
                    Opacity = 0.17,
                    Color = Color.FromRgb(24, 52, 64)
                }
            };
            root.Children.Add(_cardBorder);

            Grid card = new Grid();
            card.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            card.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
            card.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
            card.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            card.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            _cardBorder.Child = card;

            Grid header = BuildHeader();
            Grid.SetRow(header, 0);
            card.Children.Add(header);

            Grid modeBar = BuildModeBar();
            Grid.SetRow(modeBar, 1);
            card.Children.Add(modeBar);

            Border divider = new Border { Background = UiFactory.Brush("#28456670"), Margin = new Thickness(14,0,14,0) };
            Grid.SetRow(divider, 2);
            card.Children.Add(divider);

            Grid content = new Grid { Margin = new Thickness(12, 4, 12, 0) };
            _scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _scroll.Resources.Add(typeof(ScrollBar), UiFactory.SlimScrollBarStyle());
            _itemsPanel = new StackPanel();
            _scroll.Content = _itemsPanel;
            content.Children.Add(_scroll);
            _emptyText = new TextBlock
            {
                Text = "还没有倒数事项\n点击右上角 + 添加",
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 15,
                Opacity = 0.90,
                LineHeight = 28,
                IsHitTestVisible = false
            };
            content.Children.Add(_emptyText);
            Grid.SetRow(content, 3);
            card.Children.Add(content);

            DockPanel footer = new DockPanel { Margin = new Thickness(10, 0, 16, 0) };
            _personalButton = TileButton("查看全部未完成的个人倒数，包括过期和远期事项");
            _personalButton.Padding = new Thickness(8, 0, 8, 0);
            _personalButton.Click += delegate
            {
                if (_personalOnly) SetDisplayMode(_data.Settings.DisplayMode);
                else
                {
                    _personalOnly = true;
                    _scroll.ScrollToTop();
                    RefreshList();
                }
            };
            footer.Children.Add(_personalButton);
            _undoButton = TileButton("撤销上次删除（Ctrl+Z）");
            _undoButton.Content = "撤销删除";
            _undoButton.Padding = new Thickness(6, 0, 6, 0);
            _undoButton.Click += delegate { UndoDeletion(); };
            footer.Children.Add(_undoButton);
            _footerText = new TextBlock
            {
                FontSize = 12,
                TextAlignment = TextAlignment.Right,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            footer.Children.Add(_footerText);
            Grid.SetRow(footer, 4);
            card.Children.Add(footer);

            AddResizeThumbs(root);
            Content = root;
            ApplyAppearance();
            RefreshList();
        }

        private Grid BuildHeader()
        {
            Grid header = new Grid { Margin = new Thickness(15, 0, 10, 0) };
            header.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 5; i++) header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

            _titlePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // Use the small optical variant at native resolution on any display.
            using (Stream mark = GetType().Assembly.GetManifestResourceStream("TitleMark"))
            {
                if (mark != null)
                {
                    var logo = (Viewbox)System.Windows.Markup.XamlReader.Load(mark);
                    logo.Height = logo.Width = 23;
                    logo.Margin = new Thickness(0, 0, 8, 0);
                    _titlePanel.Children.Add(logo);
                    _titlePanel.SizeChanged += delegate { logo.Visibility = _titlePanel.ActualWidth < 94 ? Visibility.Collapsed : Visibility.Visible; };
                }
            }
            _titlePanel.Children.Add(new TextBlock
            {
                Text = "小倒数",
                FontSize = 19,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(_titlePanel);

            _archiveButton = IconButton("查看已完成事项", "M10,2 A8,8 0 1 1 9.99,2 M6,10 L9,13 L14,7");
            _archiveButton.Click += delegate { OpenArchive(); };
            Button add = IconButton("新建倒数（Ctrl+N）", "M3,10 H17 M10,3 V17");
            add.Click += delegate { AddItem(); };
            Button settings = IconButton("磁贴设置", "M2,6 H5 M10,6 H18 M2,14 H10 M15,14 H18 M7.5,3.5 A2.5,2.5 0 1 1 7.49,3.5 M12.5,11.5 A2.5,2.5 0 1 1 12.49,11.5");
            settings.Click += delegate { OpenSettings(); };
            _lockButton = TileButton("锁定磁贴");
            _lockButton.Click += delegate { ToggleLock(); };
            Button hide = IconButton("隐藏到托盘（Esc）", "M3,10 H17");
            hide.Click += delegate { HideToTray(); };

            int column = 1;
            foreach (Button button in new[] { _archiveButton, add, settings, _lockButton, hide })
            {
                button.Width = button.Height = 32;
                Grid.SetColumn(button, column++);
                header.Children.Add(button);
            }
            return header;
        }

        private Grid BuildModeBar()
        {
            Grid bar = new Grid { Margin = new Thickness(15, 1, 15, 3) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            StackPanel modes = new StackPanel { Orientation = Orientation.Horizontal };
            _dayModeButton = ModeButton("日", "Day");
            _weekModeButton = ModeButton("周", "Week");
            _monthModeButton = ModeButton("月", "Month");
            modes.Children.Add(_dayModeButton);
            modes.Children.Add(_weekModeButton);
            modes.Children.Add(_monthModeButton);
            bar.Children.Add(modes);

            _deadlineSortButton = IconButton("按紧迫度分组", "M2,5 H10 M2,10 H8 M2,15 H6 M15,3 V17 M12,14 L15,17 L18,14");
            _deadlineSortButton.Width = 30;
            System.Windows.Automation.AutomationProperties.SetAutomationId(_deadlineSortButton, "DeadlineSortToggle");
            _deadlineSortButton.Click += delegate
            {
                _data.Settings.SortByDeadline = !_data.Settings.SortByDeadline;
                SaveAndRefresh();
            };
            Grid.SetColumn(_deadlineSortButton, 1);
            bar.Children.Add(_deadlineSortButton);
            var calendar = CalendarButton();
            Grid.SetColumn(calendar, 2);
            bar.Children.Add(calendar);

            _periodText = new TextBlock
            {
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_periodText, 3);
            bar.Children.Add(_periodText);
            return bar;
        }

        private Button ModeButton(string text, string mode)
        {
            Button button = TileButton(mode == "Day" ? "未来 24 小时" : mode == "Week" ? "未来 7 天" : "未来 1 个月");
            button.Content = text;
            button.Tag = mode;
            button.Width = 42;
            button.Margin = new Thickness(0, 0, 4, 0);
            button.FontWeight = FontWeights.Normal;
            button.Click += delegate { SetDisplayMode(mode); };
            return button;
        }

        private void SetDisplayMode(string mode)
        {
            _personalOnly = false;
            _data.Settings.DisplayMode = mode;
            _scroll.ScrollToTop();
            SaveAndRefresh();
        }

        private void UpdateModeButtons()
        {
            foreach (Button button in new[] { _dayModeButton, _weekModeButton, _monthModeButton })
            {
                bool selected = !_personalOnly && Convert.ToString(button.Tag) == _data.Settings.DisplayMode;
                SetSelected(button, selected);
                button.Opacity = selected ? 1 : 0.74;
            }
            _periodText.Text = GetPeriodText();
            _deadlineSortButton.Visibility = _personalOnly ? Visibility.Collapsed : Visibility.Visible;
            bool sorted = _data.Settings.SortByDeadline;
            SetButtonLabel(_deadlineSortButton, sorted ? "已按紧迫度分组，点击恢复默认顺序" : "按紧迫度分组并排序");
            SetSelected(_deadlineSortButton, sorted);
            SetSelected(_personalButton, _personalOnly);
        }

        private string GetPeriodText()
        {
            if (_personalOnly) return "我的全部待办";
            if (_data.Settings.DisplayMode == "Month") return "未来 1 个月";
            if (_data.Settings.DisplayMode == "Week") return "未来 7 天";
            return "未来 24 小时";
        }

        private int GetAdaptiveHorizonDays()
        {
            // The tile height is the user's visual-density choice. A compact
            // tile stays focused on today; taller tiles reveal a week or a
            // month without another mode switch in the UI.
            double usableHeight = Math.Max(0, Height - 180);
            if (usableHeight < 180) return 1;
            if (usableHeight < 360) return 7;
            return 30;
        }

        private void AddResizeThumbs(Grid root)
        {
            AddResizeThumb(root, "Left", Cursors.SizeWE, HorizontalAlignment.Left, VerticalAlignment.Stretch, 8, double.NaN);
            AddResizeThumb(root, "Right", Cursors.SizeWE, HorizontalAlignment.Right, VerticalAlignment.Stretch, 8, double.NaN);
            AddResizeThumb(root, "Top", Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 8);
            AddResizeThumb(root, "Bottom", Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 8);
            AddResizeThumb(root, "TopLeft", Cursors.SizeNWSE, HorizontalAlignment.Left, VerticalAlignment.Top, 16, 16);
            AddResizeThumb(root, "TopRight", Cursors.SizeNESW, HorizontalAlignment.Right, VerticalAlignment.Top, 16, 16);
            AddResizeThumb(root, "BottomLeft", Cursors.SizeNESW, HorizontalAlignment.Left, VerticalAlignment.Bottom, 16, 16);
            AddResizeThumb(root, "BottomRight", Cursors.SizeNWSE, HorizontalAlignment.Right, VerticalAlignment.Bottom, 16, 16);
        }

        private void AddResizeThumb(Grid root, string direction, Cursor cursor,
            HorizontalAlignment horizontal, VerticalAlignment vertical, double width, double height)
        {
            Thumb thumb = new Thumb
            {
                Tag = direction,
                Cursor = cursor,
                HorizontalAlignment = horizontal,
                VerticalAlignment = vertical,
                Background = Brushes.Transparent,
                Opacity = 0.01
            };
            if (!double.IsNaN(width)) thumb.Width = width;
            if (!double.IsNaN(height)) thumb.Height = height;
            thumb.DragDelta += ResizeThumbDragDelta;
            thumb.DragCompleted += delegate { SaveData(); };
            Panel.SetZIndex(thumb, 100);
            _resizeThumbs.Add(thumb);
            root.Children.Add(thumb);
        }

        private void ResizeThumbDragDelta(object sender, DragDeltaEventArgs e)
        {
            if (_data.Settings.IsLocked) return;
            Thumb thumb = sender as Thumb;
            string direction = thumb == null ? string.Empty : Convert.ToString(thumb.Tag);

            if (direction.Contains("Right")) Width = Math.Max(MinWidth, Math.Min(MaxWidth, Width + e.HorizontalChange));
            if (direction.Contains("Bottom")) Height = Math.Max(MinHeight, Math.Min(MaxHeight, Height + e.VerticalChange));
            if (direction.Contains("Left"))
            {
                double oldWidth = Width;
                double newWidth = Math.Max(MinWidth, Math.Min(MaxWidth, oldWidth - e.HorizontalChange));
                Left += oldWidth - newWidth;
                Width = newWidth;
            }
            if (direction.Contains("Top"))
            {
                double oldHeight = Height;
                double newHeight = Math.Max(MinHeight, Math.Min(MaxHeight, oldHeight - e.VerticalChange));
                Top += oldHeight - newHeight;
                Height = newHeight;
            }
            e.Handled = true;
        }

        private void ApplyAppearance()
        {
            Color background;
            try { background = (Color)ColorConverter.ConvertFromString(_data.Settings.BackgroundColor); }
            catch { background = Color.FromRgb(27, 35, 50); }
            background.A = (byte)Math.Round(255 * GetBackgroundOpacity());

            _dark = 0.2126 * background.R + 0.7152 * background.G + 0.0722 * background.B < 140;
            // Keep the selected background color and alpha. Color stops share
            // the same alpha so the highlight vanishes at zero opacity.
            Color light = _dark ? Color.FromRgb(76, 124, 130) : Color.FromRgb(238, 254, 248);
            double mix = _dark ? 0.24 : 0.38;
            Color tint = Color.FromArgb(background.A,
                (byte)Math.Round(background.R + (light.R - background.R) * mix),
                (byte)Math.Round(background.G + (light.G - background.G) * mix),
                (byte)Math.Round(background.B + (light.B - background.B) * mix));
            _cardBorder.Background = new LinearGradientBrush(tint, background, new Point(0, 0), new Point(.42, 1));
            _cardBorder.BorderBrush = UiFactory.Brush(_dark ? "#536E999D" : "#91F6FEFF");
            Foreground = UiFactory.Brush(_dark ? "#EFF8F7" : "#263C42");
            foreach (Thumb thumb in _resizeThumbs)
                thumb.IsHitTestVisible = !_data.Settings.IsLocked;
            bool locked = _data.Settings.IsLocked;
            _titlePanel.Cursor = locked ? Cursors.Arrow : Cursors.SizeAll;
            _lockButton.Content = TileIcon("M6,8 H14 Q16.5,8 16.5,10.5 V15.5 Q16.5,18 14,18 H6 Q3.5,18 3.5,15.5 V10.5 Q3.5,8 6,8 Z M10,12 V14 M6,8 V6 A4,4 0 0 1 14,6 " + (locked ? "V8" : ""));
            SetButtonLabel(_lockButton, locked ? "已锁定位置和大小，点击解锁" : "锁定位置和大小");
            SetSelected(_lockButton, locked);
        }

        private void RefreshList()
        {
            if (_itemsPanel == null) return;
            _itemsPanel.Children.Clear();
            DateTime now = DateTime.Now;
            var personal = CountdownRules.SortActive(_data.Items);
            int completed = _data.Items.Count - personal.Count;
            _undoButton.Visibility = _deleted.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (_deleted.Count > 0)
            {
                SetSelected(_undoButton, true);
                SetButtonLabel(_undoButton, "撤销删除（Ctrl+Z） · " + _deleted.Peek().Title);
            }
            SetButtonLabel(_archiveButton, "查看已完成的个人倒数（" + completed + " 项）");
            _personalButton.Content = _personalOnly ? "返回倒数" : "我的倒数  " + personal.Count + " ›";
            SetButtonLabel(_personalButton, _personalOnly ? "返回日、周、月视图" : "查看全部未完成的个人倒数，包括过期和远期事项");
            UpdateModeButtons();
            if (_personalOnly)
            {
                int overdue = personal.Count(item => CountdownVisualRules.GetDeadline(item) < now);
                foreach (var group in personal.GroupBy(item => CountdownVisualRules.GetDeadline(item) < now).OrderBy(g => g.Key))
                {
                    _itemsPanel.Children.Add(BuildSectionHeading((group.Key ? "已过期" : "待完成") + "  " + group.Count()));
                    foreach (var item in group) _itemsPanel.Children.Add(BuildItemRow(item, now));
                }
                _emptyText.Visibility = personal.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                _emptyText.Text = "还没有个人倒数\n点击右上角 + 添加";
                _footerText.Text = "待完成 " + (personal.Count - overdue) + "  ·  已过期 " + overdue + "  ·  已完成 " + completed;
                _footerText.ToolTip = _footerText.Text;
                return;
            }
            var codexItems = _data.Settings.ShowCodexDeadlines && _codexSnapshot != null
                ? CountdownRules.FilterActive(_codexSnapshot.Items, _data.Settings.DisplayMode, now)
                : new List<CountdownItem>();
            List<GameEvent> allGameEvents = _data.Settings.GameEventsEnabled && _gameEventSnapshot != null
                ? _gameEventSnapshot.Events.ToList()
                : new List<GameEvent>();
            List<GameEvent> gameEvents = FilterGameEvents(allGameEvents, _data.Settings.DisplayMode, now)
                .Where(delegate(GameEvent item) { return !item.IsCompleted; }).ToList();
            List<CountdownItem> active = CountdownRules.FilterActive(_data.Items, _data.Settings.DisplayMode, now);
            var upcoming = _calendars.Upcoming(_data.Settings.DisplayMode, now);
            string codexSyncNote = codexItems.Count > 0 && (_codexUsingCache || _codexReadFailed)
                ? "上次同步 " + _codexSnapshot.SyncedAt.ToLocalTime().ToString("MM-dd HH:mm")
                : string.Empty;
            bool sortByDeadline = _data.Settings.SortByDeadline;
            if (sortByDeadline)
            {
                codexItems = codexItems.OrderBy(CountdownVisualRules.GetDeadline).ToList();
                active = active.OrderByDescending(item => item.IsPinned).ThenBy(CountdownVisualRules.GetDeadline).ToList();
                foreach (DeadlineBand band in Enum.GetValues(typeof(DeadlineBand)))
                {
                    var bandCodex = codexItems.Where(item => CountdownVisualRules.GetBand(CountdownVisualRules.GetDeadline(item), now) == band).ToList();
                    var bandGames = gameEvents.Where(item => CountdownVisualRules.GetBand(item.EndAt, now) == band).ToList();
                    var bandPersonal = active.Where(item => CountdownVisualRules.GetBand(CountdownVisualRules.GetDeadline(item), now) == band).ToList();
                    var bandCalendars = upcoming.Where(row => CountdownVisualRules.GetBand(CountdownVisualRules.GetDeadline(row.Item), now) == band).ToList();
                    int count = bandCodex.Count + bandGames.Count + bandPersonal.Count + bandCalendars.Count;
                    if (count == 0) continue;
                    _itemsPanel.Children.Add(BuildDeadlineBandHeading(band, count));
                    RenderCountdownSections(bandCodex, bandGames, bandPersonal, bandCalendars, codexSyncNote, now, true);
                }
            }
            else RenderCountdownSections(codexItems, gameEvents, active, upcoming, codexSyncNote, now, false);

            int total = active.Count + gameEvents.Count + codexItems.Count + upcoming.Count;
            bool empty = total == 0;
            _emptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            _emptyText.Text = empty ? "当前范围没有事项\n点击右上角 + 添加" : string.Empty;
            var status = new List<string> { "范围内 " + total + " 项" };
            if (_calendars.StorageWarning != null) status.Add("日历配置异常");
            else if (_calendars.Feeds.Any(feed => feed.Enabled && feed.Failed)) status.Add("日历同步失败");
            if (_data.Settings.GameEventsEnabled && _gameEventSnapshot != null)
            {
                string note = _gameEventSnapshot.GetStatusText();
                if (!string.IsNullOrWhiteSpace(note)) status.Add(note);
            }
            if (_data.Settings.ShowCodexDeadlines && _codexReadFailed && codexItems.Count == 0) status.Add("Codex 暂未同步");
            _footerText.Text = string.Join("  ·  ", status);
            _footerText.ToolTip = _footerText.Text + "\n个人倒数 " + active.Count + "  ·  游戏活动 " + gameEvents.Count + "  ·  Codex " + codexItems.Count;
            if (_calendars.Feeds.Any()) _footerText.ToolTip += "  ·  日历 " + upcoming.Count;
        }

        private void RenderCountdownSections(List<CountdownItem> codexItems, List<GameEvent> gameEvents,
            List<CountdownItem> personal, List<IcsUpcoming> upcoming, string codexSyncNote, DateTime now, bool sortByDeadline)
        {
            var sections = new List<KeyValuePair<DateTime?, Action>>();
            AddCalendarSections(sections, upcoming, now);
            if (codexItems.Count > 0)
                sections.Add(new KeyValuePair<DateTime?, Action>(CountdownVisualRules.GetDeadline(codexItems[0]), delegate
                {
                    _itemsPanel.Children.Add(BuildSectionHeading(codexSyncNote.Length == 0 ? "Codex" : "Codex · " + codexSyncNote));
                    foreach (CountdownItem item in codexItems) _itemsPanel.Children.Add(BuildItemRow(item, now, true));
                }));
            if (gameEvents.Count > 0)
            {
                if (!sortByDeadline)
                    sections.Add(new KeyValuePair<DateTime?, Action>(null, delegate
                    {
                        _itemsPanel.Children.Add(BuildSectionHeading("游戏活动"));
                    }));
                foreach (var group in gameEvents.GroupBy(item => item.Game ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(group => GameIds.GetDisplayName(group.Key)))
                    sections.Add(new KeyValuePair<DateTime?, Action>(group.Min(item => item.EndAt), delegate
                    {
                        _itemsPanel.Children.Add(BuildGameEventSection(group.Key, group, now));
                    }));
            }
            if (personal.Count > 0)
                sections.Add(new KeyValuePair<DateTime?, Action>(personal.Min(item => CountdownVisualRules.GetDeadline(item)), delegate
                {
                    if (sortByDeadline || gameEvents.Count > 0 || codexItems.Count > 0 || upcoming.Count > 0)
                        _itemsPanel.Children.Add(BuildSectionHeading("我的倒数"));
                    foreach (CountdownItem item in personal) _itemsPanel.Children.Add(BuildItemRow(item, now));
                }));

            IEnumerable<KeyValuePair<DateTime?, Action>> displaySections = sections;
            if (sortByDeadline) displaySections = sections.OrderBy(section => section.Key ?? DateTime.MaxValue);
            foreach (var section in displaySections) section.Value();
        }

        private FrameworkElement BuildDeadlineBandHeading(DeadlineBand band, int count)
        {
            string title;
            switch (band)
            {
                case DeadlineBand.WithinOneDay: title = "24 小时内"; break;
                case DeadlineBand.WithinThreeDays: title = "3 天内"; break;
                case DeadlineBand.WithinSevenDays: title = "7 天内"; break;
                default: title = "7 天后"; break;
            }
            var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 9, 4, 4) };
            heading.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(GetCardBandColor(band)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            var text = BuildSectionHeading(title + "   " + count);
            text.Margin = new Thickness(0);
            text.Opacity = 0.9;
            heading.Children.Add(text);
            return heading;
        }

        private List<TimelineEntry> BuildTimelineEntries(DateTime now)
        {
            DateTime rangeEnd = now.Date.AddDays(GetAdaptiveHorizonDays());
            List<TimelineEntry> entries = new List<TimelineEntry>();

            if (_data.Settings.GameEventsEnabled && _gameEventSnapshot != null)
            {
                IEnumerable<GameEvent> source = _gameEventSnapshot.Events
                    .Where(delegate(GameEvent item)
                    {
                        return item != null && !item.IsCompleted && item.EndAt.HasValue &&
                            item.EndKind != GameEventTimeCertainty.Relative &&
                            item.EndAt.Value >= now && item.EndAt.Value <= rangeEnd;
                    });
                foreach (IGrouping<string, GameEvent> group in source.GroupBy(delegate(GameEvent item)
                {
                    return GameEventMerger.DisplayKey(item);
                }, StringComparer.OrdinalIgnoreCase))
                {
                    GameEvent item = group.OrderBy(delegate(GameEvent value) { return value.EndAt ?? DateTime.MaxValue; }).FirstOrDefault();
                    if (item == null || !item.EndAt.HasValue || item.EndAt.Value < now || item.EndAt.Value > rangeEnd) continue;
                    DateTime start = item.StartAt ?? item.EndAt.Value.AddHours(-12);
                    if (start > rangeEnd) continue;
                    entries.Add(new TimelineEntry
                    {
                        Id = item.Id,
                        Title = item.Title,
                        Game = item.Game,
                        Detail = GetGameEventDetail(item),
                        Start = start,
                        End = item.EndAt.Value,
                        Deadline = item.EndAt.Value,
                         IsGameEvent = true,
                         IsRecurring = item.IsRecurring,
                         IsRelative = item.EndKind == GameEventTimeCertainty.Relative,
                         RelativeText = item.EndText,
                         Urgency = CountdownVisualRules.GetUrgency(item.EndAt, now),
                        SourceUrl = item.SourceUrl,
                        SourceTip = GameEventMerger.Tooltip(item),
                        Complete = delegate { CompleteGameEvent(item); }
                    });
                }
            }

            foreach (CountdownItem item in _data.Items.Where(delegate(CountdownItem value) { return !value.IsCompleted; }))
            {
                DateTime? deadline = CountdownVisualRules.GetDeadline(item);
                if (!deadline.HasValue || deadline.Value > rangeEnd) continue;
                DateTime start = item.HasTime && item.CreatedAt != DateTime.MinValue ? item.CreatedAt : now;
                if (start > now) start = now;
                if (start > deadline.Value) start = deadline.Value.AddHours(-1);
                entries.Add(new TimelineEntry
                {
                    Id = item.Id,
                    Title = item.Title,
                    Game = string.Empty,
                    Detail = string.IsNullOrWhiteSpace(RecurrenceRules.GetText(item)) ? "我的倒数" : "我的倒数  ·  ↻ " + RecurrenceRules.GetText(item),
                    Start = start,
                    End = deadline.Value,
                    Deadline = deadline.Value,
                    IsGameEvent = false,
                    IsRecurring = RecurrenceRules.IsRecurring(item),
                    Urgency = CountdownVisualRules.GetUrgency(deadline, now),
                    Complete = delegate { CompleteItem(item); }
                });
            }

            return entries.OrderBy(delegate(TimelineEntry entry) { return entry.Deadline; })
                .ThenByDescending(delegate(TimelineEntry entry) { return entry.IsGameEvent; })
                .ThenBy(delegate(TimelineEntry entry) { return entry.Title; })
                .ToList();
        }

        private string GetGameEventDetail(GameEvent item)
        {
            string game = GameIds.GetDisplayName(item.Game);
            string server = string.Equals(item.Server, "CN", StringComparison.OrdinalIgnoreCase) ? string.Empty :
                " · " + GameServerOptions.GetDisplayName(item.Server);
            string recurring = item.IsRecurring ? " · ↻ " + item.RecurrenceText : string.Empty;
            return game + server + recurring;
        }

        private Border BuildTimeline(List<TimelineEntry> entries, DateTime now)
        {
            int horizonDays = GetAdaptiveHorizonDays();
            DateTime rangeStart = now.Date;
            DateTime rangeEnd = rangeStart.AddDays(horizonDays);
            double timelineWidth = Math.Max(260, Math.Min(860, Width - 42));
            const double axisHeight = 34;
            const double rowHeight = 43;
            double timelineHeight = axisHeight + rowHeight * entries.Count;

            Canvas canvas = new Canvas
            {
                Width = timelineWidth,
                Height = timelineHeight,
                ClipToBounds = true,
                Background = UiFactory.Brush(Color.FromArgb(160, 255, 255, 255))
            };
            Border frame = new Border
            {
                CornerRadius = new CornerRadius(13),
                BorderThickness = new Thickness(1),
                BorderBrush = UiFactory.Brush(Color.FromArgb(75, 130, 139, 153)),
                Background = UiFactory.Brush(Color.FromArgb(170, 255, 255, 255)),
                Margin = new Thickness(0, 0, 0, 8),
                Child = canvas
            };

            int tickCount = horizonDays <= 1 ? 6 : horizonDays;
            for (int i = 0; i <= tickCount; i++)
            {
                double ratio = (double)i / tickCount;
                double x = timelineWidth * ratio;
                Border line = new Border
                {
                    Width = 1,
                    Height = Math.Max(1, timelineHeight - axisHeight),
                    Background = UiFactory.Brush(Color.FromArgb((byte)(i == 0 || i == tickCount ? 35 : 55), 80, 93, 111))
                };
                Canvas.SetLeft(line, Math.Max(0, x - 0.5));
                Canvas.SetTop(line, axisHeight);
                Panel.SetZIndex(line, 1);
                canvas.Children.Add(line);

                bool showLabel = horizonDays <= 7 || i % 5 == 0 || i == tickCount;
                if (showLabel)
                {
                    DateTime tick = rangeStart.AddTicks((rangeEnd - rangeStart).Ticks * i / tickCount);
                    TextBlock label = new TextBlock
                    {
                        Text = horizonDays <= 1 ? tick.ToString("HH:mm") : (i == 0 ? tick.ToString("M月d日") : tick.ToString("d日")),
                        FontSize = 10,
                        Foreground = UiFactory.Brush(Color.FromArgb(155, 64, 75, 91)),
                        Background = Brushes.Transparent
                    };
                    Canvas.SetLeft(label, Math.Min(Math.Max(3, x - 18), Math.Max(3, timelineWidth - 42)));
                    Canvas.SetTop(label, 9);
                    Panel.SetZIndex(label, 5);
                    canvas.Children.Add(label);
                }
            }

            TextBlock rangeLabel = new TextBlock
            {
                Text = horizonDays <= 1 ? "今天" : (rangeStart.ToString("yyyy年M月") + " · 自动时间范围"),
                FontSize = 10,
                FontWeight = FontWeights.Normal,
                Foreground = UiFactory.Brush(Color.FromArgb(175, 45, 56, 70))
            };
            Canvas.SetLeft(rangeLabel, 10);
            Canvas.SetTop(rangeLabel, 9);
            Panel.SetZIndex(rangeLabel, 6);
            canvas.Children.Add(rangeLabel);

            for (int index = 0; index < entries.Count; index++)
            {
                TimelineEntry entry = entries[index];
                double rowTop = axisHeight + index * rowHeight;
                Border rowLine = new Border
                {
                    Width = timelineWidth,
                    Height = 1,
                    Background = UiFactory.Brush(Color.FromArgb(55, 110, 120, 133))
                };
                Canvas.SetLeft(rowLine, 0);
                Canvas.SetTop(rowLine, rowTop + rowHeight - 1);
                Panel.SetZIndex(rowLine, 2);
                canvas.Children.Add(rowLine);

                DateTime visibleStart = entry.Start < rangeStart ? rangeStart : entry.Start;
                DateTime visibleEnd = entry.End > rangeEnd ? rangeEnd : entry.End;
                double left;
                double right;
                if (visibleEnd < rangeStart)
                {
                    left = 0;
                    right = Math.Min(timelineWidth, 86);
                }
                else
                {
                    left = Math.Max(0, Math.Min(timelineWidth, (visibleStart - rangeStart).TotalSeconds / (rangeEnd - rangeStart).TotalSeconds * timelineWidth));
                    right = Math.Max(left, Math.Min(timelineWidth, (visibleEnd - rangeStart).TotalSeconds / (rangeEnd - rangeStart).TotalSeconds * timelineWidth));
                }
                double barWidth = Math.Max(86, right - left);
                if (left + barWidth > timelineWidth) barWidth = Math.Max(32, timelineWidth - left);
                Border bar = BuildTimelineBar(entry, now, barWidth);
                Canvas.SetLeft(bar, left);
                Canvas.SetTop(bar, rowTop + 5);
                Panel.SetZIndex(bar, 10);
                canvas.Children.Add(bar);
            }

            double nowRatio = Math.Max(0, Math.Min(1, (now - rangeStart).TotalSeconds / (rangeEnd - rangeStart).TotalSeconds));
            double nowX = timelineWidth * nowRatio;
            Border nowLine = new Border
            {
                Width = 2,
                Height = timelineHeight,
                Background = UiFactory.Brush(Color.FromArgb(220, 77, 99, 238))
            };
            Canvas.SetLeft(nowLine, Math.Max(0, nowX - 1));
            Canvas.SetTop(nowLine, 0);
            Panel.SetZIndex(nowLine, 30);
            canvas.Children.Add(nowLine);
            TextBlock nowLabel = new TextBlock
            {
                Text = "现在",
                FontSize = 10,
                FontWeight = FontWeights.Normal,
                Foreground = UiFactory.Brush("#4356D9"),
                Background = UiFactory.Brush(Color.FromArgb(210, 255, 255, 255)),
                Padding = new Thickness(2, 0, 2, 0)
            };
            Canvas.SetLeft(nowLabel, Math.Min(Math.Max(2, nowX - 14), Math.Max(2, timelineWidth - 30)));
            Canvas.SetTop(nowLabel, 1);
            Panel.SetZIndex(nowLabel, 40);
            canvas.Children.Add(nowLabel);
            return frame;
        }

        private Border BuildTimelineBar(TimelineEntry entry, DateTime now, double width)
        {
            Color color = GetTimelineColor(entry, now);
            Border bar = new Border
            {
                Width = width,
                Height = 33,
                CornerRadius = new CornerRadius(9),
                Background = UiFactory.Brush(color),
                Padding = new Thickness(7, 3, 5, 3),
                ToolTip = string.IsNullOrWhiteSpace(entry.SourceTip) ? entry.Detail : entry.SourceTip
            };
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            StackPanel text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock title = new TextBlock
            {
                Text = (entry.IsRecurring ? "↻ " : string.Empty) + entry.Title,
                FontSize = Math.Max(11, _data.Settings.FontSize - 2),
                FontWeight = FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = UiFactory.Brush("#263345")
            };
            text.Children.Add(title);
            text.Children.Add(new TextBlock
            {
                Text = entry.Detail,
                FontSize = Math.Max(9, _data.Settings.FontSize - 6),
                Opacity = 0.72,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = UiFactory.Brush("#334255")
            });
            Grid.SetColumn(text, 0);
            grid.Children.Add(text);
            TextBlock countdown = new TextBlock
            {
                Text = entry.IsRelative && !string.IsNullOrWhiteSpace(entry.RelativeText)
                    ? entry.RelativeText
                    : FormatTimelineCountdown(entry.Deadline, now),
                FontSize = Math.Max(10, _data.Settings.FontSize - 4),
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 3, 0),
                Foreground = UiFactory.Brush("#42516A")
            };
            Grid.SetColumn(countdown, 1);
            grid.Children.Add(countdown);
            Button done = new Button
            {
                Content = "✓",
                Width = 22,
                Height = 23,
                Padding = new Thickness(0),
                FontSize = 13,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = UiFactory.Brush(Color.FromArgb(180, 45, 57, 70)),
                ToolTip = "标记完成",
                Cursor = Cursors.Hand
            };
            done.Click += delegate(object sender, RoutedEventArgs e)
            {
                e.Handled = true;
                if (entry.Complete != null) entry.Complete();
            };
            Grid.SetColumn(done, 2);
            grid.Children.Add(done);
            bar.Child = grid;
            bar.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2 && !string.IsNullOrWhiteSpace(entry.SourceUrl))
                {
                    try { System.Diagnostics.Process.Start(entry.SourceUrl); }
                    catch { }
                }
            };
            return bar;
        }

        private static Color GetTimelineColor(TimelineEntry entry, DateTime now)
        {
            if (entry.Urgency == CountdownVisualRules.Urgent) return Color.FromRgb(231, 171, 166);
            if (entry.Urgency == CountdownVisualRules.Soon) return Color.FromRgb(231, 207, 167);
            return entry.Deadline <= now.AddDays(7)
                ? Color.FromRgb(147, 188, 177)
                : Color.FromRgb(158, 190, 221);
        }

        private static string FormatTimelineCountdown(DateTime deadline, DateTime now)
        {
            TimeSpan difference = deadline - now;
            bool future = difference.TotalSeconds >= 0;
            TimeSpan absolute = difference.Duration();
            int totalMinutes = Math.Max(1, (int)Math.Floor(absolute.TotalMinutes));
            int days = totalMinutes / (24 * 60);
            int hours = (totalMinutes % (24 * 60)) / 60;
            int minutes = totalMinutes % 60;
            string value = days > 0 ? days + "d" + hours + "h" : (hours > 0 ? hours + "h" + minutes + "m" : minutes + "m");
            return future ? value : "已过 " + value;
        }

        private sealed class TimelineEntry
        {
            public string Id;
            public string Title;
            public string Game;
            public string Detail;
            public DateTime Start;
            public DateTime End;
            public DateTime Deadline;
            public bool IsGameEvent;
            public bool IsRecurring;
            public bool IsRelative;
            public string RelativeText;
            public int Urgency;
            public string SourceUrl;
            public string SourceTip;
            public Action Complete;
        }

        private static List<GameEvent> FilterGameEvents(IEnumerable<GameEvent> source, string mode, DateTime now)
        {
            DateTime rangeEnd = now.AddDays(1);
            if (string.Equals(mode, "Week", StringComparison.OrdinalIgnoreCase)) rangeEnd = now.AddDays(7);
            else if (string.Equals(mode, "Month", StringComparison.OrdinalIgnoreCase)) rangeEnd = now.AddMonths(1);
            return (source ?? new List<GameEvent>()).Where(delegate(GameEvent item)
            {
                // The game section is a rolling deadline list: show confirmed
                // cut-offs due within the selected horizon, not every activity
                // whose active interval overlaps a calendar view.
                if (!item.EndAt.HasValue || item.EndKind == GameEventTimeCertainty.Relative) return false;
                DateTime deadline = item.EndAt.Value;
                if (deadline < now) return false;
                return deadline <= rangeEnd;
            }).OrderBy(delegate(GameEvent item) { return item.EndAt ?? DateTime.MaxValue; })
                .ThenBy(delegate(GameEvent item) { return item.Title; }).ToList();
        }

        private TextBlock BuildSectionHeading(string text)
        {
            return new TextBlock
            {
                Text = text, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text,
                FontSize = Math.Max(13, _data.Settings.FontSize - 2),
                FontWeight = FontWeights.Normal, Margin = new Thickness(4, 7, 4, 3)
            };
        }

        private Expander BuildGameEventSection(string game, IEnumerable<GameEvent> source, DateTime now)
        {
            List<GameEvent> events = source.ToList();
            string groupKey = game + "/" + (_data.Settings.SortByDeadline ? CountdownVisualRules.GetBand(events[0].EndAt, now).ToString() : "all");
            string server = events[0].Server;
            string serverText = string.Equals(server, "CN", StringComparison.OrdinalIgnoreCase) ? string.Empty :
                "  ·  " + GameServerOptions.GetDisplayName(server);
            TextBlock header = new TextBlock
            {
                Text = GameIds.GetDisplayName(game) + serverText + "   " + events.Count,
                FontSize = Math.Max(12, _data.Settings.FontSize - 3), FontWeight = FontWeights.Normal,
                Foreground = Foreground, Margin = new Thickness(3, 0, 0, 0)
            };
            StackPanel content = new StackPanel();
            foreach (GameEvent item in events) content.Children.Add(BuildGameEventRow(item, now));
            var group = new Expander
            {
                Header = header, Content = content, Template = GameGroupTemplate, IsExpanded = !_collapsedGames.Contains(groupKey),
                Margin = new Thickness(0, 2, 0, 4), Padding = new Thickness(0, 1, 0, 0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Foreground = Foreground
            };
            group.Expanded += delegate { _collapsedGames.Remove(groupKey); };
            group.Collapsed += delegate { _collapsedGames.Add(groupKey); };
            return group;
        }

        private Border BuildGameEventRow(GameEvent item, DateTime now)
        {
            var details = new List<string>();
            if (item.IsStale) details.Add("旧缓存");
            if (item.EndAt.HasValue) details.Add("截止 " + item.EndAt.Value.ToString("M月d日 HH:mm"));
            if (!string.IsNullOrWhiteSpace(item.GetGachaDisplay())) details.Add(item.GetGachaDisplay());
            if (item.IsRecurring) details.Add(item.GetRecurrenceDisplay());
            if (item.StartAt.HasValue) details.Add("开始 " + item.StartAt.Value.ToString("M月d日 HH:mm"));
            string detail = string.Join("  ·  ", details);
            string tip = detail + "\n" + GameEventMerger.Tooltip(item);
            return CountdownRow(item.Title, detail, item.GetCountdownText(now), item.StartAt, item.EndAt, now,
                delegate { CompleteGameEvent(item); }, null, tip);
        }

        private Border BuildItemRow(CountdownItem item, DateTime now, bool readOnly = false)
        {
            string dateFormat = item.TargetDate.Year == now.Year ? "M月d日" : "yyyy年M月d日";
            string detail = item.TargetDate.ToString(dateFormat + (item.HasTime ? " HH:mm" : ""));
            string recurrenceText = RecurrenceRules.GetText(item);
            if (!string.IsNullOrWhiteSpace(recurrenceText)) detail += "  ·  " + recurrenceText;
            string tip = item.Title + "\n" + detail;
            if (item.RecurrenceType == RecurrenceRules.Anniversary)
                tip += "\n纪念起始日 " + AnniversaryRules.Origin(item).ToString("yyyy-MM-dd");
            if (!readOnly) tip += "\n双击编辑，右键查看更多操作";
            Button pin = null;
            Action complete = null;
            if (!readOnly)
            {
                complete = delegate { CompleteItem(item); };
                pin = IconButton(item.IsPinned ? "取消置顶" : "组内置顶", "M5,3 H15 M7,3 V9 L4,12 H16 L13,9 V3 M10,12 V18");
                pin.Margin = new Thickness(6, 0, 0, 0);
                SetSelected(pin, item.IsPinned);
                pin.Opacity = item.IsPinned ? 1 : 0.7;
                pin.Click += delegate(object sender, RoutedEventArgs e) { e.Handled = true; TogglePin(item); };
            }
            DateTime? start = readOnly || item.CreatedAt == DateTime.MinValue ? (DateTime?)null : item.CreatedAt;
            Border row = CountdownRow(item.Title, detail, item.GetCountdownText(now), start,
                CountdownVisualRules.GetDeadline(item), now, complete, pin, tip);
            if (readOnly) return row;
            row.Cursor = Cursors.Hand;
            row.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2) { e.Handled = true; EditItem(item); }
            };
            row.Tag = item;
            row.ContextMenu = BuildItemMenu(item);
            return row;
        }

        private double GetBackgroundOpacity()
        {
            double value = _data.Settings.BackgroundOpacity.HasValue ? _data.Settings.BackgroundOpacity.Value : _data.Settings.Opacity;
            return Math.Max(0, Math.Min(1, value));
        }

        private double GetCardOpacity()
        {
            double value = _data.Settings.CardOpacity.HasValue ? _data.Settings.CardOpacity.Value : GetBackgroundOpacity();
            return Math.Max(0, Math.Min(1, value));
        }

        private ContextMenu BuildItemMenu(CountdownItem item)
        {
            ContextMenu menu = new ContextMenu();
            MenuItem edit = new MenuItem { Header = "编辑" };
            MenuItem pin = new MenuItem { Header = item.IsPinned ? "取消置顶" : "置顶" };
            MenuItem complete = new MenuItem { Header = "完成" };
            MenuItem delete = new MenuItem { Header = "删除" };
            edit.Click += delegate { EditItem(item); };
            pin.Click += delegate { TogglePin(item); };
            complete.Click += delegate { CompleteItem(item); };
            delete.Click += delegate { DeleteItem(item); };
            menu.Items.Add(edit);
            menu.Items.Add(pin);
            menu.Items.Add(complete);
            menu.Items.Add(new Separator());
            menu.Items.Add(delete);
            return menu;
        }

        private void AddItem()
        {
            EditCountdownDialog dialog = new EditCountdownDialog(null);
            if (dialog.ShowDialog() != true) return;
            CountdownItem item = new CountdownItem
            {
                Title = dialog.ItemTitle,
                TargetDate = dialog.TargetDate,
                HasTime = dialog.HasTime,
                IsPinned = dialog.IsPinned,
                ReminderEnabled = dialog.ReminderEnabled,
                ReminderTime = dialog.ReminderTime,
                ReminderFired = false,
                RecurrenceType = dialog.RecurrenceType,
                RecurrenceValue = dialog.RecurrenceValue,
                RecurrenceUnit = dialog.RecurrenceUnit
            };
            _data.Items.Add(item);
            ShowSavedItem(item);
        }

        private void EditItem(CountdownItem item)
        {
            EditCountdownDialog dialog = new EditCountdownDialog(item);
            if (dialog.ShowDialog() != true) return;
            bool reminderChanged = item.TargetDate != dialog.TargetDate || item.HasTime != dialog.HasTime || item.ReminderTime != dialog.ReminderTime ||
                item.ReminderEnabled != dialog.ReminderEnabled || item.RecurrenceType != dialog.RecurrenceType ||
                item.RecurrenceValue != dialog.RecurrenceValue || item.RecurrenceUnit != dialog.RecurrenceUnit;
            item.Title = dialog.ItemTitle;
            item.TargetDate = dialog.TargetDate;
            item.HasTime = dialog.HasTime;
            item.IsPinned = dialog.IsPinned;
            item.ReminderEnabled = dialog.ReminderEnabled;
            item.ReminderTime = dialog.ReminderTime;
            item.RecurrenceType = dialog.RecurrenceType;
            item.RecurrenceValue = dialog.RecurrenceValue;
            item.RecurrenceUnit = dialog.RecurrenceUnit;
            if (reminderChanged) item.ReminderFired = false;
            item.UpdatedAt = DateTime.Now;
            ShowSavedItem(item);
        }

        private void CompleteItem(CountdownItem item)
        {
            if (RecurrenceRules.IsRecurring(item))
            {
                CountdownItem completedOccurrence = new CountdownItem
                {
                    Title = item.Title,
                    TargetDate = item.TargetDate,
                    HasTime = item.HasTime,
                    IsCompleted = true,
                    IsPinned = item.IsPinned,
                    CreatedAt = item.CreatedAt,
                    UpdatedAt = DateTime.Now,
                    CompletedAt = DateTime.Now,
                    ReminderEnabled = false,
                    ReminderTime = item.ReminderTime,
                    ReminderFired = true,
                    RecurrenceType = RecurrenceRules.None,
                    RecurrenceValue = 0,
                    RecurrenceUnit = RecurrenceRules.UnitDay
                };
                _data.Items.Add(completedOccurrence);
                item.TargetDate = RecurrenceRules.GetNextDate(item, DateTime.Now);
                item.UpdatedAt = DateTime.Now;
                item.ReminderFired = false;
                SaveAndRefresh();
                return;
            }
            item.IsCompleted = true;
            item.CompletedAt = DateTime.Now;
            item.UpdatedAt = DateTime.Now;
            SaveAndRefresh();
        }

        private void CompleteGameEvent(GameEvent item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Id)) return;
            bool completed = !item.IsCompleted;
            _gameEvents.SetCompleted(item, completed);
            _gameEventSnapshot = _gameEvents.GetSnapshotForDisplay(_data.Settings.EnabledGames, _data.Settings.GameServers, _data.Settings.GameEventSources);
            RefreshList();
        }

        private void TogglePin(CountdownItem item)
        {
            item.IsPinned = !item.IsPinned;
            item.UpdatedAt = DateTime.Now;
            SaveAndRefresh();
        }

        private void DeleteItem(CountdownItem item)
        {
            if (MessageBox.Show("删除“" + item.Title + "”？", "小倒数", MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            RememberDeletion(item);
            SaveAndRefresh();
        }

        private void OpenArchive()
        {
            ArchiveDialog dialog = new ArchiveDialog(_data.Items);
            dialog.ShowDialog();
            if (!dialog.Changed) return;
            if (dialog.DeletedItem != null) RememberDeletion(dialog.DeletedItem);
            SaveAndRefresh();
        }

        private void OpenSettings()
        {
            SettingsDialog dialog = new SettingsDialog(_data.Settings, _gameEvents);
            if (dialog.ShowDialog() != true) return;
            bool embedChanged = _data.Settings.IsEmbedded != dialog.IsEmbedded;
            _data.Settings.BackgroundOpacity = dialog.BackgroundOpacity;
            _data.Settings.CardOpacity = dialog.CardOpacity;
            _data.Settings.Opacity = dialog.BackgroundOpacity;
            _data.Settings.FontSize = dialog.TileFontSize;
            _data.Settings.BackgroundColor = dialog.BackgroundColor;
            _data.Settings.GameEventsEnabled = dialog.GameEventsEnabled;
            if (_data.Settings.ShowCodexDeadlines != dialog.ShowCodexDeadlines)
            {
                _data.Settings.CodexDeadlinesEnabled = dialog.ShowCodexDeadlines;
                _nextCodexReadUtc = DateTime.MinValue;
                _codexSnapshot = dialog.ShowCodexDeadlines ? CodexDeadlines.LoadCache(_codexCachePath) : null;
                _codexUsingCache = _codexSnapshot != null;
                _codexReadFailed = false;
            }
            _data.Settings.GameEventsRefreshHours = dialog.GameEventsRefreshHours;
            _data.Settings.EnabledGames = dialog.EnabledGames;
            _data.Settings.GameServers = dialog.GameServers;
            _data.Settings.GameEventSources = dialog.GameEventSources;
            _data.Settings.IsEmbedded = dialog.IsEmbedded;
            _data.Settings.AlwaysOnTop = dialog.AlwaysOnTop;
            _data.Settings.AutoStart = dialog.AutoStart;
            try { AutoStartManager.SetEnabled(dialog.AutoStart); }
            catch (Exception ex) { MessageBox.Show("开机启动设置失败：" + ex.Message, "小倒数"); }

            if (embedChanged)
            {
                if (_data.Settings.IsEmbedded)
                {
                    if (!_desktopHost.Embed(this))
                    {
                        // An unavailable/refreshing desktop host must not leave
                        // the WPF window as an invisible child. Fall back to a
                        // normal top-level tile and keep the setting consistent.
                        _data.Settings.IsEmbedded = false;
                        _desktopHost.Detach();
                        RecoverWindow();
                    }
                    else _desktopHost.MakeVisible(this, false);
                }
                else
                {
                    _desktopHost.Detach();
                    RecoverWindow();
                }
            }
            Topmost = !_data.Settings.IsEmbedded && _data.Settings.AlwaysOnTop;
            ApplyAppearance();
            SaveAndRefresh();
            BeginGameEventSync();
            BeginCodexSync();
            UpdateTrayText();
        }

        private void ToggleLock()
        {
            _data.Settings.IsLocked = !_data.Settings.IsLocked;
            ApplyAppearance();
            SaveData();
        }

        private void SaveAndRefresh()
        {
            SaveData();
            RefreshList();
            UpdateTrayText();
        }

        private void SaveData()
        {
            try { _storage.Save(_data); }
            catch (Exception ex)
            {
                if (IsVisible) MessageBox.Show("保存失败：" + ex.Message, "小倒数", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void WindowLoaded(object sender, RoutedEventArgs e)
        {
            if (_notifyIcon == null)
            {
                InitializeTray();
                Application.Current.SessionEnding += delegate { SaveData(); };
            }
            _timer.Start();
            AppDiagnostics.Log("Window Loaded. IsVisible=" + IsVisible + ", Handle=" + _desktopHost.WindowHandleValue + ", HandleAlive=" + _desktopHost.HasLiveWindowHandle + ", EmbeddedSetting=" + _data.Settings.IsEmbedded);
            _initializing = false;
            _desktopHost.HiddenToTray = false;
            if (_data.Settings.IsEmbedded)
            {
                bool ok = _desktopHost.Embed(this);
                if (!ok)
                {
                    _data.Settings.IsEmbedded = false;
                    Topmost = _data.Settings.AlwaysOnTop;
                    _desktopHost.Detach();
                    _desktopHost.MakeVisible(this, false);
                }
            }
            else _desktopHost.MakeVisible(this, false);
            RefreshList();
            CheckReminders();
            UpdateTrayText();
            BeginGameEventSync();
            BeginCodexSync();
            _calendars.RefreshDue();
        }

        private void BeginCodexSync()
        {
            if (!_data.Settings.ShowCodexDeadlines || _codexReadInFlight || DateTime.UtcNow < _nextCodexReadUtc) return;
            _codexReadInFlight = true;
            Task.Run(new Func<List<CountdownItem>>(CodexDeadlines.Read)).ContinueWith(task =>
            {
                bool success = task.Status == TaskStatus.RanToCompletion;
                if (!success)
                {
                    var error = task.Exception;
                    AppDiagnostics.Log("Codex deadlines unavailable: " +
                        (error == null ? "cancelled" : error.GetBaseException().Message));
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _codexReadInFlight = false;
                    if (!_data.Settings.ShowCodexDeadlines) return;
                    _codexReadFailed = !success;
                    _nextCodexReadUtc = DateTime.UtcNow.AddMinutes(success ? 15 : 5);
                    if (success)
                    {
                        _codexSnapshot = new CodexDeadlineSnapshot { SyncedAt = DateTime.UtcNow, Items = task.Result };
                        _codexUsingCache = false;
                        try { CodexDeadlines.SaveCache(_codexCachePath, _codexSnapshot); }
                        catch (Exception ex) { AppDiagnostics.Log("Codex deadlines cache save failed: " + ex.GetType().Name); }
                        AppDiagnostics.Log("Codex deadlines synced: " + _codexSnapshot.Items.Count);
                    }
                    RefreshList();
                }));
            }, TaskScheduler.Default);
        }

        private void BeginGameEventSync()
        {
            if (!_data.Settings.GameEventsEnabled || _gameEventSyncInFlight) return;
            _gameEventSnapshot = _gameEvents.GetSnapshotForDisplay(_data.Settings.EnabledGames, _data.Settings.GameServers, _data.Settings.GameEventSources);
            RefreshList();
            if (!_gameEvents.ShouldRefresh(_data.Settings.EnabledGames, _data.Settings.GameServers, _data.Settings.GameEventSources, _data.Settings.GameEventsRefreshHours, DateTime.Now)) return;
            _gameEventSyncInFlight = true;
            _gameEvents.RefreshAsync(_data.Settings.EnabledGames, _data.Settings.GameServers, _data.Settings.GameEventSources, _data.Settings.GameEventsRefreshHours, delegate(GameEventSyncSnapshot snapshot)
            {
                try
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                    {
                        _gameEventSnapshot = _gameEvents.GetSnapshotForDisplay(_data.Settings.EnabledGames, _data.Settings.GameServers, _data.Settings.GameEventSources);
                        _gameEventSyncInFlight = false;
                        RefreshList();
                    }));
                }
                catch
                {
                    _gameEventSyncInFlight = false;
                }
            });
        }

        private void WindowClosing(object sender, CancelEventArgs e)
        {
            if (!_reallyExit)
            {
                e.Cancel = true;
                AppDiagnostics.Log("External close request intercepted; keeping the tile alive.");
                return;
            }
            _timer.Stop();
            _desktopHost.Detach();
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                if (_notifyIcon.Icon != null && _notifyIcon.Icon != Drawing.SystemIcons.Application) _notifyIcon.Icon.Dispose();
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
        }

        private void SaveWindowPlacement(object sender, EventArgs e)
        {
            if (_initializing || WindowState != WindowState.Normal) return;
            _data.Settings.Left = Left;
            _data.Settings.Top = Top;
            _data.Settings.Width = Width;
            _data.Settings.Height = Height;
        }

        private void WindowPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_data.Settings.IsLocked || IsInteractiveSource(e.OriginalSource as DependencyObject))
            {
                _dragCandidate = false;
                return;
            }
            _dragCandidate = true;
            _dragStart = e.GetPosition(this);
        }

        private void WindowPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _dragCandidate = false;
        }

        private void WindowPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragCandidate || _data.Settings.IsLocked || e.LeftButton != MouseButtonState.Pressed) return;
            Point current = e.GetPosition(this);
            if (Math.Abs(current.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(current.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _dragCandidate = false;
            try
            {
                DragMove();
                SaveData();
                e.Handled = true;
            }
            catch { }
        }

        private static bool IsInteractiveSource(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null)
            {
                if (current is ButtonBase || current is TextBoxBase || current is Selector ||
                    current is ScrollBar || current is Slider || current is DatePicker || current is Thumb || current is Expander) return true;
                if (current is Visual || current is System.Windows.Media.Media3D.Visual3D)
                    current = VisualTreeHelper.GetParent(current);
                else
                {
                    FrameworkContentElement content = current as FrameworkContentElement;
                    current = content == null ? null : content.Parent;
                }
            }
            return false;
        }

        private void HideToTray()
        {
            AppDiagnostics.Log("Hide to tray requested.");
            _desktopHost.HiddenToTray = true;
            Hide();
            UpdateTrayText();
        }

        private void RecoverWindow()
        {
            AppDiagnostics.Log("Manual recovery: " + DesktopVisibilityGuard.Describe(new IntPtr(_desktopHost.WindowHandleValue)));
            _desktopHost.HiddenToTray = false;
            WindowState = WindowState.Normal;
            if (!_desktopHost.HasLiveWindowHandle)
            {
                try { Hide(); }
                catch { }
            }
            Show();
            if (_data.Settings.IsEmbedded)
            {
                if (!_desktopHost.Reembed(this)) _data.Settings.IsEmbedded = false;
            }
            _desktopHost.MakeVisible(this, !_data.Settings.IsEmbedded);
            if (!_data.Settings.IsEmbedded)
            {
                DesktopVisibilityGuard.EnsureOnScreen(new IntPtr(_desktopHost.WindowHandleValue), true);
                Activate();
            }
            UpdateTrayText();
            AppDiagnostics.Log("Recover finished. IsVisible=" + IsVisible + ", Handle=" + _desktopHost.WindowHandleValue + ", HandleAlive=" + _desktopHost.HasLiveWindowHandle);
        }

        public void RecoverFromExternalLaunch()
        {
            RecoverWindow();
        }

        private void WindowKeyDown(object sender, KeyEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && e.Key == Key.N)
            {
                e.Handled = true;
                AddItem();
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.I)
            {
                e.Handled = true;
                OpenCalendars();
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z && _deleted.Count > 0)
            {
                e.Handled = true;
                UndoDeletion();
            }
            else if (e.Key == Key.Escape)
            {
                HideToTray();
            }
        }

        private void TimerTick(object sender, EventArgs e)
        {
            BeginCodexSync();
            DateTime now = DateTime.Now;
            DateTime currentMinute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
            if (_lastRenderedMinute != currentMinute)
            {
                _lastRenderedMinute = currentMinute;
                _calendars.RefreshDue();
                if (_data.Settings.GameEventsEnabled && !_gameEventSyncInFlight)
                    BeginGameEventSync();
                else RefreshList();
            }
            else if (_periodText != null) _periodText.Text = GetPeriodText();
            CheckReminders();
        }

        private void CheckReminders()
        {
            DateTime now = DateTime.Now;
            bool changed = false;
            bool advanced = false;
            foreach (CountdownItem item in _data.Items)
            {
                if (AnniversaryRules.Advance(item, now)) advanced = true;
                if (item.IsCompleted || !item.ReminderEnabled || item.ReminderFired) continue;
                DateTime? reminder = item.GetReminderDateTime();
                if (!reminder.HasValue || reminder.Value > now) continue;
                item.ReminderFired = true;
                item.UpdatedAt = now;
                changed = true;
                if (now - reminder.Value <= TimeSpan.FromHours(24) && _notifyIcon != null)
                {
                    _notifyIcon.BalloonTipTitle = item.RecurrenceType == RecurrenceRules.Anniversary
                        ? RecurrenceRules.GetText(item) : (reminder.Value.Date == now.Date ? "今天到期" : "已到期");
                    _notifyIcon.BalloonTipText = item.Title;
                    _notifyIcon.ShowBalloonTip(6000);
                }
            }
            if (changed || advanced) SaveData();
            if (advanced) RefreshList();
        }

        private void InitializeTray()
        {
            _notifyIcon = new Forms.NotifyIcon();
            try
            {
                using (Stream stream = GetType().Assembly.GetManifestResourceStream("TileIcon"))
                using (var icon = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize))
                    _notifyIcon.Icon = (Drawing.Icon)icon.Clone();
            }
            catch { _notifyIcon.Icon = Drawing.SystemIcons.Application; }
            _notifyIcon.Text = "小倒数";
            _notifyIcon.Visible = true;
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            _trayShowItem = new Forms.ToolStripMenuItem("显示磁贴");
            Forms.ToolStripMenuItem recover = new Forms.ToolStripMenuItem("找回磁贴");
            Forms.ToolStripMenuItem add = new Forms.ToolStripMenuItem("新建倒数");
            _traySettingsItem = new Forms.ToolStripMenuItem("设置");
            _trayDesktopItem = new Forms.ToolStripMenuItem("嵌入桌面");
            _trayAutoStartItem = new Forms.ToolStripMenuItem("开机启动");
            Forms.ToolStripMenuItem restore = new Forms.ToolStripMenuItem("从备份恢复…");
            Forms.ToolStripMenuItem diagnostics = new Forms.ToolStripMenuItem("复制桌面诊断");
            Forms.ToolStripMenuItem exit = new Forms.ToolStripMenuItem("退出");
            _trayShowItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ShowOrHide)); };
            recover.Click += delegate { Dispatcher.BeginInvoke(new Action(RecoverWindow)); };
            add.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { ShowWindow(); AddItem(); })); };
            _traySettingsItem.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { ShowWindow(); OpenSettings(); })); };
            _trayDesktopItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleDesktopFromTray)); };
            _trayAutoStartItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleAutoStartFromTray)); };
            restore.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { ShowWindow(); RestoreBackup(); })); };
            diagnostics.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { _desktopHost.CopyDiagnostics(); })); };
            exit.Click += delegate { Dispatcher.BeginInvoke(new Action(ExitApplication)); };
            menu.Items.Add(_trayShowItem);
            menu.Items.Add(recover);
            menu.Items.Add(add);
            menu.Items.Add(_traySettingsItem);
            menu.Items.Add(restore);
            menu.Items.Add(diagnostics);
            menu.Items.Add(ReleaseUpdates.TrayItem(Dispatcher));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(_trayDesktopItem);
            menu.Items.Add(_trayAutoStartItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exit);
            menu.Opening += delegate { UpdateTrayText(); };
            _notifyIcon.ContextMenuStrip = menu;
            _notifyIcon.MouseClick += delegate(object sender, Forms.MouseEventArgs args)
            {
                if (args.Button == Forms.MouseButtons.Left)
                    Dispatcher.BeginInvoke(new Action(RecoverWindow));
            };
            UpdateTrayText();
        }

        private void UpdateTrayText()
        {
            if (_notifyIcon == null) return;
            int active = _data.Items.Count(delegate(CountdownItem item) { return !item.IsCompleted; });
            _notifyIcon.Text = "小倒数 · " + active + " 项进行中";
            if (_trayShowItem != null) _trayShowItem.Text = _desktopHost.IsShowing ? "隐藏磁贴" : "显示磁贴";
            if (_trayDesktopItem != null) _trayDesktopItem.Checked = _data.Settings.IsEmbedded;
            if (_trayDesktopItem != null) _trayDesktopItem.Text = DesktopEnvironment.IsThirdPartyDesktopActive() ? "桌面嵌入（酷呆）" : "桌面嵌入";
            if (_trayAutoStartItem != null) _trayAutoStartItem.Checked = AutoStartManager.IsEnabled();
        }

        private void ShowOrHide()
        {
            if (_desktopHost.IsShowing) HideToTray(); else RecoverWindow();
        }

        private void ShowWindow()
        {
            RecoverWindow();
        }

        private void ToggleDesktopFromTray()
        {
            if (_desktopHost.HiddenToTray) RecoverWindow();
            _data.Settings.IsEmbedded = !_data.Settings.IsEmbedded;
            if (_data.Settings.IsEmbedded)
            {
                if (!_desktopHost.Embed(this))
                {
                    _data.Settings.IsEmbedded = false;
                    _desktopHost.Detach();
                    RecoverWindow();
                }
                else _desktopHost.MakeVisible(this, false);
            }
            else { _desktopHost.Detach(); RecoverWindow(); }
            Topmost = !_data.Settings.IsEmbedded && _data.Settings.AlwaysOnTop;
            SaveData();
            UpdateTrayText();
        }

        private void ToggleAutoStartFromTray()
        {
            try
            {
                bool enabled = !AutoStartManager.IsEnabled();
                AutoStartManager.SetEnabled(enabled);
                _data.Settings.AutoStart = enabled;
                SaveData();
            }
            catch (Exception ex)
            {
                MessageBox.Show("开机启动设置失败：" + ex.Message, "小倒数");
            }
            UpdateTrayText();
        }

        private void ExitApplication()
        {
            try { _storage.Save(_data); }
            catch (Exception ex)
            {
                if (MessageBox.Show("保存失败，退出后将丢失未保存的更改。\n" + ex.Message + "\n\n仍要退出吗？",
                    "小倒数", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
            }
            _reallyExit = true;
            Close();
            Application.Current.Shutdown();
        }
    }
}
