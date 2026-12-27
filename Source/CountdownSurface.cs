using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace LittleCountdown
{
    public sealed partial class MainWindow
    {
        private static readonly ControlTemplate TileTemplate = (ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Button}'>
              <Grid>
                <Border Background='{TemplateBinding Background}' CornerRadius='8'/>
                <Border x:Name='Feedback' CornerRadius='8' Background='Transparent'/>
                <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'
                    Margin='{TemplateBinding Padding}'/>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'>
                  <Setter TargetName='Feedback' Property='Background' Value='#2965ABA9'/>
                </Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'>
                  <Setter TargetName='Feedback' Property='BorderThickness' Value='1'/>
                  <Setter TargetName='Feedback' Property='BorderBrush' Value='#48979B'/>
                </Trigger>
                <Trigger Property='IsPressed' Value='True'>
                  <Setter TargetName='Feedback' Property='Background' Value='#45448B92'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>");

        private Button TileButton(string label)
        {
            var button = new Button
            {
                Height = 28, Padding = new Thickness(0), Cursor = Cursors.Hand,
                Template = TileTemplate, Background = Brushes.Transparent,
                FontSize = 13, FontFamily = UiFactory.MainFont,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            button.SetBinding(Button.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = this });
            SetButtonLabel(button, label);
            return button;
        }

        private static void SetButtonLabel(Button button, string label)
        {
            button.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(button, label);
        }

        private void SetSelected(Button button, bool selected)
        {
            button.Background = selected ? UiFactory.Brush(_dark ? "#4D7ED5C9" : "#A6E7FAF7") : Brushes.Transparent;
            button.Foreground = selected ? UiFactory.Brush(_dark ? "#CAFFF0" : "#155761") : Foreground;
        }

        // A toggle bound to Expander keeps keyboard control and the saved fold state.
        private static readonly ControlTemplate GameGroupTemplate = (ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Expander}'>
              <StackPanel>
                <ToggleButton IsChecked='{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'
                    Content='{TemplateBinding Header}' Foreground='{TemplateBinding Foreground}'
                    HorizontalAlignment='Left' Cursor='Hand' Height='24' Padding='0,0,6,0'>
                  <ToggleButton.Template>
                    <ControlTemplate TargetType='{x:Type ToggleButton}'>
                      <Border x:Name='Hit' Background='Transparent' CornerRadius='6' Padding='{TemplateBinding Padding}'>
                        <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                          <Grid Width='19' Height='18'>
                            <Path x:Name='Arrow' Data='M 7,5 L 11,9 L 7,13' Stroke='{TemplateBinding Foreground}'
                                StrokeThickness='1.45' StrokeLineJoin='Round' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
                          </Grid>
                          <ContentPresenter VerticalAlignment='Center'/>
                        </StackPanel>
                      </Border>
                      <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'><Setter TargetName='Arrow' Property='Data' Value='M 5,7 L 9,11 L 13,7'/></Trigger>
                        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Hit' Property='Background' Value='#2865ABA9'/></Trigger>
                        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Hit' Property='Background' Value='#3865ABA9'/></Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </ToggleButton.Template>
                </ToggleButton>
                <ContentPresenter x:Name='Rows' ContentSource='Content'/>
              </StackPanel>
              <ControlTemplate.Triggers>
                <Trigger Property='IsExpanded' Value='False'><Setter TargetName='Rows' Property='Visibility' Value='Collapsed'/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>");

        private static FrameworkElement TileIcon(string data)
        {
            var path = new System.Windows.Shapes.Path
            {
                Width = 20, Height = 20, StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Data = Geometry.Parse(data),
                SnapsToDevicePixels = false, UseLayoutRounding = false
            };
            path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });
            return path;
        }

        private Button IconButton(string label, string data)
        {
            Button button = TileButton(label);
            button.Content = TileIcon(data);
            button.Width = 28;
            return button;
        }

        // The dot and the line carry the deadline color. Keep text readable
        // when the user turns card opacity down over a tinted desktop.
        private Color GetCardBandColor(DeadlineBand band)
        {
            switch (band)
            {
                case DeadlineBand.WithinOneDay: return _dark ? Color.FromRgb(255, 161, 146) : Color.FromRgb(208, 100, 87);
                case DeadlineBand.WithinThreeDays: return _dark ? Color.FromRgb(249, 199, 133) : Color.FromRgb(201, 140, 62);
                case DeadlineBand.WithinSevenDays: return _dark ? Color.FromRgb(125, 212, 191) : Color.FromRgb(54, 151, 135);
                default: return _dark ? Color.FromRgb(157, 196, 231) : Color.FromRgb(89, 138, 180);
            }
        }

        private Brush RowBackground(DeadlineBand band)
        {
            Color tint;
            switch (band)
            {
                case DeadlineBand.WithinOneDay: tint = _dark ? Color.FromRgb(81, 55, 62) : Color.FromRgb(255, 207, 194); break;
                case DeadlineBand.WithinThreeDays: tint = _dark ? Color.FromRgb(76, 65, 53) : Color.FromRgb(255, 229, 181); break;
                case DeadlineBand.WithinSevenDays: tint = _dark ? Color.FromRgb(34, 71, 71) : Color.FromRgb(179, 232, 214); break;
                default: tint = _dark ? Color.FromRgb(39, 61, 85) : Color.FromRgb(189, 219, 247); break;
            }
            tint.A = (byte)Math.Round(GetCardOpacity() * 255);
            Color paper = _dark ? Color.FromArgb(tint.A, 36, 53, 65) : Color.FromArgb(tint.A, 250, 250, 240);
            var brush = new LinearGradientBrush(paper, tint, new Point(-.6, .5), new Point(.85, .5));
            brush.Freeze();
            return brush;
        }

        private Border CountdownRow(string title, string detail, string countdown, DateTime? start, DateTime? end,
            DateTime now, Action complete, Button pin, string tooltip)
        {
            bool overdue = end < now;
            DeadlineBand band = overdue ? DeadlineBand.WithinOneDay : CountdownVisualRules.GetBand(end, now);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var row = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 8, pin == null ? 12 : 5, 8),
                Margin = new Thickness(0, 2, 0, 3), Background = RowBackground(band), Child = grid,
                ToolTip = new TextBlock { Text = tooltip, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 }
            };
            if (complete != null)
            {
                Button done = IconButton("标记完成", "M10,2 A8,8 0 1 1 9.99,2");
                done.Foreground = UiFactory.Brush(_dark ? "#D1E9E7" : "#43616A");
                done.Click += delegate(object sender, RoutedEventArgs e) { e.Handled = true; complete(); };
                grid.Children.Add(done);
            }
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 8, 0) };
            text.Children.Add(new TextBlock
            {
                Text = title, TextWrapping = TextWrapping.Wrap, FontSize = _data.Settings.FontSize,
                FontWeight = FontWeights.Normal
            });
            text.Children.Add(new TextBlock
            {
                Text = detail, FontSize = Math.Max(11, _data.Settings.FontSize - 4),
                Opacity = 0.76, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0)
            });
            if (!overdue && start.HasValue && end > start)
            {
                double fraction = Math.Max(0, Math.Min(1, (now - start.Value).TotalSeconds / (end.Value - start.Value).TotalSeconds));
                var track = new Grid { Height = 3, Margin = new Thickness(0, 6, 0, 0), ToolTip = "进度 " + Math.Round(fraction * 100) + "%" };
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - fraction, GridUnitType.Star) });
                var rail = new Border { CornerRadius = new CornerRadius(2), Background = UiFactory.Brush(_dark ? "#30FFFFFF" : "#1A284952") };
                Grid.SetColumnSpan(rail, 2);
                track.Children.Add(rail);
                track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = UiFactory.Brush(GetCardBandColor(band)) });
                text.Children.Add(track);
            }
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            var badge = new TextBlock
            {
                Text = countdown.StartsWith("还有 ", StringComparison.Ordinal) ? countdown.Substring(3) : countdown,
                FontSize = Math.Max(12, Math.Min(16, _data.Settings.FontSize - 2)),
                FontWeight = FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
                Foreground = band == DeadlineBand.WithinOneDay ? UiFactory.Brush(_dark ? "#FFBDAF" : "#8E3B32") :
                    band == DeadlineBand.WithinThreeDays ? UiFactory.Brush(_dark ? "#FFDBA9" : "#76501C") : Foreground
            };
            Grid.SetColumn(badge, 2);
            grid.Children.Add(badge);
            if (pin != null)
            {
                Grid.SetColumn(pin, 3);
                grid.Children.Add(pin);
            }
            return row;
        }
    }
}
