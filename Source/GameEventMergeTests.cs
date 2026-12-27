using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Web.Script.Serialization;

namespace LittleCountdown
{
    internal static class GameEventMergeTests
    {
        private static int checks;
        private static void Check(bool value, string message)
        {
            checks++;
            if (!value) throw new Exception("Merge regression: " + message);
        }
        private static GameEvent Row(string title, string source)
        {
            return new GameEvent { Id = "42", Game = GameIds.BlueArchive, Server = "CN", Title = title,
                Category = GameEventCategories.Event, Source = source, SourceUrl = "https://example.test/" + source,
                StartAt = new DateTime(2099, 9, 24, 14, 0, 0), EndAt = new DateTime(2099, 10, 8, 14, 0, 0),
                EndKind = GameEventTimeCertainty.Explicit, FetchedAt = new DateTime(2099, 10, 4) };
        }
        public static void Run()
        {
            checks = 0;
            GameEvent a = Row("限时活动【夏日天空的约定】", "bluearchive-gamekee");
            GameEvent b = Row("【预告】限时活动：夏日天空的约定", "bluearchive-official");
            b.EndAt = b.EndAt.Value.AddMinutes(-1);
            b.StartAt = null; // maintenance opening has no known hour
            List<GameEvent> merged = GameEventMerger.Merge(new[] { a, b });
            Check(merged.Count == 1 && merged[0].Source == b.Source && merged[0].EndAt == b.EndAt, "official date precedence");
            Check(merged[0].Evidence.Count == 2 && !merged[0].HasTimeConflict, "evidence and one-minute boundary");
            Check(GameEventMerger.Merge(merged)[0].Evidence.Count == 2, "idempotence");
            Check(GameEventMerger.Merge(new[] { b, a })[0].Source == merged[0].Source, "provider order independence");
            b.StartAt = a.StartAt;
            b.EndAt = a.EndAt.Value.AddDays(2);
            merged = GameEventMerger.Merge(new[] { a, b });
            Check(merged.Count == 1 && merged[0].HasTimeConflict && merged[0].EndAt == b.EndAt, "visible real date conflict");
            Check(GameEventMerger.Tooltip(merged[0]).Contains("时间存在差异"), "conflict tooltip");
            GameEvent corrected = b.Clone(false); corrected.EndAt = b.EndAt.Value.AddDays(1);
            b.SourceUpdatedAt = new DateTime(2099, 10, 1);
            corrected.SourceUpdatedAt = new DateTime(2099, 10, 2);
            Check(GameEventMerger.Merge(new[] { corrected, b })[0].EndAt == corrected.EndAt, "latest official publication wins");
            foreach (string game in GameIds.AllGames)
            {
                GameEvent left = Row("「共同活动」活动：参与获取奖励", "gamecal"); left.Game = game;
                GameEvent right = Row("共同活动", "sra-activity"); right.Game = game;
                Check(GameEventMerger.Merge(new[] { left, right }).Count == 1, "shared headline rule for " + game);
            }
            GameEvent other = a.Clone(false); other.Server = "JP";
            Check(GameEventMerger.Merge(new[] { a, other }).Count == 2, "different servers");
            other = a.Clone(false); other.Game = GameIds.Genshin;
            Check(GameEventMerger.Merge(new[] { a, other }).Count == 2, "different games with same ID");
            other = a.Clone(false); other.Title = "限时活动【夏日天空的约定】复刻";
            Check(GameEventMerger.Merge(new[] { a, other }).Count == 2, "rerun qualifier");
            other = a.Clone(false); other.Title = "夏日天空";
            Check(GameEventMerger.Merge(new[] { a, other }).Count == 2, "substring is not identity");
            other = a.Clone(false); other.Title = "另一项活动";
            Check(GameEventMerger.Merge(new[] { a, other }).Count == 2, "same ID and end are not identity");
            other = a.Clone(false); other.StartAt = a.EndAt; other.EndAt = a.EndAt.Value.AddDays(7);
            Check(GameEventMerger.Merge(new[] { a, other }).Count == 2, "adjacent period");
            Check(!GameEventMerger.CanRestoreCompleted(a, other), "no completion bleed across periods");
            other = a.Clone(false); other.Category = GameEventCategories.Shop;
            GameEvent claim = a.Clone(false); claim.Category = GameEventCategories.Claim;
            Check(GameEventMerger.Merge(new[] { a, other, claim }).Count == 3, "shop and claim same-time separation");
            Check(GameEventMerger.DisplayKey(a) != GameEventMerger.DisplayKey(other), "UI grouping does not erase nodes");
            other = a.Clone(false); other.RecurrenceText = "weekly"; other.CycleKey = "2099-10-01";
            GameEvent cycle = other.Clone(false); cycle.CycleKey = "2099-10-08";
            Check(GameEventMerger.Merge(new[] { a, other, cycle }).Count == 3, "recurrence cycle isolation");
            other = a.Clone(false); other.StartAt = null; other.EndAt = a.EndAt.Value.AddDays(1);
            Check(GameEventMerger.Merge(new[] { a, other }).Count == 2, "missing start cannot justify time conflict merge");
            GameEvent pool = Row("卡池：渚(泳装)、未花(泳装)", "bluearchive-gamekee");
            pool.Category = GameEventCategories.Banner; pool.IsGacha = true; pool.GachaKind = "character";
            pool.GachaMembers = new List<string> { "渚(泳装)", "未花(泳装)" };
            GameEvent single = pool.Clone(false); single.Title = "【预告】限时招募：未花（泳装）";
            single.Source = "bluearchive-official"; single.GachaMembers = new List<string> { "未花（泳装）" };
            single.EndAt = single.EndAt.Value.AddMinutes(-1);
            Check(GameEventMerger.Merge(new[] { single, pool }).Count == 1, "group versus single banner");
            single.IsCompleted = true;
            Check(!GameEventMerger.Merge(new[] { single, pool })[0].IsCompleted, "one member completed must not hide a group");
            Check(GameEventMerger.CanRestoreCompleted(pool, single), "completed group can cover its member");
            GameEvent weapon = pool.Clone(false); weapon.GachaKind = "weapon";
            Check(GameEventMerger.Merge(new[] { pool, weapon }).Count == 2, "character and weapon isolation");
            GameEvent costume = single.Clone(false); costume.GachaMembers = new List<string> { "未花" };
            Check(GameEventMerger.Merge(new[] { pool, costume }).Count == 2, "costumes are different characters");
            GameEvent fullwidth = a.Clone(false); fullwidth.Title = "限时活动：夏日天空的约定";
            Check(GameEventMerger.Merge(new[] { a, fullwidth }).Count == 1, "headline wrapper cleanup");
            GameEvent zero = Row("庆典签到", "test"); zero.StartAt = null; zero.EndAt = null; zero.EndText = "本版本结束前";
            GameEvent unknown = zero.Clone(false); unknown.Source = "another-feed";
            Check(GameEventMerger.Merge(new[] { zero, unknown }).Count == 2, "unverified period remains unmerged");
            string json = new JavaScriptSerializer().Serialize(new { code = 0, data = new { rows = new[] {
                new { id = 1, title = "【预告】限时活动：夏日天空的约定", content = "<p>活动持续时间：2099年09月24日 维护结束后 ~ 10月08日 13:59</p><p>商店和奖励兑换开放时间：2099年09月24日 维护结束后 ~ 10月15日 13:59</p><p>任务奖励可领取时间：2099年10月15日 13:59前</p>" },
                new { id = 2, title = "【预告】总力战：霍德", content = "<p>赛季持续时间：2099年09月24日 14:00 ~ 10月01日 03:59</p><p>排名奖励结算时间：2099年10月01日 04:00 ~ 10月01日 23:59</p><p>排名奖励领取时间：2099年10月02日 00:00 ~ 10月06日 13:59</p>" }
            }}});
            List<GameEvent> official = BlueArchiveOfficialParser.Parse(json, GameIds.BlueArchive, "bluearchive-official", "https://bluearchive-cn.com/");
            Check(official.Count == 5, "official main/shop/task/raid/rank deadlines");
            Check(official.Single(x => x.DeadlineKind == "shop").EndAt == new DateTime(2099, 10, 15, 13, 59, 0), "shop end extraction");
            Check(official.Single(x => x.DeadlineKind == "task-claim").EndAt.Value.Year == 2099, "single deadline year");
            Check(!official.First(x => x.Id.StartsWith("ba-official:1:activity")).StartAt.HasValue, "maintenance opening not fabricated");
            Check(GameEventMerger.Merge(official.Concat(new[] { a })).Count == 5, "official and calendar integration");
            using (MemoryStream stream = new MemoryStream())
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(List<GameEvent>));
                serializer.WriteObject(stream, merged); stream.Position = 0;
                List<GameEvent> roundtrip = (List<GameEvent>)serializer.ReadObject(stream);
                Check(roundtrip[0].Evidence.Count == 2 && roundtrip[0].HasTimeConflict, "cache evidence roundtrip");
            }
            GameEvent pc=Row("「风之行」活动：差异挑战","gamecal"); pc.Game="genshin";
            GameEvent supplemental=pc.Clone(false); supplemental.Title="「风之行」差异挑战"; supplemental.Source="sra-activity";
            Check(GameEventMerger.Merge(new[]{pc,supplemental}).Count==1,"equivalent challenge title");
            supplemental.Title="「风之行」差异挑战（下半）";
            Check(GameEventMerger.Merge(new[]{pc,supplemental}).Count==2,"phase retained");
            supplemental.Title=pc.Title; supplemental.StartAt=pc.StartAt.Value.AddHours(25);
            Check(GameEventMerger.Merge(new[]{pc,supplemental}).Count==1,"same long event and identical end despite launch hour shift");
            supplemental.EndAt=pc.EndAt.Value.AddHours(1);
            Check(GameEventMerger.Merge(new[]{pc,supplemental}).Count==2,"different ends and starts");
            Check(GameEventMerger.Merge(new[]{Row("综合战术测试：【防御测试 • 弹力装甲】","ba"), Row("【预告】综合战术测试：防御 • 弹力装甲","ba-official")}).Count==1,"tactical exercise");
            var relative=GameEventJsonParser.Parse("[{\"title\":\"测试事件\",\"start_time\":\"2026-12-01T08:00:00+08:00\",\"end_time_kind\":\"relative\",\"end_time_text\":\"版本期间\"}]","endfield","gamecal","");
            Check(relative.Count==1 && !relative[0].EndAt.HasValue,"never invent a year-long event");
            Console.WriteLine("MERGE_TESTS_OK checks=" + checks);
        }

        public static int Probe(string directory)
        {
            try
            {
                Run();
                List<GameEvent> kee = BlueArchiveGameKeeParser.Parse(File.ReadAllText(Path.Combine(directory, "ba-index.json")),
                    File.ReadAllText(Path.Combine(directory, "ba-pools.json")), GameIds.BlueArchive, "CN",
                    "https://www.gamekee.com/v1/wiki/indexV2", "https://www.gamekee.com/v1/cardPool/query-list");
                List<GameEvent> official = BlueArchiveOfficialParser.Parse(File.ReadAllText(Path.Combine(directory, "ba-official.json")),
                    GameIds.BlueArchive, "bluearchive-official", "https://bluearchive-cn.com/api/news/list?pageIndex=1&pageNum=30&type=4");
                List<GameEvent> result = GameEventMerger.Merge(kee.Concat(official));
                List<object> reports = new List<object>();
                reports.Add(new { game = "bluearchive-live", input = kee.Count + official.Count, output = result.Count,
                    rows = result.Where(x => x.EndAt >= DateTime.Now).Select(x => new { x.Title, x.DeadlineKind, x.EndAt, x.HasTimeConflict, evidence = x.Evidence.Count }).ToArray() });
                string cachePath = Path.Combine(directory, "cache.json");
                using (FileStream stream = File.OpenRead(cachePath))
                {
                    GameEventCacheData cache = (GameEventCacheData)new DataContractJsonSerializer(typeof(GameEventCacheData)).ReadObject(stream);
                    foreach (GameEventCacheRecord record in cache.Records)
                    {
                        List<GameEvent> combined = GameEventMerger.Merge(record.Events);
                        reports.Add(new { game = record.Game, input = record.Events.Count, output = combined.Count,
                            conflicts = combined.Count(x => x.HasTimeConflict) });
                    }
                }
                File.WriteAllText(Path.Combine(directory, "merge-report.json"), new JavaScriptSerializer().Serialize(reports));
                return 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(directory, "merge-error.txt"), ex.ToString()); return 1; }
        }
    }
}
