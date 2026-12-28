using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace LittleCountdown
{
    internal sealed class IcsSubscriptionDialog : Window
    {
        private readonly IcsSubscriptions _subscriptions;
        private readonly StackPanel _feeds = new StackPanel();
        private readonly TextBox _name = Field("日历名称", 32);
        private readonly TextBox _address = Field("日历地址或文件", 4096);
        private readonly TextBlock _preview = Hint("");
        private readonly TextBlock _warning = Hint("");
        private readonly Button _browse = UiFactory.Button("选择文件", 94);
        private readonly Button _test = UiFactory.Button("测试并预览", 108);
        private readonly Button _save = UiFactory.Button("添加订阅", 94);
        private IcsPreview _result;
        private string _normalized;
        private bool _checking;

        public IcsSubscriptionDialog(IcsSubscriptions subscriptions)
        {
            _subscriptions = subscriptions;
            UiFactory.ConfigureDialog(this, "日历订阅 · 小倒数", 570, 598);
            MaxHeight = SystemParameters.WorkArea.Height;
            MaxWidth = SystemParameters.WorkArea.Width;
            var dock = new DockPanel { Margin = new Thickness(22, 12, 22, 16) };
            Content = dock;
            var close = UiFactory.Button("关闭", 84);
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.Margin = new Thickness(0, 12, 0, 0);
            close.IsCancel = true;
            DockPanel.SetDock(close, Dock.Bottom);
            dock.Children.Add(close);
            var panel = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            dock.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            panel.Children.Add(UiFactory.SectionTitle("添加日历"));
            panel.Children.Add(Hint("按开始时间倒数，全天事项保留到当天结束。仅显示单次日程，重复日程需先在来源展开。"));
            var form = new StackPanel { IsEnabled = !_subscriptions.ReadOnly };
            panel.Children.Add(form);
            form.Children.Add(UiFactory.Label("日历名称"));
            form.Children.Add(_name);
            form.Children.Add(UiFactory.Label("HTTPS 或 webcal 订阅地址，也可选本地 .ics 文件"));
            var addressLine = new DockPanel();
            DockPanel.SetDock(_browse, Dock.Right);
            addressLine.Children.Add(_browse);
            addressLine.Children.Add(_address);
            form.Children.Add(addressLine);
            form.Children.Add(Hint("每 6 小时刷新。地址和日程仅保存在本机，请勿分享含私人令牌的配置或截图。"));
            form.Children.Add(_preview);
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 0, 0)
            };
            buttons.Children.Add(_test);
            buttons.Children.Add(_save);
            form.Children.Add(buttons);
            panel.Children.Add(UiFactory.SectionTitle("我的订阅"));
            _warning.Foreground = UiFactory.Brush("#9A493A");
            panel.Children.Add(_warning);
            panel.Children.Add(_feeds);

            _browse.Click += Browse;
            _test.Click += Preview;
            _save.Click += Add;
            _address.TextChanged += delegate { ResetPreview(); };
            _name.TextChanged += delegate { UpdateButtons(); };
            _subscriptions.Changed += Rebuild;
            _subscriptions.RefreshStarted += Rebuild;
            Closed += delegate
            {
                _subscriptions.Changed -= Rebuild;
                _subscriptions.RefreshStarted -= Rebuild;
            };
            Loaded += delegate { _name.Focus(); };
            Rebuild();
            ResetPreview();
        }

        private static TextBox Field(string title, int max)
        {
            var field = new TextBox
            {
                Height = 32, Padding = new Thickness(6, 0, 6, 0), MaxLength = max,
                VerticalContentAlignment = VerticalAlignment.Center, FontSize = 13
            };
            System.Windows.Automation.AutomationProperties.SetName(field, title);
            return field;
        }

        private static TextBlock Hint(string text)
        {
            return new TextBlock
            {
                Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                Foreground = UiFactory.Brush("#466469"), Margin = new Thickness(0, 4, 0, 5)
            };
        }

        private void ResetPreview()
        {
            _result = null;
            _preview.Text = "";
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            _test.IsEnabled = !_checking && !string.IsNullOrWhiteSpace(_address.Text);
            _save.IsEnabled = !_checking && _result != null && _result.Events != null && !string.IsNullOrWhiteSpace(_name.Text);
            _browse.IsEnabled = !_checking;
            _address.IsReadOnly = _checking;
        }

        private void Browse(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "日历文件 (*.ics)|*.ics", CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            _address.Text = dialog.FileName;
            string name = Path.GetFileNameWithoutExtension(dialog.FileName);
            if (_name.Text.Trim() == "" && name.Length <= _name.MaxLength) _name.Text = name;
        }

        private async void Preview(object sender, RoutedEventArgs e)
        {
            ResetPreview();
            _checking = true;
            UpdateButtons();
            _preview.Text = "正在读取日历…";
            try
            {
                _normalized = IcsCalendar.Normalize(_address.Text);
                _result = await Task.Run(() => IcsCalendar.Fetch(_normalized));
                if (_result.Events == null) { _preview.Text = _result.Note; return; }
                string message = "可用日程 " + _result.Events.Count + " 条";
                foreach (var item in _result.Events.Take(3))
                    message += "\n" + item.Start.ToString(item.AllDay ? "yyyy-MM-dd 全天" : "yyyy-MM-dd HH:mm") + "  " + item.Title;
                if (_result.Note != "") message += "\n" + _result.Note;
                if (string.IsNullOrWhiteSpace(_name.Text)) message += "\n填写上方日历名称即可添加。";
                _preview.Text = message;
            }
            catch (InvalidDataException error) { _preview.Text = error.Message; }
            catch (Exception) { _preview.Text = "无法读取该地址或文件。"; }
            finally
            {
                _checking = false;
                UpdateButtons();
            }
        }

        private void Add(object sender, RoutedEventArgs e)
        {
            string message = _subscriptions.Add(_name.Text.Trim(), _normalized, _result);
            if (message != null) { _preview.Text = message; return; }
            _address.Clear();
            _name.Clear();
            _preview.Text = "已添加订阅。返回日、周或月视图查看相应时间范围的日程。";
        }

        private void Rebuild()
        {
            _warning.Text = _subscriptions.StorageWarning ?? "";
            _warning.Visibility = string.IsNullOrEmpty(_warning.Text) ? Visibility.Collapsed : Visibility.Visible;
            _feeds.Children.Clear();
            if (!_subscriptions.Feeds.Any()) _feeds.Children.Add(Hint("尚未添加日历。"));
            foreach (var feed in _subscriptions.Feeds)
            {
                var panel = new StackPanel();
                var row = new DockPanel();
                var actions = new StackPanel { Orientation = Orientation.Horizontal };
                DockPanel.SetDock(actions, Dock.Right);
                row.Children.Add(actions);
                var label = UiFactory.Label(feed.Name);
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                label.ToolTip = feed.Name;
                row.Children.Add(label);
                var refresh = UiFactory.Button(_subscriptions.IsBusy(feed) ? "刷新中" : "刷新", 72);
                refresh.IsEnabled = feed.Enabled && !_subscriptions.IsBusy(feed);
                refresh.Click += delegate { _subscriptions.Refresh(feed); };
                var toggle = UiFactory.Button(feed.Enabled ? "停用" : "启用", 66);
                toggle.Click += delegate
                {
                    _subscriptions.Replace(feed, feed.Toggle());
                    _subscriptions.RefreshDue();
                };
                var remove = UiFactory.Button("移除", 66);
                remove.Click += delegate
                {
                    if (MessageBox.Show(this, "移除日历「" + feed.Name + "」和本地订阅缓存？原始日历会保留。",
                        "小倒数", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                        _subscriptions.Replace(feed, null);
                };
                actions.Children.Add(refresh);
                actions.Children.Add(toggle);
                actions.Children.Add(remove);
                panel.Children.Add(row);
                string note = feed.Enabled ? "上次成功 " + feed.LastSuccess.ToLocalTime().ToString("M-d HH:mm") : "已停用，不再刷新";
                if (feed.Enabled && feed.Failed) note += " · 已保留缓存，30 分钟后重试";
                if (feed.Enabled && !string.IsNullOrEmpty(feed.Note)) note += "\n" + feed.Note;
                panel.Children.Add(Hint(note));
                _feeds.Children.Add(UiFactory.SoftCard(panel));
            }
        }
    }
}
