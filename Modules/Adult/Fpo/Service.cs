using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Fpo;

public static class FpoTo
{
    // KVS/Porntex tube (EN), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream.
    public const string SiteHost = "https://www.fpo.xxx";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    // latest: /new-1/{page}/ ; top-rated: /top-2/{page}/ ; most-popular: /popular-2/{page}/
    public static readonly (string slug, string label)[] Lists =
    {
        ("latest", "Mới nhất"),
        ("top-rated", "Hay nhất"),
        ("most-popular", "Phổ biến")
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

    static string ListPath(string list)
        => ClampList(list) switch
        {
            "top-rated" => "top-2",
            "most-popular" => "popular-2",
            _ => "new-1"
        };

    // c = "categories/<slug>" (FPO khong in tags/models tren detail)
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^(categories|tags|models)/[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        return c.ToLowerInvariant();
    }

    // Phan trang KVS:
    //   listing/category: path /{page}/
    //   search:           ?from_videos={page}  (path /2/ va ?from= bi bo qua/404 — do 2026-12-04)
    public static string Uri(string host, string search, string c, int pg, string list = null)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            return pg > 1
                ? $"{host}/search/{q}/?from_videos={pg}"
                : $"{host}/search/{q}/";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/{c}/{pg}/" : $"{host}/{c}/";

        string l = ListPath(list);
        return pg > 1 ? $"{host}/{l}/{pg}/" : $"{host}/{l}/";
    }

    public static List<MenuItem> ListMenu(string host)
    {
        var items = new List<MenuItem>(Lists.Length);
        foreach (var x in Lists)
            items.Add(new MenuItem(x.label, host + "/fpo?list=" + x.slug));
        return items;
    }

