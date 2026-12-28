using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;

namespace LittleCountdown
{
    public sealed class GameEventService
    {
        public const int DefaultRefreshHours = 6;

        private readonly string _cacheFile;
        private readonly object _gate = new object();
        private readonly Dictionary<string, GameEventProvider> _providersById = new Dictionary<string, GameEventProvider>(StringComparer.OrdinalIgnoreCase);
        private GameEventCacheData _cache;
        private bool _cacheReadFailed;
        private volatile string _cacheWarning;
        private readonly object _fileGate = new object();

        internal GameEventProvider Provider(string game, string id)
        {
            GameEventProvider provider;
            if (_providersById.TryGetValue(id, out provider) && provider.Supports(game)) return provider;
            return GameEventExtensions.Find(game, id);
        }

        private static GameEventSourceState State(GameEventCacheRecord record, string id)
        {
            GameEventSourceState state;
            return record != null && record.SourceStates != null && record.SourceStates.TryGetValue(id, out state)
                ? state : null;
        }

        internal string Report(string game, string server, string id)
        {
            lock (_gate)
            {
                var record = FindRecord(game, server);
                var state = State(record, id);
                if (state != null)
                {
                    string lastSuccess = state.LastSuccess.HasValue
                        ? "上次成功 " + state.LastSuccess.Value.ToString("MM-dd HH:mm") : "暂无成功记录";
                    return state.Failed
                        ? "尝试 " + state.LastAttempt.ToString("MM-dd HH:mm") + "   " + state.Report + "\n" + lastSuccess
                        : lastSuccess + "   " + state.Report;
                }
                string report;
                if (record == null || record.Reports == null || !record.Reports.TryGetValue(id, out report)) return "";
                return "旧记录 " + record.FetchedAt.ToString("MM-dd HH:mm") + "   " + report;
            }
        }

        private static bool IsSelected(string source, string[] selected)
        {
            return selected.Contains(source) || (source == "gamecal-summary" && selected.Contains("gamecal"));
        }

        // Legacy caches used a single winning row across sources. Recover the requested
        // source's own title, dates and URL if it was previously only supporting evidence.
        private static GameEvent SelectedCopy(GameEvent item,string[] selected,bool stale)
        {
            var evidence=(item.Evidence ?? new List<GameEventEvidence>()).Where(e=>IsSelected(e.Source,selected)).ToList();
            bool original=IsSelected(item.Source,selected);
            if (!original && evidence.Count==0) return null;
            var copy=item.Clone(stale || item.IsStale);
            copy.Evidence=evidence;
            if (!original)
            {
                var e=evidence.OrderByDescending(v=>v.FetchedAt).First();
                copy.Source=e.Source; copy.Title=e.Title; copy.Id=e.Id; copy.StartAt=e.StartAt;
                copy.EndAt=e.EndAt; copy.EndKind=e.EndKind; copy.SourceUrl=e.Url;
                copy.SourceUpdatedAt=e.SourceUpdatedAt; copy.FetchedAt=e.FetchedAt;
                copy.Description=""; copy.BannerUrl=""; copy.ActivityName=e.Title;
            }
            return copy;
        }

        public GameEventService(StorageService storage) : this(storage.DataDirectoryPath) { }

        internal GameEventService(string directory)
        {
            _cacheFile = Path.Combine(directory, "game-events-cache.json");
            RegisterProviders();
            _cache = LoadCache();
        }

        // In-memory test services never open or write a user's cache.
        internal GameEventService(GameEventCacheData data, IEnumerable<GameEventProvider> providers)
        {
            ReplaceCacheForTest(data);
            foreach (var provider in providers) _providersById.Add(provider.Id, provider);
        }

        public string CacheFilePath { get { return _cacheFile; } }

        public GameEventSyncSnapshot GetSnapshot()
        {
            return GetSnapshot(GameIds.DefaultGames, null);
        }

        public GameEventSyncSnapshot GetSnapshot(IEnumerable<string> games, IDictionary<string, string> servers)
        {
            return GetSnapshotInternal(games, servers, null, false);
        }

        public GameEventSyncSnapshot GetSnapshotForDisplay(IEnumerable<string> games, IDictionary<string, string> servers)
        {
            return GetSnapshotInternal(games, servers, null, true);
        }

