using System;
using System.Linq;

namespace LittleCountdown
{
    internal static class HypergryphAnnouncementTests
    {
        public static void Run()
        {
            DateTime issued = new DateTime(2026, 12, 21);
            var ak = new ArknightsOfficialProvider().ParseArticle("跨年纪念",
                "<p>一、跨年签到</p><p>活动时间：12月30日 04:00 - 2027年01月09日 03:59</p>" +
                "<p>二、【测试】限时寻访开启</p><p>活动时间：2027年01月01日 00:00 - 01月15日 03:59</p>" +
                "<p>活动时间：12月24日 12:00 - 12月23日 09:00</p>", "", issued, issued, true);
            if (ak.Count != 2 || ak.Any(x => x.EndAt.Value.ToUniversalTime().Year != 2027) ||
                !ak.Any(x => x.IsGacha && x.Title == "测试"))
                throw new InvalidOperationException("明日方舟公告跨年分段解析失败");
            const string article = "<p>1.「限时测试」限时活动</p><p>· 活动时间：</p>" +
                "<p>2026/12/01 04:00 - 2026/12/08 04:00（服务器时间）</p>" +
                "<p>2026/12/31 04:00 - 2027/01/07 04:00（服务器时间）</p>" +
                "<p>2.「阶段奖励」活动</p><p>· 活动时间：2026/12/23 12:00（服务器时间） - 版本更新维护前</p>";
            var provider = new EndfieldOfficialProvider();
            var ef = provider.ParseArticle("版本更新说明", article, "", issued, issued, true);
            if (ef.Count != 2 || !ef.Any(x => x.Title == "阶段奖励" && !x.EndAt.HasValue && x.EndText == "版本更新维护前") ||
                ef.Single(x => x.Title == "限时测试").EndAt.Value.ToUniversalTime() != new DateTime(2027, 1, 6, 20, 0, 0, DateTimeKind.Utc) ||
                provider.ParseArticle("版本更新说明", article, "", issued, issued, false).Count != 1)
                throw new InvalidOperationException("终末地公告多阶段或相对期限解析失败");
        }
    }
}
