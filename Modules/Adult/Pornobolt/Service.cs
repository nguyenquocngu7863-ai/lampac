using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Pornobolt;

public static class PornoboltTo
{
    // Tube Nga (custom template), UTF-8, HTML server-side.
    // Stream: detail -> Playerjs file:"/videofile/<token>?exp&sig" -> 302
    //         cachestream.net/.../xxx.mp4 (206 video/mp4).
    // Player Android khong theo duoc redirect => bat streamproxy de Lampac fetch/serve.
    public const string SiteHost = "https://ru.pornobolt.li";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== sap xep (top-level) =====
    //   ""    -> "/"        "/{pg}"
    //   "mv"  -> "/?sort=mv" "/{pg}?sort=mv"
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("mv", "Phổ biến")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        return sort.Trim().ToLowerInvariant() == "mv" ? "mv" : "";
    }

    public static string SortLabel(string sort)
    {
        string s = ClampSort(sort);
        foreach (var x in Sorts)
        {
            if (x.slug == s)
                return x.label;
        }
        return "Mới nhất";
    }

    // The loai = slug top-level /<slug>/{pg} (site KHONG co /categories/<slug>/).
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "video":
            case "search":
            case "models":
            case "model":
            case "kanal":
            case "categories":
            case "tags":
            case "aktrisy":
            case "vse-kanaly":
            case "videofile":
            case "shablon-pornobolt":
                return null;
        }
        return c.ToLowerInvariant();
    }

    // ===== URL =====
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            return $"{host}/search/{q}/{pg}";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return $"{host}/{c}/{pg}";

        string suffix = ClampSort(sort) == "mv" ? "?sort=mv" : "";
        return pg > 1 ? $"{host}/{pg}{suffix}" : $"{host}/{suffix}";
    }

    // ===== danh sach video =====
    // <div class="media-obj widethumb">
    //   <a href="/video/<slug>.html">
    //     <div class="thumb-box">
    //       <img class="tumb-img" src="..." data-video="...mp4" alt="TEN">
    //       <span class="vid-info duration">15 мин</span>
    //     </div>
    //     <p class="video-title">TEN</p>
    //   </a>
    // </div>
    const string CardSplit = "<div class=\"media-obj";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();

        // Cat phan duoi (recent-videos) khi parse trang detail.
        int pe = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        if (pe < 0)
            pe = t.IndexOf("recent-videos", StringComparison.OrdinalIgnoreCase);
        if (pe > 0)
            t = t.Substring(0, pe);

        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a href=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(href))
                continue;

            if (href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!System.Uri.TryCreate(href, UriKind.Absolute, out var u))
                    continue;
                href = u.AbsolutePath;
            }
            if (!Regex.IsMatch(href, "^/video/[a-z0-9\\-]+\\.html$", RegexOptions.IgnoreCase))
                continue;
            if (!seen.Add(href))
                continue;

            string title = card.Match("<p class=\"video-title\">(.*?)</p>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            string dur = card.Match("<span class=\"vid-info duration\">\\s*([^<]{1,24}?)\\s*</span>", trim: true);
            if (!string.IsNullOrWhiteSpace(dur))
                dur = Regex.Replace(dur, "мин", "phút", RegexOptions.IgnoreCase);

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
                    site = "pornobolt",
                    href = href,
                    image = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img)
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Pagination: <li><a href="/800">800</a></li> (home) ; /russkoe-porno/115 ; /search/milf/72
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        int i = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return pg;

        int e = t.IndexOf("</ul>", i, StringComparison.OrdinalIgnoreCase);
        string seg = e > i ? t.Substring(i, e - i) : t.Substring(i, Math.Min(2000, t.Length - i));

        int best = pg;
        foreach (Match m in Regex.Matches(seg, "<a[^>]*?(?:href=\"[^\"]*?(\\d+)\"[^>]*)?>(\\d+)</a>", RegexOptions.IgnoreCase))
        {
            string v = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value;
            if (int.TryParse(v, out int n) && n > best)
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
            if (!u.Host.Equals("pornobolt.li", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".pornobolt.li", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/video/([a-z0-9\\-]+)\\.html$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return "/video/" + m.Groups[1].Value + ".html";
    }

    // Playerjs({id:"player_container2", file: "/videofile/..."})
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var m = Regex.Match(html, "id\\s*:\\s*[\"']player_container2[\"'][\\s\\S]{0,300}?file\\s*:\\s*[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
        if (!m.Success)
            m = Regex.Match(html, "file\\s*:\\s*[\"']([^\"']*videofile[^\"']*)[\"']", RegexOptions.IgnoreCase);
        if (!m.Success)
            return qualitys;

        string url = Normalize(m.Groups[1].Value);
        if (string.IsNullOrEmpty(url))
            return qualitys;

        qualitys["auto"] = url;
        return qualitys;
    }

    static string Normalize(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        url = HttpUtility.HtmlDecode(url.Trim()).Replace("\\u0026", "&").Replace("\\/", "/");
        if (url.StartsWith("//", StringComparison.Ordinal))
            url = "https:" + url;
        if (url.StartsWith("/", StringComparison.Ordinal))
            url = SiteHost + url;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        return url;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("id=\"related_videos\"", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("id=\"related_videos\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // ===== taxonomy =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Nga", "russkoe-porno"),
        ("Gia đình giả tưởng", "incest"),
        ("Trưởng thành", "zrelye"),
        ("Làm quen", "pickup"),
        ("Thử vai", "kasting"),
        ("Trưởng thành và trẻ", "vzroslye-s-molodymi"),
        ("Người trẻ 18+", "molodenkie"),
        ("Nghiệp dư", "lyubitelskoe"),
        ("Quan hệ nhóm tập thể", "gruppovuha"),
        ("Hậu môn", "anal"),
        ("Châu Á", "aziatki"),
        ("Mỹ Latin", "latinki"),
        ("Quốc tế", "mezhrassovyj-seks"),
        ("Đầy đặn", "tolstye"),
        ("Tinh dịch", "sperma"),
        ("Đồ chơi", "igrushki"),
        ("Người đẹp", "krasotki"),
        ("Đồng tính nữ", "lesbiyanki"),
        ("Khẩu giao", "minet"),
        ("Tóc vàng", "blondinki"),
        ("Tóc nâu", "bryunetki"),
        ("Tóc đỏ", "ryzhie"),
        ("BDSM", "fetish-i-bdsm"),
        ("Ngực lớn", "bolshie-siski"),
        ("Dương vật lớn", "bolshoj-chlen"),
        ("Thủ dâm nữ", "masturbaciya"),
        ("Không cạo", "volosatye"),
        ("Thâm nhập kép", "dvojnoe-proniknovenie"),
        ("Ngoài phố", "na-ulice"),
        ("Quan hệ mạnh", "zhestkij-seks")
    };

    static string CatTitle(string slug)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(slug))
            return null;
        foreach (var x in CatsFallback)
        {
            if (x.slug == slug)
                return x.name;
        }
        return Regex.Replace(slug.Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // ===== menu =====
    // Sort chi co o top-level (category/search khong co sort).
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornobolt";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search) || !string.IsNullOrEmpty(ClampC(c)))
            return res;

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

        return res;
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornobolt";

        var menu = new List<MenuItem>(4);
        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));
            string sel = string.IsNullOrEmpty(ClampC(c)) ? null : CatTitle(ClampC(c));
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + (sel ?? "Tất cả"),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return menu;
    }

    // ===== popup long-press =====
    // Detail: <a class="all_cats" href="/categories">Категории</a>: <a class="cat-link" href="/gruppovuha">...
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("href=\"/categories\">Категории</a>", StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            int end = html.IndexOf("</div>", ci, StringComparison.OrdinalIgnoreCase);
            string cseg = end > ci ? html.Substring(ci, end - ci) : html.Substring(ci, Math.Min(2000, html.Length - ci));
            foreach (Match m in Regex.Matches(cseg, "class=\"cat-link\"[^>]*href=\"/([a-z0-9\\-]+)\"", RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value.ToLowerInvariant();
                if (ClampC(slug) == null || !seenC.Add(slug))
                    continue;
                string name = CatTitle(slug);
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/pornobolt?c=" + HttpUtility.UrlEncode(slug)
                });
            }
        }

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
                        url = host + "/pornobolt?rel=" + HttpUtility.UrlEncode(uri)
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
