using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace PerfektDamen;

public static class PerfektDamenTo
{
    // Tube (EN), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail. Stream = get_file
    // redirect sang master HLS -> dung meo "#.m3u8" de Lampac phan loai la HLS.
    public const string SiteHost = "https://www.perfektdamen.co";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("popular", "Phổ biến"),
        ("trending", "Thịnh hành")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort switch
        {
            "popular" => "popular",
            "trending" => "trending",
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

    // The loai la tag slug: /tags/<slug>/
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "popular":
            case "trending":
            case "tags":
            case "pornstars":
            case "channels":
            case "search":
            case "video":
            case "login":
            case "signup":
                return null;
        }
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   home:     "/" ; "/{N}/"
    //   sort:     "/popular/{N}/" ; "/trending/{N}/"
    //   category: "/tags/{cat}/" ; "/tags/{cat}/{N}/"
    //   search:   "/search/{q}/{N}/"
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim()).Replace("%20", "+");
            return $"{host}/search/{q}/{pg}/";
        }

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/tags/{c}/{pg}/" : $"{host}/tags/{c}/";

        sort = ClampSort(sort);

        if (sort == "popular")
            return $"{host}/popular/{pg}/";
        if (sort == "trending")
            return $"{host}/trending/{pg}/";

        return pg > 1 ? $"{host}/{pg}/" : host + "/";
    }

    // ===== danh sach video =====
    // card: <div class="  item thumb-bl thumb-bl-video video_N">
    //         <div class="thumb thumb-video">
    //           <a href="/video/<id>/" title="TEN" data-preview-custom="...preview360p.mp4/">
    //             <img ... data-original="...jpg">
    //           </a>
    //         </div>
    //         <ul class="video-meta"><li><i class="fa fa-clock-o"></i> <span>15:21</span></li>...
    const string CardSplit = "item thumb-bl thumb-bl-video";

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
            string href = card.Match("<a href=\"(/video/[^\"?#]+)\" title=");
            if (string.IsNullOrEmpty(href))
                continue;

            string title = card.Match("<a href=\"/video/[^\"]+\" title=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title) || !seen.Add(href))
                continue;

            string img = card.Match("<img[^>]+data-original=\"([^\"]+)\"");
            string preview = card.Match("data-preview-custom=\"([^\"]+)\"");

            string dur = card.Match("fa fa-clock-o\"></i>\\s*<span>([^<]{1,20}?)</span>", trim: true);
            if (dur != null && dur.Length == 0)
                dur = null;

            // Site khong in nhan chat luong dang chu -> quality = null.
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
                    site = "perfektdamen",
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

    // Trang 1 home khong in pagination-last (chi co next) -> coi la vo han, Pages tra pg+1;
    // trang vuot cuoi tra 404 -> Controller tra 200 rong de client dung.
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        int i = t.IndexOf("<div class=\"pagination\">", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return pg;

        string seg = t.Substring(i, Math.Min(3000, t.Length - i));

        int last = seg.IndexOf("pagination-last", StringComparison.OrdinalIgnoreCase);
        if (last >= 0)
        {
            var lm = Regex.Match(seg.Substring(last), "href=\"[^\"]*?/(\\d+)/?\"");
            if (lm.Success && int.TryParse(lm.Groups[1].Value, out int n) && n >= pg)
                return n;
        }

        if (seg.IndexOf("pagination-next", StringComparison.OrdinalIgnoreCase) >= 0)
            return pg + 1;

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
            if (!uri.StartsWith(SiteHost + "/", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = new Uri(uri).AbsolutePath;
        }
        var m = Regex.Match(uri, "^/video/(\\d+)/?$");
        if (!m.Success)
            return null;
        return "/video/" + m.Groups[1].Value + "/";
    }

    // var videoUrl = 'https://.../<id>_720p.mp4/';
    // <source src=".../<id>_360p.mp4/" type="video/mp4" title="360p" ...>
    // get_file redirect sang master HLS -> them "#.m3u8" (fragment khong gui len server,
    // chi de Lampac nhan dien HLS). Khong can Referer.
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        string auto = Regex.Match(html, "var videoUrl = '([^']+)'", RegexOptions.IgnoreCase).Groups[1].Value;
        auto = Normalize(auto);

        foreach (Match m in Regex.Matches(html,
            "<source[^>]+src=\"([^\"]+)\"[^>]+title=\"(\\d{3,4}p)\"[^>]+type=\"video/mp4\"",
            RegexOptions.IgnoreCase))
        {
            string q = m.Groups[2].Value.ToLowerInvariant();
            string u = Normalize(m.Groups[1].Value);
            if (string.IsNullOrEmpty(u))
                continue;
            if (!qualitys.ContainsKey(q))
                qualitys[q] = u;
        }

        if (!string.IsNullOrEmpty(auto))
        {
            if (!qualitys.ContainsKey("720p"))
                qualitys["720p"] = auto;
            qualitys["auto"] = auto;
        }

        if (qualitys.Count == 0)
            return qualitys;

        if (!qualitys.ContainsKey("auto"))
        {
            foreach (string q in new[] { "1080p", "720p", "480p", "360p" })
            {
                if (qualitys.TryGetValue(q, out string u)) { qualitys["auto"] = u; break; }
            }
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
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        // Da co fragment HLS thi giu nguyen.
        if (url.IndexOf("#.m3u8", StringComparison.OrdinalIgnoreCase) >= 0)
            return url;
        return url + "#.m3u8";
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && (html.IndexOf("class=\"related_title\"", StringComparison.OrdinalIgnoreCase) >= 0
                || html.IndexOf("Related Videos", StringComparison.OrdinalIgnoreCase) >= 0);

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("class=\"related_title\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            i = t.IndexOf("Related Videos", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // ===== taxonomy =====
    // /tags/ : <a class="item" href="/tags/<slug>/"><i ...></i> <b>NAME (COUNT)</b></a>
    // Menu dung danh sach tinh tieng Viet (on dinh, khong phu thuoc /tags/ nang ~1.7MB).
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("MILF", "milf"),
        ("Teen (18+)", "teen-18"),
        ("Hậu môn", "anal"),
        ("Hardcore", "hardcore"),
        ("Blowjob", "blowjob"),
        ("Vú to", "big-tits"),
        ("Mông to", "big-ass"),
        ("Tóc nâu", "brunette"),
        ("Tóc vàng", "blonde"),
        ("Doggystyle", "doggystyle"),
        ("Cowgirl", "cowgirl"),
        ("Truyền giáo", "missionary"),
        ("Amateur", "amateur"),
        ("Babe", "babe"),
        ("Thủ dâm", "masturbation"),
        ("Xuất tinh", "cumshot"),
        ("Vú tự nhiên", "natural-tits"),
        ("Liếm lồn", "pussy-licking2"),
        ("Handjob", "handjob"),
        ("Cạo lông", "shaved"),
        ("Chân dài", "long-legs"),
        ("POV", "pov"),
        ("Gầy", "skinny"),
        ("Châu Á", "asian"),
        ("Threesome", "threesome"),
        ("Solo", "solo-girl"),
        ("Lesbian", "lesbian"),
        ("Nhật Bản", "japanese"),
        ("Khác chủng tộc", "interracial"),
        ("Creampie", "creampie"),
        ("Nhỏ nhắn", "petite"),
        ("Mature", "mature"),
        ("Da đen", "ebony"),
        ("Tóc đỏ", "redhead"),
        ("Tất", "stockings"),
        ("Xuất tinh mặt", "facial"),
        ("Mẹ", "mom"),
        ("Fetish", "fetish"),
        ("Ấn Độ", "indian"),
        ("Hàn Quốc", "korean"),
        ("Trung Quốc", "chinese"),
        ("Thái", "thai"),
        ("Ngoài trời", "outdoors"),
        ("Văn phòng", "office"),
        ("Cô giáo", "teacher"),
        ("Nữ sinh (18+)", "schoolgirl-18"),
        ("Massage", "massage"),
        ("Tiệc", "party"),
        ("Tự quay", "home-porn"),
        ("Có lông", "hairy"),
        ("Gaping", "gaping"),
        ("BDSM", "bdsm-hardcore"),
        ("Cổ điển", "vintage"),
        ("4K", "4k"),
        ("Không che", "uncensored")
    };

    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/perfektdamen";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        // Khi dang trong the loai: site khong ho tro sort theo tag -> bo dong Sap xep.
        if (string.IsNullOrWhiteSpace(search) && string.IsNullOrWhiteSpace(ClampC(c)))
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

    public static List<MenuItem> Menu(string host, string search,
        List<(string name, string slug)> categories)
    {
        host = host.TrimEnd('/');
        string root = host + "/perfektdamen";

        var menu = new List<MenuItem>(8);
        if (string.IsNullOrWhiteSpace(search) && categories != null && categories.Count > 0)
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
    // Detail: <div class="video-info"> Channel: <a href="/channels/<slug>/">TEN</a>
    //         Pornstars: <a href="/pornstars/<slug>/">TEN</a>
    //         <ul class="video-tags"> <a href="/tags/<slug/"><i ...></i> TEN</a> ...
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var models = new List<PopupItem>();
        var seenM = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int mi = html.IndexOf("Pornstars:", StringComparison.OrdinalIgnoreCase);
        string mseg = mi >= 0 ? html.Substring(mi, Math.Min(2000, html.Length - mi)) : "";
        foreach (Match m in Regex.Matches(mseg,
            "<a href=\"/pornstars/([^\"'/]+)/\"[^>]*>([^<]{1,60})</a>", RegexOptions.IgnoreCase))
        {
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seenM.Add(m.Groups[1].Value))
                continue;
            models.Add(new PopupItem
            {
                title = name,
                url = host + "/perfektdamen?search=" + HttpUtility.UrlEncode(name)
            });
        }

        var channels = new List<PopupItem>();
        var seenCh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int chi = html.IndexOf("Channel:", StringComparison.OrdinalIgnoreCase);
        string chseg = chi >= 0 ? html.Substring(chi, Math.Min(1500, html.Length - chi)) : "";
        foreach (Match m in Regex.Matches(chseg,
            "<a href=\"/channels/([^\"'/]+)/\"[^>]*>([^<]{1,60})</a>", RegexOptions.IgnoreCase))
        {
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (string.IsNullOrWhiteSpace(name) || !seenCh.Add(m.Groups[1].Value))
                continue;
            channels.Add(new PopupItem
            {
                title = name,
                url = host + "/perfektdamen?search=" + HttpUtility.UrlEncode(name)
            });
        }

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ti = html.IndexOf("<ul class=\"video-tags\">", StringComparison.OrdinalIgnoreCase);
        if (ti >= 0)
        {
            int end = html.IndexOf("</ul>", ti, StringComparison.OrdinalIgnoreCase);
            string tseg = end > ti ? html.Substring(ti, end - ti) : html.Substring(ti);
            foreach (Match m in Regex.Matches(tseg,
                "<a href=\"/tags/([^\"'/]+)/\"[^>]*>(?:<i[^>]*></i>\\s*)?([^<]{1,50})</a>",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value;
                string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/perfektdamen?c=" + HttpUtility.UrlEncode(slug)
                });
            }
        }

        if (models.Count > 0)
            groups.Add(new PopupGroup { title = "Diễn viên", items = models });
        if (channels.Count > 0)
            groups.Add(new PopupGroup { title = "Kênh", items = channels });
        if (cats.Count > 0)
            groups.Add(new PopupGroup { title = "Thẻ", items = cats });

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
                        url = host + "/perfektdamen?rel=" + HttpUtility.UrlEncode(uri)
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
