using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Lenporno;

public static class LenpornoTo
{
    // KVS tube (RU), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (200 video/mp4).
    // Card/detail href tro toi www.lenporno.net, host duyet la my.lenporno.xyz (ca hai deu tra 200).
    public const string SiteHost = "https://my.lenporno.xyz";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("the-best", "Hay nhất"),
        ("most-popular", "Phổ biến")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        switch (sort)
        {
            case "the-best":
            case "most-popular":
                return sort;
        }
        return "";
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

    // c = "<slug>" (the loai dang path /<slug>/<page>/)
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   home:     "/" ; "/new-update/{N}/"
    //   sort:     "/{sort}/{N}/"
    //   category: "/<slug>/{N}/"
    //   search:   "/search/{q}/{N}/"
    public static string Uri(string host, string search, string c, int pg, string sort)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim().Replace(" ", "-"));
            return $"{host}/search/{q}/{pg}/";
        }

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
            return $"{host}/{c}/{pg}/";

        if (!string.IsNullOrEmpty(sort))
            return $"{host}/{sort}/{pg}/";

        return pg > 1 ? $"{host}/new-update/{pg}/" : host + "/";
    }

    // ===== danh sach video =====
    // card: <div class="innercont"> <div class="preview_screen has-trailer" id="<id>">
    //         <a href="https://www.lenporno.net/video/<slug>"> <img src="...">
    //         <div class="duration">49:37</div> ...
    //       <div class="preview_title"><a class="preview_link" href="...">TEN</a></div></div>
    const string CardSplit = "<div class=\"innercont\"";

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
            string href = card.Match("class=\"preview_link\" href=\"(https?://(?:[a-z0-9-]+\\.)?lenporno\\.(?:net|xyz)/video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href))
                href = card.Match("<a href=\"(https?://(?:[a-z0-9-]+\\.)?lenporno\\.(?:net|xyz)/video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("class=\"preview_link\"[^>]*>\\s*([^<]+?)\\s*</a>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            // Site chi in duration, KHONG in nhan chat luong dang chu -> quality = null.
            string dur = card.Match("class=\"duration\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);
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
                    site = "lenporno",
                    href = href,
                    image = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img)
                }
            };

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
        int i = t.IndexOf("<div class=\"navigation\">", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return 1;

        int j = t.IndexOf("</div>", i, StringComparison.OrdinalIgnoreCase);
        string seg = j > i ? t.Substring(i, j - i) : t.Substring(i, Math.Min(4000, t.Length - i));

        int max = 1;
        foreach (Match m in Regex.Matches(seg, ">(\\d+)</a>"))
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
            if (!Regex.IsMatch(uri, "^https?://(?:[a-z0-9-]+\\.)?lenporno\\.(?:net|xyz)/", RegexOptions.IgnoreCase))
                return null;
            uri = new Uri(uri).AbsolutePath;
        }
        if (!Regex.IsMatch(uri, "^/video/[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        if (uri.IndexOfAny(new[] { '?', '#', ' ', '\r', '\n' }) >= 0)
            return null;
        return uri;
    }

    // playerjs: file:"[240p] url,[360p] url,[480p] url,[720p] url,[1080p] url"
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var fm = Regex.Match(html, "file:\"([^\"]+)\"", RegexOptions.IgnoreCase);
        if (!fm.Success)
            fm = Regex.Match(html, "file:'([^']+)'", RegexOptions.IgnoreCase);
        if (!fm.Success)
            return qualitys;

        foreach (Match m in Regex.Matches(fm.Groups[1].Value,
            "\\[(\\d{3,4}p)\\]\\s*(https?://[^,\\s'\"\\]]+\\.mp4)",
            RegexOptions.IgnoreCase))
        {
            string u = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (u.StartsWith("//", StringComparison.Ordinal))
                u = "https:" + u;
            if (!u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;
            string q = m.Groups[1].Value.ToLowerInvariant();
            if (!qualitys.ContainsKey(q))
                qualitys[q] = u;
        }

        if (qualitys.Count == 0)
            return qualitys;

        if (!qualitys.ContainsKey("auto"))
        {
            foreach (string q in new[] { "1080p", "720p", "480p", "360p", "240p" })
            {
                if (qualitys.TryGetValue(q, out string u)) { qualitys["auto"] = u; break; }
            }
        }

        return qualitys;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("Похожее видео", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("Похожее видео", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== taxonomy =====
    // Ten the loai lay tu site la tieng Nga -> dung ban dich tieng Viet tinh (dung slug).
    public static List<(string name, string slug)> CategoryList(ReadOnlySpan<char> html)
        => new List<(string name, string slug)>(CatsFallback);

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Châu Á", "aziatskoye"),
        ("Hậu môn", "analnoye"),
        ("BDSM", "bdsm"),
        ("Tóc vàng", "blondinki"),
        ("Ngực lớn", "bolshiye-dojki"),
        ("Mông lớn", "bolshiye-popki"),
        ("Dương vật lớn", "bolshiye-chleny"),
        ("Tóc nâu", "bryunetki"),
        ("Phòng tắm", "v-vannoy"),
        ("Latex", "v-latekse"),
        ("Quần bó", "v-losinakh"),
        ("Trong xe", "v-mashine"),
        ("Văn phòng", "v-ofise"),
        ("Vớ dài", "v-chulkakh"),
        ("Không cạo", "volosatyye"),
        ("Quan hệ nhóm", "gruppovoye"),
        ("Thâm nhập kép", "dvoynoye-proniknoveniye"),
        ("Tự quay", "domashneye"),
        ("Thống trị", "dominirovaniye"),
        ("Kích thích bằng tay", "drochka"),
        ("Vợ", "gheny"),
        ("Quan hệ mạnh", "zhestkoye"),
        ("Trưởng thành", "zrelyye"),
        ("Ngoại tình", "izmena"),
        ("Thử vai", "kasting"),
        ("Người đẹp", "krasotki"),
        ("Cận cảnh", "krupnym-planom"),
        ("Đồng tính nữ", "lesbiyanki"),
        ("Phụ nữ trưởng thành", "mamki"),
        ("Mát-xa", "massazh"),
        ("Thủ dâm nữ", "masturbatsiya"),
        ("Hai nam một nữ", "mzhm"),
        ("Khẩu giao", "minet"),
        ("Người trẻ 18+", "molodyye"),
        ("Mỹ lai", "mulatki"),
        ("Ngoài trời", "na-prirode"),
        ("Nơi công cộng", "na-publike"),
        ("Nam da đen", "blacked"),
        ("Nhẹ nhàng", "nezhnoye"),
        ("Cực khoái", "orgazmy"),
        ("Orgy", "orgii"),
        ("Góc nhìn thứ nhất", "ot-pervogo-litsa"),
        ("Phim nhại", "parodii"),
        ("Làm quen", "pikap"),
        ("Premium", "premium"),
        ("Say rượu", "pyanyye"),
        ("Tư thế từ phía sau", "rakom"),
        ("Nga", "russkoye"),
        ("Tóc đỏ", "ryzhiye"),
        ("Swinger", "svingery"),
        ("Thư ký", "sekretarshi"),
        ("Đồ chơi", "seks-igrushki"),
        ("Tinh dịch", "sperma"),
        ("Đang ngủ", "spyashchiye"),
        ("Strap-on", "strapon"),
        ("Sinh viên", "studenty"),
        ("Hình xăm", "tatuirovannyye"),
        ("Đầy đặn", "tolstushki"),
        ("Fisting", "fisting"),
        ("Mảnh mai", "khudyye"),
        ("Nhật Bản", "yaponskoye"),
        ("Brazzers", "brazzers"),
        ("Full HD", "full-hd")
    };

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string sort, string c)
    {
        host = host.TrimEnd('/');
        string root = host + "/lenporno";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return res;

        // Site KHONG ho tro sort trong the loai (cat + sort luon tra ve trang chu) -> bo dong 2 khi dang o the loai.
        if (!string.IsNullOrEmpty(ClampC(c)))
            return res;

        var sub = new List<MenuItem>(Sorts.Length);
        foreach (var x in Sorts)
        {
            string q = string.IsNullOrEmpty(x.slug) ? "" : "?sort=" + HttpUtility.UrlEncode(x.slug);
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

    public static string CatLabel(List<(string name, string slug)> categories, string c)
    {
        c = ClampC(c);
        if (string.IsNullOrEmpty(c) || categories == null)
            return "Tất cả";
        foreach (var x in categories)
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
                sub.Add(new MenuItem(x.name, host + "/lenporno?c=" + HttpUtility.UrlEncode(x.slug)));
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
    // Detail: div.video_categories -> label "Категории:" (the loai) + "Модели:" (dien vien).
    static bool HasCyrillic(string text)
        => !string.IsNullOrEmpty(text) && Regex.IsMatch(text, "[\\u0400-\\u04ff]");

    static string PrettifySlug(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return slug;
        var parts = slug.Split('-', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0)
                continue;
            parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
        }
        return string.Join(" ", parts);
    }

    static string CatName(string slug, string raw)
    {
        foreach (var x in CatsFallback)
        {
            if (string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return HasCyrillic(raw) ? PrettifySlug(slug) : raw;
    }

    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var models = new List<PopupItem>();
        var seenM = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match block in Regex.Matches(html,
            "<div class=\"video_categories\">\\s*<div class=\"category_label\">(.*?)</div>(.*?)</div>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string label = Regex.Replace(block.Groups[1].Value, "<[^>]+>", " ");
            label = HttpUtility.HtmlDecode(Regex.Replace(label, "\\s+", " ").Trim());
            string b = block.Groups[2].Value;

            foreach (Match m in Regex.Matches(b,
                "<a[^>]+href=\"https?://(?:[a-z0-9-]+\\.)?lenporno\\.(?:net|xyz)/((?:model/)?[a-z0-9\\-]+)/\"[^>]*>(.*?)</a>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                string path = m.Groups[1].Value;
                string name = Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ");
                name = HttpUtility.HtmlDecode(Regex.Replace(name, "\\s+", " ").Trim());
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                if (label.IndexOf("Модел", StringComparison.OrdinalIgnoreCase) >= 0
                    || path.StartsWith("model/", StringComparison.OrdinalIgnoreCase))
                {
                    string slug = path.Substring(path.LastIndexOf('/') + 1);
                    if (!seenM.Add(slug))
                        continue;
                    // Ten dien vien Nga (Cyrillic) -> dung slug Latinh de menu khong lan ngon ngu.
                    if (HasCyrillic(name))
                        name = PrettifySlug(slug);
                    models.Add(new PopupItem
                    {
                        title = name,
                        url = host + "/lenporno?search=" + HttpUtility.UrlEncode(name)
                    });
                }
                else if (label.IndexOf("Категор", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string slug = path.Trim('/');
                    if (!seenC.Add(slug))
                        continue;
                    name = CatName(slug, name);
                    cats.Add(new PopupItem
                    {
                        title = name,
                        url = host + "/lenporno?c=" + HttpUtility.UrlEncode(slug)
                    });
                }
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
                        url = host + "/lenporno?rel=" + HttpUtility.UrlEncode(uri)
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