        public GameEventSyncSnapshot GetSnapshotForDisplay(IEnumerable<string> games, IDictionary<string, string> servers,
            IDictionary<string, string> sources)
        {
            return GetSnapshotInternal(games, servers, sources, true);
        }

        private GameEventSyncSnapshot GetSnapshotInternal(IEnumerable<string> games, IDictionary<string, string> servers,
            IDictionary<string, string> sources, bool includeRecurring)
        {
            string[] requested = NormalizeGames(games, servers);
            if (requested.Length == 0) return new GameEventSyncSnapshot(new List<GameEvent>());
            lock (_gate)
            {
                List<GameEvent> events = new List<GameEvent>();
                foreach (GameEventCacheRecord record in _cache.Records ?? new List<GameEventCacheRecord>())
                {
                    if (requested.Length > 0 && !requested.Any(delegate(string game) { return string.Equals(game, record.Game, StringComparison.OrdinalIgnoreCase); })) continue;
                    string selectedServer = GetServer(record.Game, servers);
                    if (!string.Equals(selectedServer, record.Server ?? "CN", StringComparison.OrdinalIgnoreCase)) continue;
                    if (record.Events == null) continue;
                    string[] selected = GetSources(record.Game, sources, selectedServer);
                    foreach (GameEvent item in record.Events)
                    {
                        GameEvent copy=SelectedCopy(item,selected,record.IsStale);
                        if (copy!=null) events.Add(copy);
                    }
                }
                if (includeRecurring)
                {
                    DateTime now = DateTime.Now;
                    DateTime from = now.Date.AddDays(-45);
                    DateTime to = now.Date.AddDays(45);
                    foreach (string game in requested)
                    {
                        string selectedServer = GetServer(game, servers);
                        foreach (GameEvent item in GameEventRecurringCatalog.Build(game, selectedServer, from, to, now))
                        {
                            string completedCycle;
                            if (_cache.CompletedRecurring != null &&
                                _cache.CompletedRecurring.TryGetValue(item.RecurrenceId, out completedCycle) &&
                                string.Equals(completedCycle, item.CycleKey, StringComparison.OrdinalIgnoreCase))
                                item.IsCompleted = true;
                            events.Add(item);
                        }
                    }
                }
                var snapshot = new GameEventSyncSnapshot(events.GroupBy(e => e.Game)
                    .SelectMany(group => GameEventMerger.Merge(group))
                    .OrderBy(e => e.EndAt ?? DateTime.MaxValue).ThenBy(e => e.Game).ThenBy(e => e.Title));
                foreach (string game in requested)
                {
                    string server = GetServer(game, servers);
                    var record = FindRecord(game, server);
                    if (record == null) continue;
                    foreach (string id in GetSources(game, sources, server))
                    {
                        var state = State(record, id);
                        if (state != null && state.Failed)
                            snapshot.Errors[game + "|" + id] = GameIds.GetDisplayName(game) + " · " +
                                GameEventSourceOptions.GetDisplayName(id) + "   " + state.Report;
                    }
                }
                string warning = _cacheWarning;
                if (warning != null) snapshot.Errors["cache"] = warning;
                return snapshot;
            }
        }

        public bool ShouldRefresh(IEnumerable<string> games, int refreshHours, DateTime now)
        {
            return ShouldRefresh(games, null, refreshHours, now);
        }

        public bool ShouldRefresh(IEnumerable<string> games, IDictionary<string, string> servers, int refreshHours, DateTime now)
        {
            return ShouldRefresh(games, servers, null, refreshHours, now);
        }

        public bool ShouldRefresh(IEnumerable<string> games, IDictionary<string, string> servers,
            IDictionary<string, string> sources, int refreshHours, DateTime now)
        {
            string[] requested = NormalizeGames(games, servers);
            lock (_gate)
            {
                foreach (string game in requested)
                {
                    string server = GetServer(game, servers);
                    var record = FindRecord(game, server);
                    if (GetSources(game, sources, server)
                        .Any(id => Due(record, id, now, refreshHours))) return true;
                }
            }
            return false;
        }

