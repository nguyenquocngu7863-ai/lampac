using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace P123Porno;

public static class P123PornoTo
{
    // Tube Nga (KVS), UTF-8, HTML server-side. HTTP thuong (curl_cffi) tai duoc list/detail.
    // Stream: get_file 302 -> *.pornozw.com, 206 video/mp4. Bat streamproxy de Lampac fetch/serve
    // (client Android khong theo duoc redirect).
    public const string SiteHost = "https://123porno.org";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    // 3 khoi tinh: /latest-updates/ , /top-rated/ , /most-popular/ (path-based, ?sort_by= bi bo qua).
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

    // The loai = slug trong /categories/<slug>/{N}/
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "latest-updates":
            case "top-rated":
            case "most-popular":
            case "categories":
            case "category":
            case "tags":
            case "tag":
            case "models":
            case "model":
            case "search":
            case "login":
            case "register":
            case "signup":
                return null;
        }
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   top-level: "/latest-updates/" | "/top-rated/" | "/most-popular/" ; pg>1 -> "{pg}/"
    //   category:  "/categories/{c}/" ; pg>1 -> "{pg}/" ; sort "?sort_by=rating|video_viewed"
    //   search:    "/search/{q}/" ; pg>1 -> "?from_videos={pg}" ; sort "?sort_by=..."
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        sort = ClampSort(sort);
        string sortQs = sort == "rating" ? "?sort_by=rating" : sort == "video_viewed" ? "?sort_by=video_viewed" : "";

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            string url = $"{host}/search/{q}/";
            if (pg > 1)
                url += sortQs.Length == 0 ? $"?from_videos={pg}" : sortQs + $"&from_videos={pg}";
            else if (sortQs.Length > 0)
                url += sortQs;
            return url;
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
        {
            string url = pg > 1 ? $"{host}/categories/{c}/{pg}/" : $"{host}/categories/{c}/";
            return url + sortQs;
        }

        string path = sort == "rating" ? "top-rated" : sort == "video_viewed" ? "most-popular" : "latest-updates";
        return pg > 1 ? $"{host}/{path}/{pg}/" : $"{host}/{path}/";
    }

    // ===== danh sach video =====
    // card: <div class="item  ">
    //         <a href="https://123porno.org/<slug>/" title="TEN">
    //           <div class="img"><img class="thumb lazy-load" ...
    //             data-original="https://123porno.org/contents/videos_screenshots/.../280x210/1.jpg" alt="TEN"></div>
    //           <strong class="title">TEN</strong>
    //           <div class="top-info"><div class="wrap"><div class="duration">18:16</div></div></div>
    //         </a>
    //       </div>
    const string CardSplit = "<div class=\"item";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();

        // Chi lay container danh sach chinh (bo qua menu/sidebar cung trang).
        int ci = t.IndexOf("id=\"list_videos_common_videos_list_items\"", StringComparison.OrdinalIgnoreCase);
        int si = t.IndexOf("id=\"list_videos_videos_list_search_result_items\"", StringComparison.OrdinalIgnoreCase);
        int ri = t.IndexOf("id=\"list_videos_related_videos_items\"", StringComparison.OrdinalIgnoreCase);
        int start = -1;
        foreach (int i in new[] { ci, si, ri })
        {
            if (i >= 0 && (start < 0 || i < start))
                start = i;
        }
        if (start > 0)
            t = t.Substring(start);

        int pe = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        if (pe > 0)
            t = t.Substring(0, pe);

        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a href=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(href))
                continue;

            if (href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!System.Uri.TryCreate(href, UriKind.Absolute, out var u))
                    continue;
                href = u.AbsolutePath;
            }
            href = href.TrimEnd('/');
            if (!Regex.IsMatch(href, "^/[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
                continue;
            if (ClampC(href.Substring(1)) == null)
                continue;
            if (!seen.Add(href))
                continue;

            string title = card.Match("<a [^>]*title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<strong class=\"title\">\\s*([^<]+?)\\s*</strong>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-original=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            string dur = card.Match("<div class=\"duration\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);

            // Site khong in nhan chat luong dang chu tren card -> quality = null.
            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode(href + "/"),
                picture = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img),
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                quality = null,
                bookmark = new Bookmark()
                {
                    site = "p123porno",
                    href = href + "/",
                    image = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img)
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // KVS in tong so trang trong nut "Последняя":
    //   list/category: data-parameters="sort_by:post_date;from:38"
    //   search:        data-parameters="q:...;from_videos+from_albums:42"
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        int i = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return pg;
        int e = t.IndexOf("</ul>", i, StringComparison.OrdinalIgnoreCase);
        string p = e > i ? t.Substring(i, e - i) : t.Substring(i);

        var m = Regex.Match(p, "class=\"last\">\\s*<a[^>]*data-parameters=\"[^\"]*(?:from|from_videos\\+from_albums):(\\d+)\"", RegexOptions.IgnoreCase);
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
            if (!u.Host.Equals("123porno.org", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".123porno.org", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/([a-z0-9\\-]+)/?$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        string slug = m.Groups[1].Value.ToLowerInvariant();
        if (ClampC(slug) == null)
            return null;
        return "/" + slug + "/";
    }

    // Player: flashvars video_url: 'https://123porno.org/get_file/.../NNNN.mp4/?v-acctoken=...'
    // Cung 1 ban mp4 -> quality auto. Bo "/" truoc "?" de ro duoi .mp4.
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var m = Regex.Match(html, "video_url:[\\t ]*'([^']+)'", RegexOptions.IgnoreCase);
        if (!m.Success)
            m = Regex.Match(html, "video_url:[\\t ]*\"([^\"]+)\"", RegexOptions.IgnoreCase);
        if (!m.Success)
            return qualitys;

        string url = Normalize(m.Groups[1].Value);
        if (string.IsNullOrEmpty(url))
            return qualitys;

        qualitys["auto"] = url;
        return qualitys;
    }

    static string Normalize(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        url = HttpUtility.HtmlDecode(url.Trim()).Replace("\\u0026", "&").Replace("\\/", "/");
        url = url.Replace(".mp4/?", ".mp4?");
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
        ("Đồng tính nữ", "lesbiyanki"),
        ("Thủ dâm", "masturbaciya"),
        ("Porno", "porno"),
        ("Khẩu giao", "minet"),
        ("Đẹp", "krasivoe"),
        ("Khiêu dâm", "erotika"),
        ("Mát-xa", "massaj"),
        ("Cuckold", "kukold"),
        ("Ghi hình private", "zapisi-privatov"),
        ("Ngực lớn", "bolshie-siski"),
        ("Thô bạo", "jestkoe"),
        ("Trẻ", "molodye"),
        ("Fetish", "fetish"),
        ("Porno HD", "porno-hd"),
        ("Swingers", "svingery"),
        ("Hậu môn", "analnoe"),
        ("Vớ", "v-chulkah"),
        ("Có trò chuyện", "s-razgovorami"),
        ("Tự quay", "domashnee"),
        ("Nhẹ nhàng", "nejnoe"),
        ("Vợ chồng", "muj-i-jena"),
        ("Quan hệ nhóm", "gruppovoe"),
        ("Mẹ", "mamki"),
        ("Tuyển tập", "podborki"),
        ("Gia đình", "semeynoe"),
        ("Có cốt truyện", "s-syujetom"),
        ("Mông lớn", "bolshie-popy"),
        ("Thống trị", "dominirovanie"),
        ("Pickup", "pikap"),
        ("Say rượu", "pyanye"),
        ("Loạn luân", "incest"),
        ("Trưởng thành", "zrelye"),
        ("Casting", "kastingi"),
        ("Đầy đặn", "tolstushki")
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
        string root = host + "/p123porno";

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
        string root = host + "/p123porno";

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
    // Detail: <div class="item"> Категории: <a href=".../categories/<slug>/">TEN</a> ...
    //         <div class="item"> Тэги: <a href=".../tags/<slug>/">tag Nga</a> ...
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("Категории:", StringComparison.OrdinalIgnoreCase);
        int ti = ci >= 0 ? html.IndexOf("Тэги:", ci + 1, StringComparison.OrdinalIgnoreCase) : -1;
        if (ti < 0 && ci >= 0)
            ti = html.IndexOf("Теги:", ci + 1, StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            string cseg = ti > ci ? html.Substring(ci, ti - ci) : html.Substring(ci, Math.Min(3000, html.Length - ci));
            foreach (Match m in Regex.Matches(cseg,
                "href=\"(?:https?://[^\"]*?)?/categories/([a-z0-9\\-]+)/\"",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value.ToLowerInvariant();
                string name = CatTitle(slug);
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/p123porno?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/p123porno?rel=" + HttpUtility.UrlEncode(uri)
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
