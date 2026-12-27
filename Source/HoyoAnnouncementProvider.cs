using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LittleCountdown
{
    public sealed class GenshinOfficialProvider : HoyoAnnouncementProvider
    {
        public GenshinOfficialProvider() : base(GameIds.Genshin, "hk4e-api", "hk4e", "cn_gf01", 60, "ys", 2) { }
    }

    public sealed class ZzzOfficialProvider : HoyoAnnouncementProvider
    {
        public ZzzOfficialProvider() : base(GameIds.Zzz, "announcement-static", "nap", "prod_gf_cn", 60, "zzz", 8) { }
    }

    public sealed class StarRailOfficialProvider : HoyoAnnouncementProvider
    {
        public StarRailOfficialProvider() : base(GameIds.StarRail, "hkrpg-api", "hkrpg", "prod_gf_cn", 70, "sr", 6) { }
    }

    // getAnnList dates describe announcement visibility, not event deadlines.
    // Use only explicit CN event windows from the public announcement body.
    public abstract class HoyoAnnouncementProvider : GameEventProvider
    {
        private readonly string _game, _announcements, _news, _home, _article;
        private const string Date = @"20\d\d(?:[/.-]\d{1,2}[/.-]\d{1,2}|年\d{1,2}月\d{1,2}日)";
        private const string Clock = @"\s+\d{1,2}:\d\d(?::\d\d)?";
        private const string Zone = @"(?:\s*[（(](?:UTC\+8|服务器时间|北京时间)[）)])?";
        private static readonly Regex Window = new Regex(
            @"(?:(?<start>" + Date + Clock + @")|(?:" + Date + @"\s*)?(?:\d+(?:\.\d+)?\s*)?版本更新后|" + Date + @")" +
            Zone + @"\s*(?:[~～—–-]|至)\s*(?<end>" + Date + Clock + @")(?![:\d])" + Zone);
        private static readonly Regex Label = new Regex(
            @"(?<label>整体活动时间|活动时间|获取奖励时限|开启时间|开放时间|祈愿时间|颂愿时间|上架时间|折扣时间|在售时间|赛季游玩期|紊乱爆发期|制作投稿期|作品投稿期|投稿征集阶段|预约时间|游玩时间|奖励领取时间)[〓】\s:：]*$");
        private static readonly Regex Update = new Regex(@"版本.*更新(?:公告|说明)");
        private static readonly Regex Section = new Regex(@"(?:^|\n)[■•]\s*([^\n]{1,40})\n(?:[^\n]{1,200}\n){0,3}活动时间[：:\s]*$");
        private static readonly Regex Challenge = new Regex(@"(?:^|\n)((?:末日幻影|虚构叙事|混沌回忆)[•·][^\n]{1,26})\s*$");

        protected HoyoAnnouncementProvider(string game, string host, string code, string region, int level, string site, int gid)
        {
            _game = game;
            string biz = code + "_cn";
            _announcements = "https://" + host + ".mihoyo.com/common/" + biz +
                "/announcement/api/getAnnContent?game=" + code + "&game_biz=" + biz + "&lang=zh-cn&bundle_id=" +
                biz + "&platform=pc&region=" + region + "&level=" + level + "&channel_id=1";
            _news = "https://bbs-api-static.miyoushe.com/painter/wapi/getNewsList?gids=" + gid + "&type=1&page_size=50";
            _home = "https://" + site + ".mihoyo.com/" + (game == GameIds.Genshin ? "main/news" : "news");
            _article = "https://www.miyoushe.com/" + site + "/article/";
        }

        public string Id { get { return _game + "-official"; } }
        public bool Supports(string game) { return string.Equals(_game, game, StringComparison.OrdinalIgnoreCase); }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            if (!Supports(game) || (options != null && !string.Equals(options.Server, "CN", StringComparison.OrdinalIgnoreCase)))
                throw new GameProviderException(GameProviderErrorKind.ProviderUnavailable, Id, "米哈游公告目前仅支持对应游戏的国服");
            int timeout = options == null ? 9000 : options.TimeoutMilliseconds;
            List<GameEvent> events = Parse(GameEventHttp.Get(_announcements, timeout, Id), DateTime.Now);
            try { AttachLinks(events, GameEventHttp.Get(_news, Math.Min(timeout, 4000), Id)); }
            catch (GameProviderException) { /* Each event already links to the official news page. */ }
            return GameEventNormalizer.Normalize(events, _game, Id, _home, DateTime.Now);
        }

        private static string Field(IDictionary<string, object> map, string key)
        {
            object value;
            return map != null && map.TryGetValue(key, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
        }

        private IEnumerable<IDictionary<string, object>> Rows(string json)
        {
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.DeserializeObject(json) as IDictionary<string, object>;
                if (Field(root, "retcode") != "0")
                    throw new GameProviderException(GameProviderErrorKind.ProviderUnavailable, Id, "米哈游接口返回异常，代码 " + Field(root, "retcode"));
                var data = (IDictionary<string, object>)root["data"];
                return ((object[])data["list"]).OfType<IDictionary<string, object>>();
            }
            catch (GameProviderException) { throw; }
            catch (Exception ex) { throw new GameProviderException(GameProviderErrorKind.ParseError, Id, "米哈游公告格式异常", ex); }
        }

        internal void AttachLinks(List<GameEvent> events, string json)
        {
            Dictionary<string, string> links = new Dictionary<string, string>();
            foreach (var row in Rows(json))
            {
                object value;
                if (!row.TryGetValue("post", out value)) continue;
                var post = value as IDictionary<string, object>;
                string key = GameEventIdentity.NormalizeTitle(Field(post, "subject"));
                string id = Field(post, "post_id");
                if (key.Length > 0 && Regex.IsMatch(id, @"^[0-9]{1,20}$"))
                    links[key] = links.ContainsKey(key) ? "" : _article + id;
            }
            foreach (GameEvent item in events)
            {
                string link;
                if (links.TryGetValue(GameEventIdentity.NormalizeTitle(item.Description), out link) && link.Length > 0)
                    item.SourceUrl = link;
            }
        }

        private static DateTime? ChinaTime(string text)
        {
            DateTime value;
            string date = Regex.Replace(text.Replace('年', '/').Replace('月', '/').Replace("日", "").Replace('-', '/').Replace('.', '/'), @"\s+", " ");
            if (!DateTime.TryParseExact(date, new[] { "yyyy/M/d H:mm", "yyyy/M/d H:mm:ss" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
                return null;
            return new DateTimeOffset(value, TimeSpan.FromHours(8)).LocalDateTime;
        }

        private static string Lines(string html)
        {
            string text = WebUtility.HtmlDecode(html ?? "");
            text = Regex.Replace(text, @"</(?:p|tr|h\d)>|<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"<[^>]+>", "");
            return Regex.Replace(text, @"[ \t\r]*\n\s*", "\n").Trim();
        }

        private string Title(string headline, string context, out string category, out string gacha)
        {
            category = GameEventCategories.Event;
            gacha = "";
            if (Update.IsMatch(headline))
            {
                Match section = Section.Match(context);
                if (section.Success) return section.Groups[1].Value.Trim();
                Match challenge = Challenge.Match(context);
                if (!challenge.Success) return "";
                category = GameEventCategories.Stage;
                return challenge.Groups[1].Value.Trim();
            }
            string label = Label.Match(context).Groups["label"].Value;
            // Wish tables put star-rating columns between the label and dates.
            if (label.Length == 0 && Regex.IsMatch(context, @"[祈颂]愿时间[\s\S]{0,60}$"))
                label = context.Contains("祈愿时间") ? "祈愿时间" : "颂愿时间";
            if (label.Length == 0) return "";
            string title = headline;
            if (_game == GameIds.Zzz) title = Regex.Replace(title, @"^「(.+)」活动说明$|^(.+版本「.+」)说明$", "$1$2");
            if (label == "祈愿时间" || label == "颂愿时间")
                gacha = label == "颂愿时间" ? "other" :
                    context.Contains("概率提升武器") ? "weapon" : context.Contains("概率提升角色") ? "character" : "other";
            if (label == "折扣时间" || label == "在售时间" || label == "上架时间")
            {
                category = GameEventCategories.Shop;
                if (label == "折扣时间" || label == "在售时间") title += " · 限时优惠";
            }
            Match subEvent = Regex.Match(context, @"〓([^〓\n]{1,12}纪游)〓\s*●\s*活动时间[：:\s]*$");
            if (subEvent.Success) title = subEvent.Groups[1].Value;
            // Put the phase next to the short name. The merger intentionally drops
            // long subtitles after 活动： when comparing records from different feeds.
            if (label == "紊乱爆发期" || label == "赛季游玩期" || label == "预约时间" || label == "奖励领取时间" || label.Contains("投稿"))
            {
                var name = Regex.Match(title, @"^「[^」]+」");
                title = (name.Success ? name.Value : title) + " · " + (label.Contains("投稿") ? "投稿截止" : label);
            }
            if (label == "游玩时间")
            {
                Match quoted = Regex.Match(headline, @"^「([^」]+)」");
                if (quoted.Success) title = quoted.Groups[1].Value;
            }
            return title;
        }

        internal List<GameEvent> Parse(string json, DateTime now)
        {
            var events = new List<GameEvent>();
            foreach (var row in Rows(json))
            {
                string headline = GameEventText.Clean(Field(row, "title"), 120);
                string content = Lines(Field(row, "content"));
                if (string.IsNullOrWhiteSpace(headline) || content.Length == 0) continue;
                foreach (Match window in Window.Matches(content))
                {
                    DateTime? start = ChinaTime(window.Groups["start"].Value);
                    DateTime? end = ChinaTime(window.Groups["end"].Value);
                    if (!end.HasValue || end.Value <= now || (window.Groups["start"].Success && (!start.HasValue || start >= end))) continue;
                    int length = Math.Min(window.Index, 800);
                    string context = content.Substring(window.Index - length, length).TrimEnd();
                    string category, kind;
                    string title = Title(headline, context, out category, out kind);
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    string key = GameEventIdentity.Build(_game, "CN", title, category, end);
                    // Prefer the dedicated post to a matching line in patch notes.
                    int index = events.FindIndex(x => x.Id == key);
                    if (index >= 0)
                    {
                        if (Update.IsMatch(headline)) continue;
                        events.RemoveAt(index);
                    }
                    events.Add(new GameEvent
                    {
                        Id = key, Game = _game, Server = "CN", Source = Id, SourceUrl = _home,
                        Title = title, StartAt = start, EndAt = end, EndKind = GameEventTimeCertainty.Explicit,
                        Category = category, IsGacha = kind.Length > 0, GachaKind = kind,
                        Description = headline, BannerUrl = Field(row, "banner"), FetchedAt = now
                    });
                }
            }
            if (events.Count == 0)
                throw new GameProviderException(GameProviderErrorKind.NoData, Id, "米哈游公告没有带明确截止时间的当前或未来活动");
            return events;
        }
    }
}
