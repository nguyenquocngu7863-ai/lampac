using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Uporno;

public static class UpornoTo
{
    // KVS tube (uporno.xxx), HTML server-side.
    // Card href = link doi huong /te3/o.php?l=video&u=<url that>&pqr=... => phai boc `u=`.
    // Search trang >1 = AJAX block; home/cat/sort van co friendly URL.
    // Stream: detail video_url -> 302 sang stor4.uporno.xxx/remote_control.php => streamproxy.
    public const string SiteHost = "https://www.uporno.xxx";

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
            case "get_file":
            case "contents":
            case "latest-updates":
            case "top-rated":
            case "most-popular":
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
            return $"{host}/categories/{c}/{pg}/";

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
    // <div class="thumb thumb_rel item">
    //   <a href="/te3/o.php?l=video&u=https://www.uporno.xxx/video/37816/<slug>/?pqr=..."
    //      title="TEN">
    //     <img data-original="..." data-preview="...">
    //     <div class="item-bottom"><div class="time">11:00</div></div>
    //   <div class="title">TEN</div>
    const string CardSplit = "class=\"thumb thumb_rel item\"";

    static readonly Regex VideoPath = new Regex("^(/video/\\d+/[a-z0-9\\-]+/)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static string RealPath(string href)
    {
        if (string.IsNullOrWhiteSpace(href))
            return null;
        string h = HttpUtility.HtmlDecode(href.Trim()).Replace("&amp;", "&");
        string path = h;
        if (h.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (System.Uri.TryCreate(h, UriKind.Absolute, out var u))
                path = u.AbsolutePath;
        }
        else if (h.StartsWith("/video/", StringComparison.OrdinalIgnoreCase))
        {
            return VideoPath.IsMatch(path) ? path : null;
        }
        else
        {
            var mu = Regex.Match(h, "u=(https?://[^\"'\\s]+)", RegexOptions.IgnoreCase);
            if (!mu.Success)
                return null;
            string real = mu.Groups[1].Value;
            var mp = Regex.Match(real, "(/video/\\d+/[a-z0-9\\-]+/)", RegexOptions.IgnoreCase);
            return mp.Success ? mp.Groups[1].Value : null;
        }
        return VideoPath.IsMatch(path) ? path : null;
    }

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
            string href = card.Match("<a[^>]+href=\"([^\"]+)\"");
            string path = RealPath(href);
            if (path == null || !seen.Add(path))
                continue;

            string title = card.Match("<div class=\"title\">(.*?)</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<a[^>]+title=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", " ").Trim();
            title = HttpUtility.HtmlDecode(title);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("data-original=\"([^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;
            else if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            string dur = card.Match("<div class=\"time\">([^<]{1,20}?)</div>", trim: true);

            var item = new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "uporno",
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

    // Pagination cua site chi hien cac trang gan (href="#more" + data-parameters from:N),
    // khong co last page => bao pg+1 khi trang con item.
    public static int Pages(List<PlaylistItem> playlists, int pg)
        => playlists != null && playlists.Count > 0 ? pg + 1 : pg;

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
            if (!u.Host.Equals("uporno.xxx", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".uporno.xxx", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^(/video/\\d+/[a-z0-9\\-]+/)$", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    // video_url: 'https://.../get_file/1/.../37816.mp4/?v-acctoken=...' (302 -> stor4.uporno.xxx)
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
            qualitys["auto"] = qualitys.ContainsKey("720p") ? qualitys["720p"] : FirstValue(qualitys);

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

    const string RelatedSplit = "list_videos_related_videos_items";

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

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/uporno";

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
        ("Hậu môn", "anal"),
        ("Nghiệp dư", "amateur"),
        ("Ngực lớn", "big-tits"),
        ("Mông lớn", "big-ass"),
        ("Khẩu giao", "blowjob"),
        ("Tóc nâu", "brunette"),
        ("Xuất tinh trong", "creampie"),
        ("Tư thế từ phía sau", "doggystyle"),
        ("Quan hệ mạnh", "hardcore"),
        ("Quay tại nhà", "homemade"),
        ("Mỹ Latinh", "latina"),
        ("Trưởng thành", "mature"),
        ("MILF", "milf"),
        ("Tuổi teen", "teen"),
        ("Ba người", "threesome")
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
        string root = host + "/uporno";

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

        var items = new List<PopupItem>(CatsFallback.Length);
        foreach (var x in CatsFallback)
        {
            items.Add(new PopupItem
            {
                title = x.name,
                url = host + "/uporno?c=" + HttpUtility.UrlEncode(x.slug)
            });
        }
        groups.Add(new PopupGroup { title = "Thể loại", items = items });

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
                        url = host + "/uporno?rel=" + HttpUtility.UrlEncode(uri)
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
