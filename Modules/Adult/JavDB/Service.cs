using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace JavDB;

public static class JavdbTo
{
    public const string SiteHost = "https://javdb.com";

    // Magnet lấy từ Sukebei (OneJAV bị Cloudflare chặn toàn site).
    public const string SukebeiHost = "https://sukebei.nyaa.si";

    // TorrServer NGOÀI (user cấu hình). Đổi ở đây nếu chuyển máy.
    public const string TorrHost = "http://88.210.13.145:8093";
    public const string TorrPass = "";   // rỗng = không có --httpauth
    public const int PageSize = 40;

    public const string ChromeUA =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

    // ─────────────────── HTTP ───────────────────

    public static async Task<string> GetHtmlAsync(string url, string referer, int timeoutSeconds = 20,
        System.Net.WebProxy proxy = null, int httpversion = 1)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var headers = HeadersModel.Init(
            ("User-Agent", ChromeUA),
            ("Referer", string.IsNullOrEmpty(referer) ? SiteHost + "/" : referer),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
            ("Accept-Language", "en-US,en;q=0.9"));
        string html = null;
        try { html = await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, httpversion: httpversion); } catch { }
        if (!string.IsNullOrEmpty(html) && html.Length > 200) return html;
        try { html = await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, proxy: proxy, httpversion: httpversion); } catch { return null; }
        return string.IsNullOrEmpty(html) ? null : html;
    }

    // ─────────────────── URLs ───────────────────

    public static string PageUrl(string search, string c, string sort, int pg)
    {
        var q = new List<string>();
        string sb = sort == "date" ? "1" : null;

        // c = "actors/8VYva" | "makers/MgJ" ... -> /<kind>/<id>
        if (!string.IsNullOrWhiteSpace(c))
        {
            string cc = c.Trim().TrimStart('/');
            string tail = pg > 1 ? "?page=" + pg : "";
            if (sb != null) tail += (tail.Contains('?') ? "&" : "?") + "sb=" + sb;
            return SiteHost + "/" + cc + tail;
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            q.Add("f=all");
            q.Add("q=" + HttpUtility.UrlEncode(search.Trim()));
            if (sb != null) q.Add("sb=" + sb);
            if (pg > 1) q.Add("page=" + pg);
            return SiteHost + "/search?" + string.Join("&", q);
        }

        if (sb != null) q.Add("sb=" + sb);
        if (pg > 1) q.Add("page=" + pg);
        return SiteHost + "/" + (q.Count > 0 ? "?" + string.Join("&", q) : "");
    }

    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return null;
        string u = uri.Trim();
        if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return IsSiteUri(u) ? u : null;
        if (!u.StartsWith('/')) u = "/" + u;
        return SiteHost + u;
    }

    public static bool IsSiteUri(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return url.StartsWith(SiteHost + "/", StringComparison.OrdinalIgnoreCase);
    }

    // ─────────────────── parse ───────────────────

    public sealed class Card
    {
        public string id;
        public string path;
        public string title;
        public string cover;
        public string date;
        public List<string> tags = new List<string>();
    }

    static readonly Regex rxItem = new Regex(
        "<div class=\"item\">",
        RegexOptions.IgnoreCase);

    static readonly Regex rxItemEnd = new Regex(
        "<div class=\"item\">",
        RegexOptions.IgnoreCase);

    static readonly Regex rxLink = new Regex(
        "href=\"(?<path>/v/[^\"#]+)\"",
        RegexOptions.Singleline);

    static readonly Regex rxTitle = new Regex(
        "class=\"video-title\"[^>]*>(?<t>.*?)</div>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxCover = new Regex(
        "<img[^>]+src=\"(?<src>https://[^\"]+)\"",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxDate = new Regex(
        "class=\"meta\">(?<d>[^<]+)<",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxTagSpan = new Regex(
        "<span\\s+class=\"tag[^\"]*\"[^>]*>(?<t>[^<]{1,20})</span>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxStrong = new Regex(
        "<strong>(?<s>.*?)</strong>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxTag = new Regex("<[^>]+>", RegexOptions.Singleline);

    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = HttpUtility.HtmlDecode(rxTag.Replace(s, " "));
        return Regex.Replace(s, "\\s+", " ").Trim();
    }

    public static List<Card> ParseCards(string html)
    {
        var list = new List<Card>();
        if (string.IsNullOrEmpty(html)) return list;

        var parts = html.Split(new[] { "<div class=\"item\">" }, StringSplitOptions.None);
        // parts[0] la phan truoc card dau; moi parts[i>=1] la 1 card (den card ke tiep)
        for (int i = 1; i < parts.Length; i++)
        {
            string body = parts[i];
            // cat bot phan duoi (nav/footer) de regex khong bat nham
            int cut = body.IndexOf("<div class=\"movie-list", StringComparison.OrdinalIgnoreCase);
            if (cut > 0) body = body.Substring(0, cut);

            var lk = rxLink.Match(body);
            if (!lk.Success) continue;
            string path = lk.Groups["path"].Value;
            string id = path.Trim('/').Split('/').LastOrDefault() ?? "";
            if (string.IsNullOrEmpty(id)) continue;

            var tm = rxTitle.Match(body);
            string title = tm.Success ? Clean(tm.Groups["t"].Value) : "";
            if (string.IsNullOrEmpty(title))
            {
                var st = rxStrong.Match(body);
                if (st.Success) title = Clean(st.Groups["s"].Value);
            }
            if (string.IsNullOrEmpty(title)) continue;

            var cm = rxCover.Match(body);
            string cover = cm.Success ? cm.Groups["src"].Value : "";

            var dm = rxDate.Match(body);
            string date = dm.Success ? Clean(dm.Groups["d"].Value) : "";

            var tags = new List<string>();
            foreach (Match tg in rxTagSpan.Matches(body))
            {
                string tv = Clean(tg.Groups["t"].Value);
                if (string.IsNullOrEmpty(tv)) continue;
                // bỏ tag rác của giao diện
                if (tv.StartsWith("1st ", StringComparison.OrdinalIgnoreCase)) continue;
                if (tv == "Today") continue;
                // rút gọn cho vừa poster
                tv = tv switch
                {
                    "Playable CN" => "CN",
                    "Playable" => "HD",
                    "CnSub DL" => "CnSub",
                    _ => tv
                };
                if (!tags.Contains(tv)) tags.Add(tv);
            }

            list.Add(new Card { id = id, path = path, title = title, cover = cover, date = date, tags = tags });
        }
        return list;
    }

    public static List<PlaylistItem> Playlist(string route, List<Card> cards)
    {
        var list = new List<PlaylistItem>(cards?.Count ?? 0);
        if (cards == null) return list;
        foreach (var c in cards)
        {
            string badge = (c.tags != null && c.tags.Count > 0)
                ? "[" + string.Join("] [", c.tags) + "] "
                : "";

            list.Add(new PlaylistItem
            {
                name = badge + c.title,
                video = $"{route}?uri={HttpUtility.UrlEncode(c.path)}",
                picture = c.cover,
                bookmark = new Bookmark
                {
                    site = "javdb",
                    href = c.path,
                    image = c.cover
                },
                time = c.date,
                json = true
            });
        }
        return list;
    }

    // ─────────────────── detail: magnet ───────────────────

    static readonly Regex rxMagnet = new Regex(
        "href=\"(?<m>magnet:\\?xt=urn:btih:[^\"&]+[^\"]*)\"",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    public static string StreamUrl(string html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        var m = rxMagnet.Match(html);
        if (!m.Success) return null;
        return HttpUtility.HtmlDecode(m.Groups["m"].Value).Replace("&amp;", "&");
    }

    public static List<string> AllMagnets(string html)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(html)) return list;
        foreach (Match m in rxMagnet.Matches(html))
        {
            string mag = HttpUtility.HtmlDecode(m.Groups["m"].Value).Replace("&amp;", "&");
            if (!list.Contains(mag)) list.Add(mag);
        }
        return list;
    }

    // ─────────────────── mã phim (ID) từ trang detail ───────────────────

    static readonly Regex rxCodeCopy = new Regex(
        "title=\"Copy ID\"[^>]*data-clipboard-text=\"(?<c>[^\"]+)\"",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxCodeId = new Regex(
        "<strong>ID:</strong>\\s*&nbsp;\\s*<span class=\"value\">(?<c>.*?)</span>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxCodeH2 = new Regex(
        "<h2 class=\"title is-4\">\\s*<strong>(?<c>[^<]+)</strong>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    public static string MovieCode(string html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        var m = rxCodeCopy.Match(html);
        if (!m.Success) m = rxCodeId.Match(html);
        if (!m.Success) m = rxCodeH2.Match(html);
        if (!m.Success) return null;
        string c = Clean(m.Groups["c"].Value);
        return string.IsNullOrEmpty(c) ? null : c;
    }

    // ─────────────────── Sukebei: tìm magnet theo mã phim ───────────────────

    // Biến thể để chịu được mọi cách viết mã JAV trong tên torrent:
    // SSIS-960 / SSIS960 / SSIS 960 / SSIS_960 ; FC2-PPV-1234 / FC2PPV1234 ...
    public static List<string> CodeVariants(string code)
    {
        var list = new List<string>();
        string c = (code ?? "").Trim();
        if (c.Length < 4) return list;

        void add(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length >= 4 && !list.Contains(s)) list.Add(s);
        }

        add(c);                                            // SSIS-960
        add(Regex.Replace(c, "[-_]", " "));                // SSIS 960
        add(c.Replace("-", "").Replace("_", "").Replace(" ", "")); // SSIS960
        add(c.Replace("-", "_"));                          // SSIS_960
        return list;
    }

    // Regex khớp mã trong tên torrent: cho phép '-' '_' ' ' '.' thay nhau,
    // không cho dính số phía sau (SSIS-960 KHÔNG khớp SSIS-9600).
    static string CodeRegex(string code)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char ch in code.Trim().ToUpperInvariant())
        {
            if (ch == '-' || ch == '_' || ch == ' ' || ch == '.') sb.Append("[-_ .]?");
            else sb.Append(Regex.Escape(ch.ToString()));
        }
        return "(?<![A-Z0-9])" + sb + "(?![0-9])";
    }

    static readonly Regex rxRow = new Regex(
        "<tr class=\"(?:default|success|danger)\">(?<r>.*?)</tr>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxRowTitle = new Regex(
        "<a href=\"/view/\\d+\" title=\"(?<t>[^\"]*)\"",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxRowMagnet = new Regex(
        "href=\"(?<m>magnet:\\?xt=urn:btih:[^\"]+)\"",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    static readonly Regex rxRowSeed = new Regex(
        "<td class=\"text-center\">(?<n>\\d+)</td>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    // Chọn torrent nhiều seeder nhất trong trang search (seed cao = phát nhanh).
    public static string PickBestMagnet(string html, string code)
    {
        if (string.IsNullOrEmpty(html) || string.IsNullOrEmpty(code)) return null;
        Regex match;
        try { match = new Regex(CodeRegex(code), RegexOptions.IgnoreCase); }
        catch { return null; }

        string best = null;
        int bestSeed = -1;

        foreach (Match row in rxRow.Matches(html))
        {
            string b = row.Groups["r"].Value;

            var tm = rxRowTitle.Match(b);
            string title = tm.Success ? HttpUtility.HtmlDecode(tm.Groups["t"].Value) : "";
            if (!match.IsMatch(title)) continue;

            var mm = rxRowMagnet.Match(b);
            if (!mm.Success) continue;

            int seed = 0;
            var sm = rxRowSeed.Match(b);
            if (sm.Success) int.TryParse(sm.Groups["n"].Value, out seed);

            if (seed > bestSeed)
            {
                bestSeed = seed;
                best = HttpUtility.HtmlDecode(mm.Groups["m"].Value).Replace("&amp;", "&");
            }
        }
        return best;
    }

    public static async Task<string> SukebeiMagnetAsync(string code, int httpversion = 1)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;

        foreach (string term in CodeVariants(code))
        {
            string url = SukebeiHost + "/?f=0&c=0_0&q=" + HttpUtility.UrlEncode(term) + "&s=seeders&o=desc";
            string html = await GetHtmlAsync(url, SukebeiHost + "/", timeoutSeconds: 15, httpversion: httpversion);
            if (string.IsNullOrEmpty(html)) continue;

            string mag = PickBestMagnet(html, code);
            if (!string.IsNullOrEmpty(mag)) return mag;
        }
        return null;
    }

    // ─────────────────── detail: chips (diễn viên / hãng / series / mã) ───────────────────

    static readonly Regex rxChip = new Regex(
        "<a\\s+href=\"/(?<kind>actors|makers|series|video_codes|directors|tags)/(?<id>[^\"?]+)[^\"]*\"[^>]*>(?<name>[^<]{1,80})</a>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    public static List<(string kind, string path, string name)> Chips(string html)
    {
        var list = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html)) return list;
        foreach (Match m in rxChip.Matches(html))
        {
            string kind = m.Groups["kind"].Value.ToLowerInvariant();
            string id = m.Groups["id"].Value.Trim();
            string name = Clean(m.Groups["name"].Value);
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) continue;
            string path = kind + "/" + id;
            if (!list.Any(x => x.Item2 == path))
                list.Add((kind, path, name));
        }
        return list;
    }

    // ─────────────────── menu / sort ───────────────────

    public static string ClampSort(string sort)
    {
        return sort switch
        {
            "date" => "date",
            _ => "relevance"
        };
    }

    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        var head = new List<MenuItem>();
        string cur = ClampSort(sort);
        head.Add(new MenuItem { title = $"Sắp xếp: {(cur == "date" ? "Mới nhất" : "Liên quan")}" });
        head.Add(new MenuItem { title = "Mới nhất", playlist_url = $"{host}/javdb?sort=date" });
        head.Add(new MenuItem { title = "Liên quan", playlist_url = $"{host}/javdb?sort=relevance" });
        return head;
    }

    public static List<MenuItem> Menu(string host)
    {
        return new List<MenuItem>
        {
            new MenuItem { title = "Mới nhất", playlist_url = $"{host}/javdb" },
            new MenuItem { title = "Mới ra mắt", playlist_url = $"{host}/javdb?sort=date" }
        };
    }
}
