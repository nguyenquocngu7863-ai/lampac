using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace SunPorno;

public static class SunPornoTo
{
    public static string SiteHost = "https://www.sunporno.com";

    public static string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36";

    // ===== SORT (KVS: moi sort la 1 path rieng) =====
    // trang 1: "/" (trending) · /top-rated/
    // trang n: /trending/<n>/ · /top-rated/<n>/
    public static readonly (string name, string key)[] Sorts =
    {
        ("Thịnh hành", "trending"),
        ("Đánh giá cao", "top-rated")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return null;

        sort = sort.Trim().ToLowerInvariant();
        foreach (var o in Sorts)
            if (o.key == sort)
                return o.key;

        return null;
    }

    public static string SortLabel(string sort)
    {
        foreach (var o in Sorts)
            if (o.key == sort)
                return o.name.ToLowerInvariant();

        return "thịnh hành";
    }

    // ===== URL =====
    // search  /search/<kw>/            (site khong phan trang search)
    // tag     /tags/<slug>/<pg>/
    // home    /<sort>/<pg>/
    public static string ListUrl(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        // /search/<q>/ 301 -> /s/<q>/ (http) nen di thang /s/<q>/
        if (!string.IsNullOrWhiteSpace(search))
            return host + "/s/" + Slug(search) + "/";

        if (!string.IsNullOrWhiteSpace(c))
        {
            string cc = c.Trim();
            if (cc.StartsWith("tag:", StringComparison.OrdinalIgnoreCase))
                cc = cc.Substring(4);

            return host + "/tags/" + cc.Trim('/') + "/" + (pg > 1 ? pg + "/" : "");
        }

        if (sort == "top-rated")
            return host + "/top-rated/" + (pg > 1 ? pg + "/" : "");

        // "/" la trang landing chi co 9 item -> luon dung /trending/<pg>/
        return host + "/trending/" + (pg > 1 ? pg + "/" : "");
    }

