using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace GayPornTube;

public static class GayPornTubeTo
{
    // KVS tube (EN), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (206 video/mp4).
    public const string SiteHost = "https://www.gayporntube.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    // latest: / page1 ; /page{N}.html ; sort: /<sort>/page{N}.html
    public static readonly (string slug, string label)[] Lists =
    {
        ("latest", "Mới nhất"),
        ("random", "Đang xem"),
        ("top-rated", "Đánh giá cao"),
        ("top-favorites", "Yêu thích"),
        ("most-viewed", "Xem nhiều nhất"),
        ("most-discussed", "Bình luận nhiều"),
        ("longest", "Video dài")
    };

    public static bool IsList(string list)
        => !string.IsNullOrEmpty(list) && Array.Exists(Lists, x => x.slug == list);

    public static string ClampList(string list)
        => IsList(list) ? list : "latest";

    public static string ListLabel(string list)
    {
        string l = ClampList(list);
        return Array.Find(Lists, x => x.slug == l).label;
    }

    // c = "channels/<id>/<slug>" (gayporntube dung /channels/ thay vi /categories/)
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^channels/\\d+/[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   listing:  page1 "/" ; page N "/page{N}.html"
    //   sort:     "/<sort>/page{N}.html"
    //   category: "/channels/<id>/<slug>/page{N}.html" (page1 canonical khong co page)
    //   search:   "/search/videos/<q>/" (site chi 1 trang, khong phan trang)
    public static string Uri(string host, string search, string c, int pg, string list = null)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            return $"{host}/search/videos/{q}/";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/{c}/page{pg}.html" : $"{host}/{c}/";

        string l = ClampList(list);
        if (l == "latest")
            return pg > 1 ? $"{host}/page{pg}.html" : host + "/";

        return $"{host}/{l}/page{pg}.html";
    }

    public static List<MenuItem> ListMenu(string host)
    {
        var items = new List<MenuItem>(Lists.Length);
        foreach (var x in Lists)
            items.Add(new MenuItem(x.label, host + "/gayporntube?list=" + x.slug));
        return items;
    }

    // ===== danh sach video =====
    // card: <div class="item item-col" data-video-id="ID">
    //         <a class="image..." href=".../video/<id>/<slug>/" title="TEN">
    //         <img data-src="..." data-preview="...">
    //         <div class="duration inline-duration"> 1:06 </div>
    //         <a href=".../video/..." class="title"> TEN </a>
    const string CardSplit = "<div class=\"item item-col\"";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        var cards = Rx.Split(CardSplit, html, 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a[^>]+href=\"(https?://www\\.gayporntube\\.com/video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href))
                href = card.Match("href=\"(/video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("class=\"title\">\\s*([^<]+?)\\s*</a>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-src=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                img = card.Match("<img[^>]+data-webp=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                img = card.Match("<img[^>]+src=\"([^\"]+)\"");

            string preview = card.Match("data-preview=\"([^\"]+)\"");

            // Site chi in duration, KHONG in nhan chat luong dang chu -> quality = null.
            string dur = card.Match("class=\"duration[^\"]*\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);
            if (dur != null && dur.Length == 0)
                dur = null;

            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                picture = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img),
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                quality = null,
                bookmark = new Bookmark()
                {
                    site = "gayporntube",
                    href = href,
                    image = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img)
                }
            };

            if (!string.IsNullOrEmpty(preview))
                item.preview = HttpUtility.HtmlDecode(preview);

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    public static int Pages(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return 1;

        string t = html.ToString();
        int i = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        string seg = i >= 0 ? t.Substring(i) : t;
        if (seg.Length > 12000)
            seg = seg.Substring(0, 12000);

        int max = 1;
        foreach (Match m in Regex.Matches(seg, "page(\\d+)\\.html"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max)
                max = n;
        }
        return max;
    }

    // ===== detail / stream =====
    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        uri = uri.Trim();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (!uri.StartsWith(SiteHost + "/", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = uri.Substring(SiteHost.Length);
        }
        if (!Regex.IsMatch(uri, "^/video/[^/?#]+/[^/?#]+/?"))
            return null;
        if (uri.IndexOfAny(new[] { '?', '#', ' ', '\r', '\n' }) >= 0)
            return null;
        // gayporntube: them "/" cuoi -> 404, phai giu URL KHONG slash.
        return uri.TrimEnd('/');
    }

