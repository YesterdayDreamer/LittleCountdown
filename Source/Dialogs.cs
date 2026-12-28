using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace LittleCountdown
{
    internal static class UiFactory
    {
        internal static readonly FontFamily MainFont = new FontFamily("Microsoft YaHei UI");

        internal static SolidColorBrush Brush(string value)
        {
            try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)); }
            catch { return new SolidColorBrush(Colors.Black); }
        }

        internal static SolidColorBrush Brush(Color value)
        {
            SolidColorBrush brush = new SolidColorBrush(value);
            brush.Freeze();
            return brush;
        }

        internal static Button Button(string text, double width)
        {
            Button button = new Button();
            button.Content = text;
            button.Width = width;
            button.Height = 32;
            button.Margin = new Thickness(5, 0, 0, 0);
            button.Padding = new Thickness(10, 3, 10, 3);
            button.FontFamily = MainFont;
            button.Cursor = Cursors.Hand;
            return button;
        }

        internal static TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = MainFont,
                FontSize = 13,
                Margin = new Thickness(0, 7, 0, 5),
                Foreground = Brush("#395157")
            };
        }

        internal static TextBlock SectionTitle(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = MainFont,
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Foreground = Brush("#367771"),
                Margin = new Thickness(0, 16, 0, 5)
            };
        }

        internal static Border SoftCard(UIElement child)
        {
            return new Border
            {
                Background = Brush("#66FFFFFF"),
                BorderBrush = Brush("#305F968F"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 5),
                Child = child
            };
        }

        internal static Style SlimScrollBarStyle()
        {
            Style style = new Style(typeof(ScrollBar));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 7.0));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(UIElement.OpacityProperty, 0.0));
            style.Setters.Add(new Setter(Control.TemplateProperty, SlimScrollBarTemplate()));

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.86));
            style.Triggers.Add(hover);
            return style;
        }

        private static ControlTemplate SlimScrollBarTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                "<Grid><Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True' " +
                "Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' " +
                "Value='{TemplateBinding Value}' ViewportSize='{TemplateBinding ViewportSize}'>" +
                "<Track.Thumb><Thumb MinHeight='28'><Thumb.Template>" +
                "<ControlTemplate TargetType='{x:Type Thumb}'><Border Margin='1' CornerRadius='4' Background='#8A607F81'/>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        private static ControlTemplate SlimThumbTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(Thumb));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.MarginProperty, new Thickness(1, 1, 1, 1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, Brush("#8A607F81"));
            template.VisualTree = border;
            return template;
        }

        internal static void ConfigureDialog(Window window, string title, double width, double height)
        {
            window.Title = title;
            window.Width = width;
            window.Height = height;
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.ResizeMode = ResizeMode.NoResize;
            window.ShowInTaskbar = false;
            window.Topmost = true;
            window.FontFamily = MainFont;
            window.Background = Brush("#F6FAF8");
        }
    }

    public sealed class EditCountdownDialog : Window
    {
        private readonly TextBox _titleBox;
        private readonly DatePicker _datePicker;
        private readonly CheckBox _hasTimeBox;
        private readonly ComboBox _hourBox;
        private readonly ComboBox _minuteBox;
        private readonly CheckBox _pinBox;
        private readonly CheckBox _reminderBox;
        private readonly ComboBox _timeBox;
        private readonly ComboBox _recurrenceTypeBox;
        private readonly ComboBox _recurrenceValueBox;
        private readonly ComboBox _recurrenceUnitBox;
        private readonly CountdownItem _editingItem;
        private readonly TextBlock _dateLabel;
        private readonly TextBlock _anniversaryPreview;

        public string ItemTitle { get; private set; }
        public DateTime TargetDate { get; private set; }
        public bool HasTime { get; private set; }
        public bool IsPinned { get; private set; }
        public bool ReminderEnabled { get; private set; }
        public string ReminderTime { get; private set; }
        public string RecurrenceType { get; private set; }
        public int RecurrenceValue { get; private set; }
        public string RecurrenceUnit { get; private set; }

        public EditCountdownDialog(CountdownItem item)
        {
            _editingItem = item;
            bool editing = item != null;
            UiFactory.ConfigureDialog(this, editing ? "编辑倒数" : "新建倒数", 440, editing ? 535 : 570);

            Grid root = new Grid { Margin = new Thickness(24) };
            for (int i = 0; i < 7; i++) root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock heading = new TextBlock
            {
                Text = editing ? "编辑倒数事项" : "添加一个重要日子",
                FontSize = 22,
                FontWeight = FontWeights.Normal,
                Foreground = UiFactory.Brush("#263C42"),
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            StackPanel titlePanel = new StackPanel();
            titlePanel.Children.Add(UiFactory.Label("事项名称"));
            _titleBox = new TextBox
            {
                Height = 36,
                FontSize = 15,
                Padding = new Thickness(8, 5, 8, 5),
                MaxLength = 120,
                Text = editing ? item.Title : string.Empty
            };
            titlePanel.Children.Add(_titleBox);
            if (!editing) AddTimeSuggestion(titlePanel);
            Grid.SetRow(titlePanel, 1);
            root.Children.Add(titlePanel);

            StackPanel datePanel = new StackPanel();
            _dateLabel = UiFactory.Label("目标日期");
            datePanel.Children.Add(_dateLabel);
            _datePicker = new DatePicker
            {
                Height = 34,
                FontSize = 14,
                SelectedDate = editing ? AnniversaryRules.Origin(item) : DateTime.Today.AddDays(1)
            };
            datePanel.Children.Add(_datePicker);
            Grid.SetRow(datePanel, 2);
            root.Children.Add(datePanel);

            Grid precisionGrid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            precisionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            precisionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            precisionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            precisionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            _hasTimeBox = new CheckBox
            {
                Content = "精确到时间",
                VerticalAlignment = VerticalAlignment.Center,
                IsChecked = editing && item.HasTime
            };
            precisionGrid.Children.Add(_hasTimeBox);
            _hourBox = new ComboBox { Height = 30, Margin = new Thickness(14, 0, 0, 0) };
            _minuteBox = new ComboBox { Height = 30, Margin = new Thickness(5, 0, 0, 0) };
            for (int hour = 0; hour < 24; hour++) _hourBox.Items.Add(hour.ToString("00"));
            for (int minute = 0; minute < 60; minute++) _minuteBox.Items.Add(minute.ToString("00"));
            DateTime initialTime = editing && item.HasTime ? item.TargetDate : DateTime.Now.AddHours(1);
            _hourBox.SelectedIndex = initialTime.Hour;
            _minuteBox.SelectedIndex = initialTime.Minute;
            Grid.SetColumn(_hourBox, 1);
            precisionGrid.Children.Add(_hourBox);
            TextBlock colon = new TextBlock { Text = ":", FontSize = 17, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) };
            Grid.SetColumn(colon, 2);
            precisionGrid.Children.Add(colon);
            Grid.SetColumn(_minuteBox, 3);
            precisionGrid.Children.Add(_minuteBox);
            Grid.SetRow(precisionGrid, 3);
            root.Children.Add(precisionGrid);

            _pinBox = new CheckBox
            {
                Content = "置顶显示",
                Margin = new Thickness(0, 14, 0, 8),
                IsChecked = editing && item.IsPinned
            };
            Grid.SetRow(_pinBox, 4);
            root.Children.Add(_pinBox);

            Grid reminderGrid = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            reminderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            reminderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            _reminderBox = new CheckBox
            {
                Content = "到期日提醒",
                VerticalAlignment = VerticalAlignment.Center,
                IsChecked = editing && item.ReminderEnabled
            };
            reminderGrid.Children.Add(_reminderBox);
            _timeBox = new ComboBox { Height = 30, Margin = new Thickness(15, 0, 0, 0) };
            foreach (string time in new[] { "08:00", "09:00", "10:00", "12:00", "15:00", "18:00", "20:00" })
                _timeBox.Items.Add(time);
            SelectReminderTime(editing ? (item.HasTime ? item.TargetDate.ToString("HH:mm") : item.ReminderTime) : "09:00");
            _hasTimeBox.Checked += delegate { UpdateTimeControls(); };
            _hasTimeBox.Unchecked += delegate
            {
                SelectReminderTime(_hourBox.SelectedIndex.ToString("00") + ":" + _minuteBox.SelectedIndex.ToString("00"));
                UpdateTimeControls();
            };
            _reminderBox.Checked += delegate { UpdateTimeControls(); };
            _reminderBox.Unchecked += delegate { UpdateTimeControls(); };
            Grid.SetColumn(_timeBox, 1);
            reminderGrid.Children.Add(_timeBox);
            Grid.SetRow(reminderGrid, 5);
            root.Children.Add(reminderGrid);
            UpdateTimeControls();

            Grid recurrenceGrid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            recurrenceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(135) });
            recurrenceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            recurrenceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _recurrenceTypeBox = new ComboBox { Height = 32 };
            _recurrenceTypeBox.Items.Add(new ComboBoxItem { Content = "不重复", Tag = RecurrenceRules.None });
            _recurrenceTypeBox.Items.Add(new ComboBoxItem { Content = "每周", Tag = RecurrenceRules.Weekly });
            _recurrenceTypeBox.Items.Add(new ComboBoxItem { Content = "每月指定日期", Tag = RecurrenceRules.MonthlyDay });
            _recurrenceTypeBox.Items.Add(new ComboBoxItem { Content = "每月最后一天", Tag = RecurrenceRules.MonthlyEnd });
            _recurrenceTypeBox.Items.Add(new ComboBoxItem { Content = "每隔一段时间", Tag = RecurrenceRules.Interval });
            _recurrenceTypeBox.Items.Add(new ComboBoxItem { Content = "周年纪念日", Tag = RecurrenceRules.Anniversary });
            string initialType = editing && !string.IsNullOrWhiteSpace(item.RecurrenceType) ? item.RecurrenceType : RecurrenceRules.None;
            foreach (ComboBoxItem option in _recurrenceTypeBox.Items)
            {
                if (Convert.ToString(option.Tag) == initialType) { _recurrenceTypeBox.SelectedItem = option; break; }
            }
            if (_recurrenceTypeBox.SelectedIndex < 0) _recurrenceTypeBox.SelectedIndex = 0;
            recurrenceGrid.Children.Add(_recurrenceTypeBox);

            _recurrenceValueBox = new ComboBox { Height = 32, Margin = new Thickness(12, 0, 0, 0) };
            Grid.SetColumn(_recurrenceValueBox, 1);
            recurrenceGrid.Children.Add(_recurrenceValueBox);
            _recurrenceUnitBox = new ComboBox { Height = 32, Margin = new Thickness(8, 0, 0, 0) };
            _recurrenceUnitBox.Items.Add(new ComboBoxItem { Content = "天", Tag = RecurrenceRules.UnitDay });
            _recurrenceUnitBox.Items.Add(new ComboBoxItem { Content = "小时", Tag = RecurrenceRules.UnitHour });
            _recurrenceUnitBox.Items.Add(new ComboBoxItem { Content = "分钟", Tag = RecurrenceRules.UnitMinute });
            Grid.SetColumn(_recurrenceUnitBox, 2);
            recurrenceGrid.Children.Add(_recurrenceUnitBox);
            _anniversaryPreview = UiFactory.Label(string.Empty);
            _anniversaryPreview.Margin = new Thickness(12, 0, 0, 0);
            _anniversaryPreview.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_anniversaryPreview, 1);
            Grid.SetColumnSpan(_anniversaryPreview, 2);
            recurrenceGrid.Children.Add(_anniversaryPreview);
            _datePicker.SelectedDateChanged += delegate { UpdateAnniversaryPreview(); };
            _recurrenceTypeBox.SelectionChanged += delegate
            {
                string type = GetSelectedRecurrenceType();
                int defaultValue = type == RecurrenceRules.Weekly ? (int)(_datePicker.SelectedDate ?? DateTime.Today).DayOfWeek :
                    (type == RecurrenceRules.Interval ? 1 : (_datePicker.SelectedDate ?? DateTime.Today).Day);
                PopulateRecurrenceValues(type, defaultValue);
                if (type == RecurrenceRules.Interval && _recurrenceUnitBox.SelectedIndex < 0) _recurrenceUnitBox.SelectedIndex = 0;
                UpdateRecurrenceTimeRequirement();
            };
            PopulateRecurrenceValues(initialType, editing ? item.RecurrenceValue : (int)(_datePicker.SelectedDate ?? DateTime.Today).DayOfWeek);
            string initialUnit = editing && !string.IsNullOrWhiteSpace(item.RecurrenceUnit) ? item.RecurrenceUnit : RecurrenceRules.UnitDay;
            foreach (ComboBoxItem unitOption in _recurrenceUnitBox.Items)
            {
                if (Convert.ToString(unitOption.Tag) == initialUnit) { _recurrenceUnitBox.SelectedItem = unitOption; break; }
            }
            if (_recurrenceUnitBox.SelectedIndex < 0) _recurrenceUnitBox.SelectedIndex = 0;
            _recurrenceUnitBox.SelectionChanged += delegate { UpdateRecurrenceTimeRequirement(); };
            UpdateRecurrenceTimeRequirement();
            Grid.SetRow(recurrenceGrid, 6);
            root.Children.Add(recurrenceGrid);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 18, 0, 0)
            };
            Button cancel = UiFactory.Button("取消", 78);
            Button save = UiFactory.Button("保存", 88);
            save.IsDefault = true;
            cancel.IsCancel = true;
            save.Click += SaveClick;
            buttons.Children.Add(cancel);
            buttons.Children.Add(save);
            Grid.SetRow(buttons, 8);
            root.Children.Add(buttons);

            Content = root;
            Loaded += delegate { _titleBox.Focus(); _titleBox.SelectAll(); };
        }

        private void SaveClick(object sender, RoutedEventArgs e)
        {
            string title = _titleBox.Text.Trim();
            if (title.Length == 0)
            {
                MessageBox.Show(this, "请输入事项名称。", "小倒数", MessageBoxButton.OK, MessageBoxImage.Information);
                _titleBox.Focus();
                return;
            }
            if (!_datePicker.SelectedDate.HasValue)
            {
                MessageBox.Show(this, "请选择目标日期。", "小倒数", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            ItemTitle = title;
            TargetDate = _datePicker.SelectedDate.Value.Date;
            HasTime = _hasTimeBox.IsChecked == true;
            IsPinned = _pinBox.IsChecked == true;
            ReminderEnabled = _reminderBox.IsChecked == true;
            ReminderTime = _timeBox.SelectedItem as string ?? "09:00";
            RecurrenceType = GetSelectedRecurrenceType();
            ComboBoxItem recurrenceValue = _recurrenceValueBox.SelectedItem as ComboBoxItem;
            RecurrenceValue = recurrenceValue == null ? 0 : Convert.ToInt32(recurrenceValue.Tag);
            RecurrenceUnit = GetSelectedRecurrenceUnit();
            if (RecurrenceType == RecurrenceRules.Anniversary)
            {
                if (TargetDate.Year == 9999)
                {
                    MessageBox.Show(this, "请选择 9999 年之前的纪念起始日。", "小倒数", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                RecurrenceValue = AnniversaryRules.DateKey(TargetDate);
                TargetDate = AnniversaryRules.ForEditor(_editingItem, TargetDate, DateTime.Today);
            }
            else TargetDate = RecurrenceRules.AlignOnOrAfter(TargetDate, RecurrenceType, RecurrenceValue);
            if (HasTime)
            {
                TargetDate = TargetDate.AddHours(_hourBox.SelectedIndex).AddMinutes(_minuteBox.SelectedIndex);
                ReminderTime = TargetDate.ToString("HH:mm");
            }
            DialogResult = true;
        }

        private void AddTimeSuggestion(StackPanel panel)
        {
            const string hint = "可输入「明天下午三点交材料」快速设置时间";
            var suggestion = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Left, Height = 28,
                Margin = new Thickness(0, 3, 0, 0), Padding = new Thickness(3, 0, 3, 0),
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = UiFactory.Brush("#296E69"), IsEnabled = false, Content = hint,
                Cursor = Cursors.Hand
            };
            panel.Children.Add(suggestion);
            _titleBox.TextChanged += delegate
            {
                var choice = QuickCountdown.Parse(_titleBox.Text, DateTime.Today);
                suggestion.Tag = choice;
                suggestion.IsEnabled = choice != null;
                suggestion.Content = choice == null ? hint : "应用 " + choice.Target.ToString("M月d日 HH:mm") + " 并开启提醒  ›";
                suggestion.ToolTip = choice == null ? null : "事项名称将保留为「" + choice.Title + "」";
            };
            suggestion.Click += delegate
            {
                var choice = suggestion.Tag as QuickCountdown;
                if (choice == null) return;
                _datePicker.SelectedDate = choice.Target.Date;
                _hourBox.SelectedIndex = choice.Target.Hour;
                _minuteBox.SelectedIndex = choice.Target.Minute;
                _hasTimeBox.IsChecked = true;
                _reminderBox.IsChecked = true;
                _titleBox.Text = choice.Title;
                _titleBox.Focus();
                _titleBox.CaretIndex = _titleBox.Text.Length;
            };
        }

        private void SelectReminderTime(string value)
        {
            TimeSpan time;
            if (!TimeSpan.TryParse(value, out time) || time < TimeSpan.Zero || time >= TimeSpan.FromDays(1))
                time = TimeSpan.FromHours(9);
            string label = time.Hours.ToString("00") + ":" + time.Minutes.ToString("00");
            if (!_timeBox.Items.Contains(label)) _timeBox.Items.Add(label);
            _timeBox.SelectedItem = label;
        }

        private void UpdateTimeControls()
        {
            bool precise = _hasTimeBox.IsChecked == true;
            _hourBox.IsEnabled = precise;
            _minuteBox.IsEnabled = precise;
            _timeBox.IsEnabled = _reminderBox.IsChecked == true && !precise;
            _timeBox.ToolTip = precise ? "精确到时间时，将在目标时刻提醒" : null;
        }

        private string GetSelectedRecurrenceType()
        {
            ComboBoxItem option = _recurrenceTypeBox.SelectedItem as ComboBoxItem;
            return option == null ? RecurrenceRules.None : Convert.ToString(option.Tag);
        }

        private string GetSelectedRecurrenceUnit()
        {
            ComboBoxItem option = _recurrenceUnitBox.SelectedItem as ComboBoxItem;
            return option == null ? RecurrenceRules.UnitDay : Convert.ToString(option.Tag);
        }

        private void UpdateAnniversaryPreview()
        {
            bool anniversary = GetSelectedRecurrenceType() == RecurrenceRules.Anniversary;
            _dateLabel.Text = anniversary ? "纪念起始日（填写最初的日期）" : "目标日期";
            _anniversaryPreview.Visibility = anniversary ? Visibility.Visible : Visibility.Collapsed;
            if (!anniversary) return;
            _anniversaryPreview.Text = "请选择纪念起始日";
            if (!_datePicker.SelectedDate.HasValue) return;
            DateTime origin = _datePicker.SelectedDate.Value;
            if (origin.Month == 2 && origin.Day == 29)
                _dateLabel.Text = "纪念起始日（平年按 2 月 28 日计算）";
            DateTime next = AnniversaryRules.ForEditor(_editingItem, origin, DateTime.Today);
            _anniversaryPreview.Text = next.ToString("yyyy-MM-dd") + "  ·  " + AnniversaryRules.Caption(origin, next);
        }

        private void UpdateRecurrenceTimeRequirement()
        {
            UpdateAnniversaryPreview();
            bool anniversary = GetSelectedRecurrenceType() == RecurrenceRules.Anniversary;
            bool needsTime = GetSelectedRecurrenceType() == RecurrenceRules.Interval &&
                (GetSelectedRecurrenceUnit() == RecurrenceRules.UnitHour || GetSelectedRecurrenceUnit() == RecurrenceRules.UnitMinute);
            if (needsTime) _hasTimeBox.IsChecked = true;
            if (anniversary) _hasTimeBox.IsChecked = false;
            _hasTimeBox.IsEnabled = !needsTime && !anniversary;
            _hasTimeBox.ToolTip = needsTime ? "按小时或分钟重复必须设置起始时间" :
                (anniversary ? "纪念日全天显示，可单独选择提醒时间" : null);
            _reminderBox.Content = anniversary ? "纪念日提醒" : "到期日提醒";
            UpdateTimeControls();
        }

        private void PopulateRecurrenceValues(string recurrenceType, int selectedValue)
        {
            _recurrenceValueBox.Items.Clear();
            if (recurrenceType == RecurrenceRules.Weekly)
            {
                string[] labels = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
                for (int i = 0; i < labels.Length; i++)
                    _recurrenceValueBox.Items.Add(new ComboBoxItem { Content = labels[i], Tag = i });
                _recurrenceValueBox.SelectedIndex = Math.Max(0, Math.Min(6, selectedValue));
                _recurrenceValueBox.Visibility = Visibility.Visible;
            }
            else if (recurrenceType == RecurrenceRules.MonthlyDay)
            {
                for (int day = 1; day <= 31; day++)
                    _recurrenceValueBox.Items.Add(new ComboBoxItem { Content = day + " 日", Tag = day });
                _recurrenceValueBox.SelectedIndex = Math.Max(1, Math.Min(31, selectedValue)) - 1;
                _recurrenceValueBox.Visibility = Visibility.Visible;
            }
            else if (recurrenceType == RecurrenceRules.Interval)
            {
                for (int amount = 1; amount <= 999; amount++)
                    _recurrenceValueBox.Items.Add(new ComboBoxItem { Content = amount.ToString(), Tag = amount });
                _recurrenceValueBox.SelectedIndex = Math.Max(1, Math.Min(999, selectedValue)) - 1;
                _recurrenceValueBox.Visibility = Visibility.Visible;
                _recurrenceUnitBox.Visibility = Visibility.Visible;
            }
            else
            {
                _recurrenceValueBox.Visibility = Visibility.Hidden;
                _recurrenceValueBox.SelectedIndex = -1;
                _recurrenceUnitBox.Visibility = Visibility.Hidden;
            }
            if (recurrenceType != RecurrenceRules.Interval) _recurrenceUnitBox.Visibility = Visibility.Hidden;
        }
    }

    internal sealed class ColorChoice
    {
        public string Name { get; private set; }
        public string Value { get; private set; }

        public ColorChoice(string name, string value)
        {
            Name = name;
            Value = value;
        }

        public override string ToString() { return Name; }
    }

    public sealed class SettingsDialog : Window
    {
        private readonly Slider _backgroundOpacitySlider;
        private readonly Slider _cardOpacitySlider;
        private readonly Slider _fontSlider;
        private readonly ComboBox _colorBox;
        private readonly TextBlock _backgroundOpacityLabel;
        private readonly TextBlock _cardOpacityLabel;
        private readonly CheckBox _embeddedBox;
        private readonly CheckBox _topmostBox;
        private readonly CheckBox _autoStartBox;
        private readonly CheckBox _gameEventsBox;
        private readonly CheckBox _codexDeadlinesBox;
        private readonly ComboBox _gameRefreshBox;
        private readonly Dictionary<string, CheckBox> _gameBoxes;
        private readonly Dictionary<string, ComboBox> _gameServerBoxes;
        private readonly Dictionary<string, List<CheckBox>> _gameSourceBoxes;

        public double BackgroundOpacity { get; private set; }
        public double CardOpacity { get; private set; }
        public double TileFontSize { get; private set; }
        public string BackgroundColor { get; private set; }
        public bool IsEmbedded { get; private set; }
        public bool AlwaysOnTop { get; private set; }
        public bool AutoStart { get; private set; }
        public bool GameEventsEnabled { get; private set; }
        public bool ShowCodexDeadlines { get; private set; }
        public int GameEventsRefreshHours { get; private set; }
        public List<string> EnabledGames { get; private set; }
        public Dictionary<string, string> GameServers { get; private set; }
        public Dictionary<string, string> GameEventSources { get; private set; }

        public SettingsDialog(TileSettings settings) : this(settings, null) { }

        internal SettingsDialog(TileSettings settings, GameEventService service)
        {
            UiFactory.ConfigureDialog(this, "磁贴设置", 650, 760);
            _gameBoxes = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
            _gameServerBoxes = new Dictionary<string, ComboBox>(StringComparer.OrdinalIgnoreCase);
            _gameSourceBoxes = new Dictionary<string, List<CheckBox>>(StringComparer.OrdinalIgnoreCase);
            StackPanel root = new StackPanel { Margin = new Thickness(24, 18, 24, 24) };
            root.Children.Add(new TextBlock
            {
                Text = "磁贴设置",
                FontSize = 22,
                FontWeight = FontWeights.Normal,
                Foreground = UiFactory.Brush("#263C42"),
                Margin = new Thickness(0, 0, 0, 2)
            });
            root.Children.Add(new TextBlock
            {
                Text = "调整外观、桌面行为和游戏活动来源",
                FontSize = 12,
                Foreground = UiFactory.Brush("#576F74"),
                Margin = new Thickness(0, 0, 0, 8)
            });
            root.Children.Add(UiFactory.SectionTitle("外观"));

            root.Children.Add(UiFactory.Label("背景颜色"));
            _colorBox = new ComboBox
            {
                Height = 36,
                Padding = new Thickness(8, 3, 8, 3),
                Background = Brushes.White,
                BorderBrush = UiFactory.Brush("#C7DAD8"),
                BorderThickness = new Thickness(1)
            };
            List<ColorChoice> choices = new List<ColorChoice>
            {
                new ColorChoice("深海蓝", "#1B2332"),
                new ColorChoice("浅海青", "#ADDDDA"),
                new ColorChoice("杏仁白", "#F8E9D4"),
                new ColorChoice("深青灰", "#203C45"),
                new ColorChoice("暖白灰", "#F4F1EA"),
                new ColorChoice("米白色", "#F8F5EE"),
                new ColorChoice("暖黄色", "#F4D35E"),
                new ColorChoice("奶油色", "#FFF1B8"),
                new ColorChoice("薄荷绿", "#A8DDB5"),
                new ColorChoice("雾霾蓝", "#AFCBE3"),
                new ColorChoice("淡粉色", "#F3B5C3"),
                new ColorChoice("石墨黑", "#34343A")
            };
            foreach (ColorChoice choice in choices) _colorBox.Items.Add(choice);
            _colorBox.SelectedItem = choices.FirstOrDefault(delegate(ColorChoice choice) { return choice.Value == settings.BackgroundColor; }) ?? choices[0];
            root.Children.Add(_colorBox);

            double backgroundOpacity = settings.BackgroundOpacity.HasValue ? settings.BackgroundOpacity.Value : settings.Opacity;
            double cardOpacity = settings.CardOpacity.HasValue ? settings.CardOpacity.Value : settings.Opacity;
            _backgroundOpacityLabel = UiFactory.Label("背景不透明度  " + Math.Round(backgroundOpacity * 100) + "%");
            root.Children.Add(_backgroundOpacityLabel);
            _backgroundOpacitySlider = new Slider { Minimum = 0, Maximum = 100, Value = backgroundOpacity * 100, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 0, 3) };
            _backgroundOpacitySlider.ValueChanged += delegate { _backgroundOpacityLabel.Text = "背景不透明度  " + Math.Round(_backgroundOpacitySlider.Value) + "%"; };
            root.Children.Add(_backgroundOpacitySlider);

            _cardOpacityLabel = UiFactory.Label("卡片不透明度  " + Math.Round(cardOpacity * 100) + "%");
            root.Children.Add(_cardOpacityLabel);
            _cardOpacitySlider = new Slider { Minimum = 0, Maximum = 100, Value = cardOpacity * 100, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 0, 3) };
            _cardOpacitySlider.ValueChanged += delegate { _cardOpacityLabel.Text = "卡片不透明度  " + Math.Round(_cardOpacitySlider.Value) + "%"; };
            root.Children.Add(_cardOpacitySlider);

            root.Children.Add(UiFactory.Label("事项字号"));
            _fontSlider = new Slider { Minimum = 12, Maximum = 24, Value = settings.FontSize, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 0, 4) };
            root.Children.Add(_fontSlider);

            root.Children.Add(UiFactory.SectionTitle("Codex"));
            _codexDeadlinesBox = new CheckBox
            {
                Content = "通过本机 Codex 读取并显示额度重置时间",
                ToolTip = "调用本机 Codex 查询周限额和重置卡到期时间。关闭后暂停同步。",
                IsChecked = settings.ShowCodexDeadlines
            };
            root.Children.Add(_codexDeadlinesBox);

            root.Children.Add(UiFactory.SectionTitle("游戏活动"));
            root.Children.Add(UiFactory.Label("游戏活动同步"));
            _gameEventsBox = new CheckBox
            {
                Content = "联网同步下方已勾选的游戏活动",
                Margin = new Thickness(0, 0, 0, 7),
                IsChecked = settings.GameEventsEnabled
            };
            _gameRefreshBox = new ComboBox { Height = 32, IsEnabled = settings.GameEventsEnabled };
            foreach (int hours in new[] { 1, 3, 6, 12, 24 })
                _gameRefreshBox.Items.Add(new ComboBoxItem { Content = "每 " + hours + " 小时刷新", Tag = hours });
            int selectedRefresh = Math.Max(1, Math.Min(24, settings.GameEventsRefreshHours));
            foreach (ComboBoxItem option in _gameRefreshBox.Items)
                if (Convert.ToInt32(option.Tag) == selectedRefresh) { _gameRefreshBox.SelectedItem = option; break; }
            if (_gameRefreshBox.SelectedIndex < 0) _gameRefreshBox.SelectedIndex = 2;
            _gameEventsBox.Checked += delegate { _gameRefreshBox.IsEnabled = true; };
            _gameEventsBox.Unchecked += delegate { _gameRefreshBox.IsEnabled = false; };
            root.Children.Add(_gameEventsBox);
            root.Children.Add(_gameRefreshBox);

            root.Children.Add(UiFactory.SectionTitle("关注的游戏、服务器与信息源"));
            if (service != null) root.Children.Add(UiFactory.Label("将鼠标停在信息源名称上，可查看最近同步结果。"));
            foreach (string game in GameIds.AllGames)
            {
                Grid gameRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
                gameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                gameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                gameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(235) });
                CheckBox gameBox = new CheckBox
                {
                    Content = GameIds.GetDisplayName(game),
                    IsChecked = settings.EnabledGames != null && settings.EnabledGames.Contains(game, StringComparer.OrdinalIgnoreCase),
                    VerticalAlignment = VerticalAlignment.Center
                };
                ComboBox serverBox = new ComboBox { Height = 30, Margin = new Thickness(8, 0, 0, 0) };
                string selectedServer = "CN";
                if (settings.GameServers != null) settings.GameServers.TryGetValue(game, out selectedServer);
                foreach (string server in GameServerOptions.ForGame(game))
                    serverBox.Items.Add(new ComboBoxItem { Content = GameServerOptions.GetDisplayName(server), Tag = server });
                foreach (ComboBoxItem option in serverBox.Items)
                    if (string.Equals(Convert.ToString(option.Tag), selectedServer, StringComparison.OrdinalIgnoreCase)) { serverBox.SelectedItem = option; break; }
                if (serverBox.SelectedIndex < 0 && !string.IsNullOrEmpty(selectedServer))
                {
                    // Show the saved region but never silently replace it or offer it to new users.
                    var saved = new ComboBoxItem {
                        Content = (selectedServer == "JP" ? "日服" : "国际服") + " · 暂停",
                        Tag = selectedServer, IsEnabled = false
                    };
                    serverBox.Items.Add(saved);
                    serverBox.SelectedItem = saved;
                }
                if (serverBox.SelectedIndex < 0) serverBox.SelectedIndex = 0;
                WrapPanel sourcePanel = new WrapPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                string selectedSources = null;
                if (settings.GameEventSources != null) settings.GameEventSources.TryGetValue(game, out selectedSources);
                HashSet<string> selectedSourceSet = new HashSet<string>(
                    GameEventSourceOptions.ParseSelection(game, selectedSources), StringComparer.OrdinalIgnoreCase);
                List<CheckBox> sourceBoxes = new List<CheckBox>();
                foreach (string source in GameEventSourceOptions.ForGame(game))
                {
                    CheckBox sourceBox = new CheckBox
                    {
                        Content = GameEventSourceOptions.GetDisplayName(source),
                        Tag = source,
                        IsChecked = selectedSourceSet.Contains(source),
                        Margin = new Thickness(0, 0, 10, 2)
                    };
                    if (service != null)
                    {
                        sourceBox.ToolTip = "尚未同步";
                        sourceBox.ToolTipOpening += delegate
                        {
                            var selected = serverBox.SelectedItem as ComboBoxItem;
                            string region = selected == null ? "CN" : Convert.ToString(selected.Tag);
                            string result = service.Report(game, region, source);
                            sourceBox.ToolTip = string.IsNullOrWhiteSpace(result) ? "该区服尚无同步记录" : result;
                        };
                    }
                    sourceBoxes.Add(sourceBox);
                    sourcePanel.Children.Add(sourceBox);
                }
                var paused = new TextBlock { Text = "原区服暂无来源，切换后恢复同步", TextWrapping = TextWrapping.Wrap };
                sourcePanel.Children.Add(paused);
                Action updateSources = delegate
                {
                    var choice = serverBox.SelectedItem as ComboBoxItem;
                    string region = choice == null ? "CN" : Convert.ToString(choice.Tag);
                    bool supported = GameServerOptions.ForGame(game).Contains(region);
                    var available = GameEventSourceOptions.BuiltIns(game, region);
                    foreach (var box in sourceBoxes)
                        box.Visibility = supported && available.Contains((string)box.Tag) ? Visibility.Visible : Visibility.Collapsed;
                    paused.Visibility = supported ? Visibility.Collapsed : Visibility.Visible;
                };
                serverBox.SelectionChanged += delegate { updateSources(); };
                updateSources();
                serverBox.IsEnabled = gameBox.IsChecked == true;
                sourcePanel.IsEnabled = gameBox.IsChecked == true;
                gameBox.Checked += delegate { serverBox.IsEnabled = true; sourcePanel.IsEnabled = true; };
                gameBox.Unchecked += delegate { serverBox.IsEnabled = false; sourcePanel.IsEnabled = false; };
                _gameBoxes[game] = gameBox;
                _gameServerBoxes[game] = serverBox;
                _gameSourceBoxes[game] = sourceBoxes;
                gameRow.Children.Add(gameBox);
                Grid.SetColumn(serverBox, 1);
                gameRow.Children.Add(serverBox);
                Grid.SetColumn(sourcePanel, 2);
                gameRow.Children.Add(sourcePanel);
                root.Children.Add(UiFactory.SoftCard(gameRow));
            }

            root.Children.Add(UiFactory.SectionTitle("窗口行为"));
            string desktopModeText = DesktopEnvironment.IsThirdPartyDesktopActive()
                ? "嵌入 Windows 桌面层（已检测到酷呆桌面）"
                : "嵌入 Windows 桌面层";
            _embeddedBox = new CheckBox { Content = desktopModeText, Margin = new Thickness(0, 16, 0, 7), IsChecked = settings.IsEmbedded };
            _embeddedBox.ToolTip = DesktopEnvironment.IsThirdPartyDesktopActive()
                ? "将磁贴放入桌面层。桌面宿主失效时，程序会尝试重新挂接。"
                : "磁贴成为桌面宿主的子窗口，普通应用会自然显示在它前面";
            _topmostBox = new CheckBox { Content = "普通模式下置顶", Margin = new Thickness(0, 0, 0, 7), IsChecked = settings.AlwaysOnTop };
            _autoStartBox = new CheckBox { Content = "开机自动启动", IsChecked = settings.AutoStart || AutoStartManager.IsEnabled() };
            root.Children.Add(_embeddedBox);
            root.Children.Add(_topmostBox);
            root.Children.Add(_autoStartBox);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
            Button cancel = UiFactory.Button("取消", 78);
            Button save = UiFactory.Button("保存", 88);
            cancel.Background = Brushes.Transparent;
            cancel.BorderThickness = new Thickness(0);
            cancel.Opacity = 0.72;
            save.Background = UiFactory.Brush("#C7EDE4");
            save.Foreground = UiFactory.Brush("#195953");
            save.BorderThickness = new Thickness(0);
            cancel.IsCancel = true;
            save.IsDefault = true;
            save.Click += delegate
            {
                ColorChoice choice = _colorBox.SelectedItem as ColorChoice;
                BackgroundOpacity = _backgroundOpacitySlider.Value / 100.0;
                CardOpacity = _cardOpacitySlider.Value / 100.0;
                TileFontSize = _fontSlider.Value;
                BackgroundColor = choice == null ? "#1B2332" : choice.Value;
                IsEmbedded = _embeddedBox.IsChecked == true;
                AlwaysOnTop = _topmostBox.IsChecked == true;
                AutoStart = _autoStartBox.IsChecked == true;
                GameEventsEnabled = _gameEventsBox.IsChecked == true;
                ShowCodexDeadlines = _codexDeadlinesBox.IsChecked == true;
                ComboBoxItem refresh = _gameRefreshBox.SelectedItem as ComboBoxItem;
                GameEventsRefreshHours = refresh == null ? GameEventService.DefaultRefreshHours : Convert.ToInt32(refresh.Tag);
                EnabledGames = new List<string>();
                GameServers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                GameEventSources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string game in GameIds.AllGames)
                {
                    ComboBoxItem server = _gameServerBoxes[game].SelectedItem as ComboBoxItem;
                    GameServers[game] = server == null ? "CN" : Convert.ToString(server.Tag);
                    bool supported = GameServerOptions.ForGame(game).Contains(GameServers[game]);
                    string[] selectedSources = _gameSourceBoxes[game]
                        .Where(source => source.IsChecked == true && (!supported || source.Visibility == Visibility.Visible))
                        .Select(delegate(CheckBox source) { return Convert.ToString(source.Tag); })
                        .ToArray();
                    if (supported && selectedSources.Length == 0)
                    {
                        if (GameEventsEnabled && _gameBoxes[game].IsChecked == true)
                        {
                            MessageBox.Show(this, "请为" + GameIds.GetDisplayName(game) + "选择至少一个可用的信息源。", "游戏活动");
                            return;
                        }
                        selectedSources = GameEventSourceOptions.BuiltIns(game, GameServers[game]);
                    }
                    GameEventSources[game] = GameEventSourceOptions.NormalizeSelection(game, string.Join(",", selectedSources));
                    if (_gameBoxes[game].IsChecked == true) EnabledGames.Add(game);
                }
                DialogResult = true;
            };
            buttons.Children.Add(cancel);
            buttons.Children.Add(save);
            buttons.Margin = new Thickness(24, 10, 24, 14);
            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 3, 0),
                Content = root
            };
            scroll.Resources.Add(typeof(ScrollBar), UiFactory.SlimScrollBarStyle());
            DockPanel dock = new DockPanel();
            DockPanel.SetDock(buttons, Dock.Bottom);
            dock.Children.Add(buttons);
            dock.Children.Add(scroll);
            Content = dock;
        }
    }

    public sealed class ArchiveDialog : Window
    {
        private readonly ListBox _list;
        private readonly List<CountdownItem> _items;

        public bool Changed { get; private set; }
        public CountdownItem DeletedItem { get; private set; }

        public ArchiveDialog(IEnumerable<CountdownItem> items)
        {
            _items = CountdownRules.SortCompleted(items);
            UiFactory.ConfigureDialog(this, "已完成事项", 500, 460);

            Grid root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock title = new TextBlock { Text = "已完成事项", FontSize = 22, FontWeight = FontWeights.Normal, Margin = new Thickness(0, 0, 0, 12) };
            root.Children.Add(title);

            _list = new ListBox { FontSize = 14 };
            foreach (CountdownItem item in _items)
            {
                ListBoxItem row = new ListBoxItem
                {
                    Tag = item,
                    Padding = new Thickness(8),
                    Content = item.Title + "    " + item.TargetDate.ToString(item.HasTime ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd")
                };
                _list.Items.Add(row);
            }
            Grid.SetRow(_list, 1);
            root.Children.Add(_list);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            Button restore = UiFactory.Button("恢复", 82);
            Button delete = UiFactory.Button("删除", 92);
            Button close = UiFactory.Button("关闭", 78);
            restore.Click += RestoreClick;
            delete.Click += DeleteClick;
            close.Click += delegate { Close(); };
            buttons.Children.Add(restore);
            buttons.Children.Add(delete);
            buttons.Children.Add(close);
            Grid.SetRow(buttons, 2);
            root.Children.Add(buttons);
            Content = root;
        }

        private CountdownItem SelectedItem()
        {
            ListBoxItem row = _list.SelectedItem as ListBoxItem;
            return row == null ? null : row.Tag as CountdownItem;
        }

        private void RestoreClick(object sender, RoutedEventArgs e)
        {
            CountdownItem item = SelectedItem();
            if (item == null) return;
            item.IsCompleted = false;
            item.CompletedAt = null;
            item.UpdatedAt = DateTime.Now;
            item.ReminderFired = false;
            Changed = true;
            _list.Items.Remove(_list.SelectedItem);
        }

        private void DeleteClick(object sender, RoutedEventArgs e)
        {
            CountdownItem item = SelectedItem();
            if (item == null) return;
            if (MessageBox.Show(this, "删除“" + item.Title + "”？可在小倒数主窗口按 Ctrl+Z 撤销。", "小倒数",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            DeletedItem = item;
            Changed = true;
            DialogResult = true;
        }
    }
}
