using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LittleCountdown
{
    [DataContract]
    internal sealed class IcsSubscription
    {
        [DataMember] public string Name;
        [DataMember] public string Address;
        [DataMember] public bool Enabled;
        [DataMember] public List<IcsEntry> Entries;
        [DataMember] public DateTime LastSuccess;
        [DataMember] public DateTime LastAttempt;
        [DataMember] public string Note;
        [DataMember] public bool Failed;

        public IcsSubscription Updated(IcsPreview result, DateTime now)
        {
            var next = (IcsSubscription)MemberwiseClone();
            next.LastAttempt = now;
            next.Failed = result.Events == null;
            if (!next.Failed)
            {
                next.Entries = result.Events;
                next.LastSuccess = now;
            }
            next.Note = result.Note;
            return next;
        }

        public bool Due(DateTime now)
        {
            return Enabled && (LastAttempt > now || now - LastAttempt >= TimeSpan.FromMinutes(Failed ? 30 : 360));
        }

        public IcsSubscription Toggle()
        {
            var next = (IcsSubscription)MemberwiseClone();
            next.Enabled = !Enabled;
            return next;
        }
    }

    internal sealed class IcsUpcoming
    {
        public IcsSubscription Feed;
        public CountdownItem Item;
    }

    // All mutations run on the UI thread. Each change replaces the subscription
    // object, so a late network response cannot restore a removed or paused feed.
    internal sealed class IcsSubscriptions
    {
        private const int Limit = 8;
        private readonly string _path;
        private readonly HashSet<IcsSubscription> _busy = new HashSet<IcsSubscription>();
        private List<IcsSubscription> _feeds = new List<IcsSubscription>();
        private DateTime _retryAfter;

        public event Action Changed;
        public event Action RefreshStarted;
        public IEnumerable<IcsSubscription> Feeds { get { return _feeds; } }
        public bool IsBusy(IcsSubscription feed) { return _busy.Contains(feed); }
        public bool ReadOnly { get; private set; }
        public string StorageWarning { get; private set; }

        public IcsSubscriptions(string dataDirectory)
        {
            _path = Path.Combine(dataDirectory, "ics-subscriptions.json");
            try
            {
                using (var file = File.OpenRead(_path))
                {
                    if (file.Length > 16 * 1024 * 1024) throw new InvalidDataException();
                    var feeds = (List<IcsSubscription>)Serializer().ReadObject(file);
                    if (feeds == null || feeds.Count > Limit || feeds.Any(x => x == null ||
                        string.IsNullOrWhiteSpace(x.Name) || string.IsNullOrWhiteSpace(x.Address) ||
                        x.Entries == null || x.Entries.Count > IcsCalendar.MaxItems ||
                        x.Entries.Any(e => e == null || string.IsNullOrWhiteSpace(e.Title) || (e.AllDay && e.Start.Year >= 9999))))
                        throw new InvalidDataException();
                    _feeds = feeds;
                }
            }
            catch (FileNotFoundException) { }
            catch (Exception)
            {
                ReadOnly = true;
                StorageWarning = "无法读取 ics-subscriptions.json，已暂停同步和写入。请检查文件后重启。";
            }
        }

        private static DataContractJsonSerializer Serializer()
        {
            return new DataContractJsonSerializer(typeof(List<IcsSubscription>));
        }

        public List<IcsUpcoming> Upcoming(string mode, DateTime now)
        {
            return _feeds.Where(feed => feed.Enabled)
                .SelectMany(feed => CountdownRules.FilterActive(feed.Entries.Select(e => e.Countdown()), mode, now)
                    .OrderBy(CountdownVisualRules.GetDeadline).Select(item => new IcsUpcoming { Feed = feed, Item = item }))
                .ToList();
        }

        // Write the address and the last known good snapshot together. Both are
        // local to this installation, separate from ordinary countdown backups.
        private bool Commit(List<IcsSubscription> next)
        {
            if (ReadOnly) return false;
            string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    Serializer().WriteObject(file, next);
                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);
                _feeds = next;
                StorageWarning = null;
                _retryAfter = DateTime.MinValue;
            }
            catch (Exception)
            {
                StorageWarning = "订阅未保存，请检查数据目录的写入权限和剩余空间。";
                _retryAfter = DateTime.UtcNow.AddMinutes(30);
            }
            finally
            {
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            Notify();
            return StorageWarning == null;
        }

        public string Add(string name, string address, IcsPreview preview)
        {
            if (ReadOnly) return StorageWarning;
            if (string.IsNullOrWhiteSpace(name) || name.Length > 32) return "请填写 1 至 32 个字的日历名称。";
            if (_feeds.Count >= Limit) return "最多可添加 8 份订阅。";
            var comparison = address.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ?
                StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            if (_feeds.Any(x => x.Address.Equals(address, comparison))) return "该日历已经订阅。";
            if (_feeds.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return "请使用不同的日历名称。";
            if (preview == null || preview.Events == null) return "请先测试并预览。";
            var feed = new IcsSubscription { Name = name, Address = address, Enabled = true };
            var next = _feeds.ToList();
            next.Add(feed.Updated(preview, DateTime.UtcNow));
            return Commit(next) ? null : StorageWarning;
        }

        public void Replace(IcsSubscription old, IcsSubscription replacement)
        {
            int index = _feeds.IndexOf(old);
            // The confirmation dialog pumps dispatcher messages, so a refresh
            // may have delivered a newer snapshot for the same subscription.
            if (index < 0 && replacement == null)
                index = _feeds.FindIndex(x => x.Address == old.Address && x.Name == old.Name);
            if (index < 0) return;
            var next = _feeds.ToList();
            if (replacement == null) next.RemoveAt(index);
            else next[index] = replacement;
            Commit(next);
        }

        public void RefreshDue()
        {
            DateTime now = DateTime.UtcNow;
            if (ReadOnly || now < _retryAfter) return;
            foreach (var feed in _feeds.Where(x => x.Due(now)).ToList()) Refresh(feed);
        }

        public async void Refresh(IcsSubscription feed)
        {
            if (!feed.Enabled || !_feeds.Contains(feed) || !_busy.Add(feed)) return;
            if (RefreshStarted != null) RefreshStarted();
            IcsPreview response;
            try { response = await Task.Run(() => IcsCalendar.Fetch(feed.Address)); }
            finally { _busy.Remove(feed); }
            Replace(feed, feed.Updated(response, DateTime.UtcNow));
        }

        private void Notify()
        {
            if (Changed != null) Changed();
        }
    }

    public sealed partial class MainWindow
    {
        private readonly IcsSubscriptions _calendars;
        private readonly Dictionary<string, int> _visibleCalendarRows = new Dictionary<string, int>();

        private void OpenCalendars()
        {
            var dialog = new IcsSubscriptionDialog(_calendars);
            dialog.ShowDialog();
        }

        private Button CalendarButton()
        {
            var button = IconButton("日历订阅（ICS，Ctrl+I）",
                "M5,4 H15 Q18,4 18,7 V15 Q18,18 15,18 H5 Q2,18 2,15 V7 Q2,4 5,4 Z M6,2 V6 M14,2 V6 M2,9 H18 M7,13 H13 M10,11 V15");
            button.Width = 30;
            System.Windows.Automation.AutomationProperties.SetAutomationId(button, "IcsSubscriptions");
            button.Click += delegate { OpenCalendars(); };
            return button;
        }

        private void AddCalendarSections(List<KeyValuePair<DateTime?, Action>> sections, List<IcsUpcoming> upcoming, DateTime now)
        {
            foreach (var group in upcoming.GroupBy(x => x.Feed))
            {
                sections.Add(new KeyValuePair<DateTime?, Action>(CountdownVisualRules.GetDeadline(group.First().Item), delegate
                {
                    var feed = group.Key;
                    string label = "日历 · " + feed.Name + (feed.Failed ? "（上次同步 " + feed.LastSuccess.ToLocalTime().ToString("M-d HH:mm") + "）" : "");
                    var heading = BuildSectionHeading(label);
                    heading.TextTrimming = TextTrimming.CharacterEllipsis;
                    heading.ToolTip = label + "\n" + feed.Note;
                    _itemsPanel.Children.Add(heading);
                    // Do not construct thousands of WPF cards on every timer tick
                    // when a calendar contains a busy timetable.
                    const int pageSize = 20;
                    int visible;
                    if (!_visibleCalendarRows.TryGetValue(feed.Name, out visible)) visible = pageSize;
                    foreach (var row in group.Take(visible)) _itemsPanel.Children.Add(BuildItemRow(row.Item, now, true));
                    int remaining = group.Count() - visible;
                    if (remaining > 0 || group.Count() > pageSize)
                    {
                        string text = remaining > 0 ? "再显示 " + Math.Min(pageSize, remaining) + " 项（剩余 " + remaining + " 项）" : "收起日程";
                        Button more = TileButton(text);
                        more.Content = text;
                        more.Padding = new Thickness(8, 0, 8, 0);
                        more.Click += delegate
                        {
                            _visibleCalendarRows[feed.Name] = remaining > 0 ? visible + pageSize : pageSize;
                            RefreshList();
                        };
                        _itemsPanel.Children.Add(more);
                    }
                }));
            }
        }
    }
}