    public static string TagUrl(string host, string name)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        return host.TrimEnd('/') + "/tags/" + Slug(name) + "/";
    }

    // "big ass" -> "big-ass"; giu chu so
    static string Slug(string s)
    {
        s = (s ?? "").Trim().ToLowerInvariant();
        s = Regex.Replace(s, "[^a-z0-9]+", "-");
        return s.Trim('-');
    }

    // ===== LIST =====
    // Co 2 kieu markup:
    //   trang chu:   <div class="item"> <a href=".../v/<id>/<slug>/" title="..">
    //   trang list:  <a class="item drclass" href=".../v/<id>/<slug>/" title="..">
    //   ca hai: <div class="video-title">Ten</div>, <img src="..jpg">, <div class="duration">
    public static List<PlaylistItem> Playlist(string route, string html, string from = null)
    {
        var items = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return items;

        int start = 0;
        if (!string.IsNullOrEmpty(from))
        {
            int i = html.IndexOf(from, StringComparison.Ordinal);
            if (i >= 0)
                start = i;
        }

        string body = start > 0 ? html.Substring(start) : html;

        var anchors = Regex.Matches(body,
            "<a[^>]+href=\"(?:https?://(?:www\\.)?sunporno\\.com)?(/v/(\\d+)/[^\"'/]+/)\"");

        var seen = new HashSet<string>();

        for (int n = 0; n < anchors.Count; n++)
        {
            var m = anchors[n];
            string href = HttpUtility.HtmlDecode(m.Groups[1].Value);
            string id = m.Groups[2].Value;
            if (!seen.Add(id))
                continue;

            int begin = m.Index;
            int end = Math.Min(begin + 1600, body.Length);
            if (n + 1 < anchors.Count && anchors[n + 1].Index < end)
                end = anchors[n + 1].Index;

            string b = body.Substring(begin, end - begin);

            string name = null;
            var nm = Regex.Match(b, "class=\"video-title\"[^>]*>([\\s\\S]{1,400}?)</div>");
            if (nm.Success)
                name = Strip(nm.Groups[1].Value);

            if (string.IsNullOrWhiteSpace(name))
            {
                var tm = Regex.Match(b, "title=\"([^\"]{1,300})\"");
                if (tm.Success)
                    name = HttpUtility.HtmlDecode(tm.Groups[1].Value).Replace("Porn Videos", "").Trim();
            }

            if (string.IsNullOrWhiteSpace(name))
                continue;

            string picture = null;
            var pm = Regex.Match(b, "<img[^>]+src=\"(https?://[^\"]+?\\.(?:jpg|jpeg|png|webp)[^\"]*)\"");
            if (pm.Success)
                picture = Https(HttpUtility.HtmlDecode(pm.Groups[1].Value));

            string dur = null;
            var dm = Regex.Match(b, "class=\"duration\"[^>]*>\\s*([\\d:]{3,8})\\s*<");
            if (dm.Success)
                dur = dm.Groups[1].Value;

            items.Add(new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                name = name.Trim(),
                picture = picture,
                time = dur,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "sunporno",
                    href = href,
                    image = picture
                }
            });
        }

        return items;
    }

    // Phan trang: pager co "/trending/<n>/", "/top-rated/<n>/", "/tags/<slug>/<n>/"
    public static int Pages(string html, int pg)
    {
        int max = pg;
        foreach (Match m in Regex.Matches(html ?? "", "/(?:trending|top-rated|tags/[^\"'/]+)/(\\d+)/"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max)
                max = n;
        }

        return max;
    }

    // ===== TAXONOMY =====
    // Home co khoi "tags-cloud-box" voi ~30 tag pho bien
    public static List<(string name, string slug)> Tags(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        int i = html.IndexOf("tags-cloud-box", StringComparison.Ordinal);
        if (i < 0)
            return res;

        string blk = html.Substring(i, Math.Min(8000, html.Length - i));
        var seen = new HashSet<string>();

        foreach (Match m in Regex.Matches(blk, "href=\"https?://(?:www\\.)?sunporno\\.com/tags/([^\"'/]+)/\"[^>]*>\\s*([^<]{1,40}?)\\s*<"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (slug.Length == 0 || name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((name, slug));
        }

        return res;
    }

    // ===== POPUP (chips tag cua 1 video) =====
    // video_tags: 'gangbang, russian, anal'
    public static List<(string slug, string name)> Chips(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var m = Regex.Match(html, "video_tags:\\s*'([^']*)'");
        if (!m.Success)
            return res;

        foreach (string part in m.Groups[1].Value.Split(','))
        {
            string name = part.Trim();
            if (name.Length == 0 || name == "-")
                continue;

            // "teen (18+)" -> "teen-18"
            string slug = Slug(Regex.Replace(name, "\\([^)]*\\)", " "));
            if (slug.Length == 0)
                continue;

            res.Add((slug, name));
        }

        return res;
    }

    // ===== STREAM =====
    // video_url: '.../88281.mp4/?v-acctoken=...'  (480p)
    // video_alt_url: '...hd.mp4' (720p, co khi = "/?login" => bo)
    public static Dictionary<string, string> Qualities(string html)
    {
        var res = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return res;

        var txt = Regex.Match(html, "video_url_text:\\s*'([^']+)'");
        var url = Regex.Match(html, "video_url:\\s*'([^']+)'");
        if (url.Success && url.Groups[1].Value.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            res[Label(txt, "480p")] = HttpUtility.HtmlDecode(url.Groups[1].Value);

        // video_alt_url co the la "/?login" (720p chi cho member) -> bo qua
        var atxt = Regex.Match(html, "video_alt_url_text:\\s*'([^']+)'");
        var aurl = Regex.Match(html, "video_alt_url:\\s*'([^']+)'");
        if (aurl.Success)
        {
            string alt = HttpUtility.HtmlDecode(aurl.Groups[1].Value);
            if (alt.StartsWith("http", StringComparison.OrdinalIgnoreCase) && alt.Contains(".mp4"))
                res[Label(atxt, "720p")] = alt;
        }

        return res;
    }

    static string Label(Match m, string fallback)
        => m.Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : fallback;

    // ===== MENU =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/sunporno";

        string link(string s)
        {
            string q;
            if (!string.IsNullOrWhiteSpace(search))
                q = "search=" + HttpUtility.UrlEncode(search);
            else if (!string.IsNullOrWhiteSpace(c))
                q = "c=" + HttpUtility.UrlEncode(c);
            else
                q = "";

            if (!string.IsNullOrEmpty(s))
                q += (q.Length == 0 ? "" : "&") + "sort=" + HttpUtility.UrlEncode(s);

            return q.Length == 0 ? root : root + "?" + q;
        }

        var res = new List<MenuItem>(2)
        {
            new MenuItem()
            {
                title = "Tìm kiếm", search_on = "search_on", playlist_url = root
            }
        };

        // Sort chi dung o trang chu (tag/search khong co sort rieng)
        if (string.IsNullOrWhiteSpace(search) && string.IsNullOrWhiteSpace(c))
        {
            var sub = new List<MenuItem>(Sorts.Length);
            foreach (var o in Sorts)
                sub.Add(new MenuItem(o.name, link(o.key)));

            res.Add(new MenuItem()
            {
                title = $"Sắp xếp: {SortLabel(sort)}",
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return res;
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> tags)
    {
        host = host.TrimEnd('/');
        var res = new List<MenuItem>();

        if (tags != null && tags.Count > 0)
        {
            var sub = new List<MenuItem>(tags.Count);
            foreach (var x in tags)
                sub.Add(new MenuItem(x.name, host + "/sunporno?c=" + HttpUtility.UrlEncode("tag:" + x.slug)));

            res.Add(new MenuItem()
            {
                title = $"Thể loại ({tags.Count:N0})",
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return res;
    }

    static string Strip(string s)
    {
        s = Regex.Replace(s ?? "", "<[^>]+>", " ");
        return HttpUtility.HtmlDecode(s).Trim();
    }

    static string Https(string url)
    {
        if (string.IsNullOrEmpty(url))
            return url;
        if (url.StartsWith("//"))
            return "https:" + url;
        return url;
    }
}
