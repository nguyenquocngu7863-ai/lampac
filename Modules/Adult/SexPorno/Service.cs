using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace SexPorno;

public static class SexPornoTo
{
    // Tube (RU), HTML server-side. Host chinh sexporno.pics redirect detail sang mirror
    // (sexporno6.site); stream la mp4 truc tiep tren vc.pckcdn.net (206, khong can Referer).
    public const string SiteHost = "https://sexporno.pics";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly Regex HostRx = new("^(?:[a-z0-9-]+\\.)?sexporno[0-9]*\\.(?:pics|site)$", RegexOptions.IgnoreCase);

    // ===== danh sach (top-level) =====
    // Do 2026-12-21: /new/ (moi nhat) va /best/ (hay nhat) khac thu tu / khac tap phim.
    public static readonly (string slug, string label)[] Sorts =
    {
        ("new", "Mới nhất"),
        ("best", "Hay nhất")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "new";
        sort = sort.Trim().ToLowerInvariant();
        return sort == "best" ? "best" : "new";
    }

    public static string SortLabel(string sort)
    {
        sort = ClampSort(sort);
        return sort == "best" ? "Hay nhất" : "Mới nhất";
    }

    // The loai = slug trong /<slug>/ (duong dan truc tiep, khong co /categories/<slug>/).
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "new":
            case "best":
            case "categories":
            case "search":
            case "ex":
            case "rules":
            case "dmca":
            case "2257":
                return null;
        }
        return c.ToLowerInvariant();
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("HD", "hd-porno"),
        ("Hậu môn", "anal"),
        ("Hậu môn với người trẻ", "anal-s-molodymi"),
        ("Hậu môn với người lớn tuổi", "anal-so-zrelymi"),
        ("Tóc vàng", "blondinki"),
        ("Mông lớn", "bolshaya-zhopa"),
        ("Ngực lớn", "bolshie-siski"),
        ("Dương vật lớn", "bolshoy-chlen"),
        ("Tóc nâu", "bryunetki"),
        ("Tất chân", "v-chulkah"),
        ("Webcam", "vebkam"),
        ("Rậm lông", "volosatye"),
        ("Quan hệ ba người", "vtroem"),
        ("Khẩu giao sâu", "glotaet"),
        ("Sexploitation", "grubyy-seks"),
        ("Quan hệ nhóm", "gruppovoy-seks"),
        ("Thâm nhập kép", "dvoynoe-proniknovenie"),
        ("Nông thôn", "derevnya"),
        ("Tự quay", "domashnee"),
        ("Thủ dâm dương vật", "drochka-chlena"),
        ("Khẩu giao", "ebet-v-rot"),
        ("Vợ", "zhena"),
        ("FMF", "zhmzh"),
        ("Trưởng thành", "zrelye"),
        ("Trưởng thành với người trẻ", "zrelye-s-molodymi"),
        ("Ngoại tình", "izmena"),
        ("Xuất tinh vào mông", "konchil-v-zhopu"),
        ("Xuất tinh vào miệng", "konchil-v-rot"),
        ("Xuất tinh bên trong", "konchil-vnutr"),
        ("Xinh đẹp", "krasivye"),
        ("Hét lên", "krichit"),
        ("Cận cảnh", "krupnym-planom"),
        ("Cuckold", "kukold"),
        ("Khẩu giao nữ", "kunilingus"),
        ("Nghiệp dư", "lyubitelskoe"),
        ("Mẹ", "mamki"),
        ("Thủ dâm", "masturbiruet"),
        ("MFM", "mzhm"),
        ("MILF", "milfy"),
        ("Khẩu giao", "minet"),
        ("Người trẻ", "molodye"),
        ("Ngực tự nhiên", "naturalnaya-grud"),
        ("Cực khoái", "orgazm"),
        ("Góc nhìn thứ nhất", "ot-pervogo-litsa"),
        ("Say rượu", "pyanye"),
        ("Có hội thoại", "razgovarivayut"),
        ("Tư thế từ phía sau", "rakom"),
        ("Người Nga", "russkie"),
        ("Tư thế cưỡi", "sverhu"),
        ("Camera giấu kín", "skrytaya-kamera"),
        ("Đầy đặn", "tolstye")
    };

    public static string CatTitle(string slug)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(slug))
            return null;
        foreach (var x in CatsFallback)
            if (x.slug == slug) return x.name;
        return Regex.Replace(slug.Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // URL do 2026-12-21:
    //   list / moi nhat: /new/ ; page N: /new/{N}/   (best: /best/ ; /best/{N}/)
    //   category:        /<slug>/ ; "popular" = /<slug>/{N}/ ; "new" = /<slug>/new/{N}/
    //   search:          /search/?q=<q>
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
            return $"{host}/search/?q={HttpUtility.UrlEncode(search.Trim())}";

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
        {
            // Trong category: sort "new" = /<slug>/new/ ; "popular" mac dinh = /<slug>/
            string basePath = sort == "new" ? $"{host}/{c}/new" : $"{host}/{c}";
            return pg > 1 ? $"{basePath}/{pg}/" : $"{basePath}/";
        }

        return pg > 1 ? $"{host}/{sort}/{pg}/" : $"{host}/{sort}/";
    }

    // ===== danh sach video =====
    //   <div class="thumb-list__item">
    //     <div class="video-thumb">
    //       <a class="video-thumb__container mb-1" href="/ex/27853-1797759868.html">
    //         <div class="video-thumb__preview">... <em class="thumb-overlay -tr is-hd">hd</em>
    //         <img src="..." alt="TEN" class="video-thumb__thumb">
    //       </a>
    //       <div class="thumb-info">
    //         <div class="thumb-info__item"><i class="icon icon-clock me-1"></i>22:01</div>
    const string CardSplit = "<div class=\"thumb-list__item\">";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();
        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a class=\"video-thumb__container[^\"]*\"[^>]*href=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(href))
                continue;

            string abs = HttpUtility.HtmlDecode(href.Trim());
            string path = abs;
            if (abs.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!System.Uri.TryCreate(abs, UriKind.Absolute, out var u))
                    continue;
                path = u.AbsolutePath;
            }
            if (!Regex.IsMatch(path, "^/ex/[^/]+$", RegexOptions.IgnoreCase))
                continue;
            if (!seen.Add(path))
                continue;

            string title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            title = HttpUtility.HtmlDecode(Regex.Replace(title ?? "", "<[^>]+>", "").Trim());
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+data-src=\"(https?://[^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();

            string dur = card.Match("icon-clock me-1\"></i>\\s*([0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)", trim: true);

            // Site in badge HD tren card (em.thumb-overlay.is-hd) -> quality = "HD" (khong bia).
            string quality = card.Match("<em class=\"thumb-overlay[^\"]*is-hd[^\"]*\">([^<]+)</em>", trim: true);

            playlists.Add(new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                quality = string.IsNullOrEmpty(quality) ? null : HttpUtility.HtmlDecode(quality),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "sexporno",
                    href = abs,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            });
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Phan trang: ul.pagination — so trang cuoi = max cua cac link /new/N/ (hoac /<slug>/N/).
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        int i = t.IndexOf("pagination", StringComparison.OrdinalIgnoreCase);
        string seg = i >= 0 ? t.Substring(i, Math.Min(4000, t.Length - i)) : t;
        int max = pg;
        foreach (Match m in Regex.Matches(seg, "href=\"[^\"]*/(\\d+)/\"", RegexOptions.IgnoreCase))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max && n < 100000)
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
            if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var u))
                return null;
            if (!HostRx.IsMatch(u.Host))
                return null;
            uri = u.AbsolutePath;
        }
        if (!Regex.IsMatch(uri, "^/ex/[^/?]+$", RegexOptions.IgnoreCase))
            return null;
        return uri;
    }

    // <video class="video-element" ... src="https://vc.pckcdn.net/video/.../orig.mp4">
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var m = Regex.Match(html, "<video[^>]+src=\"(https?://[^\"]+)\"", RegexOptions.IgnoreCase);
        if (!m.Success)
            return qualitys;
        string url = HttpUtility.HtmlDecode(m.Groups[1].Value).Trim();
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return qualitys;
        qualitys["auto"] = url;
        return qualitys;
    }

    const string RelatedSplit = "Смотри еще:";

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html) && html.IndexOf(RelatedSplit, StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf(RelatedSplit, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // <div class="thumb-tags"><a href="/blondinki/" class="thumb-tags__tag" title="Блондинки">
    public static List<(string name, string slug)> Tags(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "<a href=\"/([a-z0-9-]+)/\"\\s+class=\"thumb-tags__tag\"[^>]*title=\"([^\"]+)\"", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value.ToLowerInvariant();
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            res.Add((name, slug));
        }
        return res;
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        var menu = new List<MenuItem>
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/sexporno" }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return menu;

        // Do 2026-12-21: /new/ vs /best/ khac tap phim; trong category sort that la new/popular.
        var sub = new List<MenuItem>(2);
        foreach (var s in Sorts)
        {
            string cq = string.IsNullOrEmpty(ClampC(c)) ? "" : "&c=" + HttpUtility.UrlEncode(ClampC(c));
            sub.Add(new MenuItem(s.label, host + "/sexporno?sort=" + HttpUtility.UrlEncode(s.slug) + cq));
        }
        menu.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort),
            playlist_url = "submenu",
            submenu = sub
        });
        return menu;
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/sexporno";
        var menu = new List<MenuItem>(1);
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
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var tags = Tags(html);
        if (tags.Count > 0)
        {
            var items = new List<PopupItem>(tags.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (_, slug) in tags)
            {
                if (!seen.Add(slug))
                    continue;
                string name = CatTitle(slug);
                if (string.IsNullOrWhiteSpace(name) || Regex.IsMatch(name, "[\\u0400-\\u04FF]"))
                    continue;
                items.Add(new PopupItem { title = name, url = host + "/sexporno?c=" + HttpUtility.UrlEncode(slug) });
            }
            if (items.Count > 0)
                groups.Add(new PopupGroup { title = "Thể loại", items = items });
        }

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
                        url = host + "/sexporno?rel=" + HttpUtility.UrlEncode(uri)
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
