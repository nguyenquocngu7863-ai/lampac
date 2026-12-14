using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace Javtiful;

public static class JavtifulTo
{
    public static string SiteHost = "https://javtiful.com";

    // javtiful.com chan TLS voi IP may nay (ECONNRESET / SSL_connect closed) — moi
    // request toi site phai di qua Worker relay (egress Cloudflare). Host da nam
    // trong ALLOW cua worker (`Tools/cf-relay`). Env rong -> di truc tiep.
    static readonly string relayBase = System.Environment.GetEnvironmentVariable("JAVTIFUL_RELAY")?.TrimEnd('/')
        ?? System.Environment.GetEnvironmentVariable("XNHAU_RELAY")?.TrimEnd('/');

    public static string Relay(string url)
    {
        if (string.IsNullOrEmpty(relayBase) || string.IsNullOrEmpty(url)
            || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return url;
        if (url.StartsWith(relayBase, StringComparison.OrdinalIgnoreCase))
            return url;
        try
        {
            var u = new Uri(url);
            if (!u.Host.EndsWith("javtiful.com", StringComparison.OrdinalIgnoreCase))
                return url;
            return $"{relayBase}/{u.Host}{u.PathAndQuery}";
        }
        catch { return url; }
    }

    public static string ChromeUA = "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/152.0.0.0 Mobile Safari/537.36";

    static string SlugifyVi(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
            return "";
        s = s.Trim().ToLowerInvariant();
        string[][] map = new string[][]
        {
            new[] { "a", "àáạảãâầấậẩẫăằắặẳẵ" },
            new[] { "e", "èéẹẻẽêềếệểễ" },
            new[] { "i", "ìíịỉĩ" },
            new[] { "o", "òóọỏõôồốộổỗơờớợởỡ" },
            new[] { "u", "ùúụủũưừứựửữ" },
            new[] { "y", "ỳýỵỷỹ" },
            new[] { "d", "đ" },
        };
        foreach (var pair in map)
        {
            foreach (char ch in pair[1])
                s = s.Replace(ch.ToString(), pair[0]);
        }
        s = Regex.Replace(s, @"[^a-z0-9\s-]", " ");
        s = Regex.Replace(s, @"[\s_]+", "-");
        s = Regex.Replace(s, @"-+", "-").Trim('-');
        return s;
    }

    public static string Uri(string host, string search, string c, int pg, string sort = null)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;

        string page = pg > 1 ? "?page=" + pg : "";

        if (!string.IsNullOrWhiteSpace(search))
        {
            // search HOA tung tra 502 -> slugify lowercase luon
            string slug = SlugifyVi(search);
            if (string.IsNullOrEmpty(slug))
                slug = HttpUtility.UrlEncode(search);

            // Phan trang cua search cung la `?page=N` (site: /vi/search?q=x&page=2).
            // Truoc day bo quen `page` -> moi trang deu tra ve trang 1 (list lap).
            return host + "/vi/search?q=" + slug
                + (pg > 1 ? "&page=" + pg : "");
        }

        if (!string.IsNullOrEmpty(c))
        {
            string url = c.StartsWith("http") ? c : host + "/vi/" + c.Trim('/');
            string q = pg > 1 ? (url.Contains("?") ? "&" : "?") + "page=" + pg : "";

            // Sort cua site la QUERY `?sort=popular_week|popular_month|
            // popular_day|popular`, dat sau duong dan co phan trang.
            if (!string.IsNullOrWhiteSpace(sort))
                q += (q.Length == 0 ? "?" : "&") + "sort=" + sort.Trim();

            return url + q;
        }

        // home /vn khong phan trang (?page= bi bo qua) -> dung feed /vn/foryou
        string sq = page;
        if (!string.IsNullOrWhiteSpace(sort))
            sq += (sq.Length == 0 ? "?" : "&") + "sort=" + sort.Trim();

        return host + "/vi/foryou" + sq;
    }

