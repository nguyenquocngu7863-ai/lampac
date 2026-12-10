using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace YouJizz;

public static class YouJizzTo
{
    public static string SiteHost = "https://www.youjizz.com";

    public static string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

    // ===== SORT (chi trang chu: moi sort la 1 path rieng) =====
    // /newest-clips/, /most-popular/, /top-rated-week/, /trending/,
    // /top-rated/, /top-rated-month/, /highdefinition/
    // Category/tag/search KHONG co sort (path khac hoan toan) -> khong co dong 2.
    public static readonly (string name, string key)[] Sorts =
    {
        ("Mới nhất", "newest-clips"),
        ("Phổ biến", "most-popular"),
        ("Đánh giá tuần", "top-rated-week"),
        ("Thịnh hành", "trending"),
        ("Đánh giá cao", "top-rated"),
        ("Đánh giá tháng", "top-rated-month"),
        ("Chất lượng cao", "highdefinition")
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

        return "mới nhất";
    }

    static string HomePath(string sort)
    {
        foreach (var o in Sorts)
            if (o.key == sort)
                return "/" + o.key + "/";

        return "/newest-clips/";
    }

    // ===== URL =====
    // search   /search/<kw>-<pg>.html
    // category /categories/<slug>-<pg>.html
    // tag      /tags/<slug>-<pg>.html
    // home     /<sort>/<pg>.html
    public static string ListUrl(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
            return host + "/search/" + HttpUtility.UrlEncode(search.Trim()) + "-" + pg + ".html";

        if (!string.IsNullOrWhiteSpace(c))
        {
            string cc = c.Trim().Trim('/');
            if (cc.StartsWith("categories/", StringComparison.OrdinalIgnoreCase))
                return host + "/categories/" + PathSlug(cc.Substring("categories/".Length)) + "-" + pg + ".html";
            if (cc.StartsWith("tags/", StringComparison.OrdinalIgnoreCase))
                return host + "/tags/" + PathSlug(cc.Substring("tags/".Length)) + "-" + pg + ".html";

            return host + "/categories/" + PathSlug(cc) + "-" + pg + ".html";
        }

        return host + HomePath(sort) + pg + ".html";
    }

    // slug co the chua dau cach ("ai generated") -> %20 trong path
    static string PathSlug(string s)
    {
        if (string.IsNullOrEmpty(s))
            return s;
        return HttpUtility.UrlPathEncode(s.Trim());
    }

    // ===== LIST =====
    // <div class="video-thumb" data-videoId="130268851">
    //   <a class="frame video" href="/videos/<slug>-<id>.html" data-clip="//cdn...-clip.mp4?...">
    //     <img data-original="//cdne-pics...jpg"> <span class="i-hd">HD</span>
    //   <div class="video-title"><a class="agego-content-title">Tên</a>
    //   <span class="time"><i ...></i>&nbsp;10:39</span>
    public static List<PlaylistItem> Playlist(string route, string html)
    {
        var items = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return items;

        var seen = new HashSet<string>();
        int pos = 0;

        while (true)
        {
            int i = html.IndexOf("class=\"video-thumb\"", pos, StringComparison.Ordinal);
            if (i < 0)
                break;

            int end = html.IndexOf("class=\"video-thumb\"", i + 10, StringComparison.Ordinal);
            string b = end < 0 ? html.Substring(i) : html.Substring(i, end - i);
            pos = end < 0 ? html.Length : end;

            var idm = Regex.Match(b, "data-videoId=\"(\\d+)\"");
            if (!idm.Success)
                continue;

            string id = idm.Groups[1].Value;
            if (!seen.Add(id))
                continue;

            var hm = Regex.Match(b, "class=\"frame video[^\"]*\"[^>]*href=\"([^\"]+)\"");
            if (!hm.Success)
                continue;

            string href = HttpUtility.HtmlDecode(hm.Groups[1].Value);

            string name = null;
            var tm = Regex.Match(b, "class=\"agego-content-title[^\"]*\"[^>]*>([^<]+)<");
            if (tm.Success)
                name = HttpUtility.HtmlDecode(tm.Groups[1].Value);

            if (string.IsNullOrWhiteSpace(name))
                continue;

            string picture = null;
            var pm = Regex.Match(b, "data-original=\"([^\"]+)\"");
            if (pm.Success)
                picture = Https(HttpUtility.HtmlDecode(pm.Groups[1].Value));

            string dur = null;
            var dm = Regex.Match(b, "class=\"time\"[^>]*>[\\s\\S]{0,120}?&nbsp;([\\d:]{4,8})");
            if (dm.Success)
                dur = dm.Groups[1].Value;

            string quality = null;
            if (Regex.IsMatch(b, "class=\"i-hd\""))
                quality = "HD";

            var item = new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                name = name.Trim(),
                picture = picture,
                time = dur,
                quality = quality,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "youjizz",
                    href = href,
                    image = picture
                }
            };

            var vm = Regex.Match(b, "data-clip=\"([^\"]+)\"");
            if (vm.Success)
                item.preview = Https(HttpUtility.HtmlDecode(vm.Groups[1].Value));

