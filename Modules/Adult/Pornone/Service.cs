using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace Pornone;

public static class PornoneTo
{
    // Đo 2026-12-09: host `www.pornone.com` bị ERR_CONNECTION_CLOSED / SSL_connect closed,
    // chỉ `pornone.com` (không www) phản hồi => dùng host trần.
    public const string SiteHost = "https://pornone.com";
    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    static string Decode(string value) => HttpUtility.HtmlDecode(value ?? "").Trim();

    public static bool IsAllowedLabel(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        return !Regex.IsMatch(value, @"[\u0400-\u04FF\u0370-\u03FF\u4E00-\u9FFF\u3040-\u30FF\uAC00-\uD7AF\u0E00-\u0E7F\u0600-\u06FF\u0590-\u05FF]");
    }

    // Đo 2026-12-09 (Chrome thật):
    //   home      /            trang 2: /2/
    //   category  /<slug>/     trang 2: /<slug>/2/
    //   search    /search?q=<q>[&page=N]
    //   sort      /<sort>/week/<pg>/ KHÔNG đổi thứ tự (đo 35/35 y hệt) => module không có sort
    public static string Uri(string host, string search, string c, int pg)
    {
        host = string.IsNullOrWhiteSpace(host) ? SiteHost : host.TrimEnd('/');
        if (pg < 1) pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
            return host + "/search?q=" + HttpUtility.UrlEncode(search.Trim()) + (pg > 1 ? "&page=" + pg : "");

        string path = (c ?? "").Trim().Trim('/');
        if (path.Length == 0)
            return pg > 1 ? host + "/" + pg + "/" : host + "/";

        return host + "/" + path + "/" + (pg > 1 ? pg + "/" : "");
    }

