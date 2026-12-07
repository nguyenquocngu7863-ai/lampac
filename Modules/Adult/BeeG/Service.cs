using Newtonsoft.Json.Linq;
using Shared;
using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace BeeG;

public static class BeeGTo
{
    public const string SiteHost = "https://beeg.com";

    // beeg.com la SPA shell; toan bo du lieu qua API rieng (do tu Chrome that, 2026-12-07):
    //   store.externulls.com  - list/detail/play_url (JSON)
    //   video.beeg.com        - master/variant m3u8 signed (path tu /video/play_url/<id>)
    //   thumbs.externulls.com - poster  videos/<id>/<offset>.webp?size=WxH
    //   vp.externulls.com     - preview loop mp4
    public const string ApiHost = "https://store.externulls.com";
    public const string VideoHost = "https://video.beeg.com";
    public const string ThumbsHost = "https://thumbs.externulls.com";
    public const string VpHost = "https://vp.externulls.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public const int PageSize = 48;

    // ===== uri detail chuan: https://beeg.com/-0<fileid> =====
    // (video_route_symbol "-0" trong bundle; facts/file + play_url cung dung id nay)
    public static string DetailUrl(long id) => $"{SiteHost}/-0{id}";

    public static long? ParseId(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        var m = Regex.Match(uri, @"(?:/-0|-0|%2F-0)(\d{5,})", RegexOptions.IgnoreCase);
        if (m.Success && long.TryParse(m.Groups[1].Value, out long id))
            return id;
        // cho phep truyen id tran
        m = Regex.Match(uri, @"^(\d{10,})$");
        if (m.Success && long.TryParse(m.Groups[1].Value, out id))
            return id;
        return null;
    }

    // ===== search: "step sister" -> "stepsister" (slug 1 tu, lowercase) =====
    public static string Slugify(string q)
    {
        if (string.IsNullOrWhiteSpace(q))
            return null;
        string s = Regex.Replace(q.ToLowerInvariant(), @"[^a-z0-9]", "");
        return s.Length == 0 ? null : s;
    }

    // ===== filter cộng dồn (kiểu Cam4): c = "slug1|slug2|..." =====
    // Web beeg ghép tag bằng '+' (/Japanese+JapaneseSchoolgirl) -> API
    // /tag/videos/<a>,<b> = AND (đo: anal,creampie cho kết quả giao).
    public static List<string> FilterList(string c)
    {
        var res = new List<string>(4);
        if (string.IsNullOrWhiteSpace(c))
            return res;

        foreach (string part in c.Split('|'))
        {
            string slug = Regex.Replace(part.Trim().ToLowerInvariant(), @"[^a-z0-9]", "");
            if (slug.Length > 0 && !res.Contains(slug))
                res.Add(slug);
        }

        return res;
    }

    // ===== URL list: /tag/videos/<slug>[,<slug2>]?limit=48&offset=(pg-1)*48[&order=views] =====
    // home = slug "index" (do Chrome that: beeg.com/?f=X -> tag/videos/<x-lower>)
    public static string ListUrl(string search, List<string> filters, int pg, string sort)
    {
        string slug;
        if (!string.IsNullOrWhiteSpace(search))
        {
            slug = Slugify(search);
            if (slug == null)
                return null;
        }
        else if (filters != null && filters.Count > 0)
        {
            slug = string.Join(",", filters);
        }
        else
        {
            slug = "index";
        }

        long offset = (long)(pg - 1) * PageSize;
        string q = $"limit={PageSize}&offset={offset}";
        if (!string.IsNullOrEmpty(sort))
            q += "&order=" + sort;
        return $"{ApiHost}/tag/videos/{slug}?{q}";
    }

    // ===== SORT (do 2026-12-07): API tra whitelist ["created","views"] =====
    // created = mac dinh (home trung hash plain); views = pool xem nhieu nhat,
    // offset phan trang lien mach -> sort that cua cung collection.
    public static readonly (string name, string sort)[] Sorts =
    {
        ("Mới nhất", "created"),
        ("Xem nhiều", "views"),
    };

