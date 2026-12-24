using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Crocotube;

public static class CrocotubeTo
{
    // KVS/Porntex tube, UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (206 video/mp4).
    public const string SiteHost = "https://crocotube.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    // Home: / ; page N: /N/
    // Hay nhat: /top-rated/ ; Phobien: /most-popular/ ; Video dai: /longest/ ; page N: /<list>/N/
    public static readonly (string slug, string label)[] Lists =
    {
        ("latest", "Mới nhất"),
        ("top-rated", "Hay nhất"),
        ("most-popular", "Phổ biến"),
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

    // Sap xep cho category/tag: cung tap, doi thu tu -> append path /categories/<slug>/<sort>/
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("top-rated", "Hay nhất"),
        ("most-popular", "Phổ biến"),
        ("longest", "Video dài")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return null;
        string s = sort.Trim().ToLowerInvariant();
        foreach (var x in Sorts)
            if (x.slug == s && x.slug.Length > 0)
                return s;
        return null;
    }

    public static string SortLabel(string sort)
    {
        string s = ClampSort(sort) ?? "";
        return Array.Find(Sorts, x => x.slug == s).label;
    }

    // c = "categories/<slug>" | "tags/<slug>" | "pornstars/<slug>"
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^(categories|tags|pornstars)/[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        return c.ToLowerInvariant();
    }

    public static string Uri(string host, string search, string c, int pg, string sort = null, string list = null)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            return pg > 1
                ? $"{host}/search/{pg}/?q={q}"
                : $"{host}/search/?q={q}";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
        {
            string path = c;
            string s = ClampSort(sort);
            if (!string.IsNullOrEmpty(s))
                path += "/" + s;
            if (pg > 1)
                path += "/" + pg;
            return host + "/" + path + "/";
        }

        string l = ClampList(list);
        if (l == "latest")
            return pg > 1 ? $"{host}/{pg}/" : host + "/";

