using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace LittleCountdown
{
    internal static class GameEventRefreshTests
    {
        private sealed class Feed : GameEventProvider
        {
            public string Id { get; private set; }
            internal int Calls;
            internal bool Fail, Empty;
            internal Feed(string id) { Id = id; }
            public bool Supports(string game) { return game == GameIds.Genshin; }
            public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
            {
                Calls++;
                if (Fail) throw new IOException("temporary");
                if (Empty) return new List<GameEvent>();
                return new List<GameEvent> { new GameEvent {
                    Id = Id, Title = Id, Game = game, Source = Id, Server = options.Server,
                    StartAt = new DateTime(2099, 2, 1), EndAt = new DateTime(2099, 2, 10)
                }};
            }
        }

        private static void Check(bool value, string message)
        {
            if (!value) throw new Exception("Source refresh regression: " + message);
        }

        public static void Run()
        {
            CheckCacheReadFailure();
            CheckCycleBoundary();
            const string game = GameIds.Genshin;
            var a = new Feed("gamecal");
            var b = new Feed("genshin-official");
            var games = new[] { game };
            var sources = new Dictionary<string, string> { { game, a.Id + "," + b.Id } };
            var cache = new GameEventCacheData();
            var service = new GameEventService(cache, new[] { a, b });
            Action<bool> refresh = force => service.RefreshBatch(games, null, sources, 6, force, GameEventExtensions.Version);
            refresh(false);
            Check(a.Calls == 1 && b.Calls == 1, "initial fetch");
            var item = service.GetSnapshot(games, null).Events.Single(x => x.Source == b.Id);
            service.SetCompleted(item, true);
            var states = cache.Records.Single().SourceStates;
            DateTime firstSuccess = states[b.Id].LastSuccess.Value;
            states[b.Id].LastAttempt = DateTime.Now.AddHours(-7);
            b.Fail = true;
            refresh(false);
            Check(a.Calls == 1 && b.Calls == 2, "only the expired feed is retried");
            states = cache.Records.Single().SourceStates;
            Check(states[b.Id].Failed && states[b.Id].LastSuccess == firstSuccess, "failure cannot replace last success");
            var snapshot = service.GetSnapshot(games, null);
            var old = snapshot.Events.Single(x => x.Source == b.Id);
            Check(old.IsCompleted && old.IsStale && !snapshot.Events.Single(x => x.Source == a.Id).IsStale,
                "preserve stale completion and fresh sibling");
            Check(service.Report(game, "CN", b.Id).Contains("上次成功") && snapshot.Errors.Count == 1, "visible source status");
            DateTime retry = states[b.Id].LastAttempt.AddMinutes(30);
            Check(!service.ShouldRefresh(games, null, sources, 6, retry.AddSeconds(-1)) &&
                service.ShouldRefresh(games, null, sources, 6, retry), "backoff boundary");
            sources[game] = a.Id;
            Check(!service.ShouldRefresh(games, null, sources, 6, retry), "unselected failure ignored");
            sources[game] += "," + b.Id;
            refresh(false);
            Check(a.Calls == 1 && b.Calls == 2, "no early request");
            var serializer = new DataContractJsonSerializer(typeof(GameEventCacheData));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, cache);
                stream.Position = 0;
                cache = (GameEventCacheData)serializer.ReadObject(stream);
            }
            service.ReplaceCacheForTest(cache);
            states = cache.Records.Single().SourceStates;
            Check(states[b.Id].Failed && states[b.Id].LastSuccess.HasValue, "state survives cache serialization");
            states[b.Id].LastAttempt = DateTime.Now.AddMinutes(-31);
            b.Fail = false;
            refresh(false);
            snapshot = service.GetSnapshot(games, null);
            Check(a.Calls == 1 && b.Calls == 3 && !snapshot.Events.Any(x => x.IsStale) &&
                snapshot.Events.Any(x => x.IsCompleted) && snapshot.Errors.Count == 0, "retry recovery");
            a.Empty = true;
            refresh(true);
            Check(a.Calls == 2 && b.Calls == 4 && service.GetSnapshot(games, null).Events.Count == 1 &&
                service.Report(game, "CN", a.Id).Contains("共 0 条"), "manual refresh and valid empty feed");
            var legacy = cache.Records.Single();
            legacy.SourceStates = null;
            legacy.Reports = new Dictionary<string, string> { { b.Id, "1 条未截止" } };
            a.Fail = b.Fail = true;
            Check(service.ShouldRefresh(games, null, sources, 6, DateTime.Now), "no guessed success from legacy data");
            refresh(false);
            snapshot = service.GetSnapshot(games, null);
            Check(snapshot.Errors.Count == 2 && snapshot.Events.Single().IsCompleted &&
                snapshot.Events.Single().IsStale && !legacy.SourceStates[b.Id].LastSuccess.HasValue,
                "preserve last good legacy data on total failure");
            Console.WriteLine("SOURCE_REFRESH_TESTS_OK");
        }

        private static void CheckCycleBoundary()
        {
            DateTime boundary = new DateTime(2026, 12, 28, 4, 0, 0);
            Func<DateTime, GameEvent> weekly = now => GameEventRecurringCatalog.Build(GameIds.Genshin, "CN",
                now.AddDays(-10), now.AddDays(10), now).Single(x => x.RecurrenceId == "gamecal-genshin-weekly");
            var previous = weekly(boundary.AddMinutes(-1));
            var current = weekly(boundary);
            Check(previous.EndAt == boundary && current.StartAt == boundary &&
                current.EndAt == boundary.AddDays(7) && previous.CycleKey != current.CycleKey,
                "weekly rollover at exactly 04:00");
        }

        private static void CheckCacheReadFailure()
        {
            string directory = Path.Combine(Path.GetTempPath(), "GameEventCache-" + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(directory, "game-events-cache.json");
            Directory.CreateDirectory(directory);
            try
            {
                var item = new GameEvent { RecurrenceId = "test", CycleKey = "cycle" };
                new GameEventService(directory).SetCompleted(item, true);
                string before = File.ReadAllText(file);
                GameEventService blocked;
                using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    blocked = new GameEventService(directory);
                blocked.SetCompleted(new GameEvent { RecurrenceId = "test", CycleKey = "other" }, true);
                Check(File.ReadAllText(file) == before && blocked.GetSnapshot().Errors.ContainsKey("cache"),
                    "a blocked read cannot overwrite saved completions");
            }
            finally
            {
                File.Delete(file);
                File.Delete(file + ".tmp");
                Directory.Delete(directory);
            }
        }
    }
}
