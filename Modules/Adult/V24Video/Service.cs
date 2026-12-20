using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace V24Video;

public static class V24VideoTo
{
    // 24video.porn (mirror rn.24videos.space) — HTML server-side, UTF-8.
    // Stream: playerjs file:"[240p] url,[360p] url,..." tren cdnservise.com (mp4 truc tiep).
    public const string SiteHost = "https://hub.24videos.space";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly Regex HostRx = new("^(?:[a-z0-9-]+\\.)?(?:24videos\\.space|24video\\.porn)$", RegexOptions.IgnoreCase);

    // ===== the loai =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Châu Á", "aziatskoye"),
        ("Hậu môn", "analnoye"),
        ("BDSM", "bdsm"),
        ("Tóc vàng", "blondinki"),
        ("Ngực lớn", "bolshiye-dojki"),
        ("Mông lớn", "bolshiye-popki"),
        ("Chim lớn", "bolshiye-chleny"),
        ("Tóc nâu", "bryunetki"),
        ("Trong bồn tắm", "v-vannoy"),
        ("Trong văn phòng", "v-ofise"),
        ("Trong xe", "v-mashine"),
        ("Mặc đồ lót", "v-latekse"),
        ("Quần tất", "v-chulkakh"),
        ("Béo", "tolstushki"),
        ("Xăm hình", "tattooed"),
        ("Swing", "svingery"),
        ("Sinh viên", "studenty"),
        ("Dịch vụ", "servis")
    };

    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (c.StartsWith("porno-"))
            c = c.Substring(6);
        if (!Regex.IsMatch(c, "^[a-z0-9-]+$"))
            return null;
        if (c == "videos" || c == "search" || c == "movie" || c == "page")
            return null;
        return c;
    }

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

    public static string Uri(string host, string c, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        c = ClampC(c);
        string path = !string.IsNullOrEmpty(c) ? $"/porno-{c}/" : "/videos/";
        return pg > 1 ? $"{host}{path}page-{pg}/" : host + path;
    }

    public static string SearchUrl(string host, string search, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        if (pg < 1)
            pg = 1;
        string q = HttpUtility.UrlEncode((search ?? "").Trim());
        return host.TrimEnd('/') + "/search/?text=" + q + (pg > 1 ? "&page=" + pg : "");
    }

    // ===== danh sach video =====
    // <div class="item video-block">
    //   <a href="https://rn.24videos.space/movie/<slug>" class="link">
    //     <div class="img ..." id="32816">
    //       <img ... data-original="https://.../cdn/32816/12.jpg" alt="TEN">
    //       <span class="label">full hd</span>
    //       <span class="duration">59:54</span>
    //       <span class="views"><i class="icon-eye"></i>49581</span>
    //     </div>
    //     <div class="title">TEN</div>
    const string CardSplit = "class=\"item video-block\"";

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
            if (!Regex.IsMatch(path, "^/movie/[a-z0-9-]+/?$", RegexOptions.IgnoreCase))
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

            string img = card.Match("data-original=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;

            string dur = card.Match("<span class=\"duration\">\\s*([^<]{1,20}?)\\s*</span>", trim: true);
            string quality = card.Match("<span class=\"label\">\\s*([^<]{1,20}?)\\s*</span>", trim: true);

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
                    site = "v24video",
                    href = abs,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            });
        }

        return playlists.Count > 0 ? playlists : null;
    }

    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;
        string t = html.ToString();
        int best = pg;
        foreach (Match m in Regex.Matches(t, "/page-(\\d+)/", RegexOptions.IgnoreCase))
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
            if (!HostRx.IsMatch(u.Host))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^(/movie/[a-z0-9-]+)/?$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return m.Groups[1].Value;
    }

    // file:"[240p] https://...,[360p] https://...,[480p] https://...", "default_quality":"480p"
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        foreach (Match m in Regex.Matches(html, "\\[(\\d+p)\\]\\s*(https?://[^,\"\\s]+)"))
        {
            string q = m.Groups[1].Value;
            string url = HttpUtility.HtmlDecode(m.Groups[2].Value).Replace("\\/", "/").Trim();
            if (string.IsNullOrEmpty(url))
                continue;
            qualitys[q] = url;
        }

        if (qualitys.Count > 0)
        {
            string def = Regex.Match(html, "\"default_quality\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
            if (!string.IsNullOrEmpty(def) && qualitys.ContainsKey(def))
                qualitys["auto"] = qualitys[def];
            else if (qualitys.ContainsKey("480p"))
                qualitys["auto"] = qualitys["480p"];
        }

        return qualitys;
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

    // <div class="tags"> <span class="tag">Категории:</span> <a href=".../porno-<slug>/" class="link">TEN</a> ...
    public static List<(string name, string slug)> Tags(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;
        int i = html.IndexOf("<div class=\"tags\">", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return res;
        int end = html.IndexOf("</div>", html.IndexOf("</div>", i) + 6, StringComparison.OrdinalIgnoreCase);
        string seg = end > i ? html.Substring(i, end - i) : html.Substring(i, Math.Min(3000, html.Length - i));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(seg, "<a href=\"([^\"]+/porno-([a-z0-9-]+)/)\"[^>]*>([^<]+)</a>", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[2].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[3].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            res.Add((name, slug));
        }
        return res;
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search)
    {
        host = host.TrimEnd('/');
        var res = new List<MenuItem>(1)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/v24video" }
        };
        return res;
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/v24video";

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
                if (string.IsNullOrWhiteSpace(name) || Regex.IsMatch(name, "[\u0400-\u04FF]"))
                    continue;
                items.Add(new PopupItem { title = name, url = host + "/v24video?c=" + HttpUtility.UrlEncode(slug) });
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
                        url = host + "/v24video?rel=" + HttpUtility.UrlEncode(uri)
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