    public static List<Shared.Models.SISI.Base.PlaylistItem> Playlist(string uri, string html)
    {
        var playlists = new List<Shared.Models.SISI.Base.PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return playlists;

        var seen = new HashSet<string>();
        // Tach theo class chung "article class=": the phim la "video-card", the QC la
        // "video-card video-card--partner" (href ra ngoai site) -> loc tiep bang href /vn/video/.
        foreach (string raw in html.Split(new[] { "<article class=\"" }, StringSplitOptions.None))
        {
            string b = raw.Length > 5000 ? raw.Substring(0, 5000) : raw;

            var hm = Regex.Match(b, @"<a\s+href=""(/(?:vi|vn|en)/video/[^""]+)""\s+class=""video-card__thumbnail""");
            if (!hm.Success)
                continue;
            string href = SiteHost + hm.Groups[1].Value;
            if (!seen.Add(href))
                continue;

            var tm = Regex.Match(b, @"class=""video-card__title""[^>]*>([^<]{4,300})<");
            if (!tm.Success)
                continue;
            string name = HttpUtility.HtmlDecode(tm.Groups[1].Value.Trim());
            if (string.IsNullOrEmpty(name))
                continue;

            string poster = "";
            var im = Regex.Match(b, @"data-front-lazy-src=""([^""]+)""");
            if (im.Success)
            {
                poster = im.Groups[1].Value;
                if (poster.StartsWith("/"))
                    poster = SiteHost + poster;
            }

            string preview = "";
            var pv = Regex.Match(b, @"data-front-video-preview-src=""([^""]+)""");
            if (pv.Success)
                preview = pv.Groups[1].Value;

            // Card in: <span class="video-card__details"><strong>FHD</strong>02:16:24</span>
            // -> quality = FHD (nhan chat luong site in), time = 02:16:24.
            string quality = null, dur = null;
            var dt = Regex.Match(b, @"<span class=""video-card__details"">(.*?)</span>", RegexOptions.Singleline);
            if (dt.Success)
            {
                var mq = Regex.Match(dt.Groups[1].Value, @"<strong>\s*([^<]{1,12}?)\s*</strong>");
                if (mq.Success)
                    quality = HttpUtility.HtmlDecode(mq.Groups[1].Value).Trim();
                var md = Regex.Match(dt.Groups[1].Value, @"(\d{1,2}:\d{2}(?::\d{2})?)");
                if (md.Success)
                    dur = md.Groups[1].Value;
            }

            var item = new Shared.Models.SISI.Base.PlaylistItem()
            {
                video = uri + "?uri=" + HttpUtility.UrlEncode(href),
                name = name,
                picture = poster,
                time = dur,
                quality = quality,
                json = true,
                bookmark = new Shared.Models.SISI.Base.Bookmark()
                {
                    site = "javtiful",
                    href = href,
                    image = poster
                }
            };
            if (!string.IsNullOrEmpty(preview))
                item.preview = preview;

            playlists.Add(item);
        }

        return playlists;
    }

    // video page -> <source src="...mp4"> direct (fast-stream.jav.si)
    public static List<string> StreamUrls(string html)
    {
        var urls = new List<string>();
        if (string.IsNullOrEmpty(html))
            return urls;

        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(html, @"<source[^>]*src=""(https?://[^""]+)"""))
        {
            string u = m.Groups[1].Value;
            if (seen.Add(u))
                urls.Add(u);
        }