    // <source src="https://www.gayporntube.com/get_file/6/.../2166537.mp4/?v-acctoken=..." type="video/mp4" />
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var m = Regex.Match(html,
            "<source[^>]+src=\"([^\"]+)\"[^>]+type=\"video/mp4\"",
            RegexOptions.IgnoreCase);
        if (!m.Success)
            m = Regex.Match(html, "src=\"([^\"]+\\.mp4[^\"]*)\"", RegexOptions.IgnoreCase);
        if (!m.Success)
            return qualitys;

        string url = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim());
        // KVS chen "/" sau .mp4 -> bo de ro duoi .mp4 (van 206 video/mp4).
        url = url.Replace(".mp4/?", ".mp4?");
        if (url.StartsWith("//", StringComparison.Ordinal))
            url = "https:" + url;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return qualitys;

        // Site chi co 1 source (video_url), khong in quality chu -> chi quality auto.
        qualitys["auto"] = url;
        return qualitys;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("custom_list_videos_related_videos_items", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("custom_list_videos_related_videos_items", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== taxonomy =====
    // /channels/ : <div class="item categories"> <a href=".../channels/<id>/<slug>/page1.html" title="TEN">
    public static List<(string name, string slug)> CategoryList(ReadOnlySpan<char> html)
    {
        var list = new List<(string, string)>();
        if (html.IsEmpty)
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html.ToString(),
            "<a href=\"https?://www\\.gayporntube\\.com/channels/(\\d+)/([a-z0-9\\-]+)/page1\\.html\"[^>]*title=\"([^\"]+)\"",
            RegexOptions.IgnoreCase))
        {
            string id = m.Groups[1].Value;
            string slug = m.Groups[2].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[3].Value.Trim());
            string c = "channels/" + id + "/" + slug;
            if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seen.Add(c))
                continue;
            list.Add((name, c));
        }
        return list;
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Action", "channels/4/action"),
        ("Asian", "channels/6/asian"),
        ("Big Cocks", "channels/35/big-cocks"),
        ("Bisexual", "channels/37/bisexual"),
        ("Black", "channels/8/black"),
        ("Cum Shots", "channels/9/cum-shots"),
        ("Fetish", "channels/11/fetish"),
        ("Group Sex", "channels/14/group-sex"),
        ("Interracial", "channels/15/interracial"),
        ("Latino", "channels/16/latino"),
        ("Muscle Boys", "channels/18/muscle-boys"),
        ("Oral", "channels/17/oral"),
        ("Solo", "channels/34/solo"),
        ("Twink", "channels/47/cartoons"),
        ("Vintage", "channels/33/vintage"),
        ("Voyeur", "channels/41/voyeur"),
        ("Web-Cam", "channels/19/web-cam")
    };

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string list)
    {
        host = host.TrimEnd('/');
        string root = host + "/gayporntube";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return res;

        if (!string.IsNullOrEmpty(ClampC(c)))
            return res;

        res.Add(new MenuItem()
        {
            title = "Danh sách: " + ListLabel(list),
            playlist_url = "submenu",
            submenu = ListMenu(host)
        });

        return res;
    }

    static string CatLabel(List<(string name, string slug)> categories, string c)
    {
        string cc = ClampC(c);
        if (string.IsNullOrEmpty(cc) || categories == null)
            return "Tất cả";
        foreach (var x in categories)
            if (string.Equals(x.slug, cc, StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrEmpty(x.name) ? x.slug : x.name;
        return "Tất cả";
    }

    public static List<MenuItem> Menu(
        string host,
        List<(string name, string slug)> categories,
        string c = null)
    {
        host = host.TrimEnd('/');

        var menu = new List<MenuItem>(8);
        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, host + "/gayporntube?c=" + HttpUtility.UrlEncode(x.slug)));
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + CatLabel(categories, c),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return menu;
    }


    // ===== popup long-press =====
    // Detail in Tags (link search) -> nhom "Thẻ"; khong in model/category -> chi The + Lien quan.
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var tags = new List<PopupItem>();
        var seenT = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ti = html.IndexOf("video-info-tags", StringComparison.OrdinalIgnoreCase);
        string tagSeg = ti >= 0 ? html.Substring(ti) : "";
        foreach (Match m in Regex.Matches(tagSeg,
            "<a href=\"https?://www\\.gayporntube\\.com/search/videos/([a-z0-9\\-]+)/\"[^>]*>([^<]{1,60}?)</a>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenT.Add(slug))
                continue;
            tags.Add(new PopupItem
            {
                title = name,
                url = host + "/gayporntube?search=" + HttpUtility.UrlEncode(slug)
            });
        }

        if (tags.Count > 0)
            groups.Add(new PopupGroup { title = "Thẻ", items = tags });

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
                        url = host + "/gayporntube?rel=" + HttpUtility.UrlEncode(uri)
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
