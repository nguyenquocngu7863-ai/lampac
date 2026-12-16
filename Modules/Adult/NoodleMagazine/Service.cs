using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace NoodleMagazine;

public static class NoodleMagazineTo
{
    // Tube (EN/RU), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream.
    public const string SiteHost = "https://hot.noodlemagazine.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("popular", "Phổ biến")
    };

    // Trang tag/search co select rieng: 0 = Date added, 1 = Duration, 2 = Relevance.
    public static readonly (string slug, string label)[] SearchSorts =
    {
        ("", "Mới nhất"),
        ("duration", "Thời lượng"),
        ("relevance", "Liên quan")
    };

    // Tag lay tu header/footer (tags-wrapper) cua site; bam vao di theo search cua tag.
    public static readonly (string slug, string label)[] Tags =
    {
        ("sweet+martin", "sweet martin"),
        ("14+an", "14 an"),
        ("mama+chupamela", "mama chupamela"),
        ("teen+kasia", "teen kasia"),
        ("classics+90s", "classics 90s"),
        ("ancora+volta", "ancora volta"),
        ("lesbian+from+asia", "lesbian from asia"),
        ("divine+teenager", "divine teenager"),
        ("femdom+scat", "femdom scat"),
        ("pfes+109", "pfes 109"),
        ("black+wife+watch", "black wife watch"),
        ("childhood+days+1990", "childhood days 1990"),
        ("insertion+porn", "insertion porn"),
        ("missbella", "missbella"),
        ("horny+want", "horny want"),
        ("sex+party", "sex party"),
        ("tifa", "tifa"),
        ("bu+bidan+rita", "bu bidan rita"),
        ("juan+el+caballo", "juan el caballo"),
        ("you+bet+your+wife", "you bet your wife")
    };

    // Cac row "trending/explore" that tren trang chu (khong phai sort): slug -> path + nhan Viet.
    public static readonly (string slug, string label, string path)[] Views =
    {
        ("", "Mới nhất", ""),
        ("trending", "Thịnh hành", "/popular/trending"),
        ("explore", "Khám phá", "/home?range=explore"),
        ("now", "Đang xem", "/now"),
        ("recent", "Gần đây", "/home?range=recent"),
        ("day", "Hôm nay", "/home?range=day"),
        ("week", "Tuần này", "/home?range=week"),
        ("month", "Tháng này", "/home?range=month")
    };

    public static string ClampView(string view)
    {
        if (string.IsNullOrWhiteSpace(view))
            return "";
        view = view.Trim().ToLowerInvariant();
        foreach (var x in Views)
        {
            if (x.slug == view)
                return x.slug;
        }
        return "";
    }

    public static string ViewLabel(string view)
    {
        view = ClampView(view);
        foreach (var x in Views)
        {
            if (x.slug == view)
                return x.label;
        }
        return "Mới nhất";
    }

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort == "popular" || sort == "duration" || sort == "relevance" ? sort : "";
    }

    public static string ViewChoiceLabel(string view)
    {
        view = ClampView(view);
        if (view.Length == 0)
            return "Tất cả";
        foreach (var x in Views)
        {
            if (x.slug == view)
                return x.label;
        }
        return "Tất cả";
    }

    // The loai: theo search cua tag (site khong co /categories/, tag bam vao ?search=).
    public static string TagLabel(string search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return "Tất cả";
        string q = search.Trim().Replace('+', ' ').ToLowerInvariant();
        foreach (var x in Tags)
        {
            string a = x.slug.Replace('+', ' ').ToLowerInvariant();
            string b = x.label.ToLowerInvariant();
            if (q == a || q == b)
                return x.label;
        }
        return "Tất cả";
    }

    public static string SortLabel(string sort, bool search = false)
    {
        sort = ClampSort(sort);
        foreach (var x in SearchSorts)
        {
            if (x.slug == sort)
                return x.label;
        }
        if (!search)
        {
            foreach (var x in Sorts)
            {
                if (x.slug == sort)
                    return x.label;
            }
        }
        return "Mới nhất";
    }

    // Phan trang:
    //   home:    "/" ; "/home?p={N}"
    //   sort:    "/popular/week?p={N}"
    //   search:  "/video/{q}?p={N}"
    public static string Uri(string host, string search, int pg, string sort, string view = null)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim()).Replace("%20", "+");
            // Trang tag/search sort bang query rieng: 0 Mới nhất / 1 Thời lượng / 2 Liên quan.
            string s = ClampSort(sort) switch
            {
                "duration" => "1",
                "relevance" => "2",
                _ => "0"
            };
            return $"{host}/video/{q}?sort={s}&p={pg}";
        }

        // Row "trending/explore" tren trang chu: path rieng, khong phai sort. View thang sort.
        view = ClampView(view);
        if (view.Length > 0)
        {
            foreach (var x in Views)
            {
                if (x.slug != view)
                    continue;
                string sep = x.path.Contains('?') ? "&" : "?";
                return host + x.path + (pg > 1 ? sep + "p=" + pg : "");
            }
        }

        sort = ClampSort(sort);

        if (sort == "popular")
            return $"{host}/popular/week?p={pg}";

        return pg > 1 ? $"{host}/home?p={pg}" : host + "/";
    }

    // ===== danh sach video =====
    // card: <div class="item" data-video-title-base="TEN"> <a href="/watch/<id>" class="item_link">
    //         <div class="i_img" data-trailer_url="..."> <img data-src="...">
    //         <i class="hd_mark">HD</i> ... <div class="m_time">1:52:08</div>
    const string CardSplit = "<div class=\"item\" data-video-title-base";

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
            string href = card.Match("href=\"(/watch/[^\"]+)\" class=\"item_link\"");
            if (string.IsNullOrEmpty(href))
                href = card.Match("href=\"(https?://[^\"]+/watch/[^\"]+)\" class=\"item_link\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("data-video-title-base=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("class=\"title\"[^>]*>\\s*([^<]+?)\\s*</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-src=\"([^\"]+)\"");
            string preview = card.Match("data-trailer_url=\"([^\"]+)\"");

            string dur = card.Match("class=\"m_time\"[^>]*>(.*?)</div>", trim: true, options: RegexOptions.Singleline);
            if (!string.IsNullOrEmpty(dur))
            {
                dur = Regex.Replace(dur, "<[^>]+>", " ");
                dur = HttpUtility.HtmlDecode(Regex.Replace(dur, "\\s+", " ").Trim());
            }
            if (string.IsNullOrEmpty(dur))
                dur = null;

            // Site in badge "HD" trong i.hd_mark (khong phai resolution) -> giu nguyen chu site in.
            string quality = card.Match("class=\"hd_mark\"[^>]*>\\s*([^<]{1,10}?)\\s*</i>", trim: true);
            if (string.IsNullOrEmpty(quality))
                quality = null;

            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                picture = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img),
                time = dur,
                json = true,
                quality = quality,
                bookmark = new Bookmark()
                {
                    site = "noodlemagazine",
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

    // "Show more" cua site la vo han (AJAX POST cung URL + p=N). Trang cuoi tra ve 0 card,
    // khong co tong so trang trong HTML. Moi trang con "next" -> bao ton tai trang ke tiep.
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        foreach (Match m in Regex.Matches(t, "class=\"more\"([^>]*)>"))
        {
            string attrs = m.Groups[1].Value;
            if (attrs.IndexOf("data-action=\"prev\"", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;
            var pm = Regex.Match(attrs, "data-page=\"(-?\\d+)\"");
            if (!pm.Success)
                continue;
            if (int.TryParse(pm.Groups[1].Value, out int next) && next >= 0)
                return pg + 1;
        }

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
            if (!Regex.IsMatch(uri, "^https?://(?:hot\\.)?noodlemagazine\\.com/", RegexOptions.IgnoreCase))
                return null;
            uri = new Uri(uri).AbsolutePath;
        }
        if (!Regex.IsMatch(uri, "^/watch/[A-Za-z0-9_\\-]+$"))
            return null;
        if (uri.IndexOfAny(new[] { '?', '#', ' ', '\r', '\n' }) >= 0)
            return null;
        return uri;
    }

    // window.playlist = {"image":"...","sources":[{"file":"...vid_720p.mp4?...","label":"720","type":"mp4"}, ...]}
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        foreach (Match m in Regex.Matches(html,
            "\"file\"\\s*:\\s*\"(https?://[^\"]+?\\.mp4[^\"]*)\"\\s*,\\s*\"label\"\\s*:\\s*\"([^\"]+)\"",
            RegexOptions.IgnoreCase))
        {
            string u = m.Groups[1].Value.Replace("\\u0026", "&").Replace("\\/", "/");
            u = HttpUtility.HtmlDecode(u);
            if (!u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;

            string label = m.Groups[2].Value.Trim().ToLowerInvariant();
            if (label.Length == 0)
                continue;
            string q = label.EndsWith("p", StringComparison.Ordinal) ? label : label + "p";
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
            && html.IndexOf("data-i18n=\"related_videos\"", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("data-i18n=\"related_videos\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string sort, string view = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/noodlemagazine";
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var res = new List<MenuItem>(5)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (isSearch)
            return res;

        // Row "trending/explore" cua trang chu (khong phai sort).
        view = ClampView(view);
        var views = new List<MenuItem>(Views.Length);
        foreach (var x in Views)
        {
            string url = root + (x.slug.Length == 0 ? "" : "?view=" + HttpUtility.UrlEncode(x.slug));
            views.Add(new MenuItem(x.label, url));
        }
        res.Add(new MenuItem()
        {
            title = "Danh sách: " + ViewChoiceLabel(view),
            playlist_url = "submenu",
            submenu = views
        });

        var sorts = isSearch ? SearchSorts : Sorts;
        var sub = new List<MenuItem>(sorts.Length);
        foreach (var x in sorts)
        {
            string url;
            if (isSearch)
            {
                url = root + "?search=" + HttpUtility.UrlEncode(search.Trim());
                if (!string.IsNullOrEmpty(x.slug))
                    url += "&sort=" + HttpUtility.UrlEncode(x.slug);
            }
            else
            {
                url = root + (string.IsNullOrEmpty(x.slug) ? "" : "?sort=" + HttpUtility.UrlEncode(x.slug));
            }
            sub.Add(new MenuItem(x.label, url));
        }
        res.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort, isSearch),
            playlist_url = "submenu",
            submenu = sub
        });

        // The loai lay tu tag header/footer -> di theo search cua tag (site khong co /categories/).
        var tags = new List<MenuItem>(Tags.Length);
        foreach (var x in Tags)
            tags.Add(new MenuItem(x.label, root + "?search=" + HttpUtility.UrlEncode(x.label)));
        res.Add(new MenuItem()
        {
            title = "Thể loại: " + TagLabel(search),
            playlist_url = "submenu",
            submenu = tags
        });

        return res;
    }

    // ===== popup long-press =====
    // Detail khong in the loai/dien vien -> "The loai" lay meta keywords (tag cua video),
    // nhom con lai "Lien quan".
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var tags = Keywords(html);
        if (tags.Count > 0)
        {
            var items = new List<PopupItem>(tags.Count);
            foreach (string t in tags)
            {
                items.Add(new PopupItem
                {
                    title = t,
                    url = host + "/noodlemagazine?search=" + HttpUtility.UrlEncode(t)
                });
            }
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
                        url = host + "/noodlemagazine?rel=" + HttpUtility.UrlEncode(uri)
                    }
                }
            });
        }

        return groups.Count > 0 ? new PopupResult { groups = groups } : null;
    }

    // Trang detail: khoi tag `tags-wrapper` chua link `/video/<slug>` (Latin, tag cua video).
    // Luat menu: title phai Viet/Anh -> loc bo chip Cyrillic/CJK (meta keywords site thuong la tieng Nga).
    static List<string> Keywords(string html)
    {
        var res = new List<string>();
        int i = html.IndexOf("class=\"tags-wrapper\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return res;

        int end = html.IndexOf("class=\"box", i + 20, StringComparison.OrdinalIgnoreCase);
        string seg = end > i ? html.Substring(i, end - i) : html.Substring(i);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(seg,
            "<a[^>]+href=\"/video/([^\"]+)\"[^>]*>(.*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string t = Regex.Replace(
                HttpUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ")),
                "\\s+", " ").Trim();
            if (t.Length == 0 || t.Length > 40 || !seen.Add(t))
                continue;
            // Bo chip khong phai Viet/Anh (Cyrillic, CJK, Thai, Hangul...).
            if (Regex.IsMatch(t, "[\\p{IsCyrillic}\\p{IsCJKUnifiedIdeographs}\\p{IsHiragana}\\p{IsKatakana}\\p{IsHangulSyllables}\\p{IsThai}]"))
                continue;
            res.Add(t);
            if (res.Count >= 12)
                break;
        }
        return res;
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
