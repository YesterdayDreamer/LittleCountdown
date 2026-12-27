using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LittleCountdown
{
    public sealed partial class MainWindow
    {
        private readonly Stack<CountdownItem> _deleted = new Stack<CountdownItem>();
        private Button _undoButton;

        private static CountdownData LoadCountdownData(StorageService storage)
        {
            while (true)
            {
                try { return storage.Load(); }
                catch (Exception ex)
                {
                    if (!(ex is IOException) && !(ex is UnauthorizedAccessException) && !(ex is InvalidDataException))
                        throw;
                    if (ex is InvalidDataException && storage.Backups().Length != 0)
                    {
                        string backup = ChooseBackup(storage, true);
                        if (backup == null) throw new OperationCanceledException();
                        try { return storage.Recover(backup); }
                        catch (Exception error)
                        {
                            MessageBox.Show("未能恢复备份。\n" + error.Message, "小倒数", MessageBoxButton.OK, MessageBoxImage.Warning);
                            continue;
                        }
                    }
                    if (MessageBox.Show("无法读取倒数记录，已暂停写入。\n\n" + ex.Message +
                        "\n\n请检查文件是否被占用，或从备份恢复。\n是否重试？选择「否」退出。",
                        "小倒数", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                        throw new OperationCanceledException();
                }
            }
        }

        private static string ChooseBackup(StorageService storage, bool startup)
        {
            string[] paths = storage.Backups();
            if (paths.Length == 0)
            {
                MessageBox.Show("暂时没有历史记录。倒数或设置更改时自动保留最近 12 个版本。", "小倒数");
                return null;
            }
            var dialog = new Window();
            UiFactory.ConfigureDialog(dialog, "从备份恢复", 430, 414);
            var layout = new DockPanel { Margin = new Thickness(20) };
            var hint = UiFactory.Label(startup ? "主文件缺失或损坏。选择备份恢复事项和设置，原有受损文件将另存。取消将退出小倒数。" :
                "选择要恢复的版本。只还原个人倒数和已完成记录，保留当前设置。当前版本将自动备份。");
            hint.TextWrapping = TextWrapping.Wrap;
            DockPanel.SetDock(hint, Dock.Top);
            layout.Children.Add(hint);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var cancel = UiFactory.Button("取消", 78);
            cancel.IsCancel = true;
            var restore = UiFactory.Button("恢复所选", 96);
            restore.IsEnabled = false;
            actions.Children.Add(cancel);
            actions.Children.Add(restore);
            DockPanel.SetDock(actions, Dock.Bottom);
            layout.Children.Add(actions);
            var list = new ListBox { Margin = new Thickness(0, 8, 0, 0), FontSize = 13 };
            foreach (var path in paths)
            {
                var row = new ListBoxItem { Padding = new Thickness(8, 6, 8, 6) };
                string date = File.GetLastWriteTime(path).ToString("yyyy-MM-dd  HH:mm:ss");
                try
                {
                    var copy = storage.ReadBackup(path);
                    row.Tag = path;
                    row.Content = date + "     待办 " + copy.Items.Count(i => !i.IsCompleted) +
                        "    已完成 " + copy.Items.Count(i => i.IsCompleted);
                    row.ToolTip = string.Join("\n", copy.Items.Take(6).Select(i => i.Title));
                }
                catch (Exception)
                {
                    row.Content = date + "     无法读取";
                    row.IsEnabled = false;
                }
                list.Items.Add(row);
            }
            layout.Children.Add(list);
            list.SelectionChanged += delegate { restore.IsEnabled = list.SelectedItem != null; };
            restore.Click += delegate { dialog.DialogResult = true; };
            dialog.Content = layout;
            return dialog.ShowDialog() == true ? (string)((ListBoxItem)list.SelectedItem).Tag : null;
        }

        private void RestoreBackup()
        {
            try
            {
                string path = ChooseBackup(_storage, false);
                if (path == null) return;
                var snapshot = _storage.ReadBackup(path);
                snapshot.Settings = _data.Settings;
                // Persist any pending edits first. If either save fails do not
                // swap out the in-memory item list.
                _storage.Save(_data);
                _storage.Save(snapshot);
                _data.Items = snapshot.Items;
                _deleted.Clear();
                _personalOnly = true;
                RefreshList();
                _scroll.ScrollToTop();
                UpdateTrayText();
            }
            catch (Exception ex)
            {
                MessageBox.Show("未能恢复备份。\n" + ex.Message, "小倒数", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RememberDeletion(CountdownItem item)
        {
            if (_data.Items.Remove(item)) _deleted.Push(item);
        }

        private void UndoDeletion()
        {
            if (_deleted.Count == 0) return;
            var item = _deleted.Pop();
            _data.Items.Add(item);
            if (item.IsCompleted)
            {
                SaveAndRefresh();
                OpenArchive();
            }
            else ShowSavedItem(item);
        }

        private void ShowSavedItem(CountdownItem item)
        {
            // Keep the user's rolling range. Temporarily open the existing
            // all-items view only if the saved item falls outside that range.
            if (!_personalOnly && CountdownRules.FilterActive(new[] { item }, _data.Settings.DisplayMode, DateTime.Now).Count == 0)
                _personalOnly = true;
            SaveAndRefresh();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                var row = _itemsPanel.Children.OfType<Border>().FirstOrDefault(b => b.Tag == item);
                if (row != null) row.BringIntoView();
            }));
        }
    }
}
