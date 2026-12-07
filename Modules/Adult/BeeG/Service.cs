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

    // ===== URL list: /tag/videos/<slug>?limit=48&offset=(pg-1)*48[&order=views] =====
    // home = slug "index" (do Chrome that: beeg.com/?f=X -> tag/videos/<x-lower>)
    public static string ListUrl(string search, string c, int pg, string sort)
    {
        string slug;
        if (!string.IsNullOrWhiteSpace(search))
        {
            slug = Slugify(search);
            if (slug == null)
                return null;
        }
        else
        {
            slug = string.IsNullOrWhiteSpace(c) ? "index" : Regex.Replace(c.Trim(), @"[^a-z0-9]", "").ToLowerInvariant();
            if (slug.Length == 0)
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

    // ===== MENU =====
    // Dong 1 + 2 dung lai moi request (phu thuoc search/sort/c); base cache.
    public static List<MenuItem> MenuHead(string host, string search, string sort, string c)
    {
        host = host.TrimEnd('/');
        string root = host + "/beeg";
        string link(string s)
        {
            string q;
            if (!string.IsNullOrWhiteSpace(search)) q = "search=" + HttpUtility.UrlEncode(search);
            else if (!string.IsNullOrWhiteSpace(c)) q = "c=" + HttpUtility.UrlEncode(c);
            else q = "";
            if (!string.IsNullOrEmpty(s)) q += (q.Length == 0 ? "" : "&") + "sort=" + s;
            return q.Length == 0 ? root : root + "?" + q;
        }

        var res = new List<MenuItem>(2)
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = root
            }
        };

        var sub = new List<MenuItem>(Sorts.Length);
        foreach (var (name, s) in Sorts)
            sub.Add(new MenuItem(name, link(s)));

        res.Add(new MenuItem()
        {
            title = $"Sắp xếp: {SortLabel(sort)}",
            playlist_url = "submenu",
            submenu = sub
        });

        return res;
    }

    // Hang phim (100 studio) - port tu beeg.yaml NextHUB (chinh la du lieu site);
    // slug = lowercase, mo duong /tag/videos/<slug> da do tung mau.
    public static List<MenuItem> Menu(string host)
    {
        return new List<MenuItem>()
        {
            new MenuItem()
            {
                title = "Hãng phim",
                playlist_url = "submenu",
                submenu = Brands(host)
            }
        };
    }

    static List<MenuItem> Brands(string host)
    {
        string b(string name, string slug) => host.TrimEnd('/') + "/beeg?c=" + slug;
        return new List<MenuItem>()
        {
            new("Wow Girls", b("", "wowgirls")),
            new("Bratty Sis", b("", "brattysis")),
            new("Family Strokes", b("", "familystrokes")),
            new("Nubiles Porn", b("", "nubilesporn")),
            new("Adult Time", b("", "adulttime")),
            new("Nubile Films", b("", "nubilefilms")),
            new("Blacked", b("", "blacked")),
            new("Ultra Films", b("", "ultrafilms")),
            new("Sis Loves Me", b("", "sislovesme")),
            new("LetsDoeIt!", b("", "letsdoeit")),
            new("Tiny 4K", b("", "tiny4k")),
            new("Vixen", b("", "vixencom")),
            new("Team Skeet", b("", "teamskeet")),
            new("My Friend's Hot Mom", b("", "myfriendshotmom")),
            new("Pure Taboo", b("", "puretaboo")),
            new("Step Siblings Caught", b("", "stepsiblingscaught")),
            new("Porn Force", b("", "pornforce")),
            new("Dorcel Club", b("", "dorcelclub")),
            new("21 Naturals", b("", "21naturals")),
            new("Passion HD", b("", "passionhd")),
            new("Moms Teach Sex", b("", "momsteachsex")),
            new("MYLF", b("", "mylf")),
            new("New Sensations", b("", "newsensations")),
            new("Porn World", b("", "pornworld")),
            new("Bare Back Studios", b("", "barebackstudios")),
            new("Teen Fidelity", b("", "teenfidelity")),
            new("Family XXX", b("", "familyxxx")),
            new("Tushy", b("", "tushy")),
            new("NF Busty", b("", "nfbusty")),
            new("My Family Pies", b("", "myfamilypies")),
            new("Cum 4K", b("", "cum4k")),
            new("Exploited College Girls", b("", "exploitedcollegegirls")),
            new("Hot Wife XXX", b("", "hotwifexxx")),
            new("Porn Fidelity", b("", "pornfidelity")),
            new("Net Video Girls", b("", "nvg")),
            new("White Boxxx", b("", "whiteboxxx")),
            new("Deeper", b("", "deeperofficial")),
            new("Bellesa Plus", b("", "bellesaplus")),
            new("Perv Mom", b("", "pervmom")),
            new("My Pervy Family", b("", "mypervyfamily")),
            new("Exxxtra Small", b("", "exxxtrasmall")),
            new("Pure Mature", b("", "puremature")),
            new("Hegre", b("", "hegre")),
            new("Caribbeancom", b("", "caribbeancom")),
            new("21 Sextury", b("", "21sextury")),
            new("Dad Crush", b("", "dadcrush")),
            new("BFFs", b("", "bffs")),
            new("Tonight's Girlfriend", b("", "tonightsgirlfriend")),
            new("Daughter Swap", b("", "daughterswap")),
            new("Sex Art", b("", "sexart")),
            new("Jav HD", b("", "javhd")),
            new("FreeUse", b("", "freeuse")),
            new("Shop Lyfter", b("", "shoplyfter")),
            new("Joy Mii", b("", "joymii")),
            new("My Sister's Hot Friend", b("", "mysistershotfriend")),
            new("Massage Girls 18", b("", "massagegirls18")),
            new("StasyQ", b("", "stasyq")),
            new("Princess Cum", b("", "princesscum")),
            new("Club Sweethearts", b("", "clubsweethearts")),
            new("Blacked Raw", b("", "blackedraw")),
            new("Girl Cum", b("", "girlcumofficial")),
            new("Lubed (Com)", b("", "lubedcom")),
            new("Life Selector", b("", "lifeselector")),
            new("Teen Mega World", b("", "teenmegaworld")),
            new("VIP 4K", b("", "vip4k")),
            new("Backroom Casting Couch", b("", "backroomcastingcouch")),
            new("POVD", b("", "povd")),
            new("ATK Girlfriends", b("", "atkgirlfriends")),
            new("Spy Fam", b("", "spyfam")),
            new("Lust Cinema", b("", "lustcinema")),
            new("Exotic 4K", b("", "exotic4k")),
            new("Nuru Massage", b("", "nurumassage")),
            new("FreeUse Fantasy", b("", "freeusefantasy")),
            new("Vixen Plus", b("", "vixenplus")),
            new("X Art", b("", "xart")),
            new("Evil Angel", b("", "evilangel")),
            new("Erotica X", b("", "eroticax")),
            new("Casting Couch X", b("", "castingcouchx")),
            new("Luxure", b("", "luxure")),
            new("Tushy Raw", b("", "tushyraw")),
            new("My First Sex Teacher", b("", "myfirstsexteacher")),
            new("Teens Love Anal", b("", "teensloveanal")),
            new("Girls Way", b("", "girlsway")),
            new("Naughty Office", b("", "naughtyoffice")),
            new("Fit 18", b("", "fit18")),
            new("Private (Com)", b("", "privatecom")),
            new("Met Art X", b("", "metartx")),
            new("Holed", b("", "holed")),
            new("Mommy's Boy (Official)", b("", "mommysboyofficial")),
            new("Casting Couch HD", b("", "castingcouchhd")),
            new("Teen Erotica", b("", "teenerotica")),
            new("Property Sex", b("", "propertysex")),
            new("Her Limit", b("", "herlimit")),
            new("Mommy's Girl (Com)", b("", "mommysgirlcom")),
            new("Cam Soda", b("", "camsoda")),
            new("Helpless Teens", b("", "helplessteens")),
            new("A Girl Knows", b("", "agirlknows")),
            new("Transfixed", b("", "transfixed")),
            new("JAV Hub", b("", "javhub")),
            new("Viv Thomas", b("", "vivthomas"))
        };
    }
}