        private static bool Due(GameEventCacheRecord record, string id, DateTime now, int refreshHours)
        {
            var state = State(record, id);
            if (state == null || record.MergeVersion < GameEventMerger.Version) return true;
            var elapsed = now - state.LastAttempt;
            var interval = state.Failed ? TimeSpan.FromMinutes(30) : TimeSpan.FromHours(Math.Max(1, refreshHours));
            return elapsed < TimeSpan.Zero || elapsed >= interval;
        }

        public void RefreshAsync(IEnumerable<string> games, int refreshHours, Action<GameEventSyncSnapshot> completed)
        {
            RefreshAsync(games, null, refreshHours, completed);
        }

        public void RefreshAsync(IEnumerable<string> games, IDictionary<string, string> servers, int refreshHours, Action<GameEventSyncSnapshot> completed)
        {
            RefreshAsync(games, servers, null, refreshHours, completed);
        }

        public void RefreshAsync(IEnumerable<string> games, IDictionary<string, string> servers,
            IDictionary<string, string> sources, int refreshHours, Action<GameEventSyncSnapshot> completed)
        {
            RefreshAsync(games, servers, sources, refreshHours, false, completed);
        }

        public void RefreshAsync(IEnumerable<string> games, IDictionary<string, string> servers,
            IDictionary<string, string> sources, int refreshHours, bool force, Action<GameEventSyncSnapshot> completed)
        {
            string[] requested = NormalizeGames(games, servers);
            Dictionary<string, string> selectedServers = CopyServers(servers);
            Dictionary<string, string> selectedSources = CopySources(sources);
            var catalog = GameEventExtensions.Version;
            Task.Factory.StartNew(delegate
            {
                RefreshBatch(requested, selectedServers, selectedSources, refreshHours, force, catalog);
                return GetSnapshotForDisplay(requested, selectedServers, selectedSources);
            }).ContinueWith(delegate(Task<GameEventSyncSnapshot> task)
            {
                if (completed == null) return;
                if (task.IsFaulted)
                {
                    AppDiagnostics.Log("Game event refresh failed: " + task.Exception);
                    completed(GetSnapshotForDisplay(requested, selectedServers, selectedSources));
                }
                else completed(task.Result);
            }, TaskScheduler.Default);
        }

        // Diagnostic/maintenance path used by the command-line refresh tool.
        // It deliberately bypasses the normal primary-provider chain so a
        // source can be inspected and its cache refreshed without changing
        // the user's configured provider order.
        internal List<GameEvent> RefreshUsingProvider(string game, string server, GameEventProvider provider)
        {
            if (provider == null) throw new ArgumentNullException("provider");
            List<GameEvent> events = FetchAndValidate(provider, game, server);
            lock (_gate)
            {
                ApplyResults(game, server, provider.Id, new[] { new SourceResult(provider.Id, events, null) });
            }
            SaveCache();
            return events;
        }

        internal void ReplaceCacheForTest(GameEventCacheData data)
        {
            lock (_gate)
            {
                _cache = data ?? new GameEventCacheData();
                if (_cache.Records == null) _cache.Records = new List<GameEventCacheRecord>();
                if (_cache.CompletedRecurring == null) _cache.CompletedRecurring = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        public void SetCompleted(GameEvent item, bool completed)
        {
            if (item == null) return;
            if (!string.IsNullOrWhiteSpace(item.RecurrenceId) && !string.IsNullOrWhiteSpace(item.CycleKey))
            {
                bool changed = false;
                lock (_gate)
                {
                    if (_cache.CompletedRecurring == null)
                        _cache.CompletedRecurring = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    string existing;
                    if (completed)
                    {
                        if (!_cache.CompletedRecurring.TryGetValue(item.RecurrenceId, out existing) ||
                            !string.Equals(existing, item.CycleKey, StringComparison.OrdinalIgnoreCase))
                        {
                            _cache.CompletedRecurring[item.RecurrenceId] = item.CycleKey;
                            changed = true;
                        }
                    }
                    else if (_cache.CompletedRecurring.TryGetValue(item.RecurrenceId, out existing) &&
                        string.Equals(existing, item.CycleKey, StringComparison.OrdinalIgnoreCase))
                    {
                        _cache.CompletedRecurring.Remove(item.RecurrenceId);
                        changed = true;
                    }
                }
                if (changed) SaveCache();
                return;
            }
            lock (_gate)
            {
                foreach (GameEventCacheRecord record in _cache.Records ?? new List<GameEventCacheRecord>())
                    foreach (GameEvent cached in record.Events ?? new List<GameEvent>())
                        if (GameEventMerger.CanRestoreCompleted(item, cached)) cached.IsCompleted = completed;
            }
            SaveCache();
        }

        public void SetCompleted(string id, bool completed)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            bool changed = false;
            lock (_gate)
            {
                foreach (GameEventCacheRecord record in _cache.Records ?? new List<GameEventCacheRecord>())
                {
                    foreach (GameEvent item in record.Events ?? new List<GameEvent>())
                    {
                        if (!string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)) continue;
                        if (item.IsCompleted == completed) return;
                        item.IsCompleted = completed;
                        changed = true;
                        break;
                    }
                    if (changed) break;
                }
            }
            if (changed) SaveCache();
        }

