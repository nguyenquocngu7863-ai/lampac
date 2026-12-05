using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Sexxxxhub;

public static class SexxxxhubTo
{
    // KVS tube (theme sexxxxhub), HTML server-side.
    // Trang 1 = friendly URL; trang >1 cua category/search = AJAX block (khong co URL /2/).
    // Stream: detail video_url -> 302 sang vcdn.coozeporn.com => bat streamproxy.
    public const string SiteHost = "https://sexxxxhub.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly (string slug, string label)[] Sorts =
    {
        ("latest-updates", "Mới nhất"),
        ("top-rated", "Hay nhất"),
        ("most-popular", "Phổ biến")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        foreach (var x in Sorts)
        {
            if (x.slug == sort)
                return sort == "latest-updates" ? "" : sort;
        }
        return "";
    }

    public static string SortLabel(string sort)
    {
        string s = ClampSort(sort);
        if (string.IsNullOrEmpty(s))
            return "Mới nhất";
        foreach (var x in Sorts)
        {
            if (x.slug == s)
                return x.label;
        }
        return "Mới nhất";
    }

    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$"))
            return null;
        switch (c)
        {
            case "video":
            case "videos":
            case "search":
            case "categories":
            case "tags":
            case "get_file":
            case "contents":
            case "latest-updates":
            case "top-rated":
            case "most-popular":
            case "login":
            case "signup":
                return null;
        }
        return c;
    }

    public static string Uri(string host, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
        {
            if (pg == 1)
                return $"{host}/categories/{c}/1/";
            return $"{host}/categories/{c}/?mode=async&function=get_block&block_id=list_videos_common_videos_list&sort_by=post_date&from={pg}";
        }

        string s = ClampSort(sort);
        return string.IsNullOrEmpty(s) ? $"{host}/latest-updates/{pg}/" : $"{host}/{s}/{pg}/";
    }

    public static string SearchUrl(string host, string search, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;
        string q = HttpUtility.UrlEncode((search ?? "").Trim()).Replace("+", "%20");
        if (pg == 1)
            return $"{host}/search/{q}/";
        return $"{host}/search/?mode=async&function=get_block&block_id=list_videos_videos_list_search_result&q={q}&from_videos={pg}";
    }

    // ===== danh sach video =====
    // <div class="item th">
    //   <a class="card" href="https://sexxxxhub.com/video/<slug>/" title="TEN">
    //     <div class="media">
    //       <img ... data-webp="..." data-preview="...">
    //       <div class="sticky">20:52</div>
    //     </div>
    //     <div class="card-title">TEN</div>
    const string CardSplit = "class=\"item th\"";

    static readonly Regex VideoPath = new Regex("^/video/[a-z0-9\\-]+/$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();
        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a[^>]+href=\"([^\"]*?/video/[^\"]+)\"");
            if (string.IsNullOrWhiteSpace(href))
                continue;

            string abs = HttpUtility.HtmlDecode(href.Trim());
            string path = abs;
            if (abs.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!System.Uri.TryCreate(abs, UriKind.Absolute, out var u))
                    continue;
                path = u.AbsolutePath;
            }
            if (!VideoPath.IsMatch(path) || !seen.Add(path))
                continue;

            string title = card.Match("<div class=\"card-title\">(.*?)</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<a[^>]+title=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", " ").Trim();
            title = HttpUtility.HtmlDecode(title);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("data-webp=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("data-original=\"([^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;
            else if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            string dur = card.Match("<div class=\"sticky\">([^<]{1,20}?)</div>", trim: true);

            var item = new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "sexxxxhub",
                    href = SiteHost + path,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    public static int Pages(ReadOnlySpan<char> html, string c, string search, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        string pat;

        if (!string.IsNullOrWhiteSpace(search))
            pat = "from_videos(?:\\+from_albums)?:(\\d+)";
        else if (!string.IsNullOrEmpty(ClampC(c)))
            pat = "data-parameters=\"sort_by:post_date;from:(\\d+)\"";
        else
            pat = "/(?:latest-updates|top-rated|most-popular)/(\\d+)/";

        int best = pg;
        foreach (Match m in Regex.Matches(t, pat, RegexOptions.IgnoreCase))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > best)
                best = n;
        }
        return best;
    }

    // ===== detail / stream =====
    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        uri = uri.Trim();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var u))
                return null;
            if (!u.Host.Equals("sexxxxhub.com", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".sexxxxhub.com", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^(/video/[a-z0-9\\-]+/)$", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    // video_url: 'https://.../16289.mp4/?v-acctoken=...'  (302 -> vcdn.coozeporn.com)
    // video_alt_url: neu co -> them chat luong cao hon
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        void add(string urlKey, string textKey, string fallbackQ)
        {
            var mu = Regex.Match(html, urlKey + ":[\\t ]+'([^']+)'");
            if (!mu.Success)
                return;
            string url = Normalize(mu.Groups[1].Value);
            if (string.IsNullOrEmpty(url))
                return;
            var mt = Regex.Match(html, textKey + ":[\\t ]+'([^']*)'");
            string q = mt.Success && !string.IsNullOrWhiteSpace(mt.Groups[1].Value) ? mt.Groups[1].Value.Trim() : fallbackQ;
            if (string.IsNullOrWhiteSpace(q))
                q = "auto";
            qualitys[q] = url;
        }

        add("video_alt_url", "video_alt_url_text", "720p");
        add("video_url", "video_url_text", null);

        if (!qualitys.ContainsKey("auto") && qualitys.Count > 0)
            qualitys["auto"] = qualitys.ContainsKey("720p") ? qualitys["720p"]
                             : qualitys.ContainsKey("480p") ? qualitys["480p"]
                             : FirstValue(qualitys);

        return qualitys;
    }

    static string FirstValue(Dictionary<string, string> q)
    {
        foreach (var x in q)
            return x.Value;
        return null;
    }

    static string Normalize(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        url = HttpUtility.HtmlDecode(url.Trim()).Replace("&amp;", "&").Replace("\\/", "/");
        if (url.StartsWith("//", StringComparison.Ordinal))
            url = "https:" + url;
        if (url.StartsWith("/", StringComparison.Ordinal))
            url = SiteHost + url;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        return url;
    }

    const string RelatedSplit = "list_videos_related_videos";

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html) && html.IndexOf(RelatedSplit, StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf(RelatedSplit, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // The loai tren detail = link /categories/<slug>/  (dynamic, khong can menu tinh).
    public static List<string> Categories(string html)
    {
        var res = new List<string>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "href=\"(?:https?://sexxxxhub\\.com)?/categories/([a-z0-9\\-]+)/?\"", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            if (ClampC(slug) != null && seen.Add(slug))
                res.Add(slug);
        }
        return res;
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/sexxxxhub";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search) || !string.IsNullOrEmpty(ClampC(c)))
            return res;

        var sub = new List<MenuItem>(Sorts.Length);
        foreach (var x in Sorts)
        {
            string q = x.slug == "latest-updates" ? "" : "?sort=" + HttpUtility.UrlEncode(x.slug);
            sub.Add(new MenuItem(x.label, root + q));
        }
        res.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort),
            playlist_url = "submenu",
            submenu = sub
        });

        return res;
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Mang thai", "pregnant"),
        ("Giày cao gót", "high-heels"),
        ("Âm vật lớn", "big-clit"),
        ("Trên xe", "car"),
        ("Footjob", "footjob"),
        ("Femdom", "femdom"),
        ("Nhìn trộm", "voyeur"),
        ("Bukkake", "bukkake"),
        ("Fetish bàn chân", "foot-fetish"),
        ("Cổ điển", "vintage"),
        ("Người Ukraine", "ukrainian"),
        ("Ngực chảy xệ", "saggy-tits"),
        ("Âm vật", "clit"),
        ("Mảnh mai", "skinny"),
        ("Thái Lan", "thai"),
        ("Quyến rũ", "seduce"),
        ("Tiệc tùng", "party"),
        ("Colombia", "colombian"),
        ("Châu Phi", "african"),
        ("Sinh viên", "college"),
        ("Mát-xa", "massage"),
        ("Quần tất", "pantyhose"),
        ("Cận cảnh", "close-up"),
        ("Người lạ", "stranger"),
        ("Cô giáo", "teacher"),
        ("Đồ chơi người lớn", "sex-toy"),
        ("Phụ nữ lớn tuổi", "cougar"),
        ("Mỹ", "american"),
        ("Rên rỉ", "moaning"),
        ("Đổi bạn tình", "swingers")
    };

    static string CatTitle(string slug)
    {
        foreach (var x in CatsFallback)
        {
            if (x.slug == slug)
                return x.name;
        }
        return Regex.Replace((slug ?? "").Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    public static List<MenuItem> Menu(string host)
    {
        host = host.TrimEnd('/');
        string root = host + "/sexxxxhub";

        var sub = new List<MenuItem>(CatsFallback.Length);
        foreach (var x in CatsFallback)
            sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));

        return new List<MenuItem>(1)
        {
            new MenuItem() { title = "Thể loại", playlist_url = "submenu", submenu = sub }
        };
    }

    // ===== popup long-press =====
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = Categories(html);
        if (cats.Count > 0)
        {
            var items = new List<PopupItem>(cats.Count);
            foreach (var slug in cats)
            {
                items.Add(new PopupItem
                {
                    title = CatTitle(slug),
                    url = host + "/sexxxxhub?c=" + HttpUtility.UrlEncode(slug)
                });
            }
            groups.Add(new PopupGroup { title = "Thể loại", items = items });
        }

        if (!string.IsNullOrEmpty(uri) && HasRelated(html))
        {
            groups.Add(new PopupGroup
            {
                title = "Liên quan",
                items = new List<PopupItem>
                {
                    new PopupItem
                    {
                        title = "Video liên quan",
                        plain = true,
                        url = host + "/sexxxxhub?rel=" + HttpUtility.UrlEncode(uri)
                    }
                }
            });
        }

        return groups.Count > 0 ? new PopupResult { groups = groups } : null;
    }

    public class PopupResult
    {
        public object[] items { get; set; } = new object[0];
        public List<PopupGroup> groups { get; set; }
    }

    public class PopupGroup
    {
        public string title { get; set; }
        public List<PopupItem> items { get; set; }
    }

    public class PopupItem
    {
        public string title { get; set; }
        public string url { get; set; }
        public bool plain { get; set; }
        public bool play { get; set; }
    }
}
