using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace RusPornoNet;

public static class RusPornoNetTo
{
    // Tube Nga (KVS), UTF-8, HTML server-side. HTTP thuong (curl_cffi) tai duoc list/detail.
    // Stream: get_file 302 -> russkoeporno.pornozw.com/remote_control.php, 206 video/mp4.
    // Bat streamproxy de Lampac fetch/serve (client Android khong theo duoc redirect).
    public const string SiteHost = "https://wvw.russkoe-porno.net";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // The loai = slug trong /category/<slug>/{N}/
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
            case "category":
            case "categories":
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
    //   top-level: "/latest-updates/" ; pg>1 -> "{pg}/"
    //   category:  "/category/{c}/" ; pg>1 -> "{pg}/"
    //   search:    "/search/{q}/" ; pg>1 -> "?from_videos={pg}"
    public static string Uri(string host, string search, string c, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim());
            string url = $"{host}/search/{q}/";
            if (pg > 1)
                url += $"?from_videos={pg}";
            return url;
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/category/{c}/{pg}/" : $"{host}/category/{c}/";

        return pg > 1 ? $"{host}/latest-updates/{pg}/" : $"{host}/latest-updates/";
    }

    // ===== danh sach video =====
    // card: <div class="item  ">
    //         <a href="https://wvw.russkoe-porno.net/<slug>/" title="TEN">
    //           <div class="img"><img class="thumb lazy-load" ...
    //             data-original="https://wvw.russkoe-porno.net/contents/videos_screenshots/.../280x210/1.jpg" alt="TEN"></div>
    //           <strong class="title">TEN</strong>
    //           <div class="top-info"><div class="wrap"><div class="duration">13:31</div></div></div>
    //         </a>
    //       </div>
    const string CardSplit = "<div class=\"item";

    // Container danh sach chinh doi theo loai trang:
    //   search   -> list_videos_videos_list_search_result_items
    //   category -> list_videos_common_videos_list_items
    //   home p1  -> list_videos_latest_videos_list_items  (/latest-updates/)
    //   home "/" -> list_videos_most_recent_videos_items
    static readonly string[] ListIds =
    {
        "id=\"list_videos_videos_list_search_result_items\"",
        "id=\"list_videos_common_videos_list_items\"",
        "id=\"list_videos_latest_videos_list_items\"",
        "id=\"list_videos_most_recent_videos_items\""
    };

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();

        // Chi lay container danh sach chinh (bo qua menu/sidebar cung trang).
        int start = -1;
        foreach (var id in ListIds)
        {
            int i = t.IndexOf(id, StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                start = i;
                break;
            }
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
                    site = "ruspornonet",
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
    //   list/category: data-parameters="sort_by:post_date;from:120"
    //   search:        data-parameters="q:...;from_videos+from_albums:67"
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
            if (!u.Host.Equals("russkoe-porno.net", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".russkoe-porno.net", StringComparison.OrdinalIgnoreCase))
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

    // Player: flashvars video_url: 'https://wvw.russkoe-porno.net/get_file/.../NNNN.mp4/?v-acctoken=...'
    // Chi 1 ban mp4 -> quality auto. Bo "/" truoc "?" de ro duoi .mp4.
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
        ("Thủ dâm", "masturbaciya"),
        ("Ghi hình private", "zapisi-privatov"),
        ("Đồng tính nữ", "lesbiyanki"),
        ("Mông lớn", "bolshie-popy"),
        ("Ngực lớn", "bolshie-siski"),
        ("Vớ", "v-chulkah"),
        ("Khẩu giao", "minet"),
        ("Đẹp", "krasivoe"),
        ("Fetish", "fetish"),
        ("Mẹ", "mamki"),
        ("Tuyển tập", "podborki"),
        ("Khiêu dâm", "erotika"),
        ("Tự quay", "domashnee"),
        ("Trẻ", "molodye"),
        ("Hậu môn", "analnoe"),
        ("Porno", "porno"),
        ("Trưởng thành", "zrelye"),
        ("Vợ chồng", "muj-i-jena"),
        ("Porno HD", "porno-hd"),
        ("Mát-xa", "massaj"),
        ("Đầy đặn", "tolstushki"),
        ("Gia đình", "semeynoe"),
        ("Có trò chuyện", "s-razgovorami"),
        ("Nhẹ nhàng", "nejnoe"),
        ("Cuckold", "kukold"),
        ("Loạn luân", "incest"),
        ("Quan hệ nhóm", "gruppovoe"),
        ("Có cốt truyện", "s-syujetom"),
        ("Thống trị", "dominirovanie"),
        ("Pickup", "pikap"),
        ("Thô bạo", "jestkoe"),
        ("Casting", "kastingi"),
        ("Phim", "filmy"),
        ("Swingers", "svingery"),
        ("Say rượu", "pyanye")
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
    // Site KHONG co sort that (?sort_by= bi bo qua -> tra cung trang). Theo chuan SORT:
    // bo han dong "Sap xep", chi con Tim kiem + The loai.
    public static List<MenuItem> MenuHead(string host, string search)
    {
        host = host.TrimEnd('/');
        string root = host + "/ruspornonet";

        return new List<MenuItem>(1)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories)
    {
        host = host.TrimEnd('/');
        string root = host + "/ruspornonet";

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
    // Detail: <div class="item"> Категории: <a href=".../category/<slug>/">TEN</a> ...
    //         video_tags/video_models rong -> khong co the loai phu.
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
            int end = html.IndexOf("</div>", ci, StringComparison.OrdinalIgnoreCase);
            string cseg = end > ci ? html.Substring(ci, end - ci) : html.Substring(ci, Math.Min(3000, html.Length - ci));
            foreach (Match m in Regex.Matches(cseg,
                "href=\"(?:https?://[^\"]*?)?/category/([a-z0-9\\-]+)/\"",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value.ToLowerInvariant();
                string name = CatTitle(slug);
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/ruspornonet?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/ruspornonet?rel=" + HttpUtility.UrlEncode(uri)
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