        private sealed class SourceResult
        {
            internal readonly string Id;
            internal readonly DateTime Attempt;
            internal readonly List<GameEvent> Events;
            internal readonly string Error;

            internal SourceResult(string id, List<GameEvent> events, string error)
            {
                Id = id;
                Attempt = DateTime.Now;
                Events = events;
                Error = error;
            }
        }

        internal void RefreshBatch(IEnumerable<string> games, IDictionary<string,string> servers,
            IDictionary<string,string> sources, int refreshHours, bool force, object catalog)
        {
            int updated = 0;
            Parallel.ForEach(games, new ParallelOptions { MaxDegreeOfParallelism = 3 }, game =>
            {
                if (catalog != GameEventExtensions.Version) return;
                string server = GetServer(game, servers);
                if (server == null) return;
                string[] providerIds = GetSources(game, sources, server);
                string selection = string.Join(",", providerIds);
                if (!force)
                {
                    lock (_gate)
                    {
                        var record = FindRecord(game, server);
                        DateTime now = DateTime.Now;
                        providerIds = providerIds.Where(id => Due(record, id, now, refreshHours)).ToArray();
                    }
                }
                if (providerIds.Length == 0) return;

                var results = new List<SourceResult>();
                foreach (string id in providerIds)
                {
                    var provider = Provider(game, id);
                    if (catalog != GameEventExtensions.Version) return;
                    try
                    {
                        if (provider == null) throw new InvalidOperationException("信息源暂不可用");
                        var events = FetchAndValidate(provider, game, server);
                        results.Add(new SourceResult(id, events, null));
                        AppDiagnostics.Log("Game event source merged game=" + game + " provider=" + id + " events=" + events.Count);
                    }
                    catch (Exception ex)
                    {
                        string error = GameEventExtensions.IsSubscription(provider)
                            ? "请测试订阅并检查地址或格式" : GameEventText.Clean(ex.Message, 100);
                        results.Add(new SourceResult(id, null, error));
                        AppDiagnostics.Log("Game event source failed game=" + game + " provider=" + id + " error=" + error);
                    }
                }
                lock (_gate)
                {
                    if (catalog != GameEventExtensions.Version) return;
                    ApplyResults(game, server, selection, results);
                    updated++;
                }
            });
            if (updated == 0) return;
            SaveCache();
            AppDiagnostics.Log("Game event refresh finished games=" + updated + " intervalHours=" + refreshHours);
        }

