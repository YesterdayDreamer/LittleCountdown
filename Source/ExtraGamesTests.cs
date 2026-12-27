using System;
using System.Linq;

namespace LittleCountdown
{
    internal static class ExtraGamesTests
    {
        public static void Run()
        {
            var sra = new SraActivityProvider();
            foreach (string game in SraActivityProvider.AdditionalGames)
                if (!sra.Supports(game) || string.IsNullOrWhiteSpace(SraActivityProvider.DisplayName(game)) ||
                    SraActivityProvider.Servers(game).Length == 0)
                    throw new InvalidOperationException("SRA 游戏登记缺失 " + game);

            // Version dates are metadata. A row without a deadline should
            // never inherit the version deadline or appear as a new event.
            const string feed = @"{""versionName"":""版本"",""endTime"":""2099-01-15T04:00:00"",
                ""activities"":[{""name"":""挑战"",""kind"":""挑战活动"",
                    ""startTime"":""2099-01-03T04:00:00"",""endTime"":""2099-01-07T03:59:59"",
                    ""cover"":""https://example.org/cover.png""},{""name"":""待定""}]}";
            var jp = SraActivityProvider.ParsePayload(feed, GameIds.BlueArchive, "test", "JP").Single();
            var cn = SraActivityProvider.ParsePayload(feed, GameIds.BlueArchive, "test", "CN").Single();
            var global = SraActivityProvider.ParsePayload(feed, "nikke", "test").Single();
            if (jp.Server != "JP" || cn.Server != "CN" || global.Server != "Global" || jp.Id == cn.Id ||
                jp.Category != GameEventCategories.Stage || jp.BannerUrl != "https://example.org/cover.png" ||
                jp.EndAt != new DateTimeOffset(2099, 1, 7, 3, 59, 59, TimeSpan.FromHours(8)).LocalDateTime)
                throw new InvalidOperationException("SRA 区服、时间或封面错误");

            // AKEData provides a parallel range per region. The later entries
            // must not cause a false conflict or duplicate in a CN calendar.
            var activity = EndfieldAkeDataProvider.ParseTables(
                @"{""one"":{""name"":{""id"":1},""timeId"":""date""}}",
                @"{""date"":{""timeRangeList"":[
                    {""openTime"":""2098/12/21 12:00:00"",""closeTime"":""2099/1/7 6:00:00""},
                    {""openTime"":""2098/12/21 12:00:00"",""closeTime"":""2099/01/07 06:00:00""},
                    {""openTime"":""2098/12/21 12:00:00"",""closeTime"":""2099/1/6 17:00:00""}]}}",
                "{}", @"{""1"":""限时活动""}", "{}", "{}", "test").Single();
            if (activity.Title != "限时活动" || !activity.StartAt.HasValue || activity.HasTimeConflict ||
                activity.EndAt != new DateTimeOffset(2099, 1, 7, 6, 0, 0, TimeSpan.FromHours(8)).LocalDateTime)
                throw new InvalidOperationException("AKEData 国服日期解析错误");

            var pool = EndfieldAkeDataProvider.ParseTables("{}",
                @"{""time_pool"":{""timeRangeList"":[{""closeTime"":""2099/01/09 06:00:00""}]}}",
                "{}", @"{""1"":""寻访"",""2"":""干员甲""}",
                @"{""pool"":{""name"":{""id"":1},""upCharIds"":[""a""]}}",
                @"{""a"":{""name"":{""id"":2}}}", "test").Single();
            if (!pool.IsGacha || pool.GachaMembers.Single() != "干员甲" || pool.StartAt.HasValue)
                throw new InvalidOperationException("AKEData 寻访信息或日期错误");
        }
    }
}
