using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace XxxPerevod;

public static class XxxPerevodTo
{
    // xxxperevod.icu — KVS theme tuy chinh (HTML server-side, UTF-8).
    // Stream: detail co video_url (360p) + video_alt_url (480p) + video_alt_url2 (720p),
    //   URL co /get_file/... , 302 sang video1.xxxperevod.icu/remote_control.php?file=...
    //   => streamproxy=true de Lampac fetch/serve.
    public const string SiteHost = "https://c.xxxperevod.icu";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly Regex HostRx = new("^(?:[a-z0-9-]+\\.)?xxxperevod\\.icu$", RegexOptions.IgnoreCase);

    // ===== sap xep =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("video_viewed", "Xem nhiều")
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

    // ===== the loai =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Nghiệp dư", "amateur"),
        ("Hậu môn", "anal"),
        ("Châu Á", "asian"),
        ("Blowjob", "blowjob"),
        ("Tóc vàng", "blonde"),
        ("Tóc nâu", "brunette"),
        ("Creampie", "creampie"),
        ("Đồng tính nữ", "lesbian"),
        ("Thủ dâm", "masturbation"),
        ("Ngực lớn", "big-tits"),
        ("Mỹ", "homemade"),
        ("Liên chủng tộc", "interracial"),
        ("Quan hệ nhóm", "group"),
        ("MILF", "milf"),
        ("Từ sau", "doggy"),
        ("Xuất tinh", "cumshot"),
        ("Bàn chân", "foot-fetish"),
        ("Quần tất", "nylon"),
        ("Trinh nữ", "virgin"),
        ("Văn phòng", "office"),
        ("Trong xe", "car"),
        ("Mát xa", "massage")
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
            case "video":
            case "videos":
            case "categories":
            case "category":
            case "search":
            case "latest-updates":
            case "top-rated":
            case "most-popular":
            case "login":
            case "signup":
            case "static":
            case "rss":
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

    public static string Uri(string host, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/categories/{c}/{pg}/" : $"{host}/categories/{c}/";

        string s = ClampSort(sort);
        string sortQ = string.IsNullOrEmpty(s) ? "" : "?sort_by=" + HttpUtility.UrlEncode(s);
        if (pg > 1)
            return sortQ == "" ? $"{host}/latest-updates/{pg}/" : $"{host}/latest-updates/{pg}/{sortQ}";
        return sortQ == "" ? host + "/" : host + "/" + sortQ;
    }

    public static string SearchUrl(string host, string search, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        if (pg < 1)
            pg = 1;
        return host.TrimEnd('/') + "/search/" + HttpUtility.UrlEncode((search ?? "").Trim()) + "/?from_videos=" + (pg - 1) * 24;
    }

    // ===== danh sach video =====
    // <div class="item " itemscope>
    //   <a href="https://c.xxxperevod.icu/video/<slug>/" title="TEN">
    //     <div class="img"><img ... data-original=".../640x360/20.jpg" ...>
    //       <span class="is-hd">HD</span> ... </div>
    //     <strong class="title">TEN</strong>
    //     <div class="duration"><meta ...>15:19</div>
    const string CardSplit = "class=\"item \"";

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
            if (!Regex.IsMatch(path, "^/video/[a-z0-9-]+/?$", RegexOptions.IgnoreCase))
                continue;
            if (!seen.Add(path))
                continue;

            string title = card.Match("<strong class=\"title\"[^>]*>(.*?)</strong>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<[^>]+title=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", " ").Trim();
            title = Regex.Replace(title, "\\s+", " ");
            title = HttpUtility.HtmlDecode(title);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("data-original=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;

            string dur = card.Match("<div class=\"duration\">(?:<meta[^>]*>)?\\s*([0-9:]{3,8})", trim: true);
            string quality = card.Match("<span class=\"is-hd\"[^>]*>\\s*([^<]{1,12}?)\\s*</span>", trim: true);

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
                    site = "xxxperevod",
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
        foreach (Match m in Regex.Matches(t, "/(\\d+)/\"[^>]*>\\s*\\d+\\s*</a>"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > best)
                best = n;
        }
        foreach (Match m in Regex.Matches(t, "from_videos=(\\d+)"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n / 24 + 1 > best)
                best = n / 24 + 1;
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
        var m = Regex.Match(uri, "^(/video/[a-z0-9-]+)/?$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return m.Groups[1].Value + "/";
    }

    // video_url_text: '360p'  video_url: 'https://.../1027_360p.mp4/?v-acctoken=...'
    // video_alt_url_text: '480p'  video_alt_url: '...1027.mp4/?v-acctoken=...'
    // video_alt_url2_text: '720p'  video_alt_url2: '...1027_720p.mp4/?v-acctoken=...'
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

    // video_tags: 'a, b, c'   video_models: 'Angela White'
    public static List<string> SplitList(string html, string key)
    {
        var res = new List<string>();
        var m = Regex.Match(html ?? "", key + ":[\\t ]+'([^']*)'");
        if (!m.Success)
            return res;
        foreach (var raw in m.Groups[1].Value.Split(','))
        {
            string s = HttpUtility.HtmlDecode(raw.Trim());
            if (!string.IsNullOrWhiteSpace(s) && !res.Contains(s))
                res.Add(s);
        }
        return res;
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/xxxperevod";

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
        string root = host + "/xxxperevod";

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

        var tags = SplitList(html, "video_tags");
        var items = new List<PopupItem>(tags.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tags)
        {
            if (Regex.IsMatch(t, "[\\u0400-\\u04FF]"))
                continue;
            string kw = Regex.Replace(t.ToLowerInvariant(), "\\s+", "-");
            kw = Regex.Replace(kw, "[^a-z0-9-]", "");
            if (string.IsNullOrEmpty(kw) || !seen.Add(kw))
                continue;
            items.Add(new PopupItem { title = t, url = host + "/xxxperevod?search=" + HttpUtility.UrlEncode(t) });
        }
        if (items.Count > 0)
            groups.Add(new PopupGroup { title = "Thẻ", items = items });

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
                        url = host + "/xxxperevod?rel=" + HttpUtility.UrlEncode(uri)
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
