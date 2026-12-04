using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace JopaOnline;

public static class JopaOnlineTo
{
    // KVS tube (RU), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (200 video/mp4).
    public const string SiteHost = "https://jopaonline.mobi";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("toprated", "Đánh giá cao"),
        ("popular", "Phổ biến")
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
        sort = ClampSort(sort);
        foreach (var x in Sorts)
        {
            if (x.slug == sort)
                return x.label;
        }
        return "Mới nhất";
    }

    // c = "<slug>" (the loai dang path /categories/<slug>)
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        return c.ToLowerInvariant();
    }

    // Phan trang (KHONG co slash cuoi):
    //   home:     "/" ; "/{N}"
    //   sort:     "/{sort}/" ; "/{sort}/{N}"
    //   category: "/categories/<slug>" ; "/categories/<slug>/{N}"
    //   catsort:  "/categories/<slug>/{sort}" ; "/categories/<slug>/{sort}/{N}"
    //   search:   "/search/{q}" ; "/search/{q}/{N}"
    public static string Uri(string host, string search, string c, int pg, string sort)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim().Replace(" ", "-"));
            return pg > 1 ? $"{host}/search/{q}/{pg}" : $"{host}/search/{q}";
        }

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
        {
            if (!string.IsNullOrEmpty(sort))
                return pg > 1 ? $"{host}/categories/{c}/{sort}/{pg}" : $"{host}/categories/{c}/{sort}";
            return pg > 1 ? $"{host}/categories/{c}/{pg}" : $"{host}/categories/{c}";
        }

        if (!string.IsNullOrEmpty(sort))
            return pg > 1 ? $"{host}/{sort}/{pg}" : $"{host}/{sort}/";

        return pg > 1 ? $"{host}/{pg}" : host + "/";
    }

    // ===== danh sach video =====
    // card: <div class="th"> <a href=".../porno-video/<id>" title="TEN">
    //         <div class="th-image"> <img src="..." data-preview="...">
    //         <div class="th-duration">40:44</div> </div>
    //         <p class="th-description">TEN</p> ... </div>
    const string CardSplit = "<div class=\"th\">";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        var cards = Rx.Split(CardSplit, html, 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("href=\"(https?://jopaonline\\.mobi/porno-video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href))
                href = card.Match("href=\"(/porno-video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("class=\"th-description\">\\s*([^<]+?)\\s*</p>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            string preview = card.Match("data-preview=\"([^\"]+)\"");

            // Site chi in duration, KHONG in nhan chat luong dang chu -> quality = null.
            string dur = card.Match("class=\"th-duration\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);
            if (dur != null && dur.Length == 0)
                dur = null;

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
                    site = "jopaonline",
                    href = href,
                    image = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img)
                }
            };

            if (!string.IsNullOrEmpty(preview))
                item.preview = HttpUtility.HtmlDecode(preview);

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    public static int Pages(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return 1;

        string t = html.ToString();
        int i = t.IndexOf("<ul class=\"pagination\">", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return 1;

        int j = t.IndexOf("</ul>", i, StringComparison.OrdinalIgnoreCase);
        string seg = j > i ? t.Substring(i, j - i) : t.Substring(i, Math.Min(4000, t.Length - i));

        int max = 1;
        foreach (Match m in Regex.Matches(seg, "/(\\d+)\""))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max)
                max = n;
        }
        return max;
    }

    // ===== detail / stream =====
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
        if (!Regex.IsMatch(uri, "^/porno-video/[^/?#]+$"))
            return null;
        if (uri.IndexOfAny(new[] { '?', '#', ' ', '\r', '\n' }) >= 0)
            return null;
        return uri.TrimEnd('/');
    }

    // playerjs: file:'[360p]https://...mp4,[720p]https://...mp4,[480p]...,[240p]...'
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var fm = Regex.Match(html, "file:'([^']+)'", RegexOptions.IgnoreCase);
        if (!fm.Success)
            return qualitys;

        foreach (Match m in Regex.Matches(fm.Groups[1].Value,
            "\\[(\\d{3,4}p)\\](https?://[^\\s,'\\]]+\\.mp4)",
            RegexOptions.IgnoreCase))
        {
            string u = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (u.StartsWith("//", StringComparison.Ordinal))
                u = "https:" + u;
            if (!u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;
            string q = m.Groups[1].Value.ToLowerInvariant();
            if (!qualitys.ContainsKey(q))
                qualitys[q] = u;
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

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("Рекомендуем", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("Рекомендуем", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== taxonomy =====
    // /categories/ : <div class="th-cats"><a href=".../categories/<slug>" ...>
    //                  <p class="th-categories">TEN</p></a>
    public static List<(string name, string slug)> CategoryList(ReadOnlySpan<char> html)
    {
        var list = new List<(string, string)>();
        if (html.IsEmpty)
            return list;

        string t = html.ToString();
        int i = t.IndexOf("th-cats", StringComparison.OrdinalIgnoreCase);
        string seg = i >= 0 ? t.Substring(i) : t;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in Regex.Split(seg, "href=\"https?://jopaonline\\.mobi/categories/"))
        {
            var hm = Regex.Match(part, "^([a-z0-9\\-]+)\"");
            var tm = Regex.Match(part, "<p class=\"th-categories\">([^<]+)</p>");
            if (!hm.Success || !tm.Success)
                continue;
            string slug = hm.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(tm.Groups[1].Value.Trim());
            if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            list.Add((name, slug));
        }
        return list;
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Mamki", "mamki"),
        ("Nga", "russkoe"),
        ("Quan hệ mạnh", "zhestkoe"),
        ("Trưởng thành", "zrelye"),
        ("Ngoại tình", "izmena"),
        ("Người đẹp", "krasotki"),
        ("Tự quay", "domashnee"),
        ("Dương vật lớn", "big-cock"),
        ("Quan hệ nhóm", "gruppovoe"),
        ("Hậu môn", "anal"),
        ("Sinh viên", "studenty"),
        ("Châu Á", "asian"),
        ("Hình ảnh đẹp", "krasiviy-seks"),
        ("Ngực lớn", "bolshie-siski"),
        ("Đồng tính nữ", "lesbiyanki"),
        ("Mông lớn", "zhopy"),
        ("Thâm nhập kép", "dvoynoe-proniknovenie"),
        ("Người trẻ 18+", "molodye"),
        ("Làm quen", "pickap"),
        ("Thủ dâm nữ", "masturbation"),
        ("Phòng tắm", "v-vannoi"),
        ("Nam da đen", "s-negrami"),
        ("Mỹ lai", "mulatki"),
        ("Mảnh mai", "hudenkie"),
        ("Vớ dài", "stockings"),
        ("Tư thế từ phía sau", "rakom"),
        ("Khẩu giao", "minet"),
        ("Tóc đỏ", "redhead"),
        ("Tóc vàng", "blonde"),
        ("Tóc nâu", "bryunetki"),
        ("Quốc tế", "mejrassovyy")
    };

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string sort, string c)
    {
        host = host.TrimEnd('/');
        string root = host + "/jopaonline";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return res;

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
        {
            // Sap xep: cung tap, doi thu tu
            var sub = new List<MenuItem>(Sorts.Length);
            foreach (var x in Sorts)
            {
                string q = "c=" + HttpUtility.UrlEncode(c);
                if (!string.IsNullOrEmpty(x.slug))
                    q += "&sort=" + HttpUtility.UrlEncode(x.slug);
                sub.Add(new MenuItem(x.label, root + "?" + q));
            }
            res.Add(new MenuItem()
            {
                title = "Sắp xếp: " + SortLabel(sort),
                playlist_url = "submenu",
                submenu = sub
            });
        }
        else
        {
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
        }

        return res;
    }

    public static List<MenuItem> Menu(
        string host,
        List<(string name, string slug)> categories)
    {
        host = host.TrimEnd('/');

        var menu = new List<MenuItem>(8);
        if (categories != null && categories.Count > 0)
        {
            foreach (var batch in ToChunks(categories, 25))
            {
                var sub = new List<MenuItem>(batch.Count);
                foreach (var x in batch)
                    sub.Add(new MenuItem(x.name, host + "/jopaonline?c=" + HttpUtility.UrlEncode(x.slug)));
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
    // Detail: /categories/<slug> (the loai) + /models/<slug> (dien vien).
    static bool HasCyrillic(string text)
        => !string.IsNullOrEmpty(text)
            && Regex.IsMatch(text, "[\\u0400-\\u04ff]");

    static string PrettifySlug(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return slug;
        var parts = slug.Split('-', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0)
                continue;
            parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
        }
        return string.Join(" ", parts);
    }

    static string CatName(string slug, string raw)
    {
        foreach (var x in CatsFallback)
        {
            if (string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return HasCyrillic(raw) ? PrettifySlug(slug) : raw;
    }
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var models = new List<PopupItem>();
        var seenM = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html,
            "<a[^>]+href=\"https?://jopaonline\\.mobi/models/([a-z0-9\\-]+)\"[^>]*>(.*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string slug = m.Groups[1].Value;
            string name = Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ");
            name = HttpUtility.HtmlDecode(Regex.Replace(name, "\\s+", " ").Trim());
            if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenM.Add(slug))
                continue;
            // Ten dien vien Nga (Cyrillic) -> dung slug Latinh de menu khong lan ngon ngu.
            if (HasCyrillic(name))
                name = PrettifySlug(slug);
            models.Add(new PopupItem
            {
                title = name,
                url = host + "/jopaonline?search=" + HttpUtility.UrlEncode(name)
            });
        }

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html,
            "<a[^>]+href=\"https?://jopaonline\\.mobi/categories/([a-z0-9\\-]+)\"[^>]*>(.*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string slug = m.Groups[1].Value;
            string name = Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ");
            name = HttpUtility.HtmlDecode(Regex.Replace(name, "\\s+", " ").Trim());
            if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                continue;
            // The loai: uu tien ban dich tieng Viet theo slug, khong de Cyrillic.
            name = CatName(slug, name);
            cats.Add(new PopupItem
            {
                title = name,
                url = host + "/jopaonline?c=" + HttpUtility.UrlEncode(slug)
            });
        }

        if (models.Count > 0)
            groups.Add(new PopupGroup { title = "Diễn viên", items = models });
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
                        url = host + "/jopaonline?rel=" + HttpUtility.UrlEncode(uri)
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
