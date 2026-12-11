using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace Xozilla;

public static class XozillaTo
{
    public static string SiteHost = "https://www.xozilla.com";

    public static string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36";

    // ===== SORT (KVS: moi sort la 1 path rieng) =====
    public static readonly (string name, string key)[] Sorts =
    {
        ("Mới nhất", "latest-updates"),
        ("Đánh giá cao", "top-rated"),
        ("Xem nhiều", "most-popular")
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

    // ===== URL =====
    // search   /search/<kw>/            (site khong phan trang search)
    // category /categories/<slug>/<pg>/
    // home     /<sort>/<pg>/
    public static string ListUrl(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
            return host + "/search/" + Slug(search) + "/";

        if (!string.IsNullOrWhiteSpace(c))
        {
            string cc = c.Trim();
            if (cc.StartsWith("cat:", StringComparison.OrdinalIgnoreCase))
                cc = cc.Substring(4);

            return host + "/categories/" + cc.Trim('/') + "/" + (pg > 1 ? pg + "/" : "");
        }

        if (string.IsNullOrEmpty(sort))
            sort = "latest-updates";

        return host + "/" + sort + "/" + (pg > 1 ? pg + "/" : "");
    }

    public static string TagUrl(string host, string name)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        return host.TrimEnd('/') + "/categories/" + Slug(name) + "/";
    }

    // "big ass" -> "big-ass"; giu chu so
    static string Slug(string s)
    {
        s = (s ?? "").Trim().ToLowerInvariant();
        s = Regex.Replace(s, "[^a-z0-9]+", "-");
        return s.Trim('-');
    }

