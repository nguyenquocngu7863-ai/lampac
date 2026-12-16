using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web;

namespace PhimSexVi;
public static class PhimSexViTo
{
    public static string SiteHost = "https://kidayteknoloji.com";
    public static string EmbedHost = "https://embed.kidayteknoloji.com";
    public static string ChromeUA = "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Mobile Safari/537.36";

    public static string Origin(string url)
    {
        try
        {
            var u = new Uri(url);
            return u.Scheme + "://" + u.Authority;
        }
        catch
        {
            return SiteHost;
        }
    }

    // Trang chu: /  (40 card)
    // The loai: /category/<slug>          + ?page=N  (24 card/trang)
    // Tim search: /search?q=<kw>          + &page=N
    // Hom epage: /videos/new?page=N       (home bo qua ?page)
    public static string Uri(string host, string search, string c, int pg)
    {
        host = string.IsNullOrEmpty(host) ? SiteHost : host;
        host = host.TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = "/search?q=" + HttpUtility.UrlEncode(search.Trim());
            return pg > 1 ? host + q + "&page=" + pg : host + q;
        }
        if (string.IsNullOrEmpty(c))
            return pg > 1 ? host + "/videos/new?page=" + pg : host + "/";
        return host + "/" + c.Trim('/') + (pg > 1 ? "?page=" + pg : "");
    }

    // Item tren trang chu / the loai:
    //   <article class="video-card">
    //     <a class="video-thumb" href="https://phimsexvi.com/video/<slug>">
    //       <img src="https://phimsexvi.com/upload/anh-bia-phim-sex/<file>.jpg" ...>
    //       <time class="video-badge" ...>1:58:54</time>
    //     <h3 class="video-title"><a href="...">TITLE</a></h3>
    static readonly Regex _itemRe = new Regex(
        "<article[^>]+class=\"video-card\"[^>]*>.*?"
        + "<a[^>]+href=\"(?<href>[^\"]*/video/[^\"]+)\"[^>]*>\\s*"
        + "<img[^>]+src=\"(?<poster>[^\"]+)\"[^>]*>"
        + "(?:.*?<time[^>]+class=\"video-badge\"[^>]*>(?<time>[^<]+)</time>)?"
        + ".*?<h3[^>]*class=\"video-title\"[^>]*>\\s*<a[^>]*>(?<title>[^<]+)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline);

    static string Abs(string url)
        => string.IsNullOrEmpty(url) ? url
         : url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? url
         : url.StartsWith("//") ? "https:" + url
         : SiteHost + (url.StartsWith("/") ? url : "/" + url);

    public static List<PlaylistItem> Playlist(string uri, string html)
    {
        var list = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return list;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in _itemRe.Matches(html))
        {
            string href = Abs(m.Groups["href"].Value);
            if (!seen.Add(href))
                continue;
            string title = HttpUtility.HtmlDecode(m.Groups["title"].Value.Trim());
            if (string.IsNullOrEmpty(title))
                continue;
            list.Add(new PlaylistItem
            {
                name = title,
                // route tuong doi: SISI se ghep thanh {host}/phimsexvi/vidosik?uri=<trang chi tiet>.
                // Neu de URL tuyet doi cua site thi bi HostStreamProxy -> /proxy/<hash> -> player
                // nhan HTML va bao "no supported source was found".
                video = string.IsNullOrEmpty(uri) ? href : uri + "?uri=" + HttpUtility.UrlEncode(href),
                // json = true: client goi vidosik roi doc {"HLS": ...}
                // thieu co nay -> player coi URL la media -> "no supported source was found"
                json = true,
                picture = Abs(m.Groups["poster"].Value),
                time = m.Groups["time"].Success
                    ? HttpUtility.HtmlDecode(m.Groups["time"].Value.Trim()) : null,
            });
        }
        return list;
    }

    // Nav the loai tu trang chu:
    //   <a class="submenu-link" href="https://phimsexvi.com/category/<slug>" title="Ten">...
    static readonly Regex _navRe = new Regex(
        "href=\"(?:https?://[^\"'/]+)?/category/(?<slug>[a-z0-9\\-]+)\"[^>]*title=\"(?<name>[^\"]{1,80})\"",
        RegexOptions.IgnoreCase);
    public static List<(string name, string path)> NavList(string html)
    {
        var list = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return list;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in _navRe.Matches(html))
        {
            string slug = m.Groups["slug"].Value;
            if (!seen.Add(slug))
                continue;
            string name = WebUtility.HtmlDecode(m.Groups["name"].Value.Trim());
            if (string.IsNullOrEmpty(name))
                continue;
            list.Add((name, "/category/" + slug));
        }
        return list;
    }

    // Trang chi tiet /video/<slug> co iframe embed. Host embed DOI THEO MIRROR:
    //   <iframe src="https://embed.beyazotokiralama.com/embed/<id>/p1?...">
    // (truoc day hardcode embed.kidayteknoloji.com nen detail lay tu mirror khac
    //  -> khong match -> vidosik "stream_links")
    static readonly Regex _embedRe = new Regex(
        "https?://(?<host>embed\\.[a-z0-9.\\-]+)/embed/(?<id>[a-zA-Z0-9]+)/p1",
        RegexOptions.IgnoreCase);
    public static (string host, string id) ExtractEmbed(string html)
    {
        if (string.IsNullOrEmpty(html))
            return (null, null);
        var m = _embedRe.Match(html);
        return m.Success
            ? (m.Groups["host"].Value, m.Groups["id"].Value)
            : (null, null);
    }

    // Trang embed chua bien JS:
    //   let m3u8_file_url = '\/phim-sex\/<id>\/cdn.m3u8';
    static readonly Regex _m3u8Re = new Regex(
        "m3u8_file_url\\s*=\\s*[\"\\'](?<path>[^\"\\']+\\.m3u8)[\"\\']",
        RegexOptions.IgnoreCase);
    public static string ExtractM3u8Path(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        var m = _m3u8Re.Match(html);
        if (!m.Success) return null;
        // Unescape backslash-slash: \/ -> /
        return m.Groups["path"].Value.Replace("\\/", "/");
    }

    // ===== popup (long-press) =====
    // Site chay nhieu mirror (kidayteknoloji.com, beyazotokiralama.com, ...) nhung
    // path giong het nhau => popup/rel LUON fetch `SiteHost + path`:
    //   - chong SSRF (khong bao gio fetch host la)
    //   - doi mirror khong phai sua code (card tra ve href tuyet doi cua mirror)
    public static string DetailPath(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        string path = uri;
        if (System.Uri.TryCreate(uri, System.UriKind.Absolute, out var u))
            path = u.PathAndQuery;
        if (!path.StartsWith("/"))
            path = "/" + path;
        return path.StartsWith("/video/", StringComparison.OrdinalIgnoreCase)
            ? path : null;
    }

    // <p class="term-block"><span class="term-label">Thể loại:</span>
    //   <a class="pill" href="https://<host>/category/<slug>" rel="tag">Ten</a></p>
    // <p class="term-block"><span class="term-label">Tags:</span>
    //   <a class="pill" href="https://<host>/tag/<slug>" rel="tag">Ten</a></p>
    public static List<(string group, string name, string cpath)> Chips(string html)
    {
        var list = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "<p class=\"term-block\">.*?</p>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            foreach (Match a in Regex.Matches(m.Value,
                "href=\"(?:https?://[^\"'/]+)?/(category|tag)/([a-z0-9\\-]+)\"[^>]*>([^<]*)<",
                RegexOptions.IgnoreCase))
            {
                string kind = a.Groups[1].Value.ToLowerInvariant();
                string slug = a.Groups[2].Value;
                string name = WebUtility.HtmlDecode(a.Groups[3].Value.Trim());
                if (string.IsNullOrEmpty(slug) || string.IsNullOrEmpty(name))
                    continue;
                string cpath = kind + "/" + slug;
                if (seen.Add(cpath))
                    list.Add((kind == "tag" ? "tag" : "category", name, cpath));
            }
        }
        return list;
    }

    // "Phim liên quan": <section aria-labelledby="related-title"> ... </section>
    // (ben trong la `article.video-card` y nhu trang list => dung lai Playlist)
    public static string RelatedBlock(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        int i = html.IndexOf("id=\"related-title\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        int end = html.IndexOf("</section>", i, StringComparison.OrdinalIgnoreCase);
        return end > i ? html.Substring(i, end - i) : html.Substring(i);
    }

    public static string CatLabel(string c, List<(string name, string path)> nav)
    {
        if (string.IsNullOrWhiteSpace(c) || nav == null || nav.Count == 0)
            return "Tất cả";
        string raw = c.Trim();
        if (raw.Length == 0)
            return "Tất cả";
        string rawNoSlash = raw.Trim('/');
        foreach (var x in nav)
        {
            if (string.Equals(x.path.Trim('/'), rawNoSlash, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return "Tất cả";
    }

    // Cong thuc menu 9g — 2 tang, KHONG muc root nao thieu submenu:    //   1. Tim kiem — search_on (duoc phep o root)
    //   2. Sap xep — submenu (chi "Moi nhat", site khong co sort khac)
    //   3. The loai — submenu tu trang chu
    public static List<MenuItem> Menu(
        string host,
        List<(string name, string path)> nav = null,
        string c = null)
    {
        var menu = new List<MenuItem>()
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = host + "/phimsexvi"
            }
        };
        var sortSub = new List<MenuItem>()
        {
            new MenuItem("Mới nhất",
                host + "/phimsexvi")
        };
        menu.Add(new MenuItem()
        {
            title = "Sắp xếp",
            playlist_url = "submenu",
            submenu = sortSub
        });
        if (nav != null && nav.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + CatLabel(c, nav),
                playlist_url = "submenu",
                submenu = nav.Select(x =>
                    new MenuItem(x.name,
                        host + "/phimsexvi?c=" + HttpUtility.UrlEncode(x.path))).ToList()
            });
        }
        return menu;
    }
}
