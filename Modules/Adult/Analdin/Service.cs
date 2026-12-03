using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;
namespace Analdin;
public static class AnaldinTo
{
    // KVS/Porntex tube, UTF-8, CDN get_file/20 (URL nằm thẳng trong flashvars)
    public const string SiteHost = "https://www.analdin.com";

    // home/list: /{list}/[{pg}/] ; category: /categories/{slug}/[{pg}/] ; search: /search/{q}/[{pg}/]
    // Site KHÔNG có sort (đo 2026-12-03: trang list chỉ có 3 listing, không có UI/syscall ?sort_by=)
    // -> bỏ hẳn dòng 2; "Hay nhất/Top Rated" và "Phổ biến/Most Viewed" là list riêng -> dòng 3.
    public static readonly (string slug, string label)[] Lists =
    {
        ("latest-updates", "Mới nhất"),
        ("top-rated", "Hay nhất"),
        ("most-popular", "Phổ biến")
    };

    public static bool IsList(string list)
        => !string.IsNullOrEmpty(list) && Array.Exists(Lists, x => x.slug == list);

    public static string ClampList(string list, string search, string category)
        => string.IsNullOrEmpty(search) && string.IsNullOrEmpty(category) && IsList(list) ? list : null;

    public static string ListLabel(string list)
        => Array.Find(Lists, x => x.slug == list).label;

    public static string Uri(string host, string category, string search, int pg, string list = null)
    {
        if (!string.IsNullOrEmpty(search))
            return pg > 1
                ? $"{host}/search/{HttpUtility.UrlEncode(search)}/{pg}/"
                : $"{host}/search/{HttpUtility.UrlEncode(search)}/";

        if (!string.IsNullOrEmpty(category))
            return pg > 1 ? $"{host}/categories/{category}/{pg}/" : $"{host}/categories/{category}/";

        if (IsList(list))
            return pg > 1 ? $"{host}/{list}/{pg}/" : $"{host}/{list}/";

        return pg > 1 ? $"{host}/latest-updates/{pg}/" : $"{host}/latest-updates/";
    }

    public static List<MenuItem> ListMenu(string host)
    {
        var items = new List<MenuItem>(Lists.Length);
        foreach (var x in Lists)
            items.Add(new MenuItem(x.label, host + "/analdin?list=" + x.slug));
        return items;
    }

    // Menu thể loại: 175 mục nằm trong popup #popup-categories (chỉ có ở trang list/detail)
    public static List<MenuItem> Categories(string host, ReadOnlySpan<char> html)
    {
        var result = new List<MenuItem>();
        if (html.IsEmpty)
            return result;

        int idx = html.IndexOf("id=\"popup-categories\"");
        if (idx < 0)
            return result;

        var block = html.Slice(idx);
        var rx = Rx.Split("href=\"" + SiteHost + "/categories/", block, 1);
        if (rx.Count == 0)
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rx.Rows())
        {
            string slug = row.Match("^([a-z0-9-]+)/\"");
            if (string.IsNullOrEmpty(slug) || !seen.Add(slug))
                continue;
            string title = row.Match(">([^<]+)</a>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;
            result.Add(new MenuItem(HttpUtility.HtmlDecode(title), host + "/analdin?c=" + slug));
        }
        return result;
    }

    // Tìm category thật khớp tên chip (so không dấu, không phân biệt hoa thường)
    public static string MatchCategorySlug(List<MenuItem> categories, string name)
    {
        if (categories == null || string.IsNullOrWhiteSpace(name))
            return null;
        string key = Fold(name);
        foreach (var c in categories)
        {
            string slug = System.Uri.UnescapeDataString(c.playlist_url ?? "");
            int i = slug.IndexOf("c=", StringComparison.Ordinal);
            if (i < 0)
                continue;
            string s = slug.Substring(i + 2);
            if (Fold(c.title) == key || s == Slug(name))
                return s;
        }
        return null;
    }