        // Called under _gate. Read the latest completion flags here, after all network I/O.
        private void ApplyResults(string game, string server, string selection, IEnumerable<SourceResult> results)
        {
            var record = FindRecord(game, server);
            if (record == null)
            {
                record = new GameEventCacheRecord { Game = game, Server = server };
                _cache.Records.Add(record);
            }
            var byId = results.ToDictionary(r => r.Id);
            var rows = new List<GameEvent>();
            var states = new Dictionary<string, GameEventSourceState>();
            // Older caches contain rows merged across providers. Project each untouched
            // or failed provider's evidence separately. Retain unselected sources only
            // while they still exist in this game's catalog.
            foreach (string id in GameEventSourceOptions.ForGame(game))
            {
                var prior = State(record, id);
                SourceResult result;
                bool attempted = byId.TryGetValue(id, out result);
                if (attempted)
                {
                    var state = new GameEventSourceState { LastAttempt = result.Attempt, Failed = result.Error != null };
                    states[id] = state;
                    if (!state.Failed)
                    {
                        state.LastSuccess = result.Attempt;
                        state.Report = result.Events.Count(x => !x.EndAt.HasValue || x.EndAt.Value >= result.Attempt)
                            + " 条未截止  /  共 " + result.Events.Count + " 条";
                        RestoreCompleted(result.Events, record.Events);
                        rows.AddRange(result.Events);
                        record.FetchedAt = result.Attempt;
                        continue;
                    }
                    state.LastSuccess = prior == null ? null : prior.LastSuccess;
                    state.Report = "失败 · " + result.Error;
                }
                else if (prior != null && record.MergeVersion == GameEventMerger.Version) states[id] = prior;

                var selected = new[] { id };
                foreach (var old in record.Events ?? new List<GameEvent>())
                {
                    var retained = SelectedCopy(old, selected, attempted || record.IsStale);
                    if (retained != null) rows.Add(retained);
                }
            }
            record.SourceStates = states;
            record.Reports = null;
            record.Events = rows;
            record.MergeVersion = GameEventMerger.Version;
            record.Selection = selection;
            record.Source = string.Join("+", states.Where(x => !x.Value.Failed).Select(x => x.Key));
            // Individual retained rows are marked stale, including all-failure batches.
            record.IsStale = false;
        }

        private static void RestoreCompleted(List<GameEvent> events, List<GameEvent> previous)
        {
            var completed=(previous ?? new List<GameEvent>()).Where(old=>old.IsCompleted).ToList();
            foreach (GameEvent item in events)
                item.IsCompleted = completed.Any(old => GameEventMerger.CanRestoreCompleted(old, item));
        }

        private List<GameEvent> FetchAndValidate(GameEventProvider provider, string game, string server)
        {
            List<GameEvent> events = provider.FetchEvents(game, new GameEventFetchOptions { Server = server });
            if (events == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, provider.Id, "Provider 返回 null");
            List<GameEvent> normalized = GameEventNormalizer.Normalize(events, game, provider.Id, string.Empty, DateTime.Now);
            return normalized.Where(delegate(GameEvent item)
            {
                return string.IsNullOrWhiteSpace(item.Server) || string.Equals(item.Server, server, StringComparison.OrdinalIgnoreCase);
            }).ToList();
        }

