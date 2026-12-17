using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Pornve;

public static class PornveTo
{
    // KVS tube (theme pornve), HTML server-side, UTF-8.
    // Stream: detail co video_url (480p) + video_alt_url (_720p), ca hai 302 sang
    //         /remote_control.php?file=... => bat streamproxy de Lampac fetch/serve.
    public const string SiteHost = "https://pornve.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== sap xep =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("latest-updates", "Mới nhất"),
        ("top-rated", "Hay nhất"),
        ("most-popular", "Phổ biến")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        foreach (var x in Sorts)
        {
            if (x.slug == sort)
                return sort;
        }
        return "";
    }

    public static string SortLabel(string sort)
    {
        string s = ClampSort(sort);
        foreach (var x in Sorts)
        {
            if (x.slug == s)
                return x.label;
        }
        return "Mới nhất";
    }

    // The loai = /tags/{slug}/ , trang N = /tags/{slug}/by/latest/{N}/
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$"))
            return null;
        switch (c)
        {
            case "video":
            case "tags":
            case "search":
            case "members":
            case "get_file":
            case "contents":
            case "latest-updates":
            case "top-rated":
            case "most-popular":
            case "login":
            case "signup":
            case "static":
                return null;
        }
        return c;
    }

    public static string Uri(string host, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/tags/{c}/by/latest/{pg}/" : $"{host}/tags/{c}/";

        string s = ClampSort(sort);
        if (!string.IsNullOrEmpty(s))
            return s == "latest-updates" ? $"{host}/latest-updates/{pg}/" : $"{host}/{s}/all_time/{pg}/";

        return $"{host}/latest-updates/{pg}/";
    }

    public static string SearchUrl(string host, string search, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        if (pg < 1)
            pg = 1;
        return host.TrimEnd('/') + "/search/" + HttpUtility.UrlEncode((search ?? "").Trim()) + "/" + pg + "/";
    }

    public static string ModelUrl(string host, string m, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        if (string.IsNullOrWhiteSpace(m) || !Regex.IsMatch(m, "^\\d+$"))
            return null;
        if (pg < 1)
            pg = 1;
        return pg > 1 ? $"{host}/members/{m}/{pg}/" : $"{host}/members/{m}/";
    }

    // ===== danh sach video =====
    // <div class="thumb item ">
    //   <a href="https://pornve.com/video/<id>/<slug>/" title="TEN">
    //     <div class="img-holder">
    //       <img src="..." data-webp="..." alt="TEN" data-preview="...">
    //       <div class="item-bottom"><div class="time">15:32</div></div>
    //     </div>
    //     <div class="title">TEN</div>
    const string CardSplit = "class=\"thumb item";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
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
            string href = card.Match("<a href=\"([^\"]+)\"");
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
            if (!Regex.IsMatch(path, "^/video/\\d+/[a-z0-9\\-]+/$", RegexOptions.IgnoreCase))
                continue;
            if (!seen.Add(path))
                continue;

            string title = card.Match("<div class=\"title\">(.*?)</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<[^>]+alt=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", "").Trim();
            title = HttpUtility.HtmlDecode(title);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("data-webp=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;
            else if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            string dur = card.Match("<div class=\"time\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);

            var item = new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "pornve",
                    href = abs,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Dem trang tu pagination cua site (home 16353, search 300, tag chi 1 trang).
    public static int Pages(ReadOnlySpan<char> html, string c, string search, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        string pat;

        if (!string.IsNullOrWhiteSpace(search))
            pat = "/search/[^/\"]+/(\\d+)/";
        else if (!string.IsNullOrEmpty(ClampC(c)))
            pat = "/tags/[a-z0-9\\-]+/by/latest/(\\d+)/";
        else
            pat = "/(?:latest-updates|top-rated|most-popular)(?:/all_time)?/(\\d+)/";

        int best = pg;
        foreach (Match m in Regex.Matches(t, pat, RegexOptions.IgnoreCase))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > best)
                best = n;
        }
        return best;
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
            if (!u.Host.Equals("pornve.com", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".pornve.com", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/video/(\\d+)/([a-z0-9\\-]+)/$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return "/video/" + m.Groups[1].Value + "/" + m.Groups[2].Value + "/";
    }

    // video_url_text: '480p'  video_url: 'https://.../get_file/...mp4/?v-acctoken=...'
    // video_alt_url_text: '720p'  video_alt_url: '..._720p.mp4/?v-acctoken=...'
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        void add(string urlKey, string textKey)
        {
            var mu = Regex.Match(html, urlKey + ":[\\t ]+'([^']+)'");
            if (!mu.Success)
                return;
            string url = Normalize(mu.Groups[1].Value);
            if (string.IsNullOrEmpty(url))
                return;

            var mt = Regex.Match(html, textKey + ":[\\t ]+'([^']*)'");
            string q = mt.Success ? mt.Groups[1].Value.Trim() : null;
            if (string.IsNullOrWhiteSpace(q))
                q = url.Contains("_720p") ? "720p" : "480p";

            qualitys[q] = url;
        }

        add("video_url", "video_url_text");
        add("video_alt_url", "video_alt_url_text");

        if (qualitys.Count > 0 && !qualitys.ContainsKey("auto"))
            qualitys["auto"] = qualitys.ContainsKey("720p") ? qualitys["720p"] : qualitys["480p"];

        return qualitys;
    }

    static string Normalize(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        url = HttpUtility.HtmlDecode(url.Trim()).Replace("\\u0026", "&").Replace("\\/", "/");
        if (url.StartsWith("//", StringComparison.Ordinal))
            url = "https:" + url;
        if (url.StartsWith("/", StringComparison.Ordinal))
            url = SiteHost + url;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        return url;
    }

    const string RelatedSplit = "id=\"list_videos_related_videos_items\"";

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

    // <a href="https://pornve.com/members/63372/" class="sub-btn"> ... <em> valllb </em> ...
    public static List<(string id, string name)> Models(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "<a href=\"https?://pornve\\.com/members/(\\d+)/\"[^>]*>(.*?)</a>", RegexOptions.Singleline))
        {
            string id = m.Groups[1].Value;
            string name = Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ");
            name = Regex.Replace(name, "\\s+", " ").Trim();
            name = HttpUtility.HtmlDecode(name);
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(id))
                continue;
            res.Add((id, name));
        }
        return res;
    }

    // ===== taxonomy (menu the loai, khop yaml NextHUB) =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Tóc vàng", "blonde"),
        ("Đã cạo", "shaved"),
        ("Âm hộ khít", "tight-pussy"),
        ("Tóc nâu", "brunette"),
        ("Phụ nữ trưởng thành", "milf"),
        ("Khẩu giao sâu", "deepthroat"),
        ("Góc nhìn thứ nhất", "pov"),
        ("Xuất tinh lên mặt", "facial"),
        ("Châu Á", "asian"),
        ("Xuất tinh trong", "creampie"),
        ("Ngón tay", "fingering"),
        ("Quan hệ mạnh", "hardcore"),
        ("Mỹ Latinh", "latina"),
        ("Ngực tự nhiên", "natural-tits"),
        ("Tư thế từ phía sau", "doggy"),
        ("Nghiệp dư", "amateur"),
        ("Ngực lớn", "big-tits"),
        ("Quan hệ hậu môn", "anal")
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
        return Regex.Replace(slug.Replace('-', ' ').Replace('_', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornve";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search) || !string.IsNullOrEmpty(ClampC(c)))
            return res;

        var sub = new List<MenuItem>(Sorts.Length);
        foreach (var x in Sorts)
        {
            string q = x.slug == "latest-updates" ? "" : "?sort=" + HttpUtility.UrlEncode(x.slug);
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
        string root = host + "/pornve";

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

        var models = Models(html);
        if (models.Count > 0)
        {
            var items = new List<PopupItem>(models.Count);
            foreach (var (id, name) in models)
            {
                items.Add(new PopupItem
                {
                    title = name,
                    url = host + "/pornve?m=" + id
                });
            }
            groups.Add(new PopupGroup { title = "Diễn viên", items = items });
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
                        url = host + "/pornve?rel=" + HttpUtility.UrlEncode(uri)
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