    static string Fold(string s)
    {
        s = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char ch in s)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return Regex.Replace(sb.ToString().Replace('đ', 'd').Replace('Đ', 'D').ToLowerInvariant(), "\\s+", " ").Trim();
    }

    public static string Slug(string name)
    {
        string s = Fold(name);
        s = Regex.Replace(s, "[^a-z0-9]+", "-").Trim('-');
        return s;
    }

    public static List<PlaylistItem> Playlist(string host, ReadOnlySpan<char> html)
        => Cards(host, html);

    // trang list có <li class="last-page"><a href="/latest-updates/2821/">Last</a>
    public static int TotalPages(ReadOnlySpan<char> html)
    {
        int idx = html.IndexOf("class=\"last-page\"");
        if (idx < 0)
            return 1;
        string n = Rx.Match(html.Slice(idx), "href=\"[^\"]*?/([0-9]+)/\"");
        return int.TryParse(n, out int pages) && pages > 0 ? pages : 1;
    }

    // khối "Related Videos": <div class="related-videos" id="list_videos_related_videos">
    public static List<PlaylistItem> Related(string host, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int idx = html.IndexOf("list_videos_related_videos");
        if (idx < 0)
            return null;
        return Cards(host, html.Slice(idx));
    }

    // card: <div class="item  "> <a class="popup-video-link" href="https://www.analdin.com/videos/<id>/<slug>/"
    //         thumb="..." vthumb="..."> <strong>Tên</strong> ... <div class="duration">12:34</div>
    static List<PlaylistItem> Cards(string host, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        var cards = Rx.Split("<div class=\"item\\s*\">", html, 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards.Rows())
        {
            string href = card.Match("href=\"" + SiteHost + "(/videos/[0-9]+/[^\"]+/)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;
            // đo 2026-12-03: site đổi <strong> -> <strong class="title">
            string title = card.Match("<strong[^>]*>([^<]+)</strong>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("title=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(title))
                continue;
            string img = card.Match("thumb=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                img = card.Match("<img[^>]+data-original=\"([^\"]+)\"");
            string time = card.Match("<div class=\"duration\">([^<]+)</div>", trim: true);
            playlists.Add(new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title),
                video = "analdin/vidosik?uri=" + HttpUtility.UrlEncode(href),
                picture = img,
                time = time,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "analdin",
                    href = href,
                    image = img
                }
            });
        }
        return playlists.Count > 0 ? playlists : null;
    }

    // chỉ nhận /videos/<id>/<slug>/ — chặn SSRF/host lạ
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
        if (!uri.StartsWith("/videos/", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!uri.EndsWith("/", StringComparison.Ordinal))
            uri += "/";
        if (uri.IndexOfAny(new[] { '?', '#', ' ', '\r', '\n' }) >= 0)
            return null;
        return uri;
    }

    // flashvars: video_url (540p), video_alt_url (720p HD), có thể có alt2/alt3
    public static StreamItem Stream(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        var list = new List<(string key, string label, string url)>();
        foreach (string key in new[] { "video_alt_url3", "video_alt_url2", "video_alt_url", "video_url" })
        {
            string url = Rx.Match(html, key + ":\\s*'([^']+)'");
            if (string.IsNullOrEmpty(url) || !url.Contains("/get_file/"))
                continue;
            if (list.Exists(x => x.url == url))
                continue;
            string label = Rx.Match(html, key + "_text:\\s*'([^']+)'");
            list.Add((key, string.IsNullOrWhiteSpace(label) ? null : label.Trim(), url));
        }
        if (list.Count == 0)
            return null;

        var qualitys = new Dictionary<string, string>();
        foreach (var x in list)
        {
            string q = Quality(x.label, x.key);
            if (string.IsNullOrEmpty(q) || qualitys.ContainsKey(q))
                continue;
            qualitys[q] = x.url;
        }
        if (qualitys.Count == 0)
            return null;

        if (!qualitys.ContainsKey("auto"))
        {
            foreach (string q in new[] { "2160p", "1080p", "720p", "540p", "480p", "360p" })
            {
                if (qualitys.TryGetValue(q, out string u)) { qualitys["auto"] = u; break; }
            }
            if (!qualitys.ContainsKey("auto"))
                qualitys["auto"] = qualitys.Values.First();
        }

        return new StreamItem() { qualitys = qualitys };
    }

    static string Quality(string label, string key)
    {
        var m = Regex.Match(label ?? "", "([0-9]{3,4})p", RegexOptions.IgnoreCase);
        if (m.Success)
            return m.Groups[1].Value + "p";

        return key switch
        {
            "video_alt_url3" => "2160p",
            "video_alt_url2" => "1080p",
            "video_alt_url" => "720p",
            "video_url" => "540p",
            _ => null
        };
    }

    // Popup long-press: thể loại của video + "Liên quan" (typed như Vtrahe)
    public static PopupResult Popup(string host, string uri, ReadOnlySpan<char> html, List<MenuItem> categories)
    {
        if (html.IsEmpty)
            return null;

        string htmlStr = new string(html);
        var groups = new List<PopupGroup>();

        List<PopupItem> From(string key, Func<string, string> url)
        {
            string csv = Rx.Match(htmlStr.AsSpan(), key + ":\\s*'([^']*)'");
            csv = csv?.Trim();
            if (string.IsNullOrWhiteSpace(csv))
                return null;
            var items = new List<PopupItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in HttpUtility.HtmlDecode(csv).Split(','))
            {
                string name = raw.Trim();
                if (string.IsNullOrEmpty(name) || !seen.Add(name))
                    continue;
                items.Add(new PopupItem { title = name, url = url(name) });
            }
            return items.Count > 0 ? items : null;
        }

        var cats = From("video_categories", name =>
        {
            string slug = MatchCategorySlug(categories, name);
            return slug != null ? host + "/analdin?c=" + slug : host + "/analdin?search=" + HttpUtility.UrlEncode(name);
        });
        if (cats != null)
            groups.Add(new PopupGroup { title = "Thể loại", items = cats });

        var models = From("video_models", name => host + "/analdin?search=" + HttpUtility.UrlEncode(name));
        if (models != null)
            groups.Add(new PopupGroup { title = "Diễn viên", items = models });

        var tags = From("video_tags", name => host + "/analdin?search=" + HttpUtility.UrlEncode(name));
        if (tags != null)
            groups.Add(new PopupGroup { title = "Thẻ", items = tags });

        if (!string.IsNullOrEmpty(uri) && html.IndexOf("list_videos_related_videos") >= 0)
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
                        url = host + "/analdin?rel=" + HttpUtility.UrlEncode(uri)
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