        private void RegisterProviders()
        {
            foreach (var provider in new GameEventProvider[] {
                new GameCalProvider(), new SraActivityProvider(),
                new GenshinOfficialProvider(), new ZzzOfficialProvider(), new StarRailOfficialProvider(),
                new ArknightsProvider(), new ArknightsOfficialProvider(), new AnythingIcsArknightsProvider(),
                new EndfieldAkeDataProvider(), new EndfieldOfficialProvider(),
                new BlueArchiveGameKeeProvider(), new BlueArchiveOfficialProvider()
            }.Concat(GameEventExtensions.Providers())) _providersById.Add(provider.Id, provider);
        }
        private GameEventCacheData LoadCache()
        {
            try
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(GameEventCacheData));
                using (FileStream stream = File.OpenRead(_cacheFile))
                {
                    GameEventCacheData data = serializer.ReadObject(stream) as GameEventCacheData;
                    if (data == null || data.SchemaVersion != 1 || data.Records == null) throw new InvalidDataException("cache schema");
                    if (data.CompletedRecurring == null) data.CompletedRecurring = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (GameEventCacheRecord record in data.Records)
                    {
                        if (record.Events == null) record.Events = new List<GameEvent>();
                        if (string.IsNullOrWhiteSpace(record.Game)) record.Game = string.Empty;
                        if (string.IsNullOrWhiteSpace(record.Server)) record.Server = "CN";
                        foreach (GameEvent item in record.Events)
                        {
                            // Older builds mistakenly treated full HTML descriptions containing
                            // “每日/每周” as recurrence rules. Drop only those oversized values;
                            // explicit short recurrence metadata remains intact.
                            if (!string.IsNullOrWhiteSpace(item.RecurrenceText) &&
                                (item.RecurrenceText.IndexOf("<", StringComparison.Ordinal) >= 0 || item.RecurrenceText.Length > 160))
                                item.RecurrenceText = string.Empty;
                            item.Title = GameEventText.Clean(item.Title, 120);
                            item.EndText = GameEventText.Clean(item.EndText, 160);
                        }
                    }
                    // Cross-source merging is deferred until the current selection is known.
                    return data;
                }
            }
            catch (FileNotFoundException) { return new GameEventCacheData(); }
            catch (DirectoryNotFoundException) { return new GameEventCacheData(); }
            catch (Exception ex)
            {
                // The cache also owns the user's event completion state. A failed read
                // must never lead to a later automatic overwrite with a fresh snapshot.
                _cacheReadFailed = true;
                _cacheWarning = "活动缓存读取失败，已暂停保存，请检查后重启";
                AppDiagnostics.Log("Game event cache load failed: " + ex.Message);
                return new GameEventCacheData();
            }
        }

        private void SaveCache()
        {
            if (_cacheReadFailed || string.IsNullOrEmpty(_cacheFile)) return;
            lock (_fileGate) SaveCacheCore();
        }
        private void SaveCacheCore()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_cacheFile));
                string temporary = _cacheFile + ".tmp";
                var serializer = new DataContractJsonSerializer(typeof(GameEventCacheData));
                using (var buffer = new MemoryStream())
                {
                    // A shallow record list can race a completion toggle or another refresh.
                    lock (_gate) serializer.WriteObject(buffer, _cache);
                    using (FileStream stream = File.Create(temporary))
                    {
                        buffer.WriteTo(stream);
                        stream.Flush(true);
                    }
                }
                if (File.Exists(_cacheFile)) File.Replace(temporary,_cacheFile,null);
                else File.Move(temporary,_cacheFile);
                _cacheWarning = null;
            }
            catch (Exception ex)
            {
                _cacheWarning = "活动缓存保存失败，请检查目录权限或磁盘空间";
                AppDiagnostics.Log("Game event cache save failed: " + ex.Message);
            }
        }

        private GameEventCacheRecord FindRecord(string game, string server)
        {
            return (_cache.Records ?? new List<GameEventCacheRecord>()).FirstOrDefault(delegate(GameEventCacheRecord record)
            {
                return string.Equals(record.Game, game, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(record.Server ?? "CN", server ?? "CN", StringComparison.OrdinalIgnoreCase);
            });
        }

        private static string[] NormalizeGames(IEnumerable<string> games, IDictionary<string, string> servers)
        {
            return (games ?? GameIds.DefaultGames).Where(IsKnownGame)
                .Where(game => GetServer(game, servers) != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static Dictionary<string, string> CopyServers(IDictionary<string, string> servers)
        {
            Dictionary<string, string> copy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (servers != null)
                foreach (KeyValuePair<string, string> item in servers) copy[item.Key] = item.Value;
            return copy;
        }

        private static Dictionary<string, string> CopySources(IDictionary<string, string> sources)
        {
            Dictionary<string, string> copy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (sources != null)
                foreach (KeyValuePair<string, string> item in sources) copy[item.Key] = item.Value;
            return copy;
        }

        private static string[] GetSources(string game, IDictionary<string, string> sources, string server)
        {
            string source = null;
            if (sources != null) sources.TryGetValue(game, out source);
            string[] selection = GameEventSourceOptions.ParseSelection(game, source);
            if (game != GameIds.BlueArchive || server == "CN") return selection;
            // Never run the CN announcement reader abroad or enable an unselected replacement.
            return selection.Where(id => id != "bluearchive-official").ToArray();
        }

        private static string GetServer(string game, IDictionary<string, string> servers)
        {
            string server = null;
            if (servers != null) servers.TryGetValue(game, out server);
            if (string.IsNullOrWhiteSpace(server)) server = GameEventExtensions.Server(game);
            // A saved region can lose coverage. Never substitute another region's deadlines.
            return GameServerOptions.ForGame(game).FirstOrDefault(option =>
                string.Equals(option, server, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsKnownGame(string game)
        {
            return GameIds.AllGames.Any(delegate(string known) { return string.Equals(known, game, StringComparison.OrdinalIgnoreCase); });
        }
    }
}