    // ===== danh sach video =====
    // card: <div class="item  "> <a href=".../video/<id>/<slug>/" title="TEN">
    //         <div class="img"> <img class="thumb" data-original="...">
    //         <span class="duration">29:22</span> </div>
    //         <strong class="title"> TEN </strong> ...
    //         (data-preview o the img)
    const string CardSplit = "<div class=\"item  \">";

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
            string href = card.Match("<a href=\"(https?://www\\.fpo\\.xxx/video/[^\"]+)\" title=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(href))
                href = card.Match("<a href=\"(/video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            if (href.StartsWith("/", StringComparison.Ordinal))
                href = SiteHost + href;

            string title = card.Match("title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<strong[^>]*>\\s*([^<]+?)\\s*</strong>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-original=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                img = card.Match("<img[^>]+src=\"([^\"]+)\"");

            string preview = card.Match("data-preview=\"([^\"]+)\"");

            // Site chi in duration, KHONG in nhan chat luong dang chu -> quality = null.
            string dur = card.Match("class=\"duration\">\\s*([^<]{1,20}?)\\s*</span>", trim: true);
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
                    site = "fpo",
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
        foreach (Match m in Regex.Matches(seg, "from[_a-z+]*:(\\d+)|class=\"num\">\\s*(\\d+)"))
        {
            string v = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            if (int.TryParse(v, out int n) && n > max)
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
        if (!uri.EndsWith("/", StringComparison.Ordinal))
            uri += "/";
        return uri;
    }

    // kt_player: video_url (do duoc 854x480 = 480p), video_alt_url (1280x720 = 720p),
    // co the co video_alt_url2 (1080p) / video_alt_url3 (2160p).
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        void add(string key, string label)
        {
            var m = Regex.Match(html, key + ":[\\t ]+'([^']+)'", RegexOptions.IgnoreCase);
            if (!m.Success)
                return;
            string url = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim());
            // KVS chen "/" sau .mp4 -> bo de ro duoi .mp4 (van 206 video/mp4).
            url = url.Replace(".mp4/?", ".mp4?");
            if (url.StartsWith("//", StringComparison.Ordinal))
                url = "https:" + url;
            if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                qualitys[label] = url;
        }

        // Thu tu tu cao xuong thap: player lay key dau tien lam mac dinh -> chon cao nhat.
        add("video_alt_url3", "2160p");
        add("video_alt_url2", "1080p");
        add("video_alt_url", "720p");
        add("video_url", "480p");

        if (qualitys.Count == 0)
            return qualitys;

        foreach (string q in new[] { "2160p", "1080p", "720p", "480p", "360p" })
        {
            if (qualitys.TryGetValue(q, out string u))
            {
                qualitys["auto"] = u;
                break;
            }
        }

        return qualitys;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("list_videos_related_videos_items", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("list_videos_related_videos_items");
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== taxonomy =====
    // /categories/ : <div id="list_categories_categories_list_items">
    //                 <a class="item" href=".../categories/<slug>/" title="TEN">
    public static List<(string name, string slug)> CategoryList(ReadOnlySpan<char> html)
    {
        var list = new List<(string, string)>();
        if (html.IsEmpty)
            return list;

        string t = html.ToString();
        int i = t.IndexOf("list_categories_categories_list_items", StringComparison.OrdinalIgnoreCase);
        if (i >= 0)
            t = t.Substring(i);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(t,
            "<a class=\"item\" href=\"https?://www\\.fpo\\.xxx/categories/([a-z0-9\\-]+)/\" title=\"([^\"]+)\"",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            list.Add((name, slug));
        }
        return list;
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Blowjobs", "blowjobs"),
        ("Big Tits", "big-tits"),
        ("Anal", "anal"),
        ("Milf", "milf"),
        ("Teen", "teen"),
        ("Amateur", "amateur"),
        ("Hardcore", "hardcore"),
        ("Lesbian", "lesbian"),
        ("Japanese", "japanese"),
        ("Interracial", "interracial"),
        ("POV", "pov"),
        ("Squirt", "squirt")
    };

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string list)
    {
        host = host.TrimEnd('/');
        string root = host + "/fpo";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return res;

        // Category khong co sort/listing -> dung o dong 1 + taxonomy.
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

    public static List<MenuItem> Menu(
        string host,
        List<(string name, string slug)> categories,
        string c = null)
    {
        host = host.TrimEnd('/');

        string cc = (c ?? "").Trim('/');
        string selCat = null;
        if (cc.StartsWith("categories/", StringComparison.OrdinalIgnoreCase))
        {
            string slug = cc.Substring("categories/".Length);
            foreach (var x in categories ?? new List<(string, string)>())
                if (string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase)) { selCat = x.name; break; }
        }

        var menu = new List<MenuItem>(8);
        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, host + "/fpo?c=" + HttpUtility.UrlEncode("categories/" + x.slug)));
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + (selCat ?? "Tất cả"),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return menu;
    }

    // ===== popup long-press =====
    // FPO detail khong in the loai/tag/model -> chi co nhom "Liên quan".
    // Van parse models/cats/tags neu trang co (regex khong khop nav /models-2/, /categories/).
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var models = new List<PopupItem>();
        var seenM = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html,
            "href=\"https?://www\\.fpo\\.xxx/models/([a-z0-9\\-]+)/\"[^>]*>\\s*([^<]{1,60}?)\\s*</a>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            if (!seenM.Add(slug))
                continue;
            models.Add(new PopupItem
            {
                title = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim()),
                url = host + "/fpo?c=" + HttpUtility.UrlEncode("models/" + slug)
            });
        }

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html,
            "href=\"https?://www\\.fpo\\.xxx/categories/([a-z0-9\\-]+)/\"[^>]*>\\s*([^<]{1,60}?)\\s*</a>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            if (!seenC.Add(slug))
                continue;
            cats.Add(new PopupItem
            {
                title = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim()),
                url = host + "/fpo?c=" + HttpUtility.UrlEncode("categories/" + slug)
            });
        }

        var tags = new List<PopupItem>();
        var seenT = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html,
            "href=\"https?://www\\.fpo\\.xxx/tags/([a-z0-9\\-]+)/\"[^>]*>\\s*([^<]{1,60}?)\\s*</a>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            if (!seenT.Add(slug))
                continue;
            tags.Add(new PopupItem
            {
                title = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim()),
                url = host + "/fpo?c=" + HttpUtility.UrlEncode("tags/" + slug)
            });
        }

        if (models.Count > 0)
            groups.Add(new PopupGroup { title = "Diễn viên", items = models });
        if (cats.Count > 0)
            groups.Add(new PopupGroup { title = "Thể loại", items = cats });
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
                        url = host + "/fpo?rel=" + HttpUtility.UrlEncode(uri)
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