        return pg > 1 ? $"{host}/{l}/{pg}/" : $"{host}/{l}/";
    }

    public static List<MenuItem> ListMenu(string host)
    {
        var items = new List<MenuItem>(Lists.Length);
        foreach (var x in Lists)
            items.Add(new MenuItem(x.label, host + "/crocotube?list=" + x.slug));
        return items;
    }

    // ===== danh sach video =====
    // card: <div class="thumb"> <a href=".../videos/<slug>/" class="ct-video-thumb"
    //         data-preview="..._trailer_360p.mp4"> <div class="...-image img">
    //         <img src="..."> <div class="...-duration">7:56</div></div>
    //         <div class="...-title">TEN</div> ... </a> </div>
    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        var cards = Rx.Split("<div class=\"thumb\">", html, 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("href=\"https?://crocotube\\.com(/videos/[^\"]+)\"");
            if (string.IsNullOrEmpty(href))
                href = card.Match("href=\"(/videos/[^\"]+)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("class=\"ct-video-thumb-title\">([^<]+)</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                img = card.Match("data-src=\"([^\"]+)\"");

            string preview = card.Match("data-preview=\"([^\"]+)\"");

            // Site chi in duration, KHONG in nhan chat luong dang chu -> quality = null.
            string dur = card.Match("class=\"ct-video-thumb-duration\">([^<]{1,20}?)</div>", trim: true);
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
                    site = "crocotube",
                    href = SiteHost + href,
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

    // Trang khong in tong so trang; day du 60 card => con trang sau.
    public static int Pages(int itemCount, int pg)
        => itemCount >= 60 ? pg + 1 : pg;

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
        if (!Regex.IsMatch(uri, "^/videos/[^/?#]+/?"))
            return null;
        if (uri.IndexOfAny(new[] { '?', '#', ' ', '\r', '\n' }) >= 0)
            return null;
        if (!uri.EndsWith("/", StringComparison.Ordinal))
            uri += "/";
        return uri;
    }

    // <source src="https://crocotube.com/get_file/1/<hash>/<id>/<id>_720p.mp4/?v-acctoken=..."
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        foreach (Match m in Regex.Matches(html,
            "<source[^>]+src=\"(https?://[^\"]+_(\\d{3,4})p\\.mp4[^\"]*)\"",
            RegexOptions.IgnoreCase))
        {
            string url = HttpUtility.HtmlDecode(m.Groups[1].Value);
            if (url.StartsWith("//"))
                url = "https:" + url;
            string q = m.Groups[2].Value + "p";
            if (!qualitys.ContainsKey(q))
                qualitys[q] = url;
        }

        if (qualitys.Count == 0)
            return qualitys;

        if (!qualitys.ContainsKey("auto"))
        {
            foreach (string q in new[] { "2160p", "1080p", "720p", "540p", "480p", "360p" })
            {
                if (qualitys.TryGetValue(q, out string u)) { qualitys["auto"] = u; break; }
            }
            if (!qualitys.ContainsKey("auto"))
            {
                foreach (var kv in qualitys) { qualitys["auto"] = kv.Value; break; }
            }
        }

        return qualitys;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("ct-related-videos-title", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("ct-related-videos-title");
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== taxonomy =====
    // /categories/ : <a class="ct-az-list-item" href="https://crocotube.com/categories/<slug>/">TEN</a>
    public static List<(string name, string slug)> CategoryList(ReadOnlySpan<char> html)
    {
        var list = new List<(string, string)>();
        if (html.IsEmpty)
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html.ToString(),
            "<a class=\"ct-az-list-item\" href=\"https?://crocotube\\.com/categories/([a-z0-9\\-]+)/\"[^>]*>([^<]+)</a>",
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

    // Homepage nav: <a href="https://crocotube.com/tags/<slug>/">TEN</a>
    public static List<(string name, string slug)> TagList(ReadOnlySpan<char> html)
    {
        var list = new List<(string, string)>();
        if (html.IsEmpty)
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html.ToString(),
            "<a href=\"https?://crocotube\\.com/tags/([a-z0-9\\-]+)/\"[^>]*>([^<]{1,40})</a>",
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

    // Fallback tinh (menu hien thi duoc ca khi /categories/ bi chan).
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Model", "model"),
        ("Slap", "slap"),
        ("Grandpa", "grandpa"),
        ("Hitchhiker", "hitchhiker"),
        ("Lactating", "lactating"),
        ("Plumber", "plumber"),
        ("Cucumber", "cucumber"),
        ("Bizarre", "bizarre"),
        ("Balloon", "balloon"),
        ("Wrestling", "wrestling"),
        ("Cum", "cum"),
        ("Ass", "ass"),
        ("Asshole", "asshole"),
        ("BBW", "bbw"),
        ("Big ass", "big-ass"),
        ("Big black cock", "big-black-cock"),
        ("Big dick", "big-cock"),
        ("Big tits", "big-tits"),
        ("Blowjob", "blowjob"),
        ("Brunette", "brunette"),
        ("Hairy", "hairy"),
        ("Hardcore", "hardcore"),
        ("Japanese", "japanese"),
        ("Lesbian", "lesbian"),
        ("Milf", "milf"),
        ("Teens", "teens")
    };

    public static readonly (string name, string slug)[] TagsFallback =
    {
        ("Bisexual", "bisexual"),
        ("Gay", "gay"),
        ("Lesbian", "lesbian"),
        ("Shemale", "shemale")
    };

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string sort, string c, string list)
    {
        host = host.TrimEnd('/');
        string root = host + "/crocotube";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return res;

        string cc = ClampC(c);
        if (!string.IsNullOrEmpty(cc))
        {
            // Sap xep: cung tap, doi thu tu
            var sub = new List<MenuItem>(Sorts.Length);
            foreach (var x in Sorts)
            {
                string q = "c=" + HttpUtility.UrlEncode(cc);
                if (!string.IsNullOrEmpty(x.slug))
                    q += "&sort=" + HttpUtility.UrlEncode(x.slug);
                sub.Add(new MenuItem(x.label, root + "?" + q));
            }
            res.Add(new MenuItem()
            {
                title = "Sắp xếp: " + SortLabel(sort),
                playlist_url = "submenu",
                submenu = sub
            });
        }
        else
        {
            res.Add(new MenuItem()
            {
                title = "Danh sách: " + ListLabel(list),
                playlist_url = "submenu",
                submenu = ListMenu(host)
            });
        }

        return res;
    }

    public static List<MenuItem> Menu(
        string host,
        List<(string name, string slug)> categories,
        List<(string name, string slug)> tags,
        string c = null)
    {
        host = host.TrimEnd('/');

        string cc = (c ?? "").Trim('/');
        string selCat = null, selTag = null;

        if (cc.StartsWith("categories/", StringComparison.OrdinalIgnoreCase))
        {
            string slug = cc.Substring("categories/".Length);
            foreach (var x in categories ?? new List<(string, string)>())
                if (string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase)) { selCat = x.name; break; }
        }
        else if (cc.StartsWith("tags/", StringComparison.OrdinalIgnoreCase))
        {
            string slug = cc.Substring("tags/".Length);
            foreach (var x in tags ?? new List<(string, string)>())
                if (string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase)) { selTag = x.name; break; }
        }

        var menu = new List<MenuItem>(4);
        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, host + "/crocotube?c=" + HttpUtility.UrlEncode("categories/" + x.slug)));
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + (selCat ?? "Tất cả"),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        if (tags != null && tags.Count > 0)
        {
            var sub = new List<MenuItem>(tags.Count);
            foreach (var x in tags)
                sub.Add(new MenuItem(x.name, host + "/crocotube?c=" + HttpUtility.UrlEncode("tags/" + x.slug)));
            menu.Add(new MenuItem()
            {
                title = "Thẻ: " + (selTag ?? "Tất cả"),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return menu;
    }


    // ===== popup long-press =====
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        var groups = new List<PopupGroup>();

        var models = new List<PopupItem>();
        var cats = new List<PopupItem>();
        var seenM = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(html,
            "class=\"ct-video-under-model button\"\\s+href=\"https?://crocotube\\.com/pornstars/([a-z0-9\\-]+)/\"[^>]*>([^<]+)</a>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            if (!seenM.Add(slug))
                continue;
            models.Add(new PopupItem
            {
                title = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim()),
                url = host + "/crocotube?c=" + HttpUtility.UrlEncode("pornstars/" + slug)
            });
        }

        foreach (Match m in Regex.Matches(html,
            "class=\"ct-video-under-cat-button\"\\s+href=\"https?://crocotube\\.com/categories/([a-z0-9\\-]+)/\"[^>]*>([^<]+)</a>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            if (!seenC.Add(slug))
                continue;
            cats.Add(new PopupItem
            {
                title = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim()),
                url = host + "/crocotube?c=" + HttpUtility.UrlEncode("categories/" + slug)
            });
        }

        if (models.Count > 0)
            groups.Add(new PopupGroup { title = "Diễn viên", items = models });
        if (cats.Count > 0)
            groups.Add(new PopupGroup { title = "Thể loại", items = cats });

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
                        url = host + "/crocotube?rel=" + HttpUtility.UrlEncode(uri)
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
