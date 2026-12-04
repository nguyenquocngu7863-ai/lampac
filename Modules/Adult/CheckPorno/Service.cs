using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace CheckPorno;

public static class CheckPornoTo
{
    // Tube (RU), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (mp4).
    public const string SiteHost = "https://checkporno.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("rating", "Đánh giá cao"),
        ("video_viewed", "Xem nhiều nhất")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort switch
        {
            "rating" => "rating",
            "video_viewed" => "video_viewed",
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
            case "videos":
            case "video":
            case "categories":
            case "category":
            case "tags":
            case "models":
            case "search":
            case "login":
            case "register":
            case "signup":
                return null;
        }
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   list / moi nhat: "/videos" ; "?page={N}" ; sort "?sort=rating|video_viewed"
    //   category:        "/categories/{c}/" ; "?page={N}"
    //   search:          "/search/{q}/" ; "?page={N}"
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            return $"{host}/search/{q}?page={pg}";
        }

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
        {
            // Site 301 bo slash cuoi -> dung thang URL khong slash de httpHydra khong mat body.
            string cqs = sort == "rating" ? "?sort=rating" : sort == "video_viewed" ? "?sort=video_viewed" : "";
            cqs = cqs.Length == 0 ? $"?page={pg}" : cqs + $"&page={pg}";
            return $"{host}/categories/{c}{cqs}";
        }

        string qs = "";
        if (sort == "rating")
            qs = "?sort=rating";
        else if (sort == "video_viewed")
            qs = "?sort=video_viewed";

        if (pg > 1)
            qs = qs.Length == 0 ? $"?page={pg}" : qs + $"&page={pg}";

        return $"{host}/videos{qs}";
    }

    // ===== danh sach video =====
    // card: <div class="video col-12 col-sm-6 col-md-4 col-lg-3 pl-2 pr-2 mb-4">
    //         <a class="preview-wrap ..." href=".../videos/<slug>" title="TEN">
    //           <div class="img ..."><picture>...
    //             <img ... data-src=".../640x360/2.jpg" alt="TEN">
    //           </picture> <div class="duration"> 20:02 </div></div>
    //         </a> ...
    //       </div>
    const string CardSplit = "<div class=\"video col-12 col-sm-6 col-md-4 col-lg-3";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();

        // Chi lay container danh sach chinh (bo qua sidebar/tag/model cung trang).
        int ci = t.IndexOf("id=\"list_videos_", StringComparison.OrdinalIgnoreCase);
        if (ci > 0)
            t = t.Substring(ci);
        int me = t.IndexOf("class=\"models-wrapper\"", StringComparison.OrdinalIgnoreCase);
        if (me > 0)
            t = t.Substring(0, me);

        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a class=\"preview-wrap[^\"]*\"[^>]*href=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(href))
                continue;

            if (href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!System.Uri.TryCreate(href, UriKind.Absolute, out var u))
                    continue;
                href = u.AbsolutePath;
            }
            href = href.TrimEnd('/');
            if (!Regex.IsMatch(href, "^/videos/[^/]+$", RegexOptions.IgnoreCase))
                continue;
            if (!seen.Add(href))
                continue;

            string title = card.Match("<a class=\"preview-wrap[^\"]*\"[^>]*title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-src=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            string dur = card.Match("<div class=\"duration\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);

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
                    site = "checkporno",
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

    // KVS in tong so trang trong nut "Показать еще": data-max-queries="374".
    // Trang vuot cuoi tra 200 voi 0 card.
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        var m = Regex.Match(html.ToString(), "data-max-queries=\"(\\d+)\"", RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int total) && total >= pg)
            return total;
        return pg;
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
            if (!u.Host.Equals("checkporno.com", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".checkporno.com", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/videos/([A-Za-z0-9\\-_]+)/?$");
        if (!m.Success)
            return null;
        return "/videos/" + m.Groups[1].Value;
    }

    // Player: <source src=".../9070_1080.mp4"> ... 720/480/360/240, bo _preview.mp4.
    // Cac ban deu mp4 tren CDN, khong can Referer.
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        foreach (Match m in Regex.Matches(html, "<source[^>]+src=\"([^\"]+)\"", RegexOptions.IgnoreCase))
        {
            string url = Normalize(m.Groups[1].Value);
            if (string.IsNullOrEmpty(url))
                continue;
            var qm = Regex.Match(url, "_(\\d{3,4})\\.mp4", RegexOptions.IgnoreCase);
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
            && html.IndexOf("id=\"list_videos_related_videos_items\"", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("id=\"list_videos_related_videos_items\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // ===== taxonomy =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Brazzers", "brazzers"),
        ("Fake Hostel", "fake-hostel"),
        ("Fake Taxi", "fake-taxi"),
        ("Pornhub", "pornhub"),
        ("Public Agent", "public-agent"),
        ("Hậu môn", "analnyy-seks"),
        ("Liếm hậu môn", "anilingus"),
        ("BDSM", "bdsm"),
        ("Tóc vàng", "blondinki"),
        ("Mông lớn", "bolshie-popki"),
        ("Ngực lớn", "bolshie-siski"),
        ("Dương vật lớn", "bolshoy-chlen"),
        ("Anh em", "brat-i-sestra"),
        ("Tóc nâu", "bryunetki"),
        ("Bukkake", "bukkake"),
        ("Trong xe", "v-mashine"),
        ("Văn phòng", "v-ofise"),
        ("Webcam", "veb-kamera"),
        ("Gang bang", "gang-bang"),
        ("Thô bạo", "grubyy-seks"),
        ("Quan hệ nhóm", "gruppovuha"),
        ("Thâm nhập kép", "dvoynoe-proniknovenie"),
        ("Trinh nữ", "devstvennicy"),
        ("Cô gái solo", "devushki-solo"),
        ("Tự quay", "domashnee-porno"),
        ("Cực mạnh", "jestkiy-seks"),
        ("JMJ", "jmj"),
        ("Trưởng thành", "zrelye"),
        ("Đồ chơi", "igrushki"),
        ("Ngoại tình", "izmeny"),
        ("Kazakhstan", "kazahskoe-porno"),
        ("Camshot", "kamshoty"),
        ("Casting Woodman", "kasting-vudmana"),
        ("Xuất trong", "konchayut-vnutr"),
        ("Cosplay", "kospley"),
        ("Đẹp", "krasivoe-porno"),
        ("Người đẹp", "krasotki"),
        ("Cận cảnh", "krupnym-planom"),
        ("Cuckold", "kukold"),
        ("Liếm âm hộ", "kunilingus"),
        ("Latinh", "latinki"),
        ("Đồng tính nữ", "lesbiyanki"),
        ("Ngực nhỏ", "malenkie-siski"),
        ("Mẹ", "mamki"),
        ("Mát-xa", "massaj"),
        ("Thủ dâm", "masturbaciya"),
        ("Khác chủng tộc", "mejrassovoe"),
        ("MJM", "mjm"),
        ("Khẩu giao", "minet"),
        ("Trẻ", "molodye"),
        ("Nơi công cộng", "na-publike"),
        ("Cực khoái", "orgazm"),
        ("Orgy", "orgii"),
        ("Góc nhìn thứ nhất", "ot-pervogo-lica"),
        ("Cha và con gái", "otec-i-doch"),
        ("Porno 365", "porno-365"),
        ("Full HD", "porno-full-hd"),
        ("Porno VK", "porno-vk"),
        ("Cách ly", "porno-na-karantine"),
        ("Có trò chuyện", "porno-s-razgovorami"),
        ("Có cốt truyện", "porno-s-syujetom"),
        ("Thực tế", "realnyy-seks"),
        ("Nga", "russkoe-porno"),
        ("Bán dâm", "seks-za-dengi"),
        ("Squirt", "skvirt"),
        ("Strap-on", "strapon"),
        ("Thoát y", "striptiz"),
        ("Mẹ và con trai", "syn-i-mat"),
        ("Đầy đặn", "tolstushki"),
        ("Ukraine", "ukrainskoe-porno"),
        ("Fisting", "fisting"),
        ("Hentai", "hentay"),
        ("Mảnh mai", "hudye"),
        ("Vớ", "chulki"),
        ("Nữ sinh", "shkolnicy"),
        ("Khiêu dâm", "erotika"),
        ("XXX", "xxx"),
        ("Vtrahe", "vtrahe")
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
        string root = host + "/checkporno";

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
        string root = host + "/checkporno";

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
    // Detail: <span class="desc-label"> Категории: </span> <a href=".../categories/<slug>">TEN</a> ...
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("Категории:", StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            int end = html.IndexOf("Теги:", ci + 1, StringComparison.OrdinalIgnoreCase);
            string cseg = end > ci ? html.Substring(ci, end - ci) : html.Substring(ci, Math.Min(3000, html.Length - ci));
            foreach (Match m in Regex.Matches(cseg,
                "href=\"(?:https?://[^\"]*?)?/categories/([a-z0-9\\-]+)\"",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value.ToLowerInvariant();
                string name = CatTitle(slug);
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/checkporno?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/checkporno?rel=" + HttpUtility.UrlEncode(uri)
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
