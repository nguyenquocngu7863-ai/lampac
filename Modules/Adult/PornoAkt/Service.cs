using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace PornoAkt;

public static class PornoAktTo
{
    // Tube Nga (DLE), UTF-8, HTML server-side.
    // Stream: <li data-type="m4v" data-url=".../uploads/files/...mp4"> -> 206 video/mp4,
    // KHONG redirect. Van bat streamproxy theo luat mac dinh 2026-12-04.
    public const string SiteHost = "https://a.pornoakt.club";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // The loai = slug dau URL /<slug>/ (DLE category).
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "page":
            case "index.php":
            case "favorites":
            case "tags":
            case "tag":
            case "rss.xml":
            case "search":
            case "login":
            case "register":
            case "lostpassword":
                return null;
        }
        return c.ToLowerInvariant();
    }

    // Phan trang DLE:
    //   home:     "/" ; pg>1 -> "/page/{pg}/"
    //   category: "/{c}/" ; pg>1 -> "/{c}/page/{pg}/"
    //   search:   index.php?do=search&...&search_start={(pg-1)*25}&story={q}
    public static string Uri(string host, string search, string c, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            int start = (pg - 1) * 25;
            return $"{host}/index.php?do=search&subaction=search&search_start={start}&full_search=0&result_from=25&story={q}";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/{c}/page/{pg}/" : $"{host}/{c}/";

        return pg > 1 ? $"{host}/page/{pg}/" : $"{host}/";
    }

    // ===== danh sach video =====
    // <article class="shortstory cf">
    //   <a href="https://a.pornoakt.club/6366-slug.html" class="short_post post_img">
    //     <img src="/uploads/posts/...jpg">
    //     <div class="video_time">55:41</div>
    //   </a>
    //   <div class="short_post_content"><h2 class="short_title"><a href="..." title="TEN">
    const string CardSplit = "<article";

    static readonly string[] ListIds =
    {
        "id=\"dle-content\"",
        "class=\"shortstory cf\""
    };

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();

        int start = t.IndexOf("id=\"dle-content\"", StringComparison.OrdinalIgnoreCase);
        if (start > 0)
            t = t.Substring(start);

        int pe = t.IndexOf("navigation-holder", StringComparison.OrdinalIgnoreCase);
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
                if (!u.Host.EndsWith("pornoakt.club", StringComparison.OrdinalIgnoreCase))
                    continue;
                href = u.AbsolutePath;
            }
            href = href.TrimEnd('/');
            if (!Regex.IsMatch(href, "^/\\d+-[a-z0-9\\-]+\\.html$", RegexOptions.IgnoreCase))
                continue;
            if (!seen.Add(href))
                continue;

            string title = card.Match("<h2[^>]*>\\s*<a [^>]*title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<h2[^>]*>\\s*<a [^>]*>(.*?)</a>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("title=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+data-src=\"([^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            string dur = card.Match("<div class=\"video_time\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);

            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                quality = null,
                bookmark = new Bookmark()
                {
                    site = "pornoakt",
                    href = href,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // home/category: /page/{N}/ hoac "Последняя"; search: DLE JS list_submit(N) (khong in link).
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        int best = pg;

        int nav = t.IndexOf("class=\"navigation\"", StringComparison.OrdinalIgnoreCase);
        string seg = nav >= 0 ? t.Substring(nav, Math.Min(4000, t.Length - nav)) : t;
        int e = seg.IndexOf("</div>", StringComparison.OrdinalIgnoreCase);
        if (e > 0)
            seg = seg.Substring(0, e);

        foreach (Match m in Regex.Matches(seg, "/page/(\\d+)/", RegexOptions.IgnoreCase))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > best)
                best = n;
        }
        foreach (Match m in Regex.Matches(seg, "list_submit\\((\\d+)\\)", RegexOptions.IgnoreCase))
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
            if (!u.Host.Equals("pornoakt.club", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".pornoakt.club", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/(\\d+-[a-z0-9\\-]+\\.html)$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return "/" + m.Groups[1].Value;
    }

    // <li data-type="m4v" data-url="https://a.pornoakt.club/uploads/files/...mp4">
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var m = Regex.Match(html, "data-url=\"(https?://[^\"]+\\.mp4[^\"]*)\"", RegexOptions.IgnoreCase);
        if (!m.Success)
            m = Regex.Match(html, "(https?://[^\"'\\s]+\\.mp4)", RegexOptions.IgnoreCase);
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
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        return url;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("related_news_block", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("related_news_block", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // ===== taxonomy =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("HD", "hd"),
        ("Quan hệ hậu môn", "anal"),
        ("Châu Á", "aziaty"),
        ("BDSM", "bdsm"),
        ("Ngực lớn", "bolshaja-grud"),
        ("Dương vật lớn", "bolshie-chleny"),
        ("Quan hệ nhóm", "gruppovoe-porno"),
        ("Tự quay", "domashnee-porno"),
        ("Mông lớn", "zadnicy"),
        ("Trưởng thành", "zrelye"),
        ("Cưỡng ép giả tưởng", "iznasilovanie"),
        ("Gia đình giả tưởng", "incest"),
        ("Phụ nữ trưởng thành", "mamashi"),
        ("Mát-xa", "massazh"),
        ("Thủ dâm nữ", "masturbacija"),
        ("Khác chủng tộc", "mezhrassovoe-porno"),
        ("Khẩu giao", "minet"),
        ("Ngoài trời", "na-prirode"),
        ("Nga", "russkoe-porno"),
        ("Camera ẩn", "skrytaja-kamera"),
        ("Squirt", "skvirt"),
        ("Thoát y", "striptiz"),
        ("Người chuyển giới", "transvestity"),
        ("Hentai", "hentai"),
        ("Fisting", "fisting"),
        ("Phụ nữ da đen", "chernye")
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
    // Site KHONG co sort -> khong co dong "Sap xep".
    public static List<MenuItem> MenuHead(string host, string search)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornoakt";

        return new List<MenuItem>(1)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornoakt";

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
    // Detail: <b>Категория:</b> <a href=".../bdsm/">БДСМ</a> / ...
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("Категория:", StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            int end = html.IndexOf("</div>", ci, StringComparison.OrdinalIgnoreCase);
            string cseg = end > ci ? html.Substring(ci, end - ci) : html.Substring(ci, Math.Min(2000, html.Length - ci));
            foreach (Match m in Regex.Matches(cseg,
                "href=\"(?:https?://[^\"]*?)?/([a-z0-9\\-]+)/\"",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value.ToLowerInvariant();
                if (ClampC(slug) == null)
                    continue;
                string name = CatTitle(slug);
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/pornoakt?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/pornoakt?rel=" + HttpUtility.UrlEncode(uri)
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
