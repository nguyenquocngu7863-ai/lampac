using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace JavhdVn;

public static class JavhdVnTo
{
    public static string SiteHost = "https://javhdz.sh";

    public static string ChromeUA = "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/152.0.0.0 Mobile Safari/537.36";

    // URL site: home = / (24 moi nhat), trang >=2 = /movies?page=N (JSON 18 item),
    // category = /category/<slug>/page/N/, search = /search/<tu-khoa>/
    public static string Uri(string host, string search, string c, int pg)
    {
        host = (string.IsNullOrWhiteSpace(host) ? SiteHost : host).TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
            return $"{host}/search/{HttpUtility.UrlEncode(Slug(search))}/";

        if (!string.IsNullOrWhiteSpace(c))
        {
            string path = c.Trim().Trim('/');
            return pg <= 1
                ? $"{host}/{path}/"
                : $"{host}/{path}/page/{pg}/";
        }

        return pg <= 1 ? $"{host}/" : $"{host}/movies?page={pg - 1}";
    }

    public static string Slug(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
            return "";
        return s.Trim().ToLowerInvariant().Replace(" ", "-");
    }

    // JSON cua /movies?page=N: {"movies":"<li>...</li>","total":4059}
    public static string MoviesHtml(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || body[0] != '{')
            return body;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("movies", out var m))
                return m.GetString() ?? "";
        }
        catch { }
        return null;
    }

    public static List<PlaylistItem> Playlist(string route, string html)
    {
        var items = new List<PlaylistItem>();
        if (string.IsNullOrWhiteSpace(html))
            return items;

        html = MoviesHtml(html);
        if (string.IsNullOrWhiteSpace(html))
            return items;

        var seen = new HashSet<string>();

        foreach (string raw in html.Split(new[] { "class=\"movie-item m-block\"" }, StringSplitOptions.None))
        {
            if (raw.Length < 40)
                continue;

            var hm = Regex.Match(raw, "^[^>]*?href=\"([^\"]+)\"");
            if (!hm.Success || !hm.Groups[1].Value.EndsWith(".html"))
                continue;

            string href = hm.Groups[1].Value;
            if (!href.StartsWith("http"))
                href = SiteHost + "/" + href.TrimStart('/');
            if (!seen.Add(href))
                continue;

            string name = null;
            var nm = Regex.Match(raw, "^[^>]*?title=\"([^\"]+)\"");
            if (nm.Success)
                name = HttpUtility.HtmlDecode(nm.Groups[1].Value.Trim());

            if (string.IsNullOrEmpty(name))
            {
                var tm = Regex.Match(raw, @"class=""movie-title-1"">([^<]{2,300})<");
                if (tm.Success)
                    name = HttpUtility.HtmlDecode(tm.Groups[1].Value.Trim());
            }

            if (string.IsNullOrEmpty(name))
                continue;

            string poster = null;
            var im = Regex.Match(raw, @"<img[^>]+src=""([^""]+)""");
            if (im.Success)
            {
                poster = im.Groups[1].Value;
                if (poster.StartsWith("data/"))
                    poster = "/" + poster;
                if (poster.StartsWith("/"))
                    poster = SiteHost + poster;
            }

            // Card khong in duration: nhan dau tien site in la ribbon-sub (Vietsub/LTX-Sub).
            string time = null;
            var rb = Regex.Match(raw, @"class=""ribbon-sub"">([^<]{1,24})<");
            if (rb.Success)
                time = HttpUtility.HtmlDecode(rb.Groups[1].Value.Trim());

            items.Add(new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                name = name,
                picture = poster,
                time = time,
                quality = null,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "javhdvn",
                    href = href,
                    image = poster
                }
            });
        }

        return items;
    }

    // The loai tinh tu menu site (4 muc) + the pho bien lay tu home (/search/<slug>/).
    public static List<MenuItem> Menu(string host, List<(string name, string slug)> tags)
    {
        host = host.TrimEnd('/');

        var cats = new List<MenuItem>()
        {
            new("Có che", host + "/javhdvn?c=category/censored-2"),
            new("Không che", host + "/javhdvn?c=category/uncensored-3"),
            new("Diễn viên đẹp", host + "/javhdvn?c=category/beauty-4"),
            new("Đồng phục", host + "/javhdvn?c=category/uniform-5")
        };

        var menu = new List<MenuItem>()
        {
            new MenuItem()
            {
                title = "Thể loại",
                playlist_url = "submenu",
                submenu = cats
            }
        };

        if (tags != null && tags.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = "Thẻ phổ biến",
                playlist_url = "submenu",
                submenu = tags.Select(t => new MenuItem(
                    t.name, host + "/javhdvn?c=search/" + t.slug)).ToList()
            });
        }

        return menu;
    }

    public static List<(string name, string slug)> Tags(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html,
            @"class=""tag-link""[^>]*title=""([^""]+)""[^>]*href=""/search/([^/""]+)/"""))
        {
            string name = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim());
            string slug = m.Groups[2].Value.Trim();
            if (name.Length == 0 || !seen.Add(slug))
                continue;
            res.Add((name, slug));
        }
        return res;
    }

    // Chip cua trang detail: the (/search/<slug>/) + the loai (/category/<slug>/).
    public static List<(string kind, string name, string slug)> Chips(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrWhiteSpace(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(html,
            @"<a[^>]+href=""(/category/([^/""]+))/""[^>]*>([^<]{1,40})<"))
        {
            string url = m.Groups[1].Value, slug = m.Groups[2].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[3].Value.Trim());
            if (seen.Add("cat:" + slug))
                res.Add(("cat", name.Length == 0 ? slug : name, url));
        }

        foreach (Match m in Regex.Matches(html,
            @"<a[^>]+href=""(/search/([^/""]+))/""[^>]*>([^<]{1,40})<"))
        {
            string slug = m.Groups[2].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[3].Value.Trim());
            if (seen.Add("tag:" + slug))
                res.Add(("tag", name.Length == 0 ? slug : name, slug));
        }

        return res;
    }

    // Card "lien quan" nam cung markup movie-item o cuoi trang detail.
    public static List<PlaylistItem> Related(string route, string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return new List<PlaylistItem>();

        // Trang detail chi co card o khoi "lien quan" -> parse ca trang.
        return Playlist(route, html);
    }

    // Player: jwplayer(...).setup({sources:[{file:window.atob("<base64 master.m3u8>")}]})
    public static string MasterUrl(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return null;

        var m = Regex.Match(html, @"window\.atob\(""([A-Za-z0-9+/=]{24,})""\)");
        if (!m.Success)
            return null;

        try
        {
            string url = Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups[1].Value));
            return url.StartsWith("http") ? url : null;
        }
        catch { return null; }
    }

    public static string Poster(string html)
    {
        var m = Regex.Match(html, @"property=""og:image""\s+content=""([^""]+)""");
        if (!m.Success)
            m = Regex.Match(html, @"content=""([^""]+)""\s+property=""og:image""");
        return m.Success ? m.Groups[1].Value : null;
    }

    // Tra ve q -> URL variant tuyet doi (480p/720p/1080p) tu master playlist.
    public static List<(string q, string url)> Variants(string masterUrl, string masterText)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(masterUrl) || string.IsNullOrWhiteSpace(masterText))
            return res;

        var m = Regex.Matches(masterText,
            @"#EXT-X-STREAM-INF:[^\n]*RESOLUTION=\d+x(\d+)[^\n]*\n([^\n#][^\n]*)");

        var baseUri = new Uri(masterUrl);
        foreach (Match x in m)
        {
            string q = x.Groups[1].Value + "p";
            string line = x.Groups[2].Value.Trim();
            string abs;
            try { abs = new Uri(baseUri, line).ToString(); }
            catch { continue; }

            if (res.All(v => v.Item1 != q))
                res.Add((q, abs));
        }

        return res;
    }
}
