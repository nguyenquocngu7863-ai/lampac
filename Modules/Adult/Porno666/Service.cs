using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Porno666;

public static class Porno666To
{
    // Tube Nga (KVS), UTF-8, HTML server-side. HTTP thuong tai duoc list/detail.
    // Stream: detail -> iframe porno666.video/embed/<id> -> video_url (360p) + video_alt_url (720p).
    // get_file 302 -> mos2.porno666.video/remote_control.php; player Android khong theo duoc redirect
    // => bat streamproxy de Lampac fetch/serve.
    public const string SiteHost = "https://wwwp.porno666.news";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    // 3 khoi path-based: /latest-updates/ , /top-rated/ , /most-popular/.
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("top-rated", "Hay nhất"),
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
    //   top-level: "/latest-updates/{pg}/" | "/top-rated/{pg}/" | "/most-popular/{pg}/"
    //   category:  "/categories/{c}/{pg}/"          (site KHONG co sort cho category: .../top-rated/ -> 404)
    //   search:    "/search/{q}/"                    (page 2 -> 404 => chi 1 trang)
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
            return $"{host}/search/{q}/";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return $"{host}/categories/{c}/{pg}/";

        string path = ClampSort(sort) is var s && s.Length > 0 ? s : "latest-updates";
        return $"{host}/{path}/{pg}/";
    }

    // ===== danh sach video =====
    // card: <div class="item trailer">
    //         <a href="https://wwwp.porno666.news/video/<id>/" title="TEN">
    //           <div class="img"><img ... data-original="https://.../533x300/1.jpg" alt="TEN">
    //           <div class="duration">39:14</div>
    const string CardSplit = "<div class=\"item";

    static readonly string[] ListIds =
    {
        "id=\"list_videos_videos_list_search_result_items\"",
        "id=\"list_videos_common_videos_list_items\"",
        "id=\"list_videos_latest_videos_list_items\"",
        "id=\"list_videos_most_recent_videos_list_items\""
    };

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();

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
            if (!Regex.IsMatch(href, "^/video/\\d+$", RegexOptions.IgnoreCase))
                continue;
            if (!seen.Add(href))
                continue;

            string title = card.Match("<a [^>]*title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-original=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            string dur = card.Match("<div class=\"duration\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);

            // Site khong in nhan chat luong tren card -> quality = null.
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
                    site = "porno666",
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

    // Nut "Последняя" -> /latest-updates/509/ ; category -> /categories/<c>/127/
    // Search khong co pager (page 2 = 404) => giu pg (1).
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        var m = Regex.Match(t, "class=\"last\">\\s*<a[^>]*href=\"[^\"]*/(\\d+)/\"", RegexOptions.IgnoreCase);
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
            if (!u.Host.Equals("porno666.news", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".porno666.news", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/video/(\\d+)/?$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return "/video/" + m.Groups[1].Value + "/";
    }

    // iframe src="https://porno666.video/embed/<id>" trong trang detail.
    public static string EmbedUrl(string detailHtml)
    {
        if (string.IsNullOrEmpty(detailHtml))
            return null;
        var m = Regex.Match(detailHtml, "https?://porno666\\.video/embed/(\\d+)", RegexOptions.IgnoreCase);
        if (!m.Success)
        {
            var d = Regex.Match(detailHtml, "/video/(\\d+)/", RegexOptions.IgnoreCase);
            if (!d.Success)
                return null;
            return "https://porno666.video/embed/" + d.Groups[1].Value;
        }
        return "https://porno666.video/embed/" + m.Groups[1].Value;
    }

    // Player: flashvars video_url (360p) + video_alt_url (720p, video_alt_url_hd=1).
    // Bo "/" truoc "?" de ro duoi .mp4.
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        string u360 = MatchVar(html, "video_url");
        string uAlt = MatchVar(html, "video_alt_url");
        string altText = MatchVarRaw(html, "video_alt_url_text");

        if (!string.IsNullOrEmpty(uAlt))
            qualitys[QualityKey(altText, "720p")] = uAlt;
        if (!string.IsNullOrEmpty(u360))
            qualitys["360p"] = u360;

        string best = !string.IsNullOrEmpty(uAlt) ? uAlt : u360;
        if (!string.IsNullOrEmpty(best))
            qualitys["auto"] = best;

        return qualitys;
    }

    static string QualityKey(string text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;
        text = text.Trim().ToLowerInvariant();
        return Regex.IsMatch(text, "^\\d{3,4}p$") ? text : fallback;
    }

    static string MatchVar(string html, string name)
    {
        var m = Regex.Match(html, name + ":[\\t ]*'([^']+)'", RegexOptions.IgnoreCase);
        if (!m.Success)
            m = Regex.Match(html, name + ":[\\t ]*\"([^\"]+)\"", RegexOptions.IgnoreCase);
        return m.Success ? Normalize(m.Groups[1].Value) : null;
    }

    static string MatchVarRaw(string html, string name)
    {
        var m = Regex.Match(html, name + ":[\\t ]*'([^']*)'", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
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
        ("Châu Á", "aziatki"),
        ("Hậu môn", "analnyy-seks"),
        ("BDSM", "bdsm"),
        ("Tóc vàng", "blondinki"),
        ("Ngực lớn", "bolshie-siski"),
        ("Dương vật lớn", "bolshie-chleny"),
        ("Tóc nâu", "bryunetki"),
        ("Không cạo", "volosatye"),
        ("Quan hệ nhóm", "gruppovoe"),
        ("Tự quay", "domashnee-i-chastnoe"),
        ("Vợ", "jeny"),
        ("Quan hệ mạnh", "jestkoe"),
        ("Mông lớn", "jopy"),
        ("Trưởng thành", "zrelye"),
        ("Đồ chơi", "igrushki"),
        ("Ngoại tình", "izmena"),
        ("Thử vai", "kasting"),
        ("Phụ nữ trưởng thành", "mamki"),
        ("Mát-xa", "massaj"),
        ("Thủ dâm nữ", "masturbaciya"),
        ("Khẩu giao", "minet"),
        ("Người trẻ 18+", "molodye"),
        ("Không dàn dựng", "ne-postanovochnoe"),
        ("Nam da đen", "negry"),
        ("Cực khoái", "orgazmy"),
        ("Làm quen", "pikap"),
        ("VK", "porno-vk"),
        ("Phim", "porno-film"),
        ("Say rượu", "pyanye"),
        ("Tư thế từ phía sau", "rakom"),
        ("Nga", "russkoe"),
        ("Tóc đỏ", "ryjie"),
        ("Swinger", "svingery"),
        ("Quan hệ ba người", "seks-vtroem"),
        ("Tinh dịch", "sperma"),
        ("Đang ngủ", "spyashchie"),
        ("Strap-on", "strapon"),
        ("Sinh viên", "studenty"),
        ("Đầy đặn", "tolstye"),
        ("Mảnh mai", "hudye"),
        ("Vớ dài", "chulki-i-kolgotki"),
        ("Nhật Bản", "yaponskoe")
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
    // Sort chi co o top-level (category khong co sort: .../top-rated/ -> 404).
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/porno666";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search) || !string.IsNullOrEmpty(ClampC(c)))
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

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/porno666";

        var menu = new List<MenuItem>(8);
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

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("Категории:", StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            int end = html.IndexOf("</div>", ci, StringComparison.OrdinalIgnoreCase);
            string cseg = end > ci ? html.Substring(ci, end - ci) : html.Substring(ci, Math.Min(3000, html.Length - ci));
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
                    url = host + "/porno666?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/porno666?rel=" + HttpUtility.UrlEncode(uri)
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
