using System;
using System.Collections.Generic;
using System.Linq;

namespace LittleCountdown
{
    internal static class HoyoAnnouncementTests
    {
        private static void Require(bool valid, string reason)
        {
            if (!valid) throw new InvalidOperationException("米哈游公告测试失败 " + reason);
        }

        public static void Run()
        {
            const string json = @"{""retcode"":0,""data"":{""list"":[
                {""ann_id"":1,""title"":""FAQ"",""end_time"":""2035-12-31 23:59:59"",""content"":""防沉迷公告""},
                {""ann_id"":2,""title"":""「活动甲」活动说明"",""content"":""<p>【活动时间】</p><p>2026/12/28 04:00（服务器时间）~&lt;t&gt;<span>2027/01/10 03:59</span>&lt;/t&gt;（服务器时间）</p>""},
                {""ann_id"":3,""title"":""1.0版本更新公告"",""content"":""<p>• 签到乙</p><p>说明</p><p>活动时间：1.0版本更新后~2027/01/12 03:59（UTC+8）</p><p>• 已结束</p><p>活动时间：2025/02/01 04:00 ~ 2025/02/03 04:00</p>""},
                {""ann_id"":4,""title"":""「丙」活动说明"",""content"":""【活动时间】版本更新后 ~ 版本结束""},
                {""ann_id"":5,""title"":""「丁」活动说明"",""content"":""【活动时间】2027/01/20 04:00 ~ 2027/01/12 04:00""}]}}";
            var provider = new ZzzOfficialProvider();
            DateTime now = new DateTime(2026, 12, 25);
            List<GameEvent> rows = provider.Parse(json, now);
            Require(rows.Count == 2, "排除长期公告、相对期限、倒置时间与已过期活动");
            var first = rows.Single(item => item.Title == "活动甲");
            Require(first.EndAt.Value.ToUniversalTime() == new DateTime(2027, 1, 9, 19, 59, 0, DateTimeKind.Utc), "国服时间换算");
            Require(!rows.Single(item => item.Title == "签到乙").StartAt.HasValue, "不推算开服时间");
            const string phases = @"{""retcode"":0,""data"":{""list"":[
                {""title"":""「试炼」活动：挑战"",""content"":""整体活动时间：2026/12/25 04:00 ~ 2027/01/10 03:59<p>紊乱爆发期：2026/12/25 04:00 ~ 2027/01/01 03:59</p>""},
                {""title"":""「试验」玩法说明"",""content"":""预约时间：2026/12/23 4.8版本更新后 - 2026/12/27 10:00:00""}]}}";
            var deadlines = GameEventMerger.Merge(new GenshinOfficialProvider().Parse(phases, now));
            Require(deadlines.Count == 3 && !deadlines.Any(x => x.HasTimeConflict), "阶段截止和整个活动截止均应保留");
            foreach (string body in new[] { "{\"retcode\":-1003,\"data\":null}", "{\"retcode\":0,\"data\":{\"list\":[]}}", "not-json" })
            {
                try { provider.Parse(body, now); }
                catch (GameProviderException) { continue; }
                throw new InvalidOperationException("米哈游无效公告响应不应视为同步成功");
            }
        }
    }
}
