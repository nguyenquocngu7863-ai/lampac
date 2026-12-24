using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace DuJav;

public static class DuJavTo
{
    public static string SiteHost = "https://d.dujav.com";
    const string Lang = "/vi";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static string Uri(string host, string search, string c, int pg, string sort = null)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        var tail = new List<string>(2);
        if (pg > 1) tail.Add("page=" + pg);
        if (!string.IsNullOrWhiteSpace(sort)) tail.Add("sort=" + sort.Trim());
        string tailStr(List<string> t, string first)
        {
            if (t.Count == 0) return "";
            return first + string.Join("&", t);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            string u = host + Lang + "/search?q=" + System.Uri.EscapeDataString(search.Trim());
            return u + tailStr(tail, "&");
        }

        string path;
        if (string.IsNullOrWhiteSpace(c))
        {
            path = Lang;
        }
        else
        {
            string cc = c.Trim();
            if (cc.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                try { cc = new System.Uri(cc).AbsolutePath; } catch { }
            }
            // cat bo prefix ngon ngu neu co (/vi/censored -> censored)
            cc = Regex.Replace(cc, @"^/[a-z]{2}(/|$)", "/").Trim('/');
            path = Lang + "/" + cc;
        }

        return host + path + tailStr(tail, "?");
    }

    // Card: <a ... data-video-id="118114" href="/vi/uncen-leak/slug"><article>
    //         <img src="/images/..." alt="Ten phim"> ... (khong co <a> long nhau)
    public static List<PlaylistItem> Playlist(string route, string html)
    {
        var list = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match card in Regex.Matches(html,
            @"<a\b[^>]*\bdata-video-id=""\d+""[^>]*\bhref=""([^""]+)""[^>]*>([\s\S]*?)</a>",
            RegexOptions.IgnoreCase))
        {
            string href = card.Groups[1].Value.Trim();
            if (href.StartsWith("//"))
                href = "https:" + href;
            else if (href.StartsWith("/"))
                href = SiteHost + href;
            else if (!href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!seen.Add(href))
                continue;

            string inner = card.Groups[2].Value;

            string poster = null;
            var pm = Regex.Match(inner, @"<img\b[^>]*\bsrc=""([^""]+)""", RegexOptions.IgnoreCase);
            if (pm.Success)
            {
                poster = pm.Groups[1].Value.Trim();
                if (poster.StartsWith("//"))
                    poster = "https:" + poster;
                else if (poster.StartsWith("/"))
                    poster = SiteHost + poster;
            }

            string name = "";
            var nm = Regex.Match(inner, @"<img\b[^>]*\balt=""([^""]*)""", RegexOptions.IgnoreCase);
            if (nm.Success)
                name = HttpUtility.HtmlDecode(nm.Groups[1].Value).Trim();
            if (string.IsNullOrEmpty(name))
            {
                try { name = System.Uri.UnescapeDataString(href.TrimEnd('/').Split('/')[^1]).Replace("-", " "); }
                catch { name = href; }
            }

            list.Add(new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                name = name,
                picture = poster,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "dujav",
                    href = href,
                    image = poster
                }
            });
        }

        return list;
    }

    // ========== Info popup (long-press) ==========
    // Khoi "Thông tin" cua trang detail co 3 loai pill link:
    //   Hãng     -> /vi/by/<slug>      (nha san xuat / series)
    //   Diễn viên-> /vi/stars/<slug>
    //   Thể loại -> /vi/topics/<slug>
    // Nhan dien kind bang chinh path (khong phu thuoc chu co dau).
    public static List<(string kind, string slug, string name)> Chips(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        int start = html.IndexOf("details-heading", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
            return res;
        int end = html.IndexOf("related-videos-heading", start, StringComparison.OrdinalIgnoreCase);
        if (end < 0)
            end = Math.Min(html.Length, start + 15000);
        string block = html.Substring(start, end - start);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match a in Regex.Matches(block,
            @"href=""/vi/(by|stars|topics)/([^""#?]+)""[^>]*>([\s\S]*?)</a>",
            RegexOptions.IgnoreCase))
        {
            string kind = a.Groups[1].Value.ToLowerInvariant();
            string slug = a.Groups[2].Value.Trim();
            if (string.IsNullOrEmpty(slug) || !seen.Add(kind + "/" + slug))
                continue;

            // Dien vien: anchor co avatar <span>L</span> roi moi toi ten -> lay span CUOI.
            string inner = a.Groups[3].Value;
            var spans = Regex.Matches(inner, @"<span[^>]*>([^<]+)</span>");
            string name = spans.Count > 0
                ? Clean(HttpUtility.HtmlDecode(spans[^1].Groups[1].Value))
                : Clean(HttpUtility.HtmlDecode(Regex.Replace(inner, "<[^>]+>", " ")));
            if (string.IsNullOrEmpty(name))
                name = slug;

            res.Add((kind, slug, name));
        }
        return res;
    }

    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace('\uFEFF', ' ').Replace('\u200B', ' ').Trim();
    }

    // Khoi "Video liên quan" cua trang detail: cung markup card nhu trang list
    // (data-video-id + href="/vi/...").
    public static List<PlaylistItem> PlaylistRelated(string route, string html)
    {
        if (string.IsNullOrEmpty(html))
            return new List<PlaylistItem>();
        int i = html.IndexOf("related-videos-heading", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return new List<PlaylistItem>();
        string block = html.Substring(i, Math.Min(80000, html.Length - i));
        return Playlist(route, block);
    }

    // Chi nhan URL thuoc dujav.com (chong SSRF tu tham so uri/rel).
    public static string NormalizePageUrl(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        value = HttpUtility.HtmlDecode(value.Trim());
        int frag = value.IndexOf('#');
        if (frag >= 0) value = value[..frag];
        if (value.StartsWith("//")) value = "https:" + value;
        else if (value.StartsWith("/")) value = SiteHost + value;
        else if (!value.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            value = SiteHost + "/" + value.Trim('/');
        if (!System.Uri.TryCreate(value, UriKind.Absolute, out var parsed))
            return null;
        if (!parsed.Host.Equals("dujav.com", StringComparison.OrdinalIgnoreCase) &&
            !parsed.Host.EndsWith(".dujav.com", StringComparison.OrdinalIgnoreCase))
            return null;
        return value;
    }

    // Taxonomy tu JSON-LD BreadcrumbList (vi du trang /vi/topics, /vi/stars):
    //   {"@type":"ListItem","position":1,"name":"hd","url":".../vi/topics/hd"}
    // Parse THEO BLOCK (thu tu field name/url khong on dinh) roi trich rieng.
    // kind = "topics" | "stars" -> path tuong doi "topics/hd", "stars/ai-sayama".
    // Ten topic tren site la slug ("sailor-suit") -> doi sang Title Case cho
    // de doc; ten dien vien da dep thi giu nguyen.
    public static List<(string name, string path)> Taxonomies(string html, string kind)
    {
        var res = new List<(string name, string path)>();
        if (string.IsNullOrEmpty(html))
            return res;

        string prefix = Lang + "/" + kind + "/";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match b in Regex.Matches(html,
            @"\{[^{}]*?""@type"":""ListItem""[^{}]*?\}",
            RegexOptions.IgnoreCase))
        {
            string block = b.Groups[0].Value;
            var nm = Regex.Match(block, @"""name"":""([^""]+)""");
            var um = Regex.Match(block, @"""url"":""([^""]+)""");
            if (!nm.Success || !um.Success)
                continue;

            int i = um.Groups[1].Value.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (i < 0)
                continue;
            string slug = um.Groups[1].Value.Substring(i + prefix.Length).Trim('/');
            if (string.IsNullOrEmpty(slug) || slug.Contains("/") || !seen.Add(slug))
                continue;

            string name;
            try { name = Regex.Unescape(nm.Groups[1].Value).Trim(); }
            catch { name = nm.Groups[1].Value.Trim(); }
            if (!name.Contains(" ") && name.Contains("-"))
            {
                // slug -> "Sailor Suit" (khong che ten, chi doi dau -)
                var words = name.Split('-', StringSplitOptions.RemoveEmptyEntries);
                for (int w = 0; w < words.Length; w++)
                    if (words[w].Length > 0)
                        words[w] = char.ToUpperInvariant(words[w][0]) + words[w].Substring(1);
                name = string.Join(" ", words);
            }
            if (string.IsNullOrEmpty(name))
                name = slug;

            res.Add((name, kind + "/" + slug));
        }

        return res;
    }

    // Fetch chuoi video page -> iframe /watch -> api/player -> token page.
    // Tra tokenHtml (null neu gay buoc nao). Dung chung cho ca 2 backend.
    public static async Task<string> FetchTokenHtml(string pageUrl, System.Net.WebProxy proxyDirect = null)
    {
        if (string.IsNullOrWhiteSpace(pageUrl))
            return null;
        try
        {
            string page = await Http.Get(pageUrl, timeoutSeconds: 12, proxy: proxyDirect,
                headers: HeadersModel.Init(("User-Agent", ChromeUA)));
            string wslug = ExtractWatchSlug(page);
            if (string.IsNullOrEmpty(wslug))
                return null;

            string api = await Http.Get(SiteHost + "/api/player/" + wslug, timeoutSeconds: 12,
                proxy: proxyDirect,
                headers: HeadersModel.Init(
                    ("User-Agent", ChromeUA),
                    ("Referer", pageUrl)));
            string tok = ExtractApiToken(api);
            if (string.IsNullOrEmpty(tok))
                return null;

            return await Http.Get(SiteHost + tok, timeoutSeconds: 12, proxy: proxyDirect,
                headers: HeadersModel.Init(
                    ("User-Agent", ChromeUA),
                    ("Referer", pageUrl)));
        }
        catch { return null; }
    }

    // m3u8 TRUC TIEP (backend uncenxcdn). LOAI helvid ra — URL helvid trong
    // PLAYER_CONFIG phai di duong cookie (xem Controller), regex loose ma vot
    // vao la Video mat cookie -> proxy 404 (bug 2026-10-06).
    public static string ExtractDirectM3U8(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        foreach (Match m in Regex.Matches(html, @"(https?:)?//[^""\s]+\.m3u8[^""\s]*"))
        {
            string u = m.Groups[0].Value;
            if (u.Contains("helvid"))
                continue;
            if (u.StartsWith("//"))
                u = "https:" + u;
            return u;
        }
        return null;
    }

    // Player 3 buoc (do 2026-10-06):
    //   trang phim -> <iframe src="/watch/<slug>">
    //   GET /api/player/<slug> (+Referer trang phim) -> {"url":"/watch/t/<token>"}
    //   GET /watch/t/<token> -> tokenHtml (uncenxcdn: m3u8 truc tiep;
    //   helvid: window.PLAYER_CONFIG -> duong cookie, xem Controller)
    // (Ham cu ResolveM3U8 tu-fetch da thay bang FetchTokenHtml + trich xuat.)

    // Backend 2 (helvid, ~80% phim): token page co
    //   window.PLAYER_CONFIG = {"m3u8":"https://helvid.com/m/...","videoKey":"..."}
    // Chuoi mo (do 2026-10-06, UA Android):
    //   GET upload18.org/play/index/<videoKey> (Referer=trang phim) -> cookie u18ps
    //   GET helvid m3u8 (Referer=trang play upload18 + cookie) -> 200 #EXTM3U
    // Cloudflare helvid chap nhan khi co Referer upload18 + cookie (khong can
    // browser). Lay Origin tu PLAYER_CONFIG.
    public static string ExtractWatchSlug(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        var f = Regex.Match(html, @"<iframe\b[^>]*\bsrc=""/watch/([^""]+)""",
            RegexOptions.IgnoreCase);
        return f.Success ? f.Groups[1].Value.Trim() : null;
    }

    public static string ExtractApiToken(string json)
    {
        if (string.IsNullOrEmpty(json))
            return null;
        var tok = Regex.Match(json, @"""url"":""([^""]+)""");
        return tok.Success ? tok.Groups[1].Value.Trim() : null;
    }

    public static string ExtractPlayerConfig(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        try
        {
            var m = Regex.Match(html, @"window\.PLAYER_CONFIG\s*=\s*(\{.*?\});",
                RegexOptions.Singleline);
            if (!m.Success)
                return null;
            using var doc = System.Text.Json.JsonDocument.Parse(m.Groups[1].Value);
            if (doc.RootElement.TryGetProperty("m3u8", out var el))
            {
                string u = el.GetString();
                return string.IsNullOrWhiteSpace(u) ? null : u.Trim();
            }
        }
        catch { }
        return null;
    }

    public static string ExtractVideoKey(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        try
        {
            var m = Regex.Match(html, @"window\.PLAYER_CONFIG\s*=\s*(\{.*?\});",
                RegexOptions.Singleline);
            if (!m.Success)
                return null;
            using var doc = System.Text.Json.JsonDocument.Parse(m.Groups[1].Value);
            if (doc.RootElement.TryGetProperty("videoKey", out var el))
            {
                string v = el.GetString();
                return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            }
        }
        catch { }
        return null;
    }

    // Sort that cua site — do 2026-10-06 truc tiep (so ca set + sequence):
    //   home + category (censored, topics/hd, trending) + actor (n=12):
    //     updated_at/today_view/weekly_view/monthly_view/total_view DOI het
    //   popular: chi updated_at + published_at song (4 sort view = TRUNG vi
    //     trang nay von da xep theo view); published_at = "Ngày phát hành"
    //   search: tat ca TRUNG -> khong sort duoc
    public static readonly (string name, string sort)[] SortsHome =
    {
        ("Mặc định",            ""),
        ("Cập nhật gần đây",    "updated_at"),
        ("Lượt xem hằng ngày",  "today_view"),
        ("Lượt xem hằng tuần",  "weekly_view"),
        ("Lượt xem hằng tháng", "monthly_view"),
        ("Lượt xem hằng năm",   "total_view"),
    };

    public static readonly (string name, string sort)[] SortsPopular =
    {
        ("Mặc định",         ""),
        ("Cập nhật gần đây", "updated_at"),
        ("Ngày phát hành",   "published_at"),
    };

    // Tap sort AP DUOC cho context nay. null = site khong sort duoc o day
    // (search; trang index stars/topics khong co video) -> KHONG hien dong 2.
    public static (string name, string sort)[] SortsFor(string search, string c)
    {
        if (!string.IsNullOrWhiteSpace(search)) return null;
        if (string.IsNullOrWhiteSpace(c)) return SortsHome;

        string cc = c.Trim();
        if (cc.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            try { cc = new System.Uri(cc).AbsolutePath; } catch { }
        }
        cc = Regex.Replace(cc, @"^/[a-z]{2}(/|$)", "/").Trim('/');

        if (cc == "popular") return SortsPopular;
        if (cc == "stars" || cc == "topics") return null;  // trang index: khong co video
        return SortsHome;
    }

    public static string NormalizeSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort)) return null;
        sort = sort.Trim().ToLowerInvariant();
        foreach (var (_, s) in SortsHome) if (s == sort) return s;
        foreach (var (_, s) in SortsPopular) if (s == sort) return s;
        return null;
    }

    // Gop + kiem tra sort co DUOC phep o context nay khong (khong thi ve null)
    public static string ClampSort(string sort, string search, string c)
    {
        sort = NormalizeSort(sort);
        if (string.IsNullOrEmpty(sort)) return null;
        var opts = SortsFor(search, c);
        if (opts == null) return null;
        foreach (var o in opts) if (o.sort == sort) return sort;
        return null;
    }

    public static string SortLabel(string sort) =>
        string.IsNullOrEmpty(sort) ? "mặc định"
        : sort == "updated_at" ? "cập nhật gần đây"
        : sort == "today_view" ? "lượt xem hằng ngày"
        : sort == "weekly_view" ? "lượt xem hằng tuần"
        : sort == "monthly_view" ? "lượt xem hằng tháng"
        : sort == "total_view" ? "lượt xem hằng năm"
        : sort == "published_at" ? "ngày phát hành" : sort;

    // ===== head cua menu: phu thuoc search/sort/c -> dung lai moi request =====
    // Context KHONG sort duoc (search — da do tat ca TRUNG) -> KHONG hien dong 2.
    public static List<Shared.Models.SISI.Base.MenuItem> MenuHead(
        string host, string search, string sort, string c)
    {
        host = host.TrimEnd('/');
        string root = host + "/dujav";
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
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = root
            }
        };

        var opts = SortsFor(search, c);
        if (opts == null || opts.Length == 0)
            return res;

        var sub = new List<Shared.Models.SISI.Base.MenuItem>(opts.Length);
        foreach (var (name, s) in opts)
            sub.Add(new(name, link(s)));

        res.Add(new Shared.Models.SISI.Base.MenuItem()
        {
            title = $"Sắp xếp: {SortLabel(sort)}",
            playlist_url = "submenu",
            submenu = sub
        });
        return res;
    }

    // ===== base: KHONG phu thuoc search/sort/c -> cache dung 1 lan =====
    // KHONG co nhom Dien vien: site co ~38k dien vien, lay vai chuc nguoi
    // top vao menu vua thieu vua kho chiu -> bo han (2026-10-06).
    public static List<Shared.Models.SISI.Base.MenuItem> Menu(
        string host, IReadOnlyList<(string name, string path)> topics, string c = null)
    {
        host = host.TrimEnd('/');
        string cat(string c) => host + "/dujav?c=" + HttpUtility.UrlEncode(c);

        // Nhan dong theo `c`: trending/popular | censored/... | topic path (khong co prefix).
        string cc = (c ?? "").Trim().Trim('/');
        string selList = null, selRate = null, selTopic = null;

        if (cc.Equals("trending", StringComparison.OrdinalIgnoreCase)) selList = "Thịnh hành";
        else if (cc.Equals("popular", StringComparison.OrdinalIgnoreCase)) selList = "Phổ biến";
        else if (cc.Equals("censored", StringComparison.OrdinalIgnoreCase)) selRate = "Có che";
        else if (cc.Equals("uncensored", StringComparison.OrdinalIgnoreCase)) selRate = "Không che";
        else if (cc.Equals("uncen-leak", StringComparison.OrdinalIgnoreCase)) selRate = "Rò rỉ không che";
        else if (cc.Equals("amateur", StringComparison.OrdinalIgnoreCase)) selRate = "Nghiệp dư";
        else if (cc.Equals("chinese-av", StringComparison.OrdinalIgnoreCase)) selRate = "Trung Quốc";
        else if (cc.Equals("subtitle", StringComparison.OrdinalIgnoreCase)) selRate = "Có phụ đề";
        else
        {
            foreach (var (name, path) in topics ?? new List<(string, string)>())
                if (string.Equals((path ?? "").Trim('/'), cc, StringComparison.OrdinalIgnoreCase))
                { selTopic = name; break; }
        }

        var root = new List<Shared.Models.SISI.Base.MenuItem>();

        // Dong 3: list toan cuc (URL rieng, khong phai sort) — xem 9g #3
        root.Add(new Shared.Models.SISI.Base.MenuItem()
        {
            title = "Danh sách: " + (selList ?? "Tất cả"),
            playlist_url = "submenu",
            submenu = new List<Shared.Models.SISI.Base.MenuItem>()
            {
                new("Thịnh hành", cat("trending")),
                new("Phổ biến", cat("popular")),
            }
        });

        root.Add(new Shared.Models.SISI.Base.MenuItem()
        {
            title = "Kiểm duyệt: " + (selRate ?? "Tất cả"),
            playlist_url = "submenu",
            submenu = new List<Shared.Models.SISI.Base.MenuItem>()
            {
                new("Có che", cat("censored")),
                new("Không che", cat("uncensored")),
                new("Rò rỉ không che", cat("uncen-leak")),
                new("Nghiệp dư", cat("amateur")),
                new("Trung Quốc", cat("chinese-av")),
                new("Có phụ đề", cat("subtitle")),
            }
        });

        if (topics != null && topics.Count > 0)
        {
            // ~500 topic -> chia bucket theo chu cai (moi submenu <= 300,
            // client SISI chi 1 tang)
            if (topics.Count > 300)
                root.AddRange(DirBuckets(host, "Thể loại", topics));
            else
            {
                var sub = new List<Shared.Models.SISI.Base.MenuItem>(topics.Count);
                foreach (var (name, path) in topics)
                    sub.Add(new(name, cat(path)));
                root.Add(new Shared.Models.SISI.Base.MenuItem()
                {
                    title = "Thể loại: " + (selTopic ?? "Tất cả"),
                    playlist_url = "submenu",
                    submenu = sub
                });
            }
        }

        return root;
    }

    public const int MaxPerBucket = 300;

    // Chia taxonomy lon thanh nhieu submenu theo chu cai (moi cai <= 300).
    // Copy tu JavCt (da verify tren app): gom theo ky tu dau, flatten roi cat
    // chunk; chunk cat giua mot chu cai thi them (1/2),(2/2).
    public static List<Shared.Models.SISI.Base.MenuItem> DirBuckets(
        string host, string title,
        IReadOnlyList<(string name, string path)> all, int maxPer = MaxPerBucket)
    {
        host = host.TrimEnd('/');
        var res = new List<Shared.Models.SISI.Base.MenuItem>();
        if (all == null || all.Count == 0)
            return res;

        var groups = new Dictionary<char, List<(string name, string path)>>();
        foreach (var it in all)
        {
            if (string.IsNullOrWhiteSpace(it.name))
                continue;
            char c = char.ToUpperInvariant(it.name.Trim()[0]);
            if (c < 'A' || c > 'Z')
                c = '#';
            if (!groups.TryGetValue(c, out var lst))
            {
                lst = new List<(string, string)>();
                groups[c] = lst;
            }
            lst.Add(it);
        }

        var keys = groups.Keys.OrderBy(CharRank).ToList();

        var flat = new List<(char key, string name, string path)>(all.Count);
        foreach (var k in keys)
            foreach (var it in groups[k])
                flat.Add((k, it.name, it.path));

        var from = new List<char>();
        var to = new List<char>();
        var subs = new List<List<Shared.Models.SISI.Base.MenuItem>>();
        for (int i = 0; i < flat.Count; i += maxPer)
        {
            int n = Math.Min(maxPer, flat.Count - i);
            from.Add(flat[i].key);
            to.Add(flat[i + n - 1].key);
            subs.Add(flat.Skip(i).Take(n).Select(x =>
                new Shared.Models.SISI.Base.MenuItem(
                    x.name, host + "/dujav?c=" + HttpUtility.UrlEncode(x.path))).ToList());
        }

        for (int k = 0; k < from.Count; k++)
        {
            string name = title + " " + from[k]
                + (to[k] == from[k] ? "" : "–" + to[k]);
            if (to[k] == from[k])
            {
                int parts = from.Count(c => c == from[k]);
                if (parts > 1)
                {
                    int nth = 1;
                    for (int q = 0; q < k; q++)
                        if (from[q] == from[k])
                            nth++;
                    name += $" ({nth}/{parts})";
                }
            }
            res.Add(new Shared.Models.SISI.Base.MenuItem(name, "submenu")
            { submenu = subs[k] });
        }

        return res;
    }

    // `#` < 0 < 1 < ... < 9 < A < ... < Z
    static int CharRank(char c)
    {
        if (c == '#') return -1;
        if (c >= '0' && c <= '9') return c;
        return 1000 + c;
    }
}
