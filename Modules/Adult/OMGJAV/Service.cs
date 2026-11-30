using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace OMGJAV;

public static class OmgjavTo
{
    public static string SiteHost = "https://omgjav.com";
    public const string ChromeUA = "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Mobile Safari/537.36";

    // Gioi han so trang: site phan trang bang cursor, moi trang phai fetch tuan tu
    // tu trang 1 -> pg-1 (khong co tham so page). Cap 30 de khong ban 500 request.
    public const int MaxPage = 30;

    static readonly Regex cardSplit = new(@"<pwx-video-card", RegexOptions.Compiled);
    static readonly Regex rxCursor = new(@"data-cursor=""(\d+),([^""]+)""", RegexOptions.Compiled);
    static readonly Regex rxCode = new(@"href=""/v/([^""/]+)""", RegexOptions.Compiled);
    static readonly Regex rxImg = new(@"<img src=""([^""]+)""", RegexOptions.Compiled);
    static readonly Regex rxAlt = new(@"<img[^>]*alt=""([^""]*)""", RegexOptions.Compiled);
    static readonly Regex rxTime = new(@">(\d{1,2}:\d{2}(?::\d{2})?)</div>", RegexOptions.Compiled);
    static readonly Regex rxEndpoint = new(@"data-endpoint=""([^""]+)""", RegexOptions.Compiled);
    static readonly Regex rxTotal = new(@"([\d,\.]+)\s+results", RegexOptions.Compiled);
    static readonly Regex rxM3u8 = new(@"""src"":""(https?:\/\/[^""]+?\.m3u8[^""]*)""", RegexOptions.Compiled);
    static readonly Regex rxContentUrl = new(@"""contentUrl"":""(https?:\/\/[^""]+\.m3u8[^""]*)""", RegexOptions.Compiled);

    static string Clean(string s) => string.IsNullOrEmpty(s) ? "" : System.Net.WebUtility.HtmlDecode(s).Trim();

    // ========== Listing ==========
    public sealed class Card
    {
        public string code;
        public string title;
        public string poster;
        public string time;
        public string cursor;
    }

