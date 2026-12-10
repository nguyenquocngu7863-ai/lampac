using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace BustyBus;

public static class BustyBusTo
{
    public static string SiteHost = "https://bustybus.com";

    public static string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

    const string Anchor = "class=\"b-thumb-item js-thumb-item js-thumb\"";

    // ===== SORT (chi trang chu, moi sort la 1 path rieng) =====
    // /new-videos/, /best-videos/, /hot/ (trang 1 la "/", trang n la "/hot/<n>/")
    public static readonly (string name, string key)[] Sorts =
    {
        ("Mới nhất", "new-videos"),
        ("Hay nhất", "best-videos"),
        ("Thịnh hành", "hot")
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
    // search   /search/<kw>/<pg>/
    // category /videos/<slug>/<pg>/
    // pornstar /pornstar/<slug>/<pg>/
    // channel  /channels/<slug>/<pg>/
    // home     /<sort>/<pg>/
    public static string ListUrl(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
            return host + "/search/" + Slug(search) + "/" + Page(pg);

        if (!string.IsNullOrWhiteSpace(c))
        {
            string cc = c.Trim();
            string path = "/videos/";

            if (cc.StartsWith("ps:", StringComparison.OrdinalIgnoreCase))
            {
                path = "/pornstar/";
                cc = cc.Substring(3);
            }
            else if (cc.StartsWith("ch:", StringComparison.OrdinalIgnoreCase))
            {
                path = "/channels/";
                cc = cc.Substring(3);
            }
            else if (cc.StartsWith("cat:", StringComparison.OrdinalIgnoreCase))
                cc = cc.Substring(4);

            return host + path + cc.Trim('/') + "/" + Page(pg);
        }

        if (sort == "new-videos" || sort == "best-videos")
            return host + "/" + sort + "/" + Page(pg);

        return pg == 1 ? host + "/" : host + "/hot/" + pg + "/";
    }

    static string Page(int pg) => pg > 1 ? pg + "/" : "";

    // "big ass" -> "big-ass"; giu chu so
    static string Slug(string s)
    {
        s = (s ?? "").Trim().ToLowerInvariant();
        s = Regex.Replace(s, "[^a-z0-9]+", "-");
        return s.Trim('-');
    }

    // ===== LIST =====
    // <div class="b-thumb-item js-thumb-item js-thumb">
    //   <a class="js-gallery-stats js-gallery-link" href="/video?play=<id>" ... title="Ten">
    //     <img data-src="https://icdn05.bustybus.com/...jpg">
    //     <div class="f-right b-thumb-item__duration"><span>12:00</span></div>
    //   <div class="b-thumb-item__title js-gallery-title">Ten</div>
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

        var seen = new HashSet<string>();
        int pos = start;

        while (true)
        {
            int i = html.IndexOf(Anchor, pos, StringComparison.Ordinal);
            if (i < 0)
                break;

            int end = html.IndexOf(Anchor, i + Anchor.Length, StringComparison.Ordinal);
            string b = end < 0 ? html.Substring(i) : html.Substring(i, end - i);
            pos = end < 0 ? html.Length : end;

            var hm = Regex.Match(b, "href=\"(/video\\?play=(\\d+))\"");
            if (!hm.Success)
                continue;

            string href = HttpUtility.HtmlDecode(hm.Groups[1].Value);
            string id = hm.Groups[2].Value;
            if (!seen.Add(id))
                continue;

            string name = null;
            var tm = Regex.Match(b, "title=\"([^\"]{1,300})\"");
            if (tm.Success)
                name = HttpUtility.HtmlDecode(tm.Groups[1].Value);

            if (string.IsNullOrWhiteSpace(name))
            {
                var nm = Regex.Match(b, "class=\"b-thumb-item__title js-gallery-title\"[^>]*>([\\s\\S]{1,400}?)</div>");
                if (nm.Success)
                    name = Strip(nm.Groups[1].Value);
            }

            if (string.IsNullOrWhiteSpace(name))
                continue;

            string picture = null;
            var pm = Regex.Match(b, "data-src=\"([^\"]+)\"");
            if (pm.Success)
                picture = Https(HttpUtility.HtmlDecode(pm.Groups[1].Value));

            string dur = null;
            var dm = Regex.Match(b, "b-thumb-item__duration\"[^>]*>\\s*<span>([\\d:]{4,8})</span>");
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
                    site = "bustybus",
                    href = href,
                    image = picture
                }
            });
        }

        return items;
    }

    // Phan trang: site chi co nut "Next" (khong co tong so trang)
    public static int Pages(string html, int pg)
        => Regex.IsMatch(html ?? "", "b-pagination__next", RegexOptions.IgnoreCase) ? pg + 1 : pg;

    // ===== TAXONOMY =====
    // /videos-by-categories/ : <a href="/videos/<slug>/" ...>Ten</a>
    public static List<(string name, string slug)> Categories(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(html, "<a href=\"/videos/([^\"'/]+)/\"[^>]*>([^<]{1,80})</a>"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (slug.Length == 0 || name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((name, slug));
        }

        return res;
    }

    // /videos-by-pornstars/ : <li><a href="/pornstar/<slug>/">Ten</a></li>
    public static List<(string name, string slug)> Pornstars(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(html, "<a href=\"/pornstar/([^\"'/]+)/\"[^>]*>([^<]{1,80})</a>"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (slug.Length == 0 || name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((name, slug));
        }

        return res;
    }

    // /channels/ : <a class="js-channel-stats" title="Ten" href="/channels/<slug>/">
    public static List<(string name, string slug)> Channels(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(html, "js-channel-stats\"[^>]*?title=\"([^\"]+)\"[^>]*?href=\"/channels/([^\"'/]+)/\""))
        {
            string name = HttpUtility.HtmlDecode(m.Groups[1].Value).Trim();
            string slug = m.Groups[2].Value;
            if (slug.Length == 0 || name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((name, slug));
        }

        return res;
    }

    // ===== POPUP (chips the loai cua 1 video) =====
    // <div class="b-links-cloud b-links-cloud--gallery"> ... <a href="/videos/<slug>/" title="Ten">
    public static List<(string slug, string name)> Chips(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        int i = html.IndexOf("b-links-cloud--gallery", StringComparison.Ordinal);
        if (i < 0)
            return res;

        string blk = html.Substring(i, Math.Min(4000, html.Length - i));
        var seen = new HashSet<string>();

        foreach (Match m in Regex.Matches(blk, "<a href=\"/videos/([^\"'/]+)/\" title=\"([^\"]+)\""))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (slug.Length == 0 || name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((slug, name));
        }

        return res;
    }

    // ===== STREAM =====
    // <video id="video" ...><source src="https://vcdn02.bustybus.com/key%3D...%2Cend%3D.../xxx.mp4" type="video/mp4">
    // key co han (data-url-exp) -> phai fetch lai trang moi lan het cache
    public static Dictionary<string, string> Qualities(string html)
    {
        var res = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return res;

        var m = Regex.Match(html, "<source\\s+src=\"(https?://[^\"]+?)\"[^>]*type=\"video/mp4\"");
        if (!m.Success)
            m = Regex.Match(html, "<source\\s+src=\"(https?://[^\"]+\\.mp4[^\"]*)\"");

        if (m.Success)
            res["Auto"] = HttpUtility.HtmlDecode(m.Groups[1].Value);

        return res;
    }

    // ===== MENU =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/bustybus";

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

        // Sort chi dung o trang chu (category/search khong co sort rieng)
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

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories,
        List<(string name, string slug)> pornstars, List<(string name, string slug)> channels)
    {
        host = host.TrimEnd('/');
        var res = new List<MenuItem>();

        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, host + "/bustybus?c=" + HttpUtility.UrlEncode("cat:" + x.slug)));

            res.Add(new MenuItem()
            {
                title = $"Thể loại ({categories.Count:N0})",
                playlist_url = "submenu",
                submenu = sub
            });
        }

        if (pornstars != null && pornstars.Count > 0)
            res.AddRange(Buckets(host, pornstars, "ps:", "Diễn viên"));

        if (channels != null && channels.Count > 0)
        {
            var sub = new List<MenuItem>(channels.Count);
            foreach (var x in channels)
                sub.Add(new MenuItem(x.name, host + "/bustybus?c=" + HttpUtility.UrlEncode("ch:" + x.slug)));

            res.Add(new MenuItem()
            {
                title = $"Kênh ({channels.Count:N0})",
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return res;
    }

    // SISI chi hien 1 tang submenu -> cat danh sach dai thanh cac muc <=300
    static List<MenuItem> Buckets(string host, List<(string name, string slug)> list, string prefix, string label)
    {
        var res = new List<MenuItem>();
        if (list == null || list.Count == 0)
            return res;

        if (list.Count <= 300)
        {
            var sub = new List<MenuItem>(list.Count);
            foreach (var x in list)
                sub.Add(new MenuItem(x.name, host + "/bustybus?c=" + HttpUtility.UrlEncode(prefix + x.slug)));

            res.Add(new MenuItem()
            {
                title = $"{label} ({list.Count:N0})",
                playlist_url = "submenu",
                submenu = sub
            });
            return res;
        }

        int buckets = (list.Count + 299) / 300;
        for (int b = 0; b < buckets; b++)
        {
            int start = b * 300;
            int count = Math.Min(300, list.Count - start);
            var sub = new List<MenuItem>(count);

            for (int i = start; i < start + count; i++)
                sub.Add(new MenuItem(list[i].name, host + "/bustybus?c=" + HttpUtility.UrlEncode(prefix + list[i].slug)));

            res.Add(new MenuItem()
            {
                title = $"{label} {start + 1}-{start + count}",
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