    public static string NormalizeSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return null;
        sort = sort.Trim().ToLowerInvariant();
        foreach (var (_, s) in Sorts)
            if (s == sort)
                return s;
        return null;
    }

    public static string ClampSort(string sort)
    {
        var s = NormalizeSort(sort);
        return string.IsNullOrEmpty(s) ? null : s;
    }

    public static string SortLabel(string sort) =>
        string.IsNullOrEmpty(sort) ? "mới nhất"
        : sort == "views" ? "xem nhiều"
        : sort == "created" ? "mới nhất" : sort;

    // ===== card: name / time (duration site in) / quality (derive tu fl_height) =====
    public static string DurationFmt(int sec)
    {
        if (sec <= 0)
            return null;
        var t = TimeSpan.FromSeconds(sec);
        return t.Hours > 0
            ? $"{t.Hours}:{t.Minutes:D2}:{t.Seconds:D2}"
            : $"{t.Minutes}:{t.Seconds:D2}";
    }

    public static string QualityLabel(int height)
    {
        if (height >= 2160) return "4K";
        if (height >= 1440) return "1440p";
        if (height >= 1080) return "1080p";
        if (height >= 720) return "720p";
        if (height >= 480) return "480p";
        if (height > 0) return "360p";
        return null;
    }

    // poster: thumbs.externulls.com/videos/<id>/<fc_thumbs cuoi>.webp?size=320x180
    // (bundle: offset = fc_thumbs[last]; khong co thi 0)
    public static string ThumbUrl(long id, JToken item, int w = 320, int h = 180)
    {
        int offset = 0;
        try
        {
            var thumbs = item?["fc_facts"]?[0]?["fc_thumbs"] as JArray;
            if (thumbs != null && thumbs.Count > 0)
                offset = thumbs.Last().Value<int>();
        }
        catch { }
        return $"{ThumbsHost}/videos/{id}/{offset}.webp?size={w}x{h}";
    }

    public static string PreviewUrl(long id) => $"{VpHost}/{id}/0-0.mp4";

    // ===== list JSON -> PlaylistItem =====
    public static List<PlaylistItem> Playlist(string route, string json)
    {
        var playlists = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(json))
            return playlists;

        JToken top;
        try { top = JToken.Parse(json); }
        catch { return playlists; }

        if (!(top is JArray arr))
            return playlists;

        var seen = new HashSet<long>();
        foreach (var it in arr)
        {
            try
            {
                var file = it?["file"];
                if (file == null)
                    continue;
                long id = file.Value<long>("id");
                if (id <= 0 || !seen.Add(id))
                    continue;

                string name = file["data"]?[0]?.Value<string>("cd_value");
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                int dur = file.Value<int?>("fl_duration") ?? 0;
                int height = file.Value<int?>("fl_height") ?? 0;

                string detail = DetailUrl(id);
                string poster = ThumbUrl(id, it);

                playlists.Add(new PlaylistItem()
                {
                    video = route + "?uri=" + HttpUtility.UrlEncode(detail),
                    name = name,
                    picture = poster,
                    time = DurationFmt(dur),
                    quality = QualityLabel(height),
                    preview = PreviewUrl(id),
                    json = true,
                    bookmark = new Bookmark()
                    {
                        site = "beeg",
                        href = detail,
                        image = poster
                    }
                });
            }
            catch { }
        }

        return playlists;
    }

    // ===== detail JSON: /facts/file/<id> -> (title, dien vien, the loai) =====
    public static (string title, List<(string slug, string name)> persons, List<(string slug, string name)> tags)
        DetailParse(string json)
    {
        var persons = new List<(string, string)>();
        var tags = new List<(string, string)>();
        string title = null;

        if (string.IsNullOrEmpty(json))
            return (null, persons, tags);

        JToken top;
        try { top = JToken.Parse(json); }
        catch { return (null, persons, tags); }

        title = top["file"]?["data"]?[0]?.Value<string>("cd_value");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tg in top["tags"] as JArray ?? new JArray())
        {
            string slug = tg.Value<string>("tg_slug");
            string name = tg.Value<string>("tg_name");
            if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name))
                continue;
            if (!seen.Add(slug))
                continue;

            // tg_slug la CamelCase ("BigTits"); API list nhan slug lowercase
            slug = slug.ToLowerInvariant();

            if (tg.Value<bool?>("is_person") == true)
                persons.Add((slug, name));
            else
                tags.Add((slug, name));
        }

        return (title, persons, tags);
    }

    // ===== /video/play_url/<id> -> https://video.beeg.com/<path> =====
    public static string StreamLink(string body)
    {
        if (string.IsNullOrEmpty(body))
            return null;
        string path = body.Trim().Trim('"');
        if (string.IsNullOrEmpty(path) || path.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : null;
        if (!path.StartsWith("key=", StringComparison.Ordinal))
            return null;
        return VideoHost + "/" + path;
    }

    // ===== /tag/recommends?type=other|brand|person&slug=index =====
    // 3 row chip cua trang chu beeg (do Chrome that): moi row 100 muc.
    // tg_name dang "Big {Tits}" -> bo {} (formatter site lam y nghia in dam).
    public static List<(string slug, string name)> RecommendsParse(string json)
    {
        var list = new List<(string, string)>();
        if (string.IsNullOrEmpty(json))
            return list;

        JToken top;
        try { top = JToken.Parse(json); }
        catch { return list; }

        if (!(top is JArray arr))
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tg in arr)
        {
            string slug = tg.Value<string>("tg_slug");
            string name = tg.Value<string>("tg_name");
            if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name))
                continue;
            if (!seen.Add(slug))
                continue;

            name = name.Replace("{", "").Replace("}", "").Trim();
            list.Add((slug.ToLowerInvariant(), name));
        }

        return list;
    }

    // ===== URL trang SISI tu state (search | filters | sort) =====
    public static string PageUrl(string host, string search, string sort, List<string> filters)
    {
        var q = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(search))
            q.Add("search=" + HttpUtility.UrlEncode(search));
        else if (filters != null && filters.Count > 0)
            q.Add("c=" + HttpUtility.UrlEncode(string.Join("|", filters)));
        if (!string.IsNullOrEmpty(sort))
            q.Add("sort=" + sort);
        return host.TrimEnd('/') + "/beeg" + (q.Count > 0 ? "?" + string.Join("&", q) : "");
    }

    // ===== head: Tim kiem + Sap xep + Bo loc (N) =====
    public static List<MenuItem> MenuHead(string host, string search, string sort, List<string> filters)
    {
        var res = new List<MenuItem>(3)
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = host.TrimEnd('/') + "/beeg"
            }
        };

        var sub = new List<MenuItem>(Sorts.Length);
        foreach (var (name, s) in Sorts)
            sub.Add(new MenuItem(name, PageUrl(host, search, s, filters)));

        res.Add(new MenuItem()
        {
            title = $"Sắp xếp: {SortLabel(sort)}",
            playlist_url = "submenu",
            submenu = sub
        });

        if (filters != null && filters.Count > 0)
        {
            res.Add(new MenuItem()
            {
                title = $"Bỏ lọc ({filters.Count})",
                playlist_url = "submenu",
                submenu = new List<MenuItem>()
                {
                    new MenuItem("Xoá tất cả lọc", PageUrl(host, search, sort, new List<string>()))
                }
            });
        }

        return res;
    }

    // ===== base: 2 nhom filter bật/tắt (Thể loại / Hãng phim) =====
    // Bam 1 muc = bat/tat slug do, cac slug khac giu nguyen (AND);
    // "Tat ca" chi bo cac slug cua nhom nay. Context search -> an nhom filter.
    public static List<MenuItem> Menu(string host, string search, string sort,
        List<(string slug, string name)> brands,
        List<(string slug, string name)> tags,
        List<string> filters)
    {
        if (!string.IsNullOrWhiteSpace(search))
            return new List<MenuItem>();

        var sel = filters ?? new List<string>();
        var selSet = new HashSet<string>(sel, StringComparer.OrdinalIgnoreCase);
        var menu = new List<MenuItem>();

        void Group(string title, List<(string slug, string name)> chips)
        {
            if (chips == null || chips.Count == 0)
                return;

            var slugs = new HashSet<string>(chips.Select(x => x.slug), StringComparer.OrdinalIgnoreCase);
            var rest = sel.Where(s => !slugs.Contains(s)).ToList();

            var sub = new List<MenuItem>(chips.Count + 1)
            {
                new MenuItem("Tất cả", PageUrl(host, null, sort, rest))
            };

            var active = new List<string>(2);
            foreach (var (slug, name) in chips)
            {
                bool on = selSet.Contains(slug);
                if (on)
                    active.Add(name);

                var next = new List<string>(sel);
                if (on)
                    next.RemoveAll(t => string.Equals(t, slug, StringComparison.OrdinalIgnoreCase));
                else
                    next.Add(slug);

                sub.Add(new MenuItem((on ? "✓ " : "") + name, PageUrl(host, null, sort, next)));
            }

            menu.Add(new MenuItem()
            {
                title = title + ": " + (active.Count == 0 ? "tất cả" : string.Join(", ", active)),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        Group("Thể loại", tags);
        Group("Hãng phim", brands);

        if (menu.Count == 0)
            Group("Hãng phim", Brands());

        return menu;
    }

    // fallback tinh (khi /tag/recommends khong tra du lieu) - slug da quet 100/100
    public static List<(string slug, string name)> Brands()
    => new List<(string slug, string name)>
        {
                        ("Wow Girls", "wowgirls"),
                        ("Bratty Sis", "brattysis"),
                        ("Family Strokes", "familystrokes"),
                        ("Nubiles Porn", "nubilesporn"),
                        ("Adult Time", "adulttime"),
                        ("Nubile Films", "nubilefilms"),
                        ("Blacked", "blacked"),
                        ("Ultra Films", "ultrafilms"),
                        ("Sis Loves Me", "sislovesme"),
                        ("LetsDoeIt!", "letsdoeit"),
                        ("Tiny 4K", "tiny4k"),
                        ("Vixen", "vixencom"),
                        ("Team Skeet", "teamskeet"),
                        ("My Friend's Hot Mom", "myfriendshotmom"),
                        ("Pure Taboo", "puretaboo"),
                        ("Step Siblings Caught", "stepsiblingscaught"),
                        ("Porn Force", "pornforce"),
                        ("Dorcel Club", "dorcelclub"),
                        ("21 Naturals", "21naturals"),
                        ("Passion HD", "passionhd"),
                        ("Moms Teach Sex", "momsteachsex"),
                        ("MYLF", "mylf"),
                        ("New Sensations", "newsensations"),
                        ("Porn World", "pornworld"),
                        ("Bare Back Studios", "barebackstudios"),
                        ("Teen Fidelity", "teenfidelity"),
                        ("Family XXX", "familyxxx"),
                        ("Tushy", "tushy"),
                        ("NF Busty", "nfbusty"),
                        ("My Family Pies", "myfamilypies"),
                        ("Cum 4K", "cum4k"),
                        ("Exploited College Girls", "exploitedcollegegirls"),
                        ("Hot Wife XXX", "hotwifexxx"),
                        ("Porn Fidelity", "pornfidelity"),
                        ("Net Video Girls", "nvg"),
                        ("White Boxxx", "whiteboxxx"),
                        ("Deeper", "deeperofficial"),
                        ("Bellesa Plus", "bellesaplus"),
                        ("Perv Mom", "pervmom"),
                        ("My Pervy Family", "mypervyfamily"),
                        ("Exxxtra Small", "exxxtrasmall"),
                        ("Pure Mature", "puremature"),
                        ("Hegre", "hegre"),
                        ("Caribbeancom", "caribbeancom"),
                        ("21 Sextury", "21sextury"),
                        ("Dad Crush", "dadcrush"),
                        ("BFFs", "bffs"),
                        ("Tonight's Girlfriend", "tonightsgirlfriend"),
                        ("Daughter Swap", "daughterswap"),
                        ("Sex Art", "sexart"),
                        ("Jav HD", "javhd"),
                        ("FreeUse", "freeuse"),
                        ("Shop Lyfter", "shoplyfter"),
                        ("Joy Mii", "joymii"),
                        ("My Sister's Hot Friend", "mysistershotfriend"),
                        ("Massage Girls 18", "massagegirls18"),
                        ("StasyQ", "stasyq"),
                        ("Princess Cum", "princesscum"),
                        ("Club Sweethearts", "clubsweethearts"),
                        ("Blacked Raw", "blackedraw"),
                        ("Girl Cum", "girlcumofficial"),
                        ("Lubed (Com)", "lubedcom"),
                        ("Life Selector", "lifeselector"),
                        ("Teen Mega World", "teenmegaworld"),
                        ("VIP 4K", "vip4k"),
                        ("Backroom Casting Couch", "backroomcastingcouch"),
                        ("POVD", "povd"),
                        ("ATK Girlfriends", "atkgirlfriends"),
                        ("Spy Fam", "spyfam"),
                        ("Lust Cinema", "lustcinema"),
                        ("Exotic 4K", "exotic4k"),
                        ("Nuru Massage", "nurumassage"),
                        ("FreeUse Fantasy", "freeusefantasy"),
                        ("Vixen Plus", "vixenplus"),
                        ("X Art", "xart"),
                        ("Evil Angel", "evilangel"),
                        ("Erotica X", "eroticax"),
                        ("Casting Couch X", "castingcouchx"),
                        ("Luxure", "luxure"),
                        ("Tushy Raw", "tushyraw"),
                        ("My First Sex Teacher", "myfirstsexteacher"),
                        ("Teens Love Anal", "teensloveanal"),
                        ("Girls Way", "girlsway"),
                        ("Naughty Office", "naughtyoffice"),
                        ("Fit 18", "fit18"),
                        ("Private (Com)", "privatecom"),
                        ("Met Art X", "metartx"),
                        ("Holed", "holed"),
                        ("Mommy's Boy (Official)", "mommysboyofficial"),
                        ("Casting Couch HD", "castingcouchhd"),
                        ("Teen Erotica", "teenerotica"),
                        ("Property Sex", "propertysex"),
                        ("Her Limit", "herlimit"),
                        ("Mommy's Girl (Com)", "mommysgirlcom"),
                        ("Cam Soda", "camsoda"),
                        ("Helpless Teens", "helplessteens"),
                        ("A Girl Knows", "agirlknows"),
                        ("Transfixed", "transfixed"),
                        ("JAV Hub", "javhub"),
            ("Viv Thomas", "vivthomas")
        };

}