    // ===== LIST =====
    // <a href="https://www.xozilla.com/videos/<id>/<slug>/" class="item" ...>
    //   <div class="img ithumb">
    //     <img ... data-original="https://i.xozilla.com/.../300x169/4.jpg">
    //     <div class="duration">18m:10s</div>
    //   <strong class="title">Ten</strong>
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
            "<a[^>]+href=\"(?:https?://(?:www\\.)?xozilla\\.com)?(/videos/(\\d+)/[^\"'/]+/)\"");


        var seen = new HashSet<string>();

        for (int n = 0; n < anchors.Count; n++)
        {
            var m = anchors[n];
            string href = HttpUtility.HtmlDecode(m.Groups[1].Value);
            string id = m.Groups[2].Value;
            if (!seen.Add(id))
                continue;

            int begin = m.Index;
            int end = Math.Min(begin + 6000, body.Length);
            if (n + 1 < anchors.Count && anchors[n + 1].Index < end)
                end = anchors[n + 1].Index;

            string b = body.Substring(begin, end - begin);

            string name = null;
            var nm = Regex.Match(b, "class=\"title\"[^>]*>([\\s\\S]{1,400}?)</strong>");
            if (nm.Success)
                name = Strip(nm.Groups[1].Value);

            if (string.IsNullOrWhiteSpace(name))
            {
                var tm = Regex.Match(b, "title=\"([^\"]{1,300})\"");
                if (tm.Success)
                    name = HttpUtility.HtmlDecode(tm.Groups[1].Value).Trim();
            }


            if (string.IsNullOrWhiteSpace(name))
                continue;

            string picture = null;
            var pm = Regex.Match(b, "data-original=\"(https?://[^\"]+?\\.(?:jpg|jpeg|png|webp)[^\"]*)\"");
            if (!pm.Success)
                pm = Regex.Match(b, "<img[^>]+src=\"(https?://[^\"]+?\\.(?:jpg|jpeg|png|webp)[^\"]*)\"");

            if (pm.Success)
                picture = Https(HttpUtility.HtmlDecode(pm.Groups[1].Value));

            string dur = null;
            var dm = Regex.Match(b, "class=\"duration\"[^>]*>\\s*([\\dmhs:]{3,10})\\s*<");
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
                    site = "xozilla",
                    href = href,
                    image = picture
                }
            });
        }

        return items;
    }

    // Pager: /<sort>/<n>/ hoac /categories/<slug>/<n>/
    // Category khong in pager -> con item thi coi nhu con trang sau
    public static int Pages(string html, int pg, int count)
    {
        int max = pg;
        foreach (Match m in Regex.Matches(html ?? "", "/(?:latest-updates|top-rated|most-popular|categories/[^\"'/]+)/(\\d+)/"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max)
                max = n;
        }

        // pager AJAX cua category chi co data-parameters="...;from:02"
        foreach (Match m in Regex.Matches(html ?? "", "from:(\\d+)"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max)
                max = n;
        }

        if (max == pg && count >= 60)
            max = pg + 1;

        return max;
    }

    // ===== TAXONOMY =====
    // /categories/ : <a href="/categories/<slug>/">Ten</a>
    public static List<(string name, string slug)> Categories(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(html, "href=\"https?://(?:www\\.)?xozilla\\.com/categories/([^\"'/]+)/\"[^>]*>\\s*([^<]{1,60}?)\\s*<"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (slug.Length == 0 || name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((name, slug));
        }

        return res;
    }

    // ===== POPUP (chips the loai cua 1 video) =====
    // video_categories: 'Big Ass, Big Tits, Mature' -> slug = lowercase, space -> '-'
    public static List<(string slug, string name)> Chips(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var m = Regex.Match(html, "video_categories:\\s*'([^']*)'");
        if (!m.Success)
            return res;

        var seen = new HashSet<string>();
        foreach (string part in m.Groups[1].Value.Split(','))
        {
            string name = part.Trim();
            if (name.Length == 0 || name == "-")
                continue;

            string slug = Slug(name);
            if (slug.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((slug, name));
        }

        return res;
    }

    // ===== STREAM =====
    // video_url: '.../849822.mp4/?v-acctoken=...'      (SD)
    // video_alt_url: '.../849822hd.mp4/?v-acctoken=...' (HD)
    public static Dictionary<string, string> Qualities(string html)
    {
        var res = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return res;

        Add(res, html, "video_url", "video_url_text", "480p");
        Add(res, html, "video_alt_url", "video_alt_url_text", "720p");

        return res;
    }

    static void Add(Dictionary<string, string> res, string html, string urlKey, string textKey, string fallback)
    {
        var u = Regex.Match(html, urlKey + ":\\s*'([^']+)'");
        if (!u.Success)
            return;

        string url = HttpUtility.HtmlDecode(u.Groups[1].Value);
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || !url.Contains(".mp4"))
            return;

        var t = Regex.Match(html, textKey + ":\\s*'([^']+)'");
        string label = t.Success && t.Groups[1].Value.Length > 0 ? t.Groups[1].Value : fallback;
        res[label] = url;
    }

    // ===== MENU =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/xozilla";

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

        // Sort chi dung o trang chu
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

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories)
    {
        host = host.TrimEnd('/');
        var res = new List<MenuItem>();

        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, host + "/xozilla?c=" + HttpUtility.UrlEncode("cat:" + x.slug)));

            res.Add(new MenuItem()
            {
                title = $"Thể loại ({categories.Count:N0})",
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return res;
    }

    // xozilla chan TLS client cua .NET (httpHydra tra rong) -> lay HTML bang curl_cffi
    public static async Task<string> CffiGet(string url, string referer = null, int maxTime = 25)
    {
        if (string.IsNullOrEmpty(url))
            return null;

        string code =
            "import sys\n"
            + "from curl_cffi import requests as rq\n"
            + "u=sys.argv[1];ref=sys.argv[2];to=int(sys.argv[3])\n"
            + "r=rq.get(u,impersonate='chrome124',timeout=to,headers={'Referer':ref,'Accept':'text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8','Accept-Language':'en-US,en;q=0.9'})\n"
            + "sys.stdout.write(r.text)\n";

        return await RunPython(code, new[] { url, referer ?? "", Math.Max(5, maxTime).ToString() });
    }

    static async Task<string> RunPython(string code, string[] args)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                psi.Environment.Remove("LD_PRELOAD");
                psi.Environment.Remove("LD_LIBRARY_PATH");
                string py = "/data/data/com.termux/files/usr/bin/python3";
                psi.FileName = File.Exists(py) ? py : "python3";
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add(code);
                foreach (var a in args)
                    psi.ArgumentList.Add(a);

                using var p = Process.Start(psi);
                if (p == null)
                    return null;

                string stdout = await p.StandardOutput.ReadToEndAsync();
                await p.WaitForExitAsync();

                if (p.ExitCode == 0 && !string.IsNullOrWhiteSpace(stdout))
                    return stdout;
            }
            catch { }

            await Task.Delay(400);
        }

        return null;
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
