using System;
using System.Collections.Generic;
using System.Linq;

namespace LittleCountdown
{
    internal static class GameEventTestSuite
    {
        public static void Run()
        {
            GameEventMergeTests.Run();
            GameEventRefreshTests.Run();
            HoyoAnnouncementTests.Run();
            HypergryphAnnouncementTests.Run();
            ExtraGamesTests.Run();
            if (GameEventSourceOptions.ForGame(GameIds.BlueArchive).Length != 3 ||
                GameEventSourceOptions.ForGame(GameIds.BlueArchive)[0] != "bluearchive-gamekee")
                throw new Exception("Blue Archive source policy failed");
            if (GameEventSourceOptions.NormalizeSelection(GameIds.Arknights, "auto") != "arknights-prts,arknights-official" ||
                GameEventSourceOptions.NormalizeSelection(GameIds.Arknights, "arknights-official,arknights-prts") !=
                    "arknights-prts,arknights-official")
                throw new Exception("multi-source normalization failed");
            if (GameEventSourceOptions.NormalizeSelection(GameIds.Endfield, "gamecal,endfield-official") !=
                    "gamecal,endfield-official" ||
                GameEventSourceOptions.NormalizeSelection(GameIds.StarRail, "gamecal") != "gamecal")
                throw new Exception("explicit activity sources must be preserved");
            List<GameEvent> sraEvents = SraActivityProvider.ParsePayload(
                "{\"version\":\"1\",\"activities\":[{\"name\":\"SRA 测试活动\",\"description\":\"公开活动协议\",\"startTime\":\"2099-01-01T10:00:00\",\"endTime\":\"2099-01-08T03:59:59\",\"cover\":\"https://example.test/sra.png\"}]}",
                GameIds.Genshin, "https://starrailassistant.top/api/v1/activity/ys.json");
            if (sraEvents.Count != 1 || sraEvents[0].Title != "SRA 测试活动" || !sraEvents[0].EndAt.HasValue)
                throw new Exception("SRA activity protocol failed");
            List<GameEvent> akeDataEvents = EndfieldAkeDataProvider.ParseTables(
                "{\"act_test\":{\"name\":{\"id\":\"txt_act\"},\"timeId\":\"time_act\",\"tabImg\":\"tab_test\",\"tagIds\":[\"tag_challenge\"]}}",
                "{\"time_act\":{\"timeRangeList\":[{\"openTime\":\"2099/01/01 10:00:00\",\"closeTime\":\"2099/01/10 03:59:59\"}]},\"time_pool\":{\"timeRangeList\":[{\"openTime\":\"2099/01/02 10:00:00\",\"closeTime\":\"2099/01/12 03:59:59\"}]}}",
                "{\"tag_challenge\":{\"name\":{\"id\":\"txt_tag\"}}}",
                "{\"txt_act\":\"AKEData 测试活动\",\"txt_tag\":\"挑战活动\",\"txt_pool\":\"测试寻访\",\"txt_char\":\"测试干员\"}",
                "{\"pool\":{\"name\":{\"id\":\"txt_pool\"},\"clientTopTimeId\":\"time_pool\",\"upCharIds\":[\"char\"],\"type\":0}}",
                "{\"char\":{\"name\":{\"id\":\"txt_char\"}}}", "https://www.akedata.wiki");
            if (akeDataEvents.Count != 2 ||
                !akeDataEvents.Any(delegate(GameEvent item) { return item.Title == "AKEData 测试活动" && item.Category == GameEventCategories.Stage; }) ||
                !akeDataEvents.Any(delegate(GameEvent item) { return item.Title == "测试寻访" && item.IsGacha && item.BannerUrl.Contains("icon_char.png"); }))
                throw new Exception("AKEData client table protocol failed");
            DateTime filterNow = DateTime.Now;
            List<CountdownItem> filterItems = new List<CountdownItem>
            {
                new CountdownItem { Title = "今天截止", TargetDate = filterNow.AddHours(12), HasTime = true },
                new CountdownItem { Title = "本周截止", TargetDate = filterNow.AddDays(2), HasTime = true },
                new CountdownItem { Title = "下月截止", TargetDate = filterNow.AddMonths(2), HasTime = true }
            };
            if (CountdownRules.FilterActive(filterItems, "Day", filterNow).Count != 1 ||
                CountdownRules.FilterActive(filterItems, "Week", filterNow).Count != 2 ||
                CountdownRules.FilterActive(filterItems, "Month", filterNow).Count != 2)
                throw new Exception("rolling countdown filter failed");

            DateTime colorNow = new DateTime(2026, 8, 17, 12, 0, 0);
            if (CountdownVisualRules.GetUrgency(colorNow.AddHours(24), colorNow) != CountdownVisualRules.Urgent ||
                CountdownVisualRules.GetUrgency(colorNow.AddHours(24).AddMinutes(1), colorNow) != CountdownVisualRules.Soon ||
                CountdownVisualRules.GetUrgency(colorNow.AddDays(3), colorNow) != CountdownVisualRules.Soon ||
                CountdownVisualRules.GetUrgency(colorNow.AddDays(3).AddMinutes(1), colorNow) != CountdownVisualRules.Normal ||
                CountdownVisualRules.GetUrgency(colorNow.AddHours(-1), colorNow) != CountdownVisualRules.Soon)
                throw new Exception("countdown urgency thresholds failed");
            CountdownItem dateOnly = new CountdownItem { TargetDate = colorNow.Date, HasTime = false };
            if (CountdownVisualRules.GetUrgency(CountdownVisualRules.GetDeadline(dateOnly), colorNow) != CountdownVisualRules.Urgent)
                throw new Exception("date-only urgency failed");

            List<GameEvent> explicitEvents = GameEventJsonParser.Parse(
                "[{\"id\":\"e1\",\"title\":\"测试活动\",\"category\":\"shop\",\"startAt\":\"2026-08-10T00:00:00+08:00\",\"endAt\":\"2026-08-18T03:59:00+08:00\"}]",
                GameIds.Genshin, "test", "https://example.test/events");
            if (explicitEvents.Count != 1 || explicitEvents[0].EndKind != GameEventTimeCertainty.Explicit ||
                explicitEvents[0].Category != GameEventCategories.Shop) throw new Exception("game event normalization failed");

            List<GameEvent> anythingIcsShape = GameEventJsonParser.Parse(
                "[{\"id\":\"ics-1\",\"name\":\"anything-ics 活动\",\"start\":\"2026-08-01T08:00:00.000Z\",\"end\":\"2026-08-21T19:59:00.000Z\"}]",
                GameIds.Arknights, "arknights-anything-ics", "https://avgt.ink/ics/ark-event.json");
            if (anythingIcsShape.Count != 1 || anythingIcsShape[0].Title != "anything-ics 活动" ||
                !anythingIcsShape[0].EndAt.HasValue)
                throw new Exception("anything-ics JSON shape failed");

            List<GameEvent> relativeEvents = GameEventJsonParser.Parse(
                "{\"events\":[{\"name\":\"版本活动\",\"endText\":\"本版本结束前\"}]}",
                GameIds.Endfield, "test", "https://example.test/events");
            if (relativeEvents.Count != 1 || relativeEvents[0].EndAt.HasValue ||
                relativeEvents[0].EndKind != GameEventTimeCertainty.Relative) throw new Exception("relative event failed");

            List<GameEvent> gameCalRelative = GameEventJsonParser.Parse(
                "{\"events\":[{\"id\":\"gc-relative\",\"title\":\"版本活动\",\"start_time\":\"2026-08-09T12:00:00+08:00\",\"end_time_kind\":\"relative\",\"end_time_text\":\"版本维护前\",\"is_gacha\":true,\"gacha_kind\":\"character\",\"banner\":\"https://example.test/banner.png\"}]}",
                GameIds.Endfield, "gamecal", "https://gamecal.nv5.me/api/events/endfield");
            if (gameCalRelative.Count != 1 || gameCalRelative[0].EndAt.HasValue ||
                gameCalRelative[0].EndKind != GameEventTimeCertainty.Relative ||
                gameCalRelative[0].EndText != "版本维护前" || !gameCalRelative[0].IsGacha ||
                gameCalRelative[0].GachaKind != "character" ||
                gameCalRelative[0].Category != GameEventCategories.Banner)
                throw new Exception("GameCal relative/gacha fields failed");
            List<GameEvent> summaryEvents = GameCalProvider.ParseSummaryGame(
                "{\"code\":200,\"data\":{\"games\":[{\"game\":\"genshin\",\"events\":[{\"id\":\"s1\",\"title\":\"summary event\",\"start_time\":\"2026-08-10T00:00:00Z\",\"end_time\":\"2026-08-20T00:00:00Z\"}]},{\"game\":\"zzz\",\"events\":[{\"id\":\"s2\",\"title\":\"other game\",\"start_time\":\"2026-08-10T00:00:00Z\",\"end_time\":\"2026-08-20T00:00:00Z\"}]}]}}",
                GameIds.Genshin);
            if (summaryEvents.Count != 1 || summaryEvents[0].Id != "s1" || summaryEvents[0].Game != GameIds.Genshin)
                throw new Exception("GameCal summary selection failed");

            List<GameEvent> fixedWindowEvents = GameEventJsonParser.Parse(
                "{\"events\":[{\"title\":\"深度巡防-三倍赏金\",\"start_time\":\"2026-08-12T04:00:00+08:00\",\"end_time\":\"2026-08-17T03:59:00+08:00\",\"description\":\"活动期间每日重置奖励\"}]}",
                GameIds.Zzz, "test", "https://example.test/events");
            if (fixedWindowEvents.Count != 1 || fixedWindowEvents[0].IsRecurring)
                throw new Exception("fixed-window event misclassified as recurring");

            List<GameEvent> recurringEvents = GameEventJsonParser.Parse(
                "{\"events\":[{\"title\":\"每周补给\",\"recurrence\":{\"type\":\"weekly\",\"day\":\"Sunday\"}}]}",
                GameIds.Genshin, "test", "https://example.test/events");
            if (recurringEvents.Count != 1 || !recurringEvents[0].IsRecurring ||
                recurringEvents[0].EndKind != GameEventTimeCertainty.Recurring ||
                recurringEvents[0].RecurrenceText.IndexOf("weekly", StringComparison.OrdinalIgnoreCase) < 0)
                throw new Exception("recurring event failed");

            List<GameEvent> inferredEvents = GameEventNormalizer.Normalize(new[]
            {
                new GameEvent
                {
                    Title = "每日活动",
                    Game = GameIds.Zzz,
                    StartAt = new DateTime(2026, 8, 10),
                    EndAt = new DateTime(2026, 8, 18),
                    EndKind = GameEventTimeCertainty.Inferred
                }
            }, GameIds.Zzz, "test", "https://example.test/events", DateTime.Now);
            if (inferredEvents.Count != 1 || inferredEvents[0].EndKind != GameEventTimeCertainty.Inferred)
                throw new Exception("inferred event failed: count=" + inferredEvents.Count + (inferredEvents.Count == 0 ? string.Empty : ",kind=" + inferredEvents[0].EndKind));

            List<GameEvent> duplicateEvents = GameEventNormalizer.Normalize(new[]
            {
                new GameEvent { Game = GameIds.Genshin, Server = "CN", Title = "同一活动", Category = "event", EndText = "版本结束前" },
                new GameEvent { Game = GameIds.Genshin, Server = "CN", Title = "同一活动", Category = "event", EndText = "版本结束前" }
            }, GameIds.Genshin, "gamecal", string.Empty, DateTime.Now);
            if (duplicateEvents.Count != 1 || string.IsNullOrWhiteSpace(duplicateEvents[0].Id)) throw new Exception("event dedupe failed");

            if (GameEventJsonParser.Parse("[]", GameIds.Genshin, "test", string.Empty).Count != 0)
                throw new Exception("empty provider response failed");
            ExpectProviderError("<html>error</html>", GameProviderErrorKind.SchemaError);
            ExpectProviderError("{}", GameProviderErrorKind.SchemaError);

            List<GameEvent> arknightsEvents = ArknightsScheduleParser.Parse(
                "{\"parse\":{\"wikitext\":{\"*\":\"| 夏日活动 || 2026/08/01 03:59 - 2026/08/15 03:59\\n\"}}}",
                GameIds.Arknights, "test-prts", "https://prts.wiki/");
            if (arknightsEvents.Count != 1 || arknightsEvents[0].EndKind != GameEventTimeCertainty.Explicit)
                throw new Exception("arknights parser failed");

            List<GameEvent> officialArknights = ArknightsOfficialParser.Parse(
                "{\"newsData\":{\"ACTIVITY\":[{\"cid\":\"a1\",\"title\":\"夏日活动\",\"displayTime\":1784982000,\"brief\":\"活动时间：08月01日 12:00 - 08月29日 03:59\"}],\"NEWS\":[]}}",
                GameIds.Arknights, "test-official", "https://ak.hypergryph.com/");
            if (officialArknights.Count != 1 || officialArknights[0].EndAt.Value.Day != 29)
                throw new Exception("official arknights parser failed");

            List<GameEvent> prtsMarkdown = ArknightsPrtsMarkdownParser.Parse(
                "| 夏日活动 | 2026-08-01 03:59 - 2026-08-15 03:59 | 进行中 |",
                GameIds.Arknights, "test-prts-mirror", "https://r.jina.ai/");
            if (prtsMarkdown.Count != 1 || prtsMarkdown[0].EndAt.Value.Day != 15)
                throw new Exception("arknights PRTS mirror parser failed");

            List<GameEvent> prtsCardMarkdown = ArknightsPrtsMarkdownParser.Parse(
                "| [![Image 1](https://example.test/a.jpg)](https://prts.wiki/w/a) [【限定寻访·夏季】车辙与风的归所](https://prts.wiki/w/b) | 2026-08-01 12:00~ 2026-08-15 03:59 |",
                GameIds.Arknights, "test-prts-card-mirror", "https://r.jina.ai/");
            if (prtsCardMarkdown.Count != 1 || prtsCardMarkdown[0].Title.IndexOf("车辙与风", StringComparison.OrdinalIgnoreCase) < 0)
                throw new Exception("arknights card-pool mirror parser failed");

            List<GameEvent> prtsTemplate = ArknightsWikitextEventParser.Parse(
                "{{活动\n|活动名称=模板夏日活动\n|开始时间=2026年8月1日 04:00\n|结束时间=2026年8月15日 03:59\n}}",
                GameIds.Arknights, "test-prts-core", "https://prts.wiki/");
            if (prtsTemplate.Count != 1 || prtsTemplate[0].Title != "模板夏日活动" || prtsTemplate[0].EndAt.Value.Day != 15)
                throw new Exception("arknights wikitext template parser failed");

            List<GameEvent> prtsCardTable = ArknightsWikitextEventParser.Parse(
                "| [[文件:卡池.jpg|缩略图]]<br/>[[车辙与风的归所|【限定寻访·夏季】车辙与风的归所]] || 2026-08-01 12:00~<br/>2026-08-15 03:59\n",
                GameIds.Arknights, "test-prts-card", "https://prts.wiki/w/卡池一览");
            if (prtsCardTable.Count != 1 || prtsCardTable[0].Title.IndexOf("车辙与风", StringComparison.OrdinalIgnoreCase) < 0 ||
                prtsCardTable[0].Category != GameEventCategories.Banner)
                throw new Exception("arknights card-pool table parser failed");

            List<GameEvent> prtsRotationTable = ArknightsWikitextEventParser.Parse(
                "|72\n|[[文件:干员轮换卡池72.png|400px|link=寻访模拟/干员轮换卡池72]]\n|2026-08-06 04:00~<br/>2026-08-20 03:59\n",
                GameIds.Arknights, "test-prts-rotation", "https://prts.wiki/w/卡池一览");
            if (prtsRotationTable.Count != 1 || prtsRotationTable[0].Title.IndexOf("干员轮换卡池72", StringComparison.OrdinalIgnoreCase) < 0)
                throw new Exception("arknights rotation-pool parser failed");

            List<ArknightsActivityLinkCandidate> activityLinks = ArknightsPrtsActivityLinkParser.Parse(
                "| 2026-08-08 16:00 || [[奇象巡展]] || 进行中 ||\n| 2026-05-15 16:00 || [[重启锚点]] || 进行中 ||",
                new DateTime(2026, 8, 16), new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
            if (activityLinks.Count != 2 || !activityLinks.Any(delegate(ArknightsActivityLinkCandidate item)
                { return item.Title == "奇象巡展" && item.IsOngoing; }))
                throw new Exception("arknights activity-link parser failed");

            List<GameEvent> activityDetail = ArknightsPrtsActivityDetailParser.Parse(
                "活动时间：08月01日 12:00 - 08月29日 03:59\n活动商店开放时间：08月01日 12:00 - 09月05日 03:59\n奖励领取结束时间：09月12日 03:59",
                "夏日活动", GameIds.Arknights, "test-prts-detail", "https://prts.wiki/w/夏日活动", 2026);
            if (activityDetail.Count != 3 || !activityDetail.Any(delegate(GameEvent item)
                { return item.Title == "夏日活动" && item.EndAt.Value.Day == 29; }) ||
                !activityDetail.Any(delegate(GameEvent item)
                { return item.Category == GameEventCategories.Shop && item.EndAt.Value.Day == 5; }) ||
                !activityDetail.Any(delegate(GameEvent item)
                { return item.Category == GameEventCategories.Claim && item.EndAt.Value.Day == 12; }))
                throw new Exception("arknights activity-detail parser failed");

            List<GameEvent> officialArticle = ArknightsOfficialArticleParser.Parse(
                "<html><body><p>活动时间：08月01日 12:00 - 08月29日 03:59</p></body></html>",
                "夏日活动", GameIds.Arknights, "test-official-article", "https://ak.hypergryph.com/news/8571.html", 2026);
            if (officialArticle.Count != 1 || officialArticle[0].EndAt.Value.Day != 29)
                throw new Exception("arknights official article parser failed");

            List<GameEvent> askEvents = ArknightsPrtsAskParser.Parse(
                "{\"query\":{\"results\":{\"奇象巡展\":{\"printouts\":{\"名称\":[{\"fulltext\":\"奇象巡展\"}],\"活动开始时间cn\":[{\"timestamp\":\"1786176000\"}],\"活动结束时间cn\":[{\"timestamp\":\"1788465540\"}],\"兑换结束时间cn\":[{\"timestamp\":\"1788724740\"}]}}}}}",
                GameIds.Arknights, "test-prts-ask", "https://prts.wiki/w/");
            // CN deadlines are displayed in the local time zone of the running application.
            var activityEnd = new DateTimeOffset(2026, 9, 4, 3, 59, 0, TimeSpan.FromHours(8)).LocalDateTime;
            var shopEnd = new DateTimeOffset(2026, 9, 7, 3, 59, 0, TimeSpan.FromHours(8)).LocalDateTime;
            if (askEvents.Count != 2 || !askEvents.Any(delegate(GameEvent item)
                { return item.Title == "奇象巡展" && item.EndAt == activityEnd; }) ||
                !askEvents.Any(delegate(GameEvent item)
                { return item.Category == GameEventCategories.Shop && item.EndAt == shopEnd; }))
                throw new Exception("arknights ASK parser failed");

            List<GameEvent> rewardCycle = new List<GameEvent>();
            ArknightsPrtsScheduleHints.Add(rewardCycle, GameIds.Arknights, "test-prts");
            if (rewardCycle.Count != 1 || !rewardCycle[0].EndAt.HasValue ||
                rewardCycle[0].Title.IndexOf("保全派驻", StringComparison.OrdinalIgnoreCase) < 0)
                throw new Exception("arknights reward-cycle hint failed");

            List<GameEvent> mergedDeadlines = ArknightsDeadlineMerger.Merge(
                prtsTemplate,
                new List<GameEvent>
                {
                    new GameEvent { Game = GameIds.Arknights, Title = "模板夏日活动", StartAt = new DateTime(2026, 8, 1, 4, 0, 0), EndAt = new DateTime(2026, 8, 16, 3, 59, 0), EndKind = GameEventTimeCertainty.Explicit, SourceUrl = "https://ak.hypergryph.com/" }
                }, GameIds.Arknights, "arknights-prts");
            if (mergedDeadlines.Count != 1 || mergedDeadlines[0].EndAt.Value.Day != 16)
                throw new Exception("arknights official deadline merge failed");

            List<GameEvent> blueArchive = BlueArchiveScheduleParser.Parse(
                "{\"Events\":[{\"Id\":1,\"Original\":{\"EventOpenCn\":1784982000,\"EventCloseCn\":1787486340}}]}",
                "{\"EventName\":{\"1\":\"测试活动\"}}", GameIds.BlueArchive, "CN", "test-schaledb", "https://schaledb.com/");
            if (blueArchive.Count != 1 || blueArchive[0].Title != "测试活动")
                throw new Exception("blue archive parser failed");

            List<GameEvent> blueArchiveGameKee = BlueArchiveGameKeeParser.Parse(
                "{\"code\":0,\"data\":[{\"module\":{\"name\":\"活动周历\"},\"list\":{\"16\":[{\"id\":7494,\"title\":\"大决战：【白&黑 • 室内战】\",\"begin_at\":1786600800,\"end_at\":1786996800,\"pub_area\":\"国服\",\"link_url\":\"https://www.gamekee.com/ba/712258.html\"}]}}]}",
                "{\"code\":0,\"data\":[{\"id\":2904,\"name\":\"桔梗(泳装)\",\"start_at\":4092703200,\"end_at\":4093912800,\"server_id\":16,\"link_url\":\"https://www.gamekee.com/ba/667849\"},{\"id\":2905,\"name\":\"莲华(泳装)\",\"start_at\":4092703200,\"end_at\":4093912800,\"server_id\":16}]}",
                GameIds.BlueArchive, "CN", "https://www.gamekee.com/v1/wiki/indexV2", "https://www.gamekee.com/v1/cardPool/query-list");
            if (blueArchiveGameKee.Count != 2 ||
                !blueArchiveGameKee.Any(delegate(GameEvent item) { return item.Category == GameEventCategories.Raid; }) ||
                !blueArchiveGameKee.Any(delegate(GameEvent item) { return item.Category == GameEventCategories.Banner && item.Title.IndexOf("莲华", StringComparison.OrdinalIgnoreCase) >= 0; }))
                throw new Exception("blue archive GameKee parser failed");

            List<GameEvent> blueArchiveOfficial = BlueArchiveOfficialParser.Parse(
                "{\"code\":0,\"data\":{\"rows\":[{\"id\":1888,\"title\":\"限时活动\",\"content\":\"<p>活动持续时间：08月13日 14:00 ~ 08月20日 13:59</p>\"}]}}",
                GameIds.BlueArchive, "test-blue-official", "https://bluearchive-cn.com/");
            if (blueArchiveOfficial.Count != 1 || blueArchiveOfficial[0].EndAt.Value.Day != 20)
                throw new Exception("official blue archive parser failed");

            List<GameEvent> cleaned = GameEventJsonParser.Parse(
                "{\"events\":[{\"title\":\"图片活动\",\"endText\":\"<p>本版本结束前</p><img src='x'>\"}]}",
                GameIds.Endfield, "test", string.Empty);
            if (cleaned.Count != 1 || cleaned[0].EndText.IndexOf("<", StringComparison.Ordinal) >= 0)
                throw new Exception("event display text cleaning failed");

            GameEventCacheData cache = new GameEventCacheData();
            cache.Records.Add(new GameEventCacheRecord
            {
                Game = GameIds.Genshin,
                FetchedAt = DateTime.Now.AddHours(-8),
                Source = "test-cache",
                Selection = GameEventSourceOptions.DefaultForGame(GameIds.Genshin),
                Events = duplicateEvents
            });
            GameEventService service = new GameEventService(cache, new GameEventProvider[0]);
            GameEventSyncSnapshot snapshot = service.GetSnapshot();
            if (snapshot.Events.Count != 1 || snapshot.Events[0].IsStale) throw new Exception("cache read failed");
            cache.Records[0].IsStale = true;
            service.ReplaceCacheForTest(cache);
            if (!service.GetSnapshot().Events[0].IsStale) throw new Exception("stale cache flag failed");

            var legacyServers = new Dictionary<string, string> { { GameIds.Genshin, "JP" } };
            if (GameIds.BuiltIn.Any(game => game != GameIds.BlueArchive && !GameServerOptions.ForGame(game).SequenceEqual(new[] { "CN" })) ||
                !GameServerOptions.ForGame(GameIds.BlueArchive).SequenceEqual(GameServerOptions.AllServers))
                throw new Exception("server catalog mismatch");
            if (service.GetSnapshotForDisplay(new[] { GameIds.Genshin }, legacyServers).Events.Count != 0 ||
                service.ShouldRefresh(new[] { GameIds.Genshin }, legacyServers, 6, DateTime.Now))
                throw new Exception("unsupported region must not receive cache, weekly events or network requests");
            if (service.ShouldRefresh(new[] { GameIds.BlueArchive },
                new Dictionary<string, string> { { GameIds.BlueArchive, "JP" } },
                new Dictionary<string, string> { { GameIds.BlueArchive, "bluearchive-official" } }, 6, DateTime.Now))
                throw new Exception("a CN-only selection must not subscribe to other feeds");
            GameEvent serverEvent = duplicateEvents[0].Clone(false);
            serverEvent.Game = GameIds.BlueArchive;
            serverEvent.Source = "bluearchive-gamekee";
            serverEvent.Server = "JP";
            GameEventCacheData serverCache = new GameEventCacheData();
            serverCache.Records.Add(new GameEventCacheRecord
            {
                Game = GameIds.BlueArchive,
                Server = "JP",
                FetchedAt = DateTime.Now,
                Source = "server-test",
                Selection = GameEventSourceOptions.DefaultForGame(GameIds.BlueArchive),
                Events = new List<GameEvent> { serverEvent }
            });
            service.ReplaceCacheForTest(serverCache);
            GameEventSyncSnapshot serverSnapshot = service.GetSnapshot(new[] { GameIds.BlueArchive },
                new Dictionary<string, string> { { GameIds.BlueArchive, "JP" } });
            if (serverSnapshot.Events.Count != 1 || serverSnapshot.Events[0].Server != "JP") throw new Exception("server filter failed");
            service.SetCompleted(serverEvent.Id, true);
            if (!service.GetSnapshot(new[] { GameIds.BlueArchive },
                new Dictionary<string, string> { { GameIds.BlueArchive, "JP" } }).Events[0].IsCompleted)
                throw new Exception("game event completion failed");
            if (service.GetSnapshot(new string[0], new Dictionary<string, string>()).Events.Count != 0)
                throw new Exception("empty game selection failed");

            service.ReplaceCacheForTest(new GameEventCacheData());
            GameEventSyncSnapshot recurringSnapshot = service.GetSnapshotForDisplay(
                new[] { GameIds.Genshin, GameIds.Zzz },
                new Dictionary<string, string> { { GameIds.Genshin, "CN" }, { GameIds.Zzz, "CN" } });
            GameEvent recurring = recurringSnapshot.Events.FirstOrDefault(delegate(GameEvent item)
            {
                return item.Game == GameIds.Zzz && item.Title == "零号空洞" && item.IsRecurring;
            });
            if (recurring == null || recurring.StartAt == null || recurring.EndAt == null)
                throw new Exception("built-in recurring activity failed");
            GameEvent imaginarium = recurringSnapshot.Events.FirstOrDefault(delegate(GameEvent item)
            {
                return item.Game == GameIds.Genshin && item.Title == "幻想真境剧诗" && item.IsRecurring;
            });
            if (imaginarium == null || !imaginarium.StartAt.HasValue || !imaginarium.EndAt.HasValue)
                throw new Exception("genshin imaginarium recurring activity failed");
            service.SetCompleted(recurring, true);
            GameEvent completedRecurring = service.GetSnapshotForDisplay(
                new[] { GameIds.Zzz }, new Dictionary<string, string> { { GameIds.Zzz, "CN" } }).Events
                .FirstOrDefault(delegate(GameEvent item) { return item.Id == recurring.Id; });
            if (completedRecurring == null || !completedRecurring.IsCompleted)
                throw new Exception("recurring cycle completion failed");
        }

        private static void ExpectProviderError(string json, GameProviderErrorKind kind)
        {
            try
            {
                GameEventJsonParser.Parse(json, GameIds.Genshin, "test", string.Empty);
                throw new Exception("expected provider error");
            }
            catch (GameProviderException ex)
            {
                if (ex.Kind != kind) throw new Exception("provider error kind failed");
            }
        }
    }
}
