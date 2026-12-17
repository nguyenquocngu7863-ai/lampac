using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Pornk;

public static class PornkTo
{
    // Tube (RU), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (mp4).
    public const string SiteHost = "https://ps.pornk.top";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("top-rated", "Đánh giá cao"),
        ("most-popular", "Phổ biến")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort switch
        {
            "top-rated" => "top-rated",
            "most-popular" => "most-popular",
            _ => ""
        };
    }

    public static string SortLabel(string sort)
    {
        sort = ClampSort(sort);
        foreach (var x in Sorts)
        {
            if (x.slug == sort)
                return x.label;
        }
        return "Mới nhất";
    }

    // The loai = slug trong /categories/<slug>/
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "search":
            case "categories":
            case "top-rated":
            case "most-popular":
            case "most-viewed":
            case "latest-updates":
            case "tags":
            case "models":
            case "login":
            case "signup":
                return null;
        }
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   home / moi nhat: "/latest-updates/" ; "/latest-updates/{N}/"
    //   sort:            "/top-rated/week/{N}/" ; "/most-popular/week/{N}/"
    //   category:        "/categories/{cat}/" ; "/categories/{cat}/{N}/"
    //   catsort:         "/categories/{cat}/{sort}/" ; ".../{N}/"
    //                    (most-popular -> most-viewed, ten that tren site)
    //   search:          "/search/{q}/{N}/"
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            return $"{host}/search/{q}/{pg}/";
        }

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
        {
            if (sort == "most-popular")
                return pg > 1 ? $"{host}/categories/{c}/most-viewed/{pg}/" : $"{host}/categories/{c}/most-viewed/";
            if (sort == "top-rated")
                return pg > 1 ? $"{host}/categories/{c}/top-rated/{pg}/" : $"{host}/categories/{c}/top-rated/";

            return pg > 1 ? $"{host}/categories/{c}/{pg}/" : $"{host}/categories/{c}/";
        }

        if (sort == "top-rated")
            return $"{host}/top-rated/week/{pg}/";
        if (sort == "most-popular")
            return $"{host}/most-popular/week/{pg}/";

        return pg > 1 ? $"{host}/latest-updates/{pg}/" : $"{host}/latest-updates/";
    }

    // ===== danh sach video =====
    // card: <a href="/video/17585" class="preview">
    //         <img src="/contents/videos_screenshots/.../25.jpg" alt="TEN" class="preview-image" />
    //         <div class="preview-info">
    //           <span class="preview-rating">80%</span>
    //           <span class="preview-title"><em>TEN</em></span>
    //           <span class="preview-duration">17:43</span>
    //         </div>
    //       </a>
    const string CardSplit = "<a href=\"/video/";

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
            // Row bat dau bang "<id>\" class=\"preview\"> ..." (delimiter da bi cat).
            string id = card.Match("^(\\d+)\" class=\"preview\"");
            if (string.IsNullOrEmpty(id))
                continue;

            string href = "/video/" + id;
            if (!seen.Add(href))
                continue;

            string title = card.Match("class=\"preview-title\"><em>(.*?)</em>", trim: true, options: RegexOptions.Singleline);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            img = Img(img);            string dur = card.Match("class=\"preview-duration\">\\s*([^<]{1,20}?)\\s*</span>", trim: true);
            if (dur != null && dur.Length == 0)
                dur = null;

            // Site khong in nhan chat luong dang chu tren card -> quality = null.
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
                    site = "pornk",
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

    // Site in anh dang path tuong doi (/contents/...). Phai ghep SiteHost truoc khi
    // dua vao proxyimg, neu khong Core fetch URL tuong doi -> 404 (anh hong).
    static string Img(string img)
    {
        if (string.IsNullOrEmpty(img))
            return null;
        img = HttpUtility.HtmlDecode(img).Trim();
        if (img.StartsWith("//", StringComparison.Ordinal))
            return "https:" + img;
        if (img.StartsWith("/", StringComparison.Ordinal))
            return SiteHost + img;
        return img;
    }

    // Site khong in "pagination-last"; chi co nut "next" (a.paginator-next) khi con trang.
    // Moi trang con next -> bao ton tai trang ke tiep. Trang vuot cuoi site tra fallback trang 1
    // (khong phai 404) nen client van dung duoc; chi can bao pg+1 khi con next.
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        return Regex.IsMatch(t, "<a [^>]*class=\"paginator-next\"", RegexOptions.IgnoreCase)
            ? pg + 1
            : pg;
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
            uri = new Uri(uri).AbsolutePath;
        }
        var m = Regex.Match(uri, "^/video/(\\d+)/?$");
        if (!m.Success)
            return null;
        return "/video/" + m.Groups[1].Value;
    }

    // Playerjs: 'file': '[480p]/get_file/1/<hash>/17000/17585/17585_480p.mp4,[720p]/get_file/1/<hash2>/..._720p.mp4'
    // Ca hai deu redirect sang mp4 tren CDN, khong can Referer.
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        foreach (Match m in Regex.Matches(html,
            "\\[(\\d{3,4}p)\\](/(?:get_file/)[^,']+?\\.mp4)",
            RegexOptions.IgnoreCase))
        {
            string q = m.Groups[1].Value.ToLowerInvariant();
            string url = Normalize(SiteHost + m.Groups[2].Value);
            if (string.IsNullOrEmpty(url))
                continue;
            if (!qualitys.ContainsKey(q))
                qualitys[q] = url;
        }

        // Fallback: meta itemprop="contentUrl" (thuong la ban 480p).
        if (qualitys.Count == 0)
        {
            string u = Regex.Match(html,
                "<meta[^>]+itemprop=\"contentUrl\"[^>]+content=\"([^\"]+)\"",
                RegexOptions.IgnoreCase).Groups[1].Value;
            u = Normalize(u);
            if (!string.IsNullOrEmpty(u))
                qualitys["480p"] = u;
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
    // /categories/ : danh sach the loai. Menu dung danh sach tinh tieng Viet (on dinh).
    public static List<(string name, string slug)> CategoryList(ReadOnlySpan<char> html)
    {
        var list = new List<(string, string)>();
        if (html.IsEmpty)
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html.ToString(),
            "href=\"(?:https?://ps\\.pornk\\.top)?/categories/([a-z0-9\\-]+)/\"[^>]*>\\s*([^<]{1,60}?)\\s*</a>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            list.Add((name, slug));
        }
        return list;
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Người đẹp", "krasotki"),
        ("BDSM", "bdsm"),
        ("Gangbang", "gangbang"),
        ("Squirt", "skvirting"),
        ("Đồ lót", "nijnee-bele"),
        ("Cuckold", "kukold"),
        ("Đầy đặn", "tolstye"),
        ("Trưởng thành", "zrelye"),
        ("Cổ điển", "retro"),
        ("Quan hệ nhóm tập thể", "gruppovuha"),
        ("Kích thích bằng tay", "drochka"),
        ("Đồ chơi", "igrushki"),
        ("Tinh dịch", "vystrely-spermy"),
        ("Ngoài trời", "na-prirode"),
        ("Thủ dâm nữ", "masturbatsiya"),
        ("Thâm nhập kép", "dvoiynoe-proniknovenie"),
        ("Đồng tính nữ", "lesbi"),
        ("Nghiệp dư", "lyubitelskoe"),
        ("Tóc vàng", "blondinki")
    };

    // Nhan the loai tieng Viet/Anh (site in ten tieng Nga). Uu tien CatsFallback, sau do
    // tu dien mo rong, cuoi cung la slug Latin (da bo dau gach) -> khong con chu Cyrillic.
    static readonly Dictionary<string, string> CatVi = new(StringComparer.OrdinalIgnoreCase)
    {
        ["russkoe"] = "Người Nga",
        ["bryunetki"] = "Tóc nâu",
        ["bolshie-siski"] = "Vú to",
        ["nijnee-bele"] = "Đồ lót",
        ["lyubitelskoe"] = "Nghiệp dư",
        ["krasotki"] = "Người đẹp",
        ["kukold"] = "Cuckold",
        ["tolstye"] = "Đầy đặn",
        ["zrelye"] = "Trưởng thành",
        ["retro"] = "Cổ điển",
        ["gruppovuha"] = "Quan hệ nhóm",
        ["drochka"] = "Kích thích bằng tay",
        ["igrushki"] = "Đồ chơi",
        ["vystrely-spermy"] = "Tinh dịch",
        ["na-prirode"] = "Ngoài trời",
        ["masturbatsiya"] = "Thủ dâm nữ",
        ["dvoiynoe-proniknovenie"] = "Thâm nhập kép",
        ["lesbi"] = "Đồng tính nữ",
        ["blondinki"] = "Tóc vàng",
        ["anal"] = "Hậu môn",
        ["minet"] = "Blowjob",
        ["molodye"] = "Teen (18+)",
        ["mature"] = "Mature",
        ["krupnye"] = "Vú to",
        ["chulkok"] = "Tất",
        ["chlen"] = "Cu to",
        ["bolshoy-chlen"] = "Cu to",
        ["orgiya"] = "Tiệc",
        ["vecherinka"] = "Tiệc",
        ["rolik"] = "Mới nhất",
        ["domashnee"] = "Tự quay",
        ["masturbatsiya-zhenskaya"] = "Thủ dâm nữ",
        ["seks"] = "Tình dục",
        ["pokaz"] = "Buổi diễn",
        ["casting"] = "Casting",
        ["Nemki"] = "Đức",
        ["yaponki"] = "Nhật Bản",
        ["kitayanki"] = "Trung Quốc",
        ["negritanki"] = "Da đen",
        ["tayki"] = "Thái Lan",
        ["indianki"] = "Ấn Độ",
        ["koreyanki"] = "Hàn Quốc",
        ["latinki"] = "Latin",
        ["anglichanki"] = "Anh",
        ["amerikanki"] = "Mỹ",
        ["francuzhenki"] = "Pháp",
        ["czech"] = "Séc",
        ["tselki"] = "Còn trinh",
        ["pisyu"] = "Tiểu",
        ["stanting"] = "Stunting",
        ["bdsm"] = "BDSM",
        ["gangbang"] = "Gangbang",
        ["skvirting"] = "Squirt"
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
        if (CatVi.TryGetValue(slug, out string vi))
            return vi;
        return Regex.Replace(slug.Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornk";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return res;

        c = ClampC(c);
        string suffix = string.IsNullOrEmpty(c) ? "" : "&c=" + HttpUtility.UrlEncode(c);

        var sub = new List<MenuItem>(Sorts.Length);
        foreach (var x in Sorts)
        {
            string q = string.IsNullOrEmpty(x.slug) ? "" : "?sort=" + HttpUtility.UrlEncode(x.slug);
            if (!string.IsNullOrEmpty(c))
                q = q.Length == 0 ? "?c=" + HttpUtility.UrlEncode(c) : q + suffix;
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

    // Tra ten hien thi tu danh sach slug, khong goi HTTP them.
    static string LabelOf(List<(string name, string slug)> list, string c)
    {
        if (list == null || list.Count == 0 || string.IsNullOrEmpty(c))
            return CatTitle(c);
        foreach (var x in list)
        {
            if (string.Equals(x.slug, c, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return CatTitle(c);
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornk";

        var menu = new List<MenuItem>(8);
        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));
            string sel = string.IsNullOrEmpty(ClampC(c)) ? null : LabelOf(categories, ClampC(c));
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
    // Detail: <div class="video-categories"><span class="text-muted">Категории:</span>
    //           <a href="/categories/<slug>/">TEN</a>, ...
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("class=\"video-categories\"", StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            int end = html.IndexOf("</div>", ci, StringComparison.OrdinalIgnoreCase);
            string cseg = end > ci ? html.Substring(ci, end - ci) : html.Substring(ci, Math.Min(2000, html.Length - ci));
            foreach (Match m in Regex.Matches(cseg,
                "<a href=\"/categories/([a-z0-9\\-]+)/\"[^>]*>([^<]{1,50})</a>",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value;
                string name = CatTitle(slug);
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/pornk?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/pornk?rel=" + HttpUtility.UrlEncode(uri)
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