    public static List<Card> ParseCards(string html)
    {
        var res = new List<Card>();
        if (string.IsNullOrEmpty(html)) return res;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in cardSplit.Split(html))
        {
            int end = raw.IndexOf("</pwx-video-card>", StringComparison.Ordinal);
            string chunk = end > 0 ? raw.Substring(0, end) : raw;
            var mc = rxCode.Match(chunk);
            if (!mc.Success) continue;
            string code = mc.Groups[1].Value.Trim();
            if (code.Length == 0 || !seen.Add(code)) continue;
            var mi = rxImg.Match(chunk);
            var ma = rxAlt.Match(chunk);
            var mt = rxTime.Match(chunk);
            var mcur = rxCursor.Match(chunk);
            res.Add(new Card()
            {
                code = code,
                title = Clean(ma.Success ? ma.Groups[1].Value : code),
                poster = mi.Success ? mi.Groups[1].Value : null,
                time = mt.Success ? mt.Groups[1].Value : null,
                cursor = mcur.Success ? mcur.Groups[1].Value + "," + mcur.Groups[2].Value : null
            });
        }
        return res;
    }

    public static List<PlaylistItem> Playlist(string route, List<Card> cards)
    {
        var list = new List<PlaylistItem>();
        if (cards == null) return list;
        foreach (var c in cards)
        {
            list.Add(new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode("/v/" + c.code),
                name = string.IsNullOrEmpty(c.title) ? c.code : c.title,
                picture = c.poster,
                time = c.time,
                json = true,
                bookmark = new Bookmark() { site = "omgjav", href = SiteHost + "/v/" + c.code, image = c.poster }
            });
        }
        return list;
    }

    public static string Endpoint(string html)
    {
        var m = rxEndpoint.Match(html ?? "");
        return m.Success ? Clean(m.Groups[1].Value) : null;
    }

    public static int Total(string html)
    {
        var m = rxTotal.Match(html ?? "");
        if (!m.Success) return 0;
        string digits = new string(m.Groups[1].Value.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out int n) ? n : 0;
    }

    public static string LastCursor(string html)
    {
        string last = null;
        foreach (Match m in rxCursor.Matches(html ?? ""))
            last = m.Groups[1].Value + "," + m.Groups[2].Value;
        return last;
    }

    public static string PageUrl(string search, string c)
    {
        string cat = (c ?? "").Trim().Trim('/');
        if (!string.IsNullOrWhiteSpace(search))
            return SiteHost + "/search?query=" + System.Uri.EscapeDataString(search.Trim());
        if (cat.StartsWith("cat:", StringComparison.OrdinalIgnoreCase))
            return SiteHost + "/categories/" + cat.Substring(4).Trim('/');
        if (cat.StartsWith("act:", StringComparison.OrdinalIgnoreCase))
            return SiteHost + "/actresses/" + cat.Substring(4).Trim('/');
        if (cat.StartsWith("std:", StringComparison.OrdinalIgnoreCase))
            return SiteHost + "/studios/" + cat.Substring(4).Trim('/');
        if (cat.Equals("newest", StringComparison.OrdinalIgnoreCase))
            return SiteHost + "/search/newest";
        return SiteHost + "/search/hottest";
    }

    // partial: /search/.../partial?cursor=<ts>&code=<code>
    public static string PartialUrl(string endpoint, string cursor)
    {
        if (string.IsNullOrEmpty(endpoint) || string.IsNullOrEmpty(cursor)) return null;
        int comma = cursor.IndexOf(',');
        if (comma <= 0) return null;
        string ts = cursor.Substring(0, comma);
        string code = cursor.Substring(comma + 1);
        string sep = endpoint.Contains('?') ? "&" : "?";
        return SiteHost + endpoint + sep + "cursor=" + System.Uri.EscapeDataString(ts)
            + "&code=" + System.Uri.EscapeDataString(code);
    }

    // ========== Detail ==========
    public static string StreamUrl(string html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        var md = Regex.Match(html, @"data-media=""([^""]+)""", RegexOptions.Compiled);
        if (md.Success)
        {
            string media = Clean(md.Groups[1].Value);
            var m = rxM3u8.Match(media);
            if (m.Success) return m.Groups[1].Value.Replace("\\/", "/");
        }
        var mc = rxContentUrl.Match(html);
        return mc.Success ? mc.Groups[1].Value : null;
    }

    // chip popup: the loai / dien vien / hang (chi lay link co slug, tranh menu nav)
    public static List<(string kind, string path, string name)> Chips(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html)) return res;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string kind, Match m)
        {
            string slug = m.Groups[1].Value.Trim().Trim('/');
            string name = Clean(m.Groups[2].Value);
            if (slug.Length == 0 || name.Length == 0) return;
            if (!seen.Add(kind + ":" + slug)) return;
            res.Add((kind, slug, name));
        }
        foreach (Match m in Regex.Matches(html, @"href=""/categories/([^""]+)""[^>]*>([^<]+)</a>"))
            Add("category", m);
        foreach (Match m in Regex.Matches(html, @"href=""/actresses/([^""]+)""[^>]*>([^<]+)</a>"))
            Add("actor", m);
        foreach (Match m in Regex.Matches(html, @"href=""/studios/((?:label|maker)/[^""]+)""[^>]*>([^<]+)</a>"))
            Add("studio", m);
        return res;
    }

    // ========== Taxonomy cho menu ==========
    public static List<(string slug, string name)> Links(string html, string prefix)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html)) return res;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string pat = @"<a href=""" + Regex.Escape(prefix) + @"([^""]+)""([^>]*)>([\s\S]*?)</a>";
        foreach (Match m in Regex.Matches(html, pat))
        {
            string slug = m.Groups[1].Value.Trim().Trim('/');
            if (slug.Length == 0) continue;
            // ten nam trong title="..." (the a chua div con), fallback text truc tiep
            var mt = Regex.Match(m.Groups[2].Value, @"title=""([^""]*)""");
            string name = mt.Success ? Clean(mt.Groups[1].Value) : Clean(Regex.Replace(m.Groups[3].Value, "<[^>]+>", ""));
            if (name.Length == 0 || name.Length > 80) continue;
            if (!seen.Add(slug)) continue;
            res.Add((slug, name));
        }
        return res;
    }

    // /studios: nhom maker/label/director + tung hang
    public static Dictionary<string, List<(string slug, string name)>> StudioGroups(string html)
    {
        var res = new Dictionary<string, List<(string, string)>>(StringComparer.OrdinalIgnoreCase);
        foreach (string g in new[] { "maker", "label", "director" })
        {
            var items = Links(html, "/studios/" + g + "/")
                .Where(x => !x.slug.Equals(g, StringComparison.OrdinalIgnoreCase))
                .Select(x => (x.slug, x.name)).ToList();
            if (items.Count > 0) res[g] = items;
        }
        return res;
    }

    // ========== Menu ==========
    public static List<MenuItem> MenuHead(string host, string search)
    {
        host = host.TrimEnd('/');
        return new List<MenuItem>(1)
        {
            new MenuItem(){ title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/omgjav" }
        };
    }

    static string CatUrl(string host, string key) => host + "/omgjav?c=" + HttpUtility.UrlEncode(key);

    public static List<MenuItem> Menu(string host, List<(string slug, string name)> cats,
        List<(string slug, string name)> actresses,
        Dictionary<string, List<(string slug, string name)>> studios)
    {
        host = host.TrimEnd('/');
        var root = new List<MenuItem>(4)
        {
            new MenuItem(){ title = "Danh sách", playlist_url = "submenu", submenu = new List<MenuItem>(){
                new("Mới nhất", CatUrl(host, "newest")),
                new("Phổ biến", host + "/omgjav"),
            }}
        };
        if (cats != null && cats.Count > 0)
            root.Add(new MenuItem()
            {
                title = "Thể loại",
                playlist_url = "submenu",
                submenu = cats.Select(x => new MenuItem(x.name, CatUrl(host, "cat:" + x.slug))).ToList()
            });
        if (actresses != null && actresses.Count > 0)
        {
            var all = actresses.Select(x => (name: x.name, path: "act:" + x.slug)).ToList();
            if (all.Count > 300) root.AddRange(DirBuckets(host, "Diễn viên", all));
            else root.Add(new MenuItem() { title = "Diễn viên", playlist_url = "submenu",
                submenu = all.Select(x => new MenuItem(x.name, CatUrl(host, x.path))).ToList() });
        }
        if (studios != null && studios.Count > 0)
        {
            var groups = new List<MenuItem>();
            foreach (var g in new[] { ("maker", "Hãng sản xuất"), ("label", "Nhãn"), ("director", "Đạo diễn") })
            {
                if (!studios.TryGetValue(g.Item1, out var items) || items.Count == 0) continue;
                var all = items.Select(x => (name: x.name, path: "std:" + g.Item1 + "/" + x.slug)).ToList();
                if (all.Count > 300)
                    groups.AddRange(DirBuckets(host, g.Item2, all));
                else
                    groups.Add(new MenuItem() { title = g.Item2 + " (" + all.Count + ")", playlist_url = "submenu",
                        submenu = all.Select(x => new MenuItem(x.name, CatUrl(host, x.path))).ToList() });
            }
            if (groups.Count > 0)
                root.Add(new MenuItem() { title = "Hãng phim", playlist_url = "submenu", submenu = groups });
        }
        return root;
    }

    public const int MaxPerBucket = 300;
    public static List<MenuItem> DirBuckets(string host, string title,
        IReadOnlyList<(string name, string path)> all, int maxPer = MaxPerBucket)
    {
        var res = new List<MenuItem>();
        if (all == null || all.Count == 0) return res;
        var groups = new Dictionary<char, List<(string name, string path)>>();
        foreach (var it in all)
        {
            if (string.IsNullOrWhiteSpace(it.name)) continue;
            char c = char.ToUpperInvariant(it.name.Trim()[0]);
            if (c < 'A' || c > 'Z') c = '#';
            if (!groups.TryGetValue(c, out var lst)) { lst = new List<(string, string)>(); groups[c] = lst; }
            lst.Add(it);
        }
        var keys = groups.Keys.OrderBy(x => x == '#' ? -1 : 1000 + x).ToList();
        var flat = new List<(char key, string name, string path)>();
        foreach (var k in keys) foreach (var it in groups[k]) flat.Add((k, it.name, it.path));

        var from = new List<char>();
        var to = new List<char>();
        var subs = new List<List<MenuItem>>();
        for (int i = 0; i < flat.Count; i += maxPer)
        {
            int n = Math.Min(maxPer, flat.Count - i);
            from.Add(flat[i].key);
            to.Add(flat[i + n - 1].key);
            subs.Add(flat.Skip(i).Take(n).Select(x => new MenuItem(x.name, CatUrl(host, x.path))).ToList());
        }
        for (int k = 0; k < from.Count; k++)
        {
            string name = title + " " + from[k] + (to[k] == from[k] ? "" : "–" + to[k]);
            if (to[k] == from[k])
            {
                int parts = from.Count(c => c == from[k]);
                if (parts > 1)
                {
                    int nth = 1;
                    for (int q = 0; q < k; q++) if (from[q] == from[k]) nth++;
                    name += $" ({nth}/{parts})";
                }
            }
            res.Add(new MenuItem(name, "submenu") { submenu = subs[k] });
        }
        return res;
    }

    // ========== Fetch ==========
    public static async Task<string> GetHtmlAsync(string url, string referer, int timeoutSeconds = 20,
        System.Net.WebProxy proxy = null, int httpversion = 1)
    {
        var headers = HeadersModel.Init(
            ("User-Agent", ChromeUA),
            ("Referer", referer ?? SiteHost + "/"),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"));
        string html = null;
        try { html = await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, httpversion: httpversion); } catch { }
        if (!string.IsNullOrEmpty(html) && html.Length > 200) return html;
        try { html = await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, proxy: proxy, httpversion: httpversion); } catch { return null; }
        return string.IsNullOrEmpty(html) ? null : html;
    }

    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri)) return null;
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return uri;
        return SiteHost + (uri.StartsWith("/") ? uri : "/v/" + uri.Trim('/'));
    }

    public static bool IsSiteUri(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return false;
        if (!uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            string h = new Uri(uri).Host;
            return h.Equals("omgjav.com", StringComparison.OrdinalIgnoreCase)
                || h.EndsWith(".omgjav.com", StringComparison.OrdinalIgnoreCase);
        }
        catch { }
        return false;
    }
}