            items.Add(item);
        }

        return items;
    }

    public static int TotalPages(string html)
    {
        if (string.IsNullOrEmpty(html))
            return 1;

        var m = Regex.Match(html, "id=\"totalPageNumber\" value=\"(\\d+)\"");
        if (m.Success && int.TryParse(m.Groups[1].Value, out int n) && n > 0)
            return n;

        return 1;
    }

    // ===== TAXONOMY =====
    // The loai: chi co trong footer nav trang chu
    //   <a href="/categories/<slug>-1.html">ten</a>
    public static List<(string name, string slug)> Categories(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(html, "href=\"/categories/([^\"/]+?)-1\\.html\"[^>]*>([^<]{1,60})<"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (slug.Length == 0 || name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((name, slug));
        }

        return res;
    }

    // The: trang /tags (1 trang, ~12k muc)
    //   <a href="/tags/<slug>-1.html">ten</a>
    public static List<(string name, string slug)> Tags(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(html, "href=\"/tags/([^\"/]+?)-1\\.html\"[^>]*>([^<]{1,60})<"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (slug.Length == 0 || name.Length == 0 || slug == "&amp;nbsp;" || !seen.Add(slug))
                continue;

            res.Add((name, slug));
        }

        return res;
    }

    // ===== DETAIL / POPUP =====
    // <div class="tag-list ..."><ul><li><a href="/tags">Tags</a>:</li>
    //   <li><a href="/tags/<slug>-1.html">ten</a></li>...
    public static List<(string slug, string name)> Chips(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        int i = html.IndexOf("class=\"tag-list", StringComparison.Ordinal);
        if (i < 0)
            return res;

        int ul = html.IndexOf("<ul>", i, StringComparison.Ordinal);
        if (ul < 0)
            return res;

        int ue = html.IndexOf("</ul>", ul, StringComparison.Ordinal);
        if (ue < 0)
            ue = Math.Min(html.Length, ul + 8000);

        string blk = html.Substring(ul, ue - ul);
        var seen = new HashSet<string>();

        foreach (Match m in Regex.Matches(blk, "href=\"/tags/([^\"/]+?)-1\\.html\"[^>]*>([^<]{1,60})<"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((slug, name));
        }

        return res;
    }

    // ===== STREAM =====
    // var dataEncodings = [{"quality":"1080","filename":"//cdn/...-1080.mp4?...","name":"1080p"}]
    public static Dictionary<string, string> Qualities(string html)
    {
        var res = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return res;

        var m = Regex.Match(html, "var dataEncodings = (\\[[\\s\\S]*?\\]);", RegexOptions.Singleline);
        if (!m.Success)
            return res;

        try
        {
            using var doc = JsonDocument.Parse(m.Groups[1].Value);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return res;

            string auto = null;
            var hls = new List<(string name, string url)>();
            var mp4 = new List<(string name, string url)>();

            foreach (var e in doc.RootElement.EnumerateArray())
            {
                string name = Str(e, "name");
                string file = Str(e, "filename");
                if (string.IsNullOrEmpty(file))
                    continue;

                string url = Https(file);
                string path = file.Split('?')[0];

                if (path.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(name, "Auto", StringComparison.OrdinalIgnoreCase))
                        auto = url;
                    else if (!string.IsNullOrEmpty(name))
                        hls.Add((name, url));
                    continue;
                }

                if (!string.IsNullOrEmpty(name))
                    mp4.Add((name, url));
            }

            // CDN mp4 (cdne-mobile.youjizz.com) treo khi request "Range: bytes=0-" hoac khong Range
            // -> trinh phat browser bao "no supported source". HLS (abre-videos) khong bi loi nay
            // nen uu tien HLS; chi khi site khong co HLS moi dung mp4.
            foreach (var (name, url) in hls.Count > 0 ? hls : mp4)
            {
                string key = name;
                int n = 2;
                while (res.ContainsKey(key))
                    key = name + "-" + n++;
                res[key] = url;
            }

            if (auto != null)
                res["Auto"] = auto;
        }
        catch { }

        return res;
    }

    // ===== MENU =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/youjizz";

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

        // Sort chi dung o trang chu (moi sort la path rieng, category/tag/search khong co)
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

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, List<(string name, string slug)> tags)
    {
        host = host.TrimEnd('/');
        var res = new List<MenuItem>();

        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var c in categories)
                sub.Add(new MenuItem(c.name, host + "/youjizz?c=" + HttpUtility.UrlEncode("categories/" + c.slug)));

            res.Add(new MenuItem()
            {
                title = "Thể loại",
                playlist_url = "submenu",
                submenu = sub
            });
        }

        if (tags != null && tags.Count > 0)
            res.AddRange(TagBuckets(host, tags));

        return res;
    }

    // SISI chi hien 1 tang submenu -> cat tag thanh cac muc <=300
    public static List<MenuItem> TagBuckets(string host, List<(string name, string slug)> tags)
    {
        var res = new List<MenuItem>();
        if (tags == null || tags.Count == 0)
            return res;

        if (tags.Count <= 300)
        {
            var sub = new List<MenuItem>(tags.Count);
            foreach (var t in tags)
                sub.Add(new MenuItem(t.name, host + "/youjizz?c=" + HttpUtility.UrlEncode("tags/" + t.slug)));

            res.Add(new MenuItem()
            {
                title = $"Thẻ ({tags.Count:N0})",
                playlist_url = "submenu",
                submenu = sub
            });
            return res;
        }

        int buckets = (tags.Count + 299) / 300;
        for (int b = 0; b < buckets; b++)
        {
            int start = b * 300;
            int count = Math.Min(300, tags.Count - start);
            var sub = new List<MenuItem>(count);

            for (int i = start; i < start + count; i++)
                sub.Add(new MenuItem(tags[i].name, host + "/youjizz?c=" + HttpUtility.UrlEncode("tags/" + tags[i].slug)));

            string title = b == 0
                ? $"Thẻ 1-{count}"
                : $"Thẻ {start + 1}-{start + count}";

            res.Add(new MenuItem()
            {
                title = title,
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return res;
    }

    static string Https(string url)
    {
        if (string.IsNullOrEmpty(url))
            return url;
        if (url.StartsWith("//"))
            return "https:" + url;
        return url;
    }

    static string Str(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v))
            return null;

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()?.Replace("\\/", "/"),
            JsonValueKind.Number => v.ToString(),
            _ => null
        };
    }
}
