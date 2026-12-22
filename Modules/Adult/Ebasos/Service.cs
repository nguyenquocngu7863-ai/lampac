using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Ebasos;

public static class EbasosTo
{
    // Tube (RU, KVS/Porntex theme), HTML server-side. NextHUB ebasos.yaml port.
    //   list : /latest-updates/{pg}/  (slug lap 2 lan: /latest-updates/latest-updates/2/ o page 2)
    //   sort : /top-rated/{pg}/
    //   cat  : /categories/{c}/{pg}/ ; catsort: /categories/{c}/top/{pg}/
    //   search: /search/{q}/{pg}/ (giu query cu, ket qua it -> 1 trang)
    // Stream: detail iframe slavnoe.net/embed/<id>/ -> flashvars video_url / video_alt_url (480p,720p)
    //   get_file 302 -> *.prscdn.work/remote_control.php -> mp4 (206).
    //   bindingToIP: phai giu session cookie cua embed khi gọi get_file.
    public const string SiteHost = "https://wel.ebasos.club";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly Regex HostRx = new("^(?:[a-z0-9-]+\\.)?ebasos\\.(?:club|tv|me|com|net|org)$", RegexOptions.IgnoreCase);

    // ===== sort =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("top-rated", "Hay nhất")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort == "top-rated" ? "top-rated" : "";
    }

    public static string SortLabel(string sort)
        => ClampSort(sort) == "top-rated" ? "Hay nhất" : "Mới nhất";

    // The loai = slug trong /categories/<slug>/ (21 muc, do 2026-12-21).
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$"))
            return null;
        switch (c)
        {
            case "latest-updates":
            case "top-rated":
            case "categories":
            case "tags":
            case "models":
            case "sites":
            case "search":
            case "videos":
                return null;
        }
        return c;
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("HD", "hd"),
        ("Châu Á", "aziatki"),
        ("Hậu môn", "anal"),
        ("Tóc vàng", "blondinki"),
        ("Ngực lớn", "bolshie-siski"),
        ("Dương vật lớn", "chleny-bolshie"),
        ("Rậm lông", "volosatye"),
        ("Khẩu giao sâu", "glubokaya-glotka"),
        ("Quan hệ nhóm", "gruppovoe"),
        ("Đồng tính nữ", "lesbos"),
        ("Trưởng thành", "zrelye"),
        ("Gia đình giả tưởng", "incest-porno"),
        ("Thử vai", "kasting"),
        ("Xuất tinh bên trong", "krempay"),
        ("Nghiệp dư", "lyubitelskoe"),
        ("Quốc tế", "mejrasovoe"),
        ("Khẩu giao", "minet"),
        ("Người trẻ 18+", "molodenkie"),
        ("Retro", "istoricheskoe"),
        ("Người Nga", "ruporno"),
        ("Đầy đặn", "tolstye")
    };

    public static string CatTitle(string slug)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(slug))
            return null;
        foreach (var x in CatsFallback)
            if (x.slug == slug) return x.name;
        return Regex.Replace(slug.Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // URL do 2026-12-21:
    //   home/latest: /latest-updates/1/ (page N: /latest-updates/N/)  -- site in lap 2 lan slug
    //   sort top   : /top-rated/N/
    //   cat        : /categories/{c}/N/   (sort top: /categories/{c}/top/N/)
    //   search     : /search/{q}/N/
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
            return $"{host}/search/{HttpUtility.UrlEncode(search.Trim()).Replace("+", "%20")}/{pg}/";

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
            return sort == "top-rated" ? $"{host}/categories/{c}/top/{pg}/" : $"{host}/categories/{c}/{pg}/";

        return sort == "top-rated" ? $"{host}/top-rated/{pg}/" : $"{host}/latest-updates/{pg}/";
    }

    // ===== danh sach video =====
    //   <div class="list-videos" id="list_videos_common_videos_list_items">
    //    <div class="item "> <a href="https://wel.ebasos.club/videos/28637/<slug>/">
    //       <div class="img"> <img class="thumb" data-original=".../426x240/1.jpg" alt="TEN">
    //          <div class="duration">25:38</div> ...
    //       </div> <span class="title">TEN.</span> </a> </div>
    const string CardSplit = "<div class=\"item \">";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();
        // Chi lay block danh sach chinh. Trang search dung container khac
        // (list_videos_videos_list_search_result_items) va block "recommended" ben duoi
        // cung class item => phai chon dung container truoc khi tach card.
        int start = t.IndexOf("id=\"list_videos_common_videos_list_items\"", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
            start = t.IndexOf("id=\"list_videos_videos_list_search_result_items\"", StringComparison.OrdinalIgnoreCase);
        if (start >= 0)
        {
            // Đến </div> đóng container: lấy thêm vài KB rồi cắt ở lần gặp block pagination/related.
            t = t.Substring(start);
            int stop = t.IndexOf("list_videos_recommended_videos_items", StringComparison.OrdinalIgnoreCase);
            if (stop < 0)
                stop = t.IndexOf("id=\"list_videos_related", StringComparison.OrdinalIgnoreCase);
            if (stop < 0)
                stop = t.IndexOf("id=\"list_videos_common_videos_list_pagination\"", StringComparison.OrdinalIgnoreCase);
            if (stop > 0)
                t = t.Substring(0, stop);
        }
        else
        {
            int end = t.IndexOf("id=\"list_videos_common_videos_list_pagination\"", StringComparison.OrdinalIgnoreCase);
            if (end > 0)
                t = t.Substring(0, end);
        }

        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a href=\"(https?://[^\"]+/videos/\\d+/[^\"]*/)\"");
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
            if (!Regex.IsMatch(path, "^/videos/\\d+/[^/]+/$"))
                continue;
            if (!seen.Add(path))
                continue;

            string title = card.Match("<span class=\"title\">(.*?)</span>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            title = HttpUtility.HtmlDecode(Regex.Replace(title ?? "", "<[^>]+>", "").Trim()).TrimEnd('.');
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-original=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();

            string dur = card.Match("<div class=\"duration\">\\s*([0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)\\s*</div>", trim: true);

            // Site khong in badge chat luong tren card -> quality = null.
            playlists.Add(new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "ebasos",
                    href = abs,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            });
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // <li class="last"><a href=".../latest-updates/latest-updates/787/">787</a></li>
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        var m = Regex.Match(html.ToString(), "<li class=\"last\"><a href=\"[^\"]*/(\\d+)/\">", RegexOptions.IgnoreCase);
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
            if (!HostRx.IsMatch(u.Host))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/videos/(\\d+)/([^/]+)/?$");
        if (!m.Success)
            return null;
        return $"/videos/{m.Groups[1].Value}/{m.Groups[2].Value}/";
    }

    // <iframe ... src="https://www.slavnoe.net/embed/37832/">
    public static string EmbedUrl(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        var m = Regex.Match(html, "<iframe[^>]+src=\"(https?://[^\"]+/embed/\\d+/?)\"", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        string u = HttpUtility.HtmlDecode(m.Groups[1].Value).Trim();
        return u.EndsWith("/") ? u : u + "/";
    }

    // flashvars: video_url:'..._480p.mp4?...', video_url_text:'480p', video_alt_url:'..._720p.mp4?...', video_alt_url_text:'720p'
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        void add(string urlKey, string textKey)
        {
            var mu = Regex.Match(html, urlKey + ":\\s*'([^']+)'");
            if (!mu.Success) return;
            string url = mu.Groups[1].Value;
            if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return;
            var mt = Regex.Match(html, textKey + ":\\s*'([^']*)'");
            string q = mt.Success ? mt.Groups[1].Value.Trim() : null;
            if (string.IsNullOrWhiteSpace(q))
            {
                var mm = Regex.Match(url, "_(\\d{3,4}p)\\.mp4");
                q = mm.Success ? mm.Groups[1].Value : "auto";
            }
            if (!qualitys.ContainsKey(q))
                qualitys[q] = url;
        }

        add("video_url", "video_url_text");
        add("video_alt_url", "video_alt_url_text");
        add("video_alt_url2", "video_alt_url2_text");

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
            if (pick != null)
                qualitys["auto"] = pick;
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

    // Detail info block:
    //   Категории: <a href=".../categories/<slug>/">TEN</a>, ...
    //   Модели: <a href=".../models/<slug>/">TEN</a>
    //   Тэги: <a href=".../tags/<slug/">TEN</a>
    public static List<(string kind, string slug, string name)> Links(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(html, "<a href=\"https?://[^\"]+/categories/([a-z0-9\\-]+)/\" class=\"epucl\">([^<]+)</a>", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value.ToLowerInvariant();
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seen.Add("cat:" + slug)) continue;
            if (name == "Все порно категории") continue;
            res.Add(("cat", slug, name));
        }

        foreach (Match m in Regex.Matches(html, "<a href=\"https?://[^\"]+/models/([a-z0-9\\-]+)/\"[^>]*>([^<]+)</a>", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value.ToLowerInvariant();
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seen.Add("model:" + slug)) continue;
            res.Add(("model", slug, name));
        }

        foreach (Match m in Regex.Matches(html, "<a href=\"https?://[^\"]+/tags/([a-z0-9\\-]+)/\" class=\"tag epucl\">([^<]+)</a>", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value.ToLowerInvariant();
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seen.Add("tag:" + slug)) continue;
            res.Add(("tag", slug, name));
        }

        return res;
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        var menu = new List<MenuItem>
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/ebasos" }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return menu;

        var sub = new List<MenuItem>(2);
        foreach (var s in Sorts)
        {
            string cq = string.IsNullOrEmpty(ClampC(c)) ? "" : "&c=" + HttpUtility.UrlEncode(ClampC(c));
            string sq = s.slug.Length == 0 ? "" : "&sort=" + HttpUtility.UrlEncode(s.slug);
            sub.Add(new MenuItem(s.label, host + "/ebasos?x=1" + sq + cq));
        }
        // sort "" khong co sort param => URL tran
        sub[0] = new MenuItem(Sorts[0].label, host + "/ebasos" + (string.IsNullOrEmpty(ClampC(c)) ? "" : "?c=" + HttpUtility.UrlEncode(ClampC(c))));
        menu.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort),
            playlist_url = "submenu",
            submenu = sub
        });
        return menu;
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/ebasos";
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
        var links = Links(html);

        void addGroup(string kind, string title)
        {
            var items = new List<PopupItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in links)
            {
                if (x.kind != kind || !seen.Add(x.slug))
                    continue;
                string name = kind == "cat" ? CatTitle(x.slug) : x.name;
                if (string.IsNullOrWhiteSpace(name) || Regex.IsMatch(name, "[\\u0400-\\u04FF]"))
                    continue;
                string url = kind == "cat" ? host + "/ebasos?c=" + HttpUtility.UrlEncode(x.slug)
                    : host + "/ebasos"; // site model/tag khong co route SISI list rieng => url ve root
                items.Add(new PopupItem { title = name, url = url });
            }
            if (items.Count > 0)
                groups.Add(new PopupGroup { title = title, items = items });
        }

        addGroup("cat", "Thể loại");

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
                        url = host + "/ebasos?rel=" + HttpUtility.UrlEncode(uri)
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
