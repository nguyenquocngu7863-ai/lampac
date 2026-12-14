using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace HellPorno;

public static class HellPornoTo
{
    // KVS tube (EN), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (206 video/mp4).
    public const string SiteHost = "https://hellporno.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    // Site chi co "Moi nhat" -> khong co sort, khong dung dong "Danh sach" 1 muc.
    public const string ListLabelText = "Mới nhất";

    // c = "<slug>" (the loai dang path /<slug>/, KHONG phai /categories/<slug>/)
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "signin":
            case "signup":
            case "community":
            case "search":
            case "videos":
            case "categories":
            case "support":
            case "dmca":
            case "terms":
            case "privacy":
            case "2257":
            case "advertising":
                return null;
        }
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   home:     "/" ; "/{N}/"
    //   category: "/<slug>/" ; "/<slug>/{N}/"
    //   search:   "/search/?q=" ; "/search/{N}/?q="
    public static string Uri(string host, string search, string c, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            return pg > 1 ? $"{host}/search/{pg}/?q={q}" : $"{host}/search/?q={q}";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/{c}/{pg}/" : $"{host}/{c}/";

        return pg > 1 ? $"{host}/{pg}/" : host + "/";
    }

    // ===== danh sach video =====
    // card: <div class="video-thumb"> <a href=".../videos/<slug>/" class="title">TEN</a>
    //         <span class="image"> <span class="time">4:58</span>
    //         <video ... src="..._trailer_360p.mp4"></video>
    //         <img ... src="...jpg"> </span> ... </div>
    const string CardSplit = "<div class=\"video-thumb";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        var cards = Rx.Split(CardSplit, html, 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("href=\"(https?://hellporno\\.com/videos/[^\"]+)\"");
            if (string.IsNullOrEmpty(href))
                href = card.Match("href=\"(/videos/[^\"]+)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("class=\"title\"[^>]*>\\s*([^<]+?)\\s*</a>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            string preview = card.Match("<video[^>]+src=\"([^\"]+)\"");

            // Site chi in duration, KHONG in nhan chat luong dang chu -> quality = null.
            string dur = card.Match("class=\"time\">\\s*([^<]{1,20}?)\\s*</span>", trim: true);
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
                    site = "hellporno",
                    href = href,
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

    public static int Pages(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return 1;

        string t = html.ToString();
        int i = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return 1;

        // Chi doc dung khoi pagination (den </div> dau tien) de khong quet lo sang aside.
        int j = t.IndexOf("</div>", i, StringComparison.OrdinalIgnoreCase);
        string seg = j > i ? t.Substring(i, j - i) : t.Substring(i, Math.Min(4000, t.Length - i));

        int max = 1;
        foreach (Match m in Regex.Matches(seg, "/(\\d+)/"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max)
                max = n;
        }
        return max;
    }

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

    // <source src=".../<id>_360p.mp4/?v-acctoken=..." title="360p" type="video/mp4" />
    // <source data-fluid-hd src=".../<id>_720p.mp4/..." title="720p" type="video/mp4" />
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var tmp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html,
            "<source[^>]+src=\"([^\"]+)\"[^>]+title=\"(\\d{3,4}p)\"[^>]+type=\"video/mp4\"",
            RegexOptions.IgnoreCase))
        {
            string url = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim());
            // KVS chen "/" sau .mp4 -> bo de ro duoi .mp4 (van 206 video/mp4).
            url = url.Replace(".mp4/?", ".mp4?");
            if (url.StartsWith("//", StringComparison.Ordinal))
                url = "https:" + url;
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;
            string q = m.Groups[2].Value.ToLowerInvariant();
            if (!tmp.ContainsKey(q))
                tmp[q] = url;
        }

        // Thu tu tu cao xuong thap: player lay key dau tien lam mac dinh -> chon cao nhat.
        foreach (string q in new[] { "2160p", "1080p", "720p", "480p", "360p", "240p" })
        {
            if (tmp.TryGetValue(q, out string u))
                qualitys[q] = u;
        }

        if (qualitys.Count == 0)
            return qualitys;

        if (!qualitys.ContainsKey("auto"))
        {
            foreach (string q in new[] { "1080p", "720p", "480p", "360p" })
            {
                if (qualitys.TryGetValue(q, out string u)) { qualitys["auto"] = u; break; }
            }
        }

        return qualitys;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("Related videos", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("Related videos", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== taxonomy =====
    // /categories/ : <div class="block-categories-videos"><div class="categories-holder-videos">
    //   <a href="https://hellporno.com/<slug>/"><span class="image">...</span><span class="title">TEN</span>
    public static List<(string name, string slug)> CategoryList(ReadOnlySpan<char> html)
    {
        var list = new List<(string, string)>();
        if (html.IsEmpty)
            return list;

        string t = html.ToString();
        int i = t.IndexOf("categories-holder-videos", StringComparison.OrdinalIgnoreCase);
        string seg = i >= 0 ? t.Substring(i) : t;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in Regex.Split(seg, "<a href=\"https?://hellporno\\.com/"))
        {
            var hm = Regex.Match(part, "^([a-z0-9\\-]+)/\"");
            var tm = Regex.Match(part, "<span class=\"title\">([^<]+)</span>");
            if (!hm.Success || !tm.Success)
                continue;
            string slug = hm.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(tm.Groups[1].Value.Trim());
            if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            switch (slug)
            {
                case "signin":
                case "signup":
                case "community":
                case "search":
                case "videos":
                case "categories":
                    continue;
            }
            list.Add((name, slug));
        }
        return list;
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Mature", "mature"),
        ("Teen (18+)", "teen"),
        ("Japanese", "japanese"),
        ("Granny", "granny"),
        ("Anal", "anal"),
        ("Mom", "mom"),
        ("Solo girl", "solo-girl"),
        ("Group sex", "group-sex"),
        ("Missionary", "missionary"),
        ("Threesome", "threesome"),
        ("MILF", "milf"),
        ("BDSM", "bdsm"),
        ("Russian", "russian"),
        ("Pissing", "pissing"),
        ("Gangbang", "gangbang"),
        ("Big tits", "big-tits"),
        ("Skinny", "skinny"),
        ("Ebony", "ebony"),
        ("Hairy", "hairy"),
        ("Asian", "asian"),
        ("Creampie", "creampie"),
        ("Handjob", "handjob"),
        ("Casting", "casting"),
        ("Arab", "arab"),
        ("Teacher", "teacher"),
        ("BBW", "bbw"),
        ("Public", "public"),
        ("Massage", "massage"),
        ("Stockings", "stockings"),
        ("Solo", "solo"),
        ("Party", "party"),
        ("Big ass", "big-ass"),
        ("Indian", "indian"),
        ("Amateur", "amateur"),
        ("POV", "pov"),
        ("Blowjob", "blowjob"),
        ("Office", "office"),
        ("Pantyhose", "pantyhose")
    };

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c)
    {
        host = host.TrimEnd('/');
        string root = host + "/hellporno";

        var res = new List<MenuItem>(1)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        return res;
    }

    // Nhan dong 1 phu thuoc `c` -> khong cache nguyen List<MenuItem> (nhan se
    // dong bang "Tất cả" mai mai). Cache taxonomy, dung menu moi request.
    static string CatLabel(List<(string name, string slug)> list, string c)
    {
        c = ClampC(c);
        if (string.IsNullOrEmpty(c) || list == null)
            return "Tất cả";

        foreach (var x in list)
        {
            if (string.Equals(x.slug, c, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }

        return "Tất cả";
    }

    public static List<MenuItem> Menu(
        string host,
        List<(string name, string slug)> categories,
        string c = null)
    {
        host = host.TrimEnd('/');

        var menu = new List<MenuItem>(8);
        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, host + "/hellporno?c=" + HttpUtility.UrlEncode(x.slug)));
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + CatLabel(categories, c),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return menu;
    }

    // ===== popup long-press =====
    // Detail: <h5>Categories</h5> <span><a href=".../<slug>/">TEN</a>, ...</span>
    //         meta og:video:actor = "Model1, Model2"
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var models = new List<PopupItem>();
        var seenM = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var am = Regex.Match(html, "<meta[^>]+property=\"og:video:actor\"[^>]+content=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        if (am.Success)
        {
            foreach (string raw in am.Groups[1].Value.Split(','))
            {
                string name = HttpUtility.HtmlDecode(raw.Trim());
                if (string.IsNullOrWhiteSpace(name) || !seenM.Add(name))
                    continue;
                models.Add(new PopupItem
                {
                    title = name,
                    url = host + "/hellporno?search=" + HttpUtility.UrlEncode(name)
                });
            }
        }

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("<h5>Categories</h5>", StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            int end = html.IndexOf("</span>", ci, StringComparison.OrdinalIgnoreCase);
            string cseg = end > ci ? html.Substring(ci, end - ci) : html.Substring(ci);
            foreach (Match m in Regex.Matches(cseg,
                "<a href=\"https?://hellporno\\.com/([a-z0-9\\-]+)/\"[^>]*>([^<]{1,40})</a>",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value;
                string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/hellporno?c=" + HttpUtility.UrlEncode(slug)
                });
            }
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
                        url = host + "/hellporno?rel=" + HttpUtility.UrlEncode(uri)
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
