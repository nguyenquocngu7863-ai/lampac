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

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort == "popular" ? "popular" : "";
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

    // Phan trang:
    //   home:    "/" ; "/home?p={N}"
    //   sort:    "/popular/week?p={N}"
    //   search:  "/video/{q}?p={N}"
    public static string Uri(string host, string search, int pg, string sort)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim()).Replace("%20", "+");
            return $"{host}/video/{q}?p={pg}";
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
    public static List<MenuItem> MenuHead(string host, string search, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/noodlemagazine";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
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

    // ===== popup long-press =====
    // Detail khong in the loai/dien vien -> popup chi nhom "Lien quan".
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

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
