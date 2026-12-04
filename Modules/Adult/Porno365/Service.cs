using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Porno365;

public static class Porno365To
{
    // Tube (RU), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (mp4).
    public const string SiteHost = "https://porno365x.blue";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("toprated", "Đánh giá cao"),
        ("popular", "Xem nhiều nhất")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort switch
        {
            "toprated" => "toprated",
            "popular" => "popular",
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

    // The loai = slug trong /<slug>/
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
            case "toprated":
            case "popular":
            case "movie":
            case "models":
            case "gif":
            case "login":
            case "signup":
                return null;
        }
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   home / moi nhat: "/1/" ; "/{N}/"
    //   sort:            "/toprated/{N}/" ; "/popular/{N}/"
    //   category:        "/{cat}/1/" ; "/{cat}/{N}/"
    //   catsort:         "/{cat}/{sort}/1/" ; ".../{N}/"
    //   search:          "/search/?q={q}&page={N}"
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            return $"{host}/search/?q={q}&page={pg}";
        }

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
        {
            if (sort == "popular")
                return $"{host}/{c}/popular/{pg}/";
            if (sort == "toprated")
                return $"{host}/{c}/toprated/{pg}/";

            return $"{host}/{c}/{pg}/";
        }

        if (sort == "toprated")
            return $"{host}/toprated/{pg}/";
        if (sort == "popular")
            return $"{host}/popular/{pg}/";

        return $"{host}/{pg}/";
    }

    // ===== danh sach video =====
    // card: <li id="21590" class="video_block trailer">
    //         <a class="image" href="https://porno365x.art/movie/21590">
    //           <div class="tumba"><img src=".../25.jpg" ... alt="TEN"></div>
    //           <p>TEN</p>
    //         </a>
    //         <span class="duration">38:10</span>
    //         <span class="video_views">45,388</span>
    //       </li>
    const string CardSplit = "<li id=\"";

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
            // Row bat dau bang "<id>\" class=\"...trailer...\">" (delimiter da bi cat).
            string id = card.Match("^(\\d+)\" class=\"[^\"]*trailer");
            if (string.IsNullOrEmpty(id))
                continue;

            string href = "/movie/" + id;
            if (!seen.Add(href))
                continue;

            string title = card.Match("<p>(.*?)</p>", trim: true, options: RegexOptions.Singleline);
            if (!string.IsNullOrWhiteSpace(title))
                title = Regex.Replace(title, "<[^>]+>", "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            string dur = card.Match("<span class=\"duration\">\\s*([^<]{1,20}?)\\s*</span>", trim: true);

            // Site khong in nhan chat luong dang chu tren card -> quality = null.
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
                    site = "porno365",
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

    // Moi trang con nut "next" (a.next_link) khi con trang; het trang khong con next.
    // Trang vuot cuoi site tra 200 voi 0 card (khong 404).
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        return Regex.IsMatch(html.ToString(), "<a[^>]*class=\"next_link\"", RegexOptions.IgnoreCase)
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
            if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var u))
                return null;
            string h = u.Host.ToLowerInvariant();
            if (h != "porno365x.blue" && h != "porno365x.art" && !h.EndsWith(".porno365x.art"))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/movie/(\\d+)/?$");
        if (!m.Success)
            return null;
        return "/movie/" + m.Groups[1].Value;
    }

    // Playerjs: sources: [{file: ".../39998_1080p.mp4?...",label: "1080p FullHD"},...]
    // Cac ban deu redirect sang mp4 tren CDN, khong can Referer.
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        foreach (Match m in Regex.Matches(html, "file:\\s*\"([^\"]+)\""))
        {
            string url = Normalize(m.Groups[1].Value);
            if (string.IsNullOrEmpty(url))
                continue;
            var qm = Regex.Match(url, "_(\\d{3,4})p\\.mp4", RegexOptions.IgnoreCase);
            if (!qm.Success)
                continue;
            string q = qm.Groups[1].Value + "p";
            if (!qualitys.ContainsKey(q))
                qualitys[q] = url;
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
            && html.IndexOf("class=\"related\"", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("class=\"related\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // ===== taxonomy =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Châu Á", "aziatki"),
        ("Hậu môn", "anal"),
        ("BDSM", "bdsm"),
        ("Tóc vàng", "blondinki"),
        ("Ngực lớn", "bolshiye-doyki"),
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
        ("Vợ", "zheny"),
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
        ("Nam da đen", "negry"),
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
        ("Hình xăm", "tatuirovannyy"),
        ("Đầy đặn", "tolstushki"),
        ("Fisting", "fisting"),
        ("Mảnh mai", "khudyye"),
        ("Nhật Bản", "yaponki"),
        ("Full HD", "porno-hd")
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
        return Regex.Replace(slug.Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/porno365";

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

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories)
    {
        host = host.TrimEnd('/');
        string root = host + "/porno365";

        var menu = new List<MenuItem>(8);
        if (categories != null && categories.Count > 0)
        {
            foreach (var batch in ToChunks(categories, 50))
            {
                var sub = new List<MenuItem>(batch.Count);
                foreach (var x in batch)
                    sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));
                menu.Add(new MenuItem()
                {
                    title = "Thể loại",
                    playlist_url = "submenu",
                    submenu = sub
                });
            }
        }

        return menu;
    }

    static IEnumerable<List<(string name, string slug)>> ToChunks(List<(string name, string slug)> src, int size)
    {
        for (int i = 0; i < src.Count; i += size)
        {
            int n = Math.Min(size, src.Count - i);
            yield return src.GetRange(i, n);
        }
    }

    // ===== popup long-press =====
    // Detail: <div class="video-categories"><div class="category-label">Категории:</div>
    //           <a href="https://porno365x.art/<slug>/">TEN</a>, ...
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
            int mi = html.IndexOf("class=\"video-categories\"", ci + 1, StringComparison.OrdinalIgnoreCase);
            string cseg = mi > ci ? html.Substring(ci, mi - ci) : html.Substring(ci, Math.Min(2000, html.Length - ci));
            foreach (Match m in Regex.Matches(cseg,
                "<a href=\"(?:https?://[^\"]*?)?/([a-z0-9\\-]+)/\"[^>]*>\\s*([^<]{1,60}?)\\s*</a>",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value;
                string name = CatTitle(slug);
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/porno365?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/porno365?rel=" + HttpUtility.UrlEncode(uri)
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