    public static List<PlaylistItem> Playlist(string route, string html)
    {
        var list = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html)) return list;

        // Đo 2026-12-09: khi search không có kết quả, site in "No results found for this criteria."
        // rồi chèn block "Popular Videos" bên dưới => nếu không chặn, module trả nhầm video phổ biến.
        if (html.Contains("No results found", StringComparison.OrdinalIgnoreCase))
            return list;

        var cards = Regex.Matches(html, @"<a\s+href=""(https?://(?:www\.)?pornone\.com/[^""]+)""\s+class=""popbop vidLinkFX[^""]*""", RegexOptions.IgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            // Đo 2026-12-09: card category hay dính fragment xem-tiếp `#r163` / `#t1`.
            // Nếu để nguyên, client decode `%23` -> `#` thành fragment của URL video.mp4
            // => cắt mất `&q=...` => server nhận q rỗng => 503 "stream_links" (category không phát).
            string href = card.Groups[1].Value;
            int hash = href.IndexOf('#');
            if (hash >= 0) href = href.Substring(0, hash);
            if (!seen.Add(href)) continue;
            if (href.Contains("/shorts/", StringComparison.OrdinalIgnoreCase)) continue;

            int start = card.Index;
            int end = i + 1 < cards.Count ? cards[i + 1].Index : Math.Min(html.Length, start + 4000);
            if (end - start > 4000) end = start + 4000;
            string block = html.Substring(start, end - start);

            var nameMatch = Regex.Match(block, @"<div\s+class=""videotitle\s*""[^>]*>(.*?)</div>", RegexOptions.Singleline);
            if (!nameMatch.Success) continue;
            string name = Regex.Replace(Decode(Decode(Regex.Replace(nameMatch.Groups[1].Value, "<[^>]+>", " "))), @"\s+", " ").Trim();
            if (string.IsNullOrEmpty(name)) continue;

            string poster = null;
            var img = Regex.Match(block, @"<img\b[^>]*\bclass=""[^""]*(?:imgvideo|thumbimg)[^""]*""[^>]*>", RegexOptions.IgnoreCase);
            if (img.Success)
            {
                var src = Regex.Match(img.Value, @"\bsrc=""([^""]+)""", RegexOptions.IgnoreCase);
                if (src.Success && src.Groups[1].Value.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    poster = Decode(src.Groups[1].Value);
            }

            string duration = null;
            // durlabel chứa <img hd.svg> trước con số => phải bỏ qua thẻ.
            var dur = Regex.Match(block, @"<span\s+class=""durlabel""[^>]*>(?:\s*<img[^>]*>)?\s*([0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)", RegexOptions.IgnoreCase);
            if (dur.Success) duration = dur.Groups[1].Value;

            list.Add(new PlaylistItem
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                name = name,
                picture = poster,
                time = duration,
                json = true,
                // Thiếu bookmark => sisi.js menu() return sớm (if (!card_data.bookmark) return)
                // => popup long-press KHÔNG hiện. Bắt buộc phải có.
                bookmark = new Bookmark()
                {
                    site = "pornone",
                    href = href,
                    image = poster
                }
            });
        }
        return list;
    }

    // Phân trang: site KHÔNG có nút "last"/tổng số trang, chỉ có <link rel="next">
    // trỏ trang kế. Trả pg+1 khi còn next để SISI load tiếp; hết next thì trả pg
    // (trang thực sự cuối). Trước đây hardcode 1/2 nên mọi row dừng sau ~2 trang.
    public static int Pages(string html, int pg)
    {
        if (string.IsNullOrEmpty(html))
            return pg;
        return Regex.IsMatch(html, @"rel=""next""", RegexOptions.IgnoreCase) ? pg + 1 : pg;
    }

    // /categories/ — mỗi mục: <a href="/slug/" class="popbop relative ..."> ... <p ...>Name</p>
    public static List<(string slug, string name)> Categories(string html)
    {
        var result = new List<(string, string)>();
        if (string.IsNullOrEmpty(html)) return result;

        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "categories", "channels", "pornstars", "shorts", "newest", "login", "register",
            "terms", "privacy", "dmca", "contact", "cookie-policy", "18usc2257", "submitted",
            "search", "de", "fr", "es", "it", "pt", "ru", "jp", "ar", "au", "mx"
        };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(html,
            @"<a\s+href=""/([a-z0-9-]+)/""\s+class=""popbop[^""]*""(.*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string slug = m.Groups[1].Value;
            if (reserved.Contains(slug) || !seen.Add(slug)) continue;

            string body = m.Groups[2].Value;
            string name = null;
            var p = Regex.Match(body, @"<p\b[^>]*>(.*?)</p>", RegexOptions.Singleline);
            if (p.Success) name = Regex.Replace(Decode(Regex.Replace(p.Groups[1].Value, "<[^>]+>", " ")), @"\s+", " ").Trim();
            if (string.IsNullOrEmpty(name))
            {
                var alt = Regex.Match(body, @"alt=""Video category ([^""]+)""", RegexOptions.IgnoreCase);
                if (alt.Success) name = Decode(alt.Groups[1].Value);
            }
            if (string.IsNullOrEmpty(name) || !IsAllowedLabel(name)) continue;
            result.Add((slug, name));
        }
        return result;
    }

    public static List<MenuItem> CategoryMenu(string host, List<(string slug, string name)> cats)
    {
        var result = new List<MenuItem>();
        var groups = cats
            .Where(x => !string.IsNullOrWhiteSpace(x.name) && !string.IsNullOrWhiteSpace(x.slug))
            .OrderBy(x => x.name, StringComparer.OrdinalIgnoreCase)
            .GroupBy(x => char.ToUpperInvariant(x.name[0]).ToString())
            .OrderBy(g => g.Key, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            int part = 0;
            foreach (var batch in group.Chunk(240))
            {
                part++;
                var items = batch.Select(x => new MenuItem(x.name, host.TrimEnd('/') + "/pornone?c=" + HttpUtility.UrlEncode(x.slug))).ToList();
                string title = group.Count() <= 240 ? "Thể loại " + group.Key : "Thể loại " + group.Key + " " + part;
                result.Add(new MenuItem { title = title, playlist_url = "submenu", submenu = items });
            }
        }
        return result;
    }

    // Chips popup: khối #pageinfo trên trang detail (Categories + Pornstars)
    public static List<(string kind, string slug, string name)> Chips(string html)
    {
        var chips = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html)) return chips;

        int start = html.IndexOf("id=\"pageinfo\"", StringComparison.OrdinalIgnoreCase);
        if (start < 0) start = html.IndexOf("id='pageinfo'", StringComparison.OrdinalIgnoreCase);
        string section = start >= 0 ? html.Substring(start, Math.Min(12000, html.Length - start)) : html;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(section,
            @"<a\b[^>]*id=['""]cat\d+['""][^>]*href=""/([^""]+)""[^>]*>(.*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string slug = m.Groups[1].Value.Trim('/');
            string name = Regex.Replace(Decode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ")), @"\s+", " ").Trim().TrimEnd(',');
            if (string.IsNullOrEmpty(slug) || slug == "" || string.IsNullOrEmpty(name)) continue;
            if (!IsAllowedLabel(name) || !seen.Add("tag:" + slug)) continue;
            chips.Add(("tag", slug, name));
        }

        foreach (Match m in Regex.Matches(section,
            @"<a\b[^>]*href=""/(?:pornstars|models)/([^""]+)""[^>]*>(.*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string slug = m.Groups[1].Value.Trim('/');
            string name = Regex.Replace(Decode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ")), @"\s+", " ").Trim();
            if (string.IsNullOrEmpty(name) || !IsAllowedLabel(name) || !seen.Add("model:" + slug)) continue;
            chips.Add(("model", slug, name));
        }
        return chips;
    }

    // Detail: <source src="..." label="720p" res="720"> — mỗi quality là 1 file mp4 riêng.
    public static List<(string url, string label)> Streams(string html)
    {
        var result = new List<(string, string)>();
        if (string.IsNullOrEmpty(html)) return result;

        foreach (Match m in Regex.Matches(html,
            @"<source\b[^>]*\bsrc=""(https?://[^""]+)""[^>]*>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string url = Decode(m.Groups[1].Value);
            if (!url.Contains("pornone.com", StringComparison.OrdinalIgnoreCase)) continue;
            if (result.Any(x => x.Item1 == url)) continue;

            string label = null;
            var lb = Regex.Match(m.Value, @"\blabel=""([^""]+)""", RegexOptions.IgnoreCase);
            if (lb.Success) label = Decode(lb.Groups[1].Value);
            if (string.IsNullOrEmpty(label))
            {
                var res = Regex.Match(m.Value, @"\bres=""(\d+)""", RegexOptions.IgnoreCase);
                if (res.Success) label = res.Groups[1].Value + "p";
            }
            if (string.IsNullOrEmpty(label)) label = "Auto";
            result.Add((url, label));
        }
        return result;
    }
}