        return urls;
    }

    // ===== player moi (2026-10): trang khong con <source> =====
    // Trang chi co JSON config:
    //   "playback":{"endpoint":"/vn/video/{id}/playback","ticket":"p1..."}
    // Tu 2026-12-11 config chi con "ticket" (thieu "endpoint") -> dung endpoint
    // tu videoId trong cung config: /vi/video/{id}/playback (do van 200).
    // Client /assets/front/js/watch-player.js lam dung 1 buoc:
    //   POST {endpoint}   body: ticket=<urlencode>
    //   headers: X-Requested-With: XMLHttpRequest, Accept: application/json,
    //            Content-Type: application/x-www-form-urlencoded;charset=UTF-8
    //   -> {success:true, sources:[{src,type,size}]}
    //   409 {renewTicket:"..."} -> doi ticket roi POST lai (ticket dung 1 lan).
    public static (string endpoint, string ticket) Playback(string html)
    {
        if (string.IsNullOrEmpty(html))
            return (null, null);

        var cfg = Regex.Match(html, @"""playback""\s*:\s*\{([^}]*)\}");
        if (!cfg.Success)
            return (null, null);

        var tk = Regex.Match(cfg.Groups[1].Value, @"""ticket""\s*:\s*""([^""]+)""");
        if (!tk.Success)
            return (null, null);

        var ep = Regex.Match(cfg.Groups[1].Value, @"""endpoint""\s*:\s*""([^""]+)""");
        if (!ep.Success)
        {
            var vid = Regex.Match(html, @"""videoId""\s*:\s*(\d+)");
            if (!vid.Success)
                return (null, null);
            return ("/vi/video/" + vid.Groups[1].Value + "/playback",
                HttpUtility.HtmlDecode(tk.Groups[1].Value));
        }

        return (HttpUtility.HtmlDecode(ep.Groups[1].Value), HttpUtility.HtmlDecode(tk.Groups[1].Value));
    }

    // JSON cua /playback: {"sources":[{"src":"https://...","type":"video/mp4","size":123}]}
    // Cung doc luon dang {url:"..."} phong khi site doi ten truong.
    public static List<string> SourceUrls(string json)
    {
        var urls = new List<string>();
        if (string.IsNullOrEmpty(json))
            return urls;

        foreach (Match m in Regex.Matches(json, @"""(?:src|file|url)""\s*:\s*""([^""]+)"""))
        {
            string u = Regex.Unescape(m.Groups[1].Value).Trim();
            if (u.StartsWith("//"))
                u = "https:" + u;
            else if (u.StartsWith("/"))
                u = SiteHost + u;

            if (!u.StartsWith("http"))
                continue;
            if (!urls.Contains(u))
                urls.Add(u);
        }

        return urls;
    }

    public static string RenewTicket(string json)
    {
        if (string.IsNullOrEmpty(json))
            return null;
        var m = Regex.Match(json, @"""renewTicket""\s*:\s*""([^""]+)""");
        return m.Success ? HttpUtility.HtmlDecode(m.Groups[1].Value) : null;
    }

    public static string VideoPoster(string html)
    {
        if (string.IsNullOrEmpty(html))
            return "";
        var m = Regex.Match(html, @"<video[^>]*poster=""([^""]+)""");
        if (!m.Success)
            return "";
        string p = m.Groups[1].Value;
        if (p.StartsWith("/"))
            p = SiteHost + p;
        return p;
    }

    // /vn/channels: card kenh (hieu) 24/ trang, 13 trang = 312 kenh.
    // Card: <a class="front-collection-card-link" href="/vn/channel/<slug>">
    //        ... <strong class="front-collection-title">NAME</strong>
    public static List<(string name, string slug)> ChannelList(string html)
    {
        var list = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return list;

        foreach (Match m in Regex.Matches(html,
            "<a class=\"directory-card__link\" "
            + "href=\"/(?:vi|vn|en)/channel/([a-z0-9\\-]+)\">(.*?)</a>",
            RegexOptions.Singleline))
        {
            string slug = m.Groups[1].Value;
            if (string.IsNullOrEmpty(slug))
                continue;

            var tm = Regex.Match(m.Groups[2].Value,
                "<strong class=\"directory-card__name\">"
                + "([^<]{1,80})</strong>");
            string name = tm.Success
                ? HttpUtility.HtmlDecode(tm.Groups[1].Value.Trim())
                : slug;
            if (string.IsNullOrEmpty(name))
                name = slug;

            list.Add((name, slug));
        }

        return list;
    }

    // So trang cua /vn/channels: <a ... href="/vn/channels?page=13">13</a>
    public static int ChannelPages(string html)
    {
        if (string.IsNullOrEmpty(html))
            return 1;

        int max = 1;
        foreach (Match m in Regex.Matches(html,
            "/(?:vi|vn|en)/channels\\?page=(\\d+)"))
        {
            if (int.TryParse(m.Groups[1].Value, out int p)
                && p > max)
                max = p;
        }

        return max > 20 ? 20 : max;
    }

    // ===== DÒNG 2 "Sắp xếp" — sort CHO LIST ĐANG MỞ (chuẩn 9g) =====
    // BẢN CŨ SAI: dòng 2 chứa 2 muc KHONG phai sort
    //   ("Mới nhất" -> ?c=videos, "JAVMost" -> ?c=javmost) va 3 muc
    //   list x sort (?c=videos&sort=...) — ca hai deu lam mat `c` dang mo.
    //   2 muc do chuyen sang dong 3 "Danh sach khac"; cac muc list x sort
    //   bo het (dong 2 da lam duoc viec do).
    //
    // Sort THAT (fetch truc tiep javtiful.com, do bo ID trang 1, 2026-10-06):
    //   /vn/videos /vn/censored /vn/uncensored /vn/reducing-mosaic
    //     -> popular, popular_today, popular_week, popular_month,
    //        most_viewed, most_liked  (6/6 doi list, khong muc nao rong)
    //     LOAI: added_week + added_month -> trung ca trang 1 & 2 (no-op)
    //           added_today  -> chi 1-17 phim, gan 0 se bi 503
    //   /vn/category/* , /vn/channel/* , /vn/javmost
    //     -> popular (10/10 category, 6/6 channel doi list)
    //     LOAI: added_today  -> 12/21 category RONG (503)
    //           added_week   -> 3/21 category RONG (503)
    //           added_month  -> trang 1 TRUNG o 6/10 category + 3/6 channel
    //           popular_week, most_viewed -> link NAV global tro sang
    //              /vn/videos?sort=... -> appended vao day = no-op
    //   /vn/foryou (home), /vn/search?q= -> KHONG sort duoc
    //     (do trang 1 + trang 2, moi gia tri deu y hệt ban khong sort)
    public static readonly string[] SortFullCs =
        { "videos", "censored", "uncensored", "reducing-mosaic" };

    public static readonly (string name, string sort)[] SortsFull =
    {
        ("Mặc định",           ""),
        ("Phổ biến",           "popular"),
        ("Phổ biến hôm nay",   "popular_today"),
        ("Phổ biến tuần này",  "popular_week"),
        ("Phổ biến tháng này", "popular_month"),
        ("Xem nhiều nhất",     "most_viewed"),
        ("Được thích nhiều nhất", "most_liked"),
    };

    public static readonly (string name, string sort)[] SortsPop =
    {
        ("Mặc định", ""),
        ("Phổ biến", "popular"),
    };

    // Tap sort AP DUOC cho context nay. null = site khong sort duoc o day
    // (home / search / c la URL day du / c la trang khac) -> dong 2 chi con
    // muc "Mac dinh" (xem MenuHead).
    public static (string name, string sort)[] SortsFor(string search, string c)
    {
        if (!string.IsNullOrWhiteSpace(search)) return null;   // /vn/search?q= -> khong sort
        if (string.IsNullOrWhiteSpace(c)) return null;         // /vn/foryou    -> khong sort

        string cc = c;
        var pm = Regex.Match(cc, @"/(?:vi|vn|en)/(.*)$", RegexOptions.IgnoreCase);
        if (pm.Success)
            cc = pm.Groups[1].Value;
        cc = cc.Trim('/');

        foreach (var x in SortFullCs)
            if (cc == x) return SortsFull;

        if (cc.StartsWith("category/") || cc.StartsWith("channel/") || cc == "javmost")
            return SortsPop;

        return null;
    }

    // Gop sort ve dung tap cua context — `sort=popular_week` o category
    // la no-op da do, khong cho phep.
    public static string NormalizeSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort)) return null;
        sort = sort.Trim().ToLowerInvariant();
        foreach (var (_, s) in SortsFull) if (s == sort) return s;
        foreach (var (_, s) in SortsPop) if (s == sort) return s;
        return null;
    }

    public static string ClampSort(string sort, string search, string c)
    {
        var opts = SortsFor(search, c);
        if (opts == null) return null;
        sort = NormalizeSort(sort);
        if (string.IsNullOrEmpty(sort)) return null;
        foreach (var o in opts) if (o.sort == sort) return sort;
        return null;
    }

    public static string SortLabel(string sort) =>
        string.IsNullOrEmpty(sort) ? "mặc định"
        : sort == "popular" ? "phổ biến"
        : sort == "popular_today" ? "phổ biến hôm nay"
        : sort == "popular_week" ? "phổ biến tuần này"
        : sort == "popular_month" ? "phổ biến tháng này"
        : sort == "most_viewed" ? "xem nhiều nhất"
        : sort == "most_liked" ? "được thích nhiều nhất" : sort;

    // ===== head cua menu: phu thuoc search/sort/c -> dung lai moi request =====
    // Context KHONG sort duoc (home /vn/foryou, /vn/search?q= — da do trang 1
    // + trang 2 moi gia tri deu trung) -> KHONG hien dong 2. Row 2 chet (bam
    // gi cung khong doi) con te hon row 2 vang.
    public static List<Shared.Models.SISI.Base.MenuItem> MenuHead(
        string host, string search, string sort, string c)
    {
        host = host.TrimEnd('/');
        string root = host + "/javtiful";
        string link(string s)
        {
            string q;
            if (!string.IsNullOrWhiteSpace(search)) q = "search=" + HttpUtility.UrlEncode(search);
            else if (!string.IsNullOrWhiteSpace(c)) q = "c=" + HttpUtility.UrlEncode(c);
            else q = "";
            if (!string.IsNullOrEmpty(s)) q += (q.Length == 0 ? "" : "&") + "sort=" + s;
            return q.Length == 0 ? root : root + "?" + q;
        }

        var res = new List<Shared.Models.SISI.Base.MenuItem>(2)
        {
            new Shared.Models.SISI.Base.MenuItem()
            {
                title = "Tìm kiếm", search_on = "search_on", playlist_url = root
            }
        };

        var opts = SortsFor(search, c);
        if (opts == null || opts.Length == 0)
            return res;

        var sub = new List<Shared.Models.SISI.Base.MenuItem>(opts.Length);
        foreach (var (name, s) in opts)
            sub.Add(new Shared.Models.SISI.Base.MenuItem(name, link(s)));

        res.Add(new Shared.Models.SISI.Base.MenuItem()
        {
            title = $"Sắp xếp: {SortLabel(sort)}",
            playlist_url = "submenu",
            submenu = sub
        });
        return res;
    }

    // ===== nhan "dang chon" cho cac hang phan loai (tra trong list da co, khong HTTP) =====
    // `c` co the den dang "category/milf", "/vi/category/milf", "/vn/category/milf/".
    static string NormC(string c)
    {
        if (string.IsNullOrWhiteSpace(c)) return null;
        string cc = c.Trim();
        var pm = Regex.Match(cc, @"(?:^|/)(?:vi|vn|en)/(.*)$", RegexOptions.IgnoreCase);
        if (pm.Success) cc = pm.Groups[1].Value;
        return cc.Trim('/').ToLowerInvariant();
    }

    // `prefix` = tien to ma URL dung khi slug trong list la dang TRAN
    // (kenh luu slug "fc2ppv" nhung link la `c=channel/fc2ppv`).
    static string CatLabel(List<(string name, string slug)> list,
        string c, string prefix = null)
    {
        string cc = NormC(c);
        if (cc == null || list == null) return "Tất cả";

        foreach (var (name, slug) in list)
        {
            string sl = slug.Trim('/').ToLowerInvariant();
            if (string.Equals(sl, cc, StringComparison.OrdinalIgnoreCase))
                return name;
            if (!string.IsNullOrEmpty(prefix)
                && string.Equals(prefix + "/" + sl, cc,
                    StringComparison.OrdinalIgnoreCase)) return name;
        }

        return "Tất cả";
    }

    static string OtherLabel(string c) => NormC(c) switch
    {
        "videos" => "Mới nhất (tất cả phim)",
        "javmost" => "JAVMost",
        _ => "Tất cả"
    };

    static string PermissionLabel(string c) => NormC(c) switch
    {
        "censored" => "Có che",
        "uncensored" => "Không che",
        "reducing-mosaic" => "Giảm mosaic",
        _ => "Tất cả"
    };

    // ===== base cua menu: KHONG phu thuoc search/sort/c -> cache 1 lan =====
    public static List<Shared.Models.SISI.Base.MenuItem> Menu(
        string host,
        List<(string name, string slug)> channels = null,
        string c = null)
    {
        var genres = new List<(string name, string slug)>()
        {
            ("Ngoại tình", "category/affair"),
            ("Nghiệp dư", "category/amateur"),
            ("Gái xinh", "category/beautiful-girl"),
            ("Ngực to", "category/big-tits"),
            ("BBW", "category/bbw"),
            ("AV Trung Quốc", "category/chinese-av"),
            ("Cosplay", "category/cosplay"),
            ("Kịch", "category/drama"),
            ("Nữ sếp", "category/female-boss"),
            ("Nữ điều tra", "category/female-investigator"),
            ("Nữ sinh", "category/female-student"),
            ("Cô giáo", "category/female-teacher"),
            ("Học sinh", "category/school-girls"),
            ("Chị dâu", "category/sister-in-law"),
            ("Giúp việc", "category/housekeeper"),
            ("Y tá", "category/nurse"),
            ("Dân văn phòng", "category/office-lady"),
            ("Thôi miên", "category/hypnosis"),
            ("Vợ người ta", "category/married-woman"),
            ("Quý bà", "category/mature-woman"),
            ("MILF", "category/milf"),
        };

        // DÒNG 1 + DÒNG 2 do MenuHead() dung rieng moi request (phu thuoc
        // c/search/sort). Day chi con cac nhom dong 3+ (context-free).
        //
        // 2 muc TRUOC DAY o dong 2 khong phai sort:
        //   "Mới nhất" -> ?c=videos (1 list), "JAVMost" -> ?c=javmost (1 list)
        //   => chuyen vao nhom "Danh sach khac" nay cho dung quy tac.
        var menu = new List<Shared.Models.SISI.Base.MenuItem>()
        {
            new Shared.Models.SISI.Base.MenuItem()
            {
                title = "Danh sách khác: " + OtherLabel(c),
                playlist_url = "submenu",
                submenu = new List<Shared.Models.SISI.Base.MenuItem>()
                {
                    new("Mới nhất (tất cả phim)", host + "/javtiful?c=videos"),
                    new("JAVMost", host + "/javtiful?c=javmost"),
                }
            },
            new Shared.Models.SISI.Base.MenuItem()
            {
                title = "Kiểm duyệt: " + PermissionLabel(c),
                playlist_url = "submenu",
                submenu = new List<Shared.Models.SISI.Base.MenuItem>()
                {
                    new("Có che", host + "/javtiful?c=censored"),
                    new("Không che", host + "/javtiful?c=uncensored"),
                    new("Giảm mosaic", host + "/javtiful?c=reducing-mosaic"),
                }
            },
            new Shared.Models.SISI.Base.MenuItem()
            {
                title = "Thể loại: " + CatLabel(genres, c),
                playlist_url = "submenu",
                submenu = genres.Select(g =>
                    new Shared.Models.SISI.Base.MenuItem(
                        g.name, host + "/javtiful?c=" + g.slug)).ToList()
            }
        };

        if (channels != null && channels.Count > 0)
        {
            menu.Add(new Shared.Models.SISI.Base.MenuItem()
            {
                title = "Kênh: " + CatLabel(channels, c, "channel"),
                playlist_url = "submenu",
                submenu = channels.Select(ch =>
                    new Shared.Models.SISI.Base.MenuItem(
                        ch.name,
                        host + "/javtiful?c=channel/" + ch.slug
                    )).ToList()
            });
        }

        return menu;
    }

    // ===== popup menu (long-press) — parse info tu trang detail =====
    // Khoi <div class="watch-detail">: label ( Dien vien / The / Danh muc / Kenh )
    // + cac chip <a href="/vi/{kind}/{slug}">ten</a>
    public static List<(string kind, string slug, string name)> Chips(string html)
    {
        var list = new List<(string kind, string slug, string name)>();
        if (string.IsNullOrEmpty(html)) return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // tach tung khoi watch-detail
        foreach (Match block in Regex.Matches(html, "<div class=\"watch-detail\">(.*?)</div>", RegexOptions.Singleline))
        {
            string content = block.Groups[1].Value;

            // lay label ( Dien vien / The / Danh muc / Kenh )
            var labelMatch = Regex.Match(content, "<strong>([^<]+)</strong>");
            if (!labelMatch.Success) continue;

            string label = HttpUtility.HtmlDecode(labelMatch.Groups[1].Value.Trim()).ToLowerInvariant();
            string kind = MapLabelToKind(label);
            if (string.IsNullOrEmpty(kind)) continue;

            // voi actress: <a href="/vi/actress/..." class="watch-actor-card"><img alt="..."><span>TEN</span></a>
            if (kind == "actress")
            {
                foreach (Match m in Regex.Matches(content, "<a[^>]+href=\"/vi/actress/([^\"]+)\"[^>]*class=\"watch-actor-card\"[^>]*>.*?<span>([^<]+)</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
                {
                    string slug = m.Groups[1].Value.Trim();
                    string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
                    if (string.IsNullOrEmpty(slug) || string.IsNullOrEmpty(name)) continue;
                    if (!seen.Add(kind + "/" + slug)) continue;
                    list.Add((kind, slug, name));
                }
            }
            // voi search (Thẻ): <a href="/vi/search?q=TEN" class="watch-link-chip">TEN</a>
            else if (kind == "search")
            {
                foreach (Match m in Regex.Matches(content, "<a[^>]+href=\"/vi/search\\?q=([^\"]+)\"[^>]*>([^<]+)</a>", RegexOptions.IgnoreCase))
                {
                    string query = m.Groups[1].Value.Trim();
                    string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
                    if (string.IsNullOrEmpty(query) || string.IsNullOrEmpty(name)) continue;
                    if (!seen.Add(kind + "/" + query)) continue;
                    list.Add((kind, query, name));
                }
            }
            // voi channel/category: <a href="/vi/{kind}/{slug}">TEN</a>
            else
            {
                foreach (Match m in Regex.Matches(content, "<a[^>]+href=\"/vi/" + kind + "/([^\"]+)\"[^>]*>([^<]+)</a>", RegexOptions.IgnoreCase))
                {
                    string slug = m.Groups[1].Value.Trim();
                    string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
                    if (string.IsNullOrEmpty(slug) || string.IsNullOrEmpty(name)) continue;
                    if (!seen.Add(kind + "/" + slug)) continue;
                    list.Add((kind, slug, name));
                }
            }
        }

        return list;
    }

    static string MapLabelToKind(string label) => label switch
    {
        "diễn viên" or "diễn viên (chính)" or "diễn viên (phụ)" => "actress",
        "kênh" => "channel",
        "danh mục" => "category",
        "thẻ" => "search",
        _ => null
    };

    // ===== video lien quan (aside.watch-related) =====
    public static List<(string slug, string title, string dur)> Related(string html)
    {
        var list = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html)) return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // tim khoi related-grid
        int i = html.IndexOf("related-grid", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return list;

        string block = html.Substring(i, Math.Min(80000, html.Length - i));

        foreach (Match m in Regex.Matches(block,
            "<a[^>]+href=\"/vi/video/(\\d+)/([^\"]+)\"[^>]*class=\"video-card__thumbnail\"[^>]*>.*?<img[^>]+data-front-lazy-src=\"([^\"]+)\"[^>]*>.*?<span class=\"video-card__details\"><strong>[^<]*</strong>([^<]+)</span>.*?<a[^>]+class=\"video-card__title\"[^>]*title=\"([^\"]+)\"",
            RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value.Trim();
            if (!seen.Add(slug)) continue;

            string poster = HttpUtility.HtmlDecode(m.Groups[3].Value.Trim());
            string dur = HttpUtility.HtmlDecode(m.Groups[4].Value.Trim()).Trim();
            string title = HttpUtility.HtmlDecode(m.Groups[5].Value.Trim());
            if (string.IsNullOrEmpty(title)) continue;
            if (title.Length > 150) title = title.Substring(0, 147) + "...";

            list.Add(("/vi/video/" + slug + "/" + Regex.Replace(title, @"[^a-z0-9-]", "-").ToLowerInvariant().Substring(0, Math.Min(60, title.Length)), title, dur));
        }

        return list;
    }

    // ===== playlist cho list video lien quan =====
    public static List<Shared.Models.SISI.Base.PlaylistItem> PlaylistRelated(string route, string html)
    {
        var items = new List<Shared.Models.SISI.Base.PlaylistItem>();
        if (string.IsNullOrEmpty(html)) return items;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        int i = html.IndexOf("related-grid", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return items;

        string block = html.Substring(i, Math.Min(80000, html.Length - i));

        foreach (Match m in Regex.Matches(block,
            "<article class=\"video-card\">.*?<a[^>]+href=\"(/vi/video/\\d+/[^\"\\s]+)\"[^>]*class=\"video-card__thumbnail\"[^>]*>.*?<img[^>]+data-front-lazy-src=\"([^\"]+)\"[^>]*>.*?<span class=\"video-card__details\"><strong>([^<]*)</strong>([^<]+)</span>.*?<a[^>]+class=\"video-card__title\"[^>]*>([^<]+)</a>",
            RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            string href = m.Groups[1].Value.Trim();
            if (!seen.Add(href)) continue;

            string poster = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (poster.StartsWith("/")) poster = SiteHost + poster;

            string quality = HttpUtility.HtmlDecode(m.Groups[3].Value.Trim()).Trim();
            string dur = HttpUtility.HtmlDecode(m.Groups[4].Value.Trim()).Trim();
            string title = HttpUtility.HtmlDecode(m.Groups[5].Value.Trim());
            if (string.IsNullOrEmpty(title)) continue;
            if (title.Length > 150) title = title.Substring(0, 147) + "...";

            string detail = href;
            items.Add(new Shared.Models.SISI.Base.PlaylistItem
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(detail),
                picture = poster,
                time = string.IsNullOrEmpty(dur) ? null : dur,
                quality = string.IsNullOrEmpty(quality) ? null : quality,
                json = true,
                bookmark = new Shared.Models.SISI.Base.Bookmark
                {
                    site = "javtiful",
                    href = SiteHost + detail,
                    image = poster
                }
            });
        }

        return items;
    }
}
