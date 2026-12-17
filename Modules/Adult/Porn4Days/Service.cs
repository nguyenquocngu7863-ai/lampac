using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Porn4Days;

public static class Porn4DaysTo
{
    // Tube (EN), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail. Stream = m3u8
    // truc tiep tren video.amateur4days.com, khong can Referer.
    public const string SiteHost = "https://porn4days.pw";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("popular", "Phổ biến")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort == "popular" ? "popular" : "";
    }

    public static string SortLabel(string sort)
    {
        sort = ClampSort(sort);
        foreach (var x in Sorts)
        {
            if (x.slug == sort)
                return x.label;
        }
        return "Mới nhất";
    }

    // c = tu khoa the loai / hang phim (site tim bang ?s=), vd "Anal", "Big Ass".
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim();
        if (c.Length > 60)
            return null;
        if (!Regex.IsMatch(c, "^[A-Za-z0-9][A-Za-z0-9 %\\-]*$"))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "newest":
            case "popullar":
            case "search":
            case "video":
            case "tags":
            case "login":
            case "signup":
                return null;
        }
        return c;
    }

    // Phan trang:
    //   newest:   "/newest/page{N}/"
    //   popular:  "/popullar/page{N}/"   (ten that tren site, viet sai chinh ta)
    //   search:   "/search/page{N}/?s={q}"
    //   category: nhu search voi q = the loai
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim()).Replace("%20", "+");
            return $"{host}/search/page{pg}/?s={q}";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
        {
            string q = HttpUtility.UrlEncode(c).Replace("%20", "+");
            return $"{host}/search/page{pg}/?s={q}";
        }

        return ClampSort(sort) == "popular"
            ? $"{host}/popullar/page{pg}/"
            : $"{host}/newest/page{pg}/";
    }

    // ===== danh sach video =====
    // card: <div class='card video-card h-100 border-0 shadow-sm'>
    //         <a href='video/<slug>' class='video-thumb ...'>
    //           <img src='../img3/<id>-1.jpg' ...>
    //           <video class='hover-trailer' src='https://video.amateur4days.com/trailers/...mp4'>
    //           <span class='video-badge left'>STUDIO</span>
    //           <span class='video-badge right'>32:37</span>
    //         </a>
    //         <h2 class='card-title ...'><a href='video/<slug>' class='... theme-link'>TEN</a></h2>
    const string CardSplit = "card video-card";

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
            string href = card.Match("<a href='(video/[^']+)'");
            if (string.IsNullOrEmpty(href))
                continue;
            href = "/" + href.TrimStart('/');

            string title = card.Match("theme-link'>([^<]{1,200})</a>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt='([^']+)'", trim: true);
            if (string.IsNullOrWhiteSpace(title) || !seen.Add(href))
                continue;

            string img = card.Match("<img src='([^']+)'");
            string preview = card.Match("<video[^>]+src='([^']+)'");

            string dur = card.Match("video-badge right'>\\s*([^<]{1,20}?)\\s*</span>", trim: true);
            if (dur != null && dur.Length == 0)
                dur = null;

            // Site khong in nhan chat luong dang chu -> quality = null.
            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                picture = Abs(img),
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                quality = null,
                bookmark = new Bookmark()
                {
                    site = "porn4days",
                    href = href,
                    image = Abs(img)
                }
            };

            string p = Abs(preview);
            if (!string.IsNullOrEmpty(p))
                item.preview = p;

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Trang co <base href="/" />, img/href deu tuong doi tu root (vd "../img3/x.jpg").
    static string Abs(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        url = HttpUtility.HtmlDecode(url.Trim()).Replace("\\/", "/");
        if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return url;
        while (url.StartsWith("../", StringComparison.Ordinal))
            url = url.Substring(3);
        url = url.TrimStart('/');
        return SiteHost + "/" + url;
    }

    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        int i = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return pg;

        string seg = t.Substring(i, Math.Min(3000, t.Length - i));

        int max = pg;
        foreach (Match m in Regex.Matches(seg, "class=\"page-link\"[^>]*>(\\d+)</a>", RegexOptions.IgnoreCase))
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
            uri = new Uri(uri).AbsolutePath;
        }
        var m = Regex.Match(uri, "^/video/([A-Za-z0-9\\-]+)/?$");
        if (!m.Success)
            return null;
        return "/video/" + m.Groups[1].Value;
    }

    // JSON-LD: "contentUrl": "https://video.amateur4days.com/hls/local/<hash>/playlist.m3u8"
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        string u = Regex.Match(html, "\"contentUrl\"\\s*:\\s*\"([^\"]+?)\"", RegexOptions.IgnoreCase).Groups[1].Value;
        u = HttpUtility.HtmlDecode(u).Replace("\\u0026", "&").Replace("\\/", "/");
        if (!string.IsNullOrEmpty(u) && u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            qualitys["auto"] = u;
        }

        return qualitys;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("Related Movies", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("Related Movies", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // ===== taxonomy =====
    // The loai = tu khoa tim kiem (?s=). Gia tri lay tu yaml, da giai ma %20.
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Anal", "Anal"),
        ("Mông to", "Big Ass"),
        ("MILF", "MILF"),
        ("Teen", "Teen"),
        ("Vú to", "Big Tits"),
        ("Lesbian", "Lesbian"),
        ("Squirt", "Squirt"),
        ("Rough Sex", "Rough Sex"),
        ("Da đen", "Ebony"),
        ("Châu Á", "Asian"),
        ("Cu to", "Big Dick"),
        ("Latin", "Latina"),
        ("Xuất tinh mặt", "Facial"),
        ("Double Penetration", "Double Penetration DP"),
        ("Khác chủng tộc", "Interracial"),
        ("Threesome", "Threesome"),
        ("Gangbang", "Gangbang"),
        ("Tóc vàng", "Blonde"),
        ("Vú tự nhiên", "Natural Tits"),
        ("Creampie", "Creampie"),
        ("Tóc nâu", "Brunette"),
        ("Deepthroat", "Deepthroat")
    };

    public static readonly (string name, string slug)[] StudiosFallback =
    {
        ("Brazzers", "premium-brazzers"),
        ("BangBros", "BangBros"),
        ("RealityKings", "RealityKings"),
        ("Mofos", "Mofos"),
        ("NaughtyAmerica", "NaughtyAmerica"),
        ("DigitalPlayground", "DigitalPlayground"),
        ("TeamSkeet", "TeamSkeet"),
        ("Blacked", "Blacked"),
        ("Tushy", "Tushy"),
        ("HardX", "HardX"),
        ("MomPOV", "MomPOV"),
        ("GirlsWay", "GirlsWay")
    };

    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/porn4days";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (string.IsNullOrWhiteSpace(search) && string.IsNullOrWhiteSpace(ClampC(c)))
        {
            var sub = new List<MenuItem>(Sorts.Length);
            foreach (var x in Sorts)
            {
                string q = string.IsNullOrEmpty(x.slug) ? "" : "?sort=" + HttpUtility.UrlEncode(x.slug);
                sub.Add(new MenuItem(x.label, root + q));
            }
            res.Add(new MenuItem()
            {
                title = "Sắp xếp: " + SortLabel(sort),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return res;
    }

    // Tra ten hien thi tu danh sach (slug -> name), khong goi HTTP them.
    static string LabelOf(List<(string name, string slug)> list, string c)
    {
        if (list == null || list.Count == 0)
            return null;
        c = ClampC(c);
        if (string.IsNullOrEmpty(c))
            return null;
        foreach (var x in list)
        {
            if (string.Equals(x.slug, c, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return null;
    }

    public static List<MenuItem> Menu(string host, string search,
        List<(string name, string slug)> categories,
        List<(string name, string slug)> studios, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/porn4days";

        var menu = new List<MenuItem>(8);
        if (!string.IsNullOrWhiteSpace(search))
            return menu;

        // The loai / Hang phim dung chung query ?c= nen tra the loai truoc.
        string catSel = LabelOf(categories, c);
        string studioSel = LabelOf(studios, c);

        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + (catSel ?? "Tất cả"),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        if (studios != null && studios.Count > 0)
        {
            var sub = new List<MenuItem>(studios.Count);
            foreach (var x in studios)
                sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));
            menu.Add(new MenuItem()
            {
                title = "Hãng phim: " + (studioSel ?? "Tất cả"),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return menu;
    }


    // ===== popup long-press =====
    // Detail info:
    //   <div class="col-4 col-md-2 fw-bold">Pornstars</div>
    //   <div class="col-8 col-md-10"> <a href="search/?s=NAME" ...> NAME </a> ... </div>
    //   <div class="col-4 col-md-2 fw-bold">Tags</div> ...tuong tu...
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var models = ParseInfoLinks(host, html, "Pornstars");
        var cats = ParseInfoLinks(host, html, "Tags");

        if (models.Count > 0)
            groups.Add(new PopupGroup { title = "Diễn viên", items = models });
        if (cats.Count > 0)
            groups.Add(new PopupGroup { title = "Thẻ", items = cats });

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
                        url = host + "/porn4days?rel=" + HttpUtility.UrlEncode(uri)
                    }
                }
            });
        }

        return groups.Count > 0 ? new PopupResult { groups = groups } : null;
    }

    static List<PopupItem> ParseInfoLinks(string host, string html, string label)
    {
        var items = new List<PopupItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        int i = html.IndexOf("fw-bold\">" + label + "</div>", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return items;

        // Cat dung row info: label ke tiep (fw-bold">) hoac toi da 2500 ky tu. Khong lay
        // window co dinh vi se tran sang khoi Tags -> chip category bi gan nham "Dien vien".
        int nextLabel = html.IndexOf("fw-bold\">", i + 10, StringComparison.OrdinalIgnoreCase);
        int segLen = nextLabel > i ? nextLabel - i : Math.Min(2500, html.Length - i);
        string seg = html.Substring(i, segLen);

        foreach (Match m in Regex.Matches(seg,
            "<a href=\"search/\\?s=([^\"]+)\"[^>]*>\\s*([^<]{1,60}?)\\s*</a>",
            RegexOptions.IgnoreCase))
        {
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                continue;
            items.Add(new PopupItem
            {
                title = name,
                url = host + "/porn4days?search=" + HttpUtility.UrlEncode(name)
            });
        }

        return items;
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
