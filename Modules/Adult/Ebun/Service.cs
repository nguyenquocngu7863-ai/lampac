using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Ebun;

public static class EbunTo
{
    // EBUN.TV — KVS theme tuy chinh, HTML server-side, UTF-8. Port tu NextHUB ebun.yaml.
    // Stream: detail co iframe 666-emded.com/embed/<id> -> detail embed chua video_url (mp4)
    // + video_alt_url_n (nhieu quality, 302 sang remote_control.php) => streamproxy=true, Referer embed.
    public const string SiteHost = "https://www1.ebun.tv";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly Regex HostRx = new("^(?:[a-z0-9-]+\\.)?(?:ebun\\.tv|ebun\\.top)$", RegexOptions.IgnoreCase);

    // ===== the loai =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Châu Á", "aziatki"),
        ("Mỹ", "amerikanskoe"),
        ("Hậu môn", "anal"),
        ("Liếm lỗ đít", "anilingus"),
        ("Ả Rập", "arabskoe-porno"),
        ("BDSM", "bdsm"),
        ("Tóc vàng", "blondinki"),
        ("Ngực lớn", "bolshie-siski"),
        ("Chim lớn", "bolshie-chleny"),
        ("Kiềm chế", "bondaj"),
        ("Tóc nâu", "bryunetki"),
        ("Domestic", "domashnee"),
        ("Thủ dâm", "drochka"),
        ("Sở thích chân", "fut-fetish"),
        ("Góc nhìn thứ nhất", "ot-pervogo-lica"),
        ("Người Nga", "russkoe"),
        ("Từ sau", "rakom"),
        ("Phim khiêu dâm", "porno-filmy"),
        ("Vợ", "jeny"),
        ("Gầy", "hudye"),
        ("Xinh đẹp", "krasivye-devushki"),
        ("Người trẻ", "molodye")
    };

    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (!Regex.IsMatch(c, "^[a-z0-9-]+$"))
            return null;
        switch (c)
        {
            case "videos":
            case "categories":
            case "search":
            case "models":
            case "most-popular":
            case "login-required":
            case "signup":
            case "js":
            case "css":
                return null;
        }
        return c;
    }

    public static string CatTitle(string slug)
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
        if (!string.IsNullOrEmpty(c))
            return $"{host}/categories/{c}/";
        return pg > 1 ? $"{host}/videos/{pg}/" : host + "/";
    }

    public static string SearchUrl(string host, string search, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        if (pg < 1)
            pg = 1;
        string q = HttpUtility.UrlEncode((search ?? "").Trim());
        return host.TrimEnd('/') + "/search/?q=" + q;
    }

    // ===== danh sach video =====
    // <div class="item th-item item_new video_31">
    //   <a href="https://www1.ebun.tv/videos/564/" data-href="?popup_id=31" class="th-in ...">
    //     <div class="thumb-in"><div class="img ...">
    //       <img ... data-src="https://.../contents/videos_screenshots/0/564/531x313/3.jpg" alt="TEN">
    //     <div class="item-info">...<div class="item-title">TEN</div>
    //     <div class="meta item-meta">...<div class="meta-time">...<span class="fa fa-clock-o"></span>9:53</div>
    const string CardSplit = "class=\"item th-item";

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
            var m = Regex.Match(path, "^/videos/(\\d+)/?$", RegexOptions.IgnoreCase);
            if (!m.Success)
                continue;
            if (!seen.Add(path))
                continue;

            string title = card.Match("<div class=\"item-title\">(.*?)</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<[^>]+alt=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", "").Trim();
            title = HttpUtility.HtmlDecode(title);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("data-webp=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("data-src=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;

            string dur = card.Match("<div class=\"meta-time\">[^<]*<span[^>]*></span>\\s*([^<]{1,12}?)\\s*</div>", trim: true);

            playlists.Add(new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "ebun",
                    href = abs,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            });
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // data-total="125" thuc ra la so trang? Do: home 125 (30/trang -> 4 trang; 125 qua lon) =>
    // dung tham so "data-total" cua button load-more lam total_pages.
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        // Site khong co trang 2 truc tiep (load-more AJAX) => total_pages = 1.
        return 1;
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
        var m = Regex.Match(uri, "^(/videos/\\d+)/?$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return m.Groups[1].Value + "/";
    }

    // <iframe ... src="https://666-emded.com/embed/7812?skin=youtube&autoplay=false">
    public static string EmbedUrl(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        var m = Regex.Match(html, "<iframe[^>]+src=\"(https?://[^\"]+)\"");
        if (!m.Success)
            return null;
        string url = HttpUtility.HtmlDecode(m.Groups[1].Value).Trim();
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        return url;
    }

    // video_url / video_alt_url / video_alt_url2 ... + video_url_text / video_alt_url_text ...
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
            {
                var mm = Regex.Match(url, "_(\\d+p)\\.mp4");
                q = mm.Success ? mm.Groups[1].Value : "auto";
            }
            qualitys[q] = url;
        }

        add("video_url", "video_url_text");
        add("video_alt_url", "video_alt_url_text");
        add("video_alt_url2", "video_alt_url2_text");
        add("video_alt_url3", "video_alt_url3_text");
        add("video_alt_url4", "video_alt_url4_text");

        if (qualitys.Count > 0 && !qualitys.ContainsKey("auto"))
        {
            string pick = null;
            foreach (var k in new[] { "720p", "480p", "360p" })
            {
                if (qualitys.ContainsKey(k)) { pick = qualitys[k]; break; }
            }
            if (pick == null)
            {
                foreach (var v in qualitys.Values) { pick = v; break; }
            }
            qualitys["auto"] = pick;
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

    // <div class="ftags"><span class="ftags-caption">Категории:</span><a href=".../categories/<slug>/">TEN</a>/...
    public static List<(string name, string slug)> Tags(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        int i = html.IndexOf("<div class=\"ftags\">", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return res;
        int end = html.IndexOf("</div>", i, StringComparison.OrdinalIgnoreCase);
        string seg = end > i ? html.Substring(i, end - i) : html.Substring(i, Math.Min(4000, html.Length - i));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(seg, "<a href=\"https?://[^\"]+/categories/([a-z0-9-]+)/\"[^>]*>([^<]+)</a>", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            res.Add((name, slug));
        }
        return res;
    }

    // <span class="ftags-caption">Модели:</span><a href="https://www1.ebun.tv/models/<slug>/">TEN</a>
    public static List<(string name, string slug)> Models(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "<a href=\"https?://[^\"]+/models/([a-z0-9-]+)/\"[^>]*>([^<]+)</a>", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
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
        return new List<MenuItem>(1)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/ebun" }
        };
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/ebun";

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
                items.Add(new PopupItem { title = name, url = host + "/ebun?c=" + HttpUtility.UrlEncode(slug) });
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
                        url = host + "/ebun?rel=" + HttpUtility.UrlEncode(uri)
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
