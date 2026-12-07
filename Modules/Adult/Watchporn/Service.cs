using Shared.Models.SISI.Base;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace Watchporn;

public static class WatchpornTo
{
    // Tube KVS, theme rieng "watchporn", HTML server-side, UTF-8 (do 2026-12-07).
    // List: /latest-updates/{pg}/ | /top-rated/{pg}/ | /most-popular/{pg}/
    //       /categories/{slug}/{pg}/ (+ sort: ?sort_by=rating|video_viewed&from={pg})
    //       /sites/{slug}/{pg}/      (studio)
    //       /models/{slug}/{pg}/ , /tags/{slug}/{pg}/
    //       search: /search/{q}/?from_videos={pg}
    // Stream: detail co video_url (720p) + video_alt_url (1080p). /get_file/... CHI tra 206
    //         khi gui cookie `kt_acctoken` (bind IP) cua phien da mo detail -> phai tu proxy
    //         qua route /watchporn/video (khong dung /proxy/ vi thieu cookie).
    public const string SiteHost = "https://watchporn.to";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    #region session (cookie cho stream)
    static readonly CookieContainer jar = new();

    public static readonly HttpClient Session = new(new HttpClientHandler
    {
        CookieContainer = jar,
        AutomaticDecompression = DecompressionMethods.All,
        AllowAutoRedirect = true
    })
    { Timeout = TimeSpan.FromSeconds(25) };

    // Detail phai di qua Session de server set cookie `kt_acctoken` cho /get_file/.
    public static async Task<string> GetDetailAsync(string url)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", ChromeUA);
            req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            req.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
            using var resp = await Session.SendAsync(req, HttpCompletionOption.ResponseContentRead);
            if (!resp.IsSuccessStatusCode)
                return null;
            return await resp.Content.ReadAsStringAsync();
        }
        catch { return null; }
    }

    public static async Task<HttpResponseMessage> OpenStreamAsync(string url, string range)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", ChromeUA);
        req.Headers.TryAddWithoutValidation("Referer", SiteHost + "/");
        req.Headers.TryAddWithoutValidation("Accept", "*/*");
        if (!string.IsNullOrEmpty(range))
            req.Headers.TryAddWithoutValidation("Range", range);
        return await Session.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
    }
    #endregion

    #region base64 (URL trong route stream)
    public static string B64(string s)
        => string.IsNullOrEmpty(s) ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(s));

    public static string UnB64(string s)
    {
        if (string.IsNullOrEmpty(s))
            return null;
        try
        {
            string raw = HttpUtility.UrlDecode(s).Replace(' ', '+');
            return Encoding.UTF8.GetString(Convert.FromBase64String(raw));
        }
        catch { return null; }
    }
    #endregion

    #region loc tham so
    public static string ClampSlug(string v)
    {
        if (string.IsNullOrWhiteSpace(v))
            return null;
        v = v.Trim().Trim('/').ToLowerInvariant();
        return Regex.IsMatch(v, "^[a-z0-9\\-]{1,60}$") ? v : null;
    }

    public static string ClampSort(string sort)
    {
        sort = (sort ?? "").Trim().ToLowerInvariant();
        if (sort == "top") return "top";
        if (sort == "popular") return "popular";
        return "";
    }

    public static string SortLabel(string sort)
        => ClampSort(sort) switch { "top" => "Hay nhất", "popular" => "Phổ biến", _ => "Mới nhất" };

    public static string Uri(string host, string c, string s, string sort, int pg)
    {
        host = (string.IsNullOrEmpty(host) ? SiteHost : host).TrimEnd('/');
        if (pg < 1) pg = 1;

        string slug = ClampSlug(c) ?? ClampSlug(s);
        string kind = !string.IsNullOrEmpty(ClampSlug(c)) ? "categories" : "sites";
        string sp = ClampSort(sort);

        if (!string.IsNullOrEmpty(slug))
        {
            if (sp == "")
                return pg > 1 ? $"{host}/{kind}/{slug}/{pg}/" : $"{host}/{kind}/{slug}/";
            string by = sp == "top" ? "rating" : "video_viewed";
            return $"{host}/{kind}/{slug}/?sort_by={by}&from={pg}";
        }

        string list = sp == "" ? "latest-updates" : (sp == "top" ? "top-rated" : "most-popular");
        return $"{host}/{list}/{pg}/";
    }

    public static string SearchUrl(string host, string search, int pg)
    {
        host = (string.IsNullOrEmpty(host) ? SiteHost : host).TrimEnd('/');
        if (pg < 1) pg = 1;
        string q = HttpUtility.UrlEncode((search ?? "").Trim()).Replace("+", "%20");
        return pg > 1 ? $"{host}/search/{q}/?from_videos={pg}" : $"{host}/search/{q}/";
    }

    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        uri = uri.Trim();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var u))
                return null;
            if (!u.Host.Equals("watchporn.to", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^(/video/\\d+/[a-z0-9\\-]+/?)$", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }
    #endregion

    #region danh sach video
    // <div class="thumb item wp-card">
    //   <a class="wp-card__link" href="https://watchporn.to/video/168665/<slug>/" title="...">
    //     <img data-webp="..." data-preview="...preview.mp4/">
    //     <span class="wp-dur">11:26</span>
    const string CardSplit = "class=\"thumb item";

    static readonly Regex VideoPath = new Regex("^/video/\\d+/[a-z0-9\\-]+/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html)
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
            string href = card.Match("<a class=\"wp-card__link\"[^>]+href=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(href))
                href = card.Match("href=\"([^\"]*?/video/\\d+/[^\"]+)\"", trim: true);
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
            if (!VideoPath.IsMatch(path) || !seen.Add(path))
                continue;

            string title = card.Match("<a class=\"wp-card__link\"[^>]+title=\"([^\"]*)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
            {
                title = card.Match("<a class=\"wp-ctitle\"[^>]*>(.*?)</a>", trim: true);
                title = Regex.Replace(title ?? "", "<[^>]+>", " ");
            }
            title = HttpUtility.HtmlDecode(title ?? "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("data-webp=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"([^\"]+)\"", trim: true);
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;
            else if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            string preview = card.Match("data-preview=\"([^\"]+)\"", trim: true);
            preview = HttpUtility.HtmlDecode(preview ?? "").Trim();
            if (preview.StartsWith("/", StringComparison.Ordinal))
                preview = SiteHost + preview;

            string dur = card.Match("class=\"wp-dur\">([^<]{1,20})<", trim: true);

            playlists.Add(new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrWhiteSpace(img) ? null : img,
                preview = string.IsNullOrWhiteSpace(preview) ? null : preview,
                time = string.IsNullOrWhiteSpace(dur) ? null : HttpUtility.HtmlDecode(dur.Trim()),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "watchporn",
                    href = SiteHost + path,
                    image = string.IsNullOrWhiteSpace(img) ? null : img
                }
            });
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // So trang: form "Page N of 3,819" (data-total chi co o vai list).
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        int i = t.IndexOf("class=\"pagination\"", StringComparison.Ordinal);
        string seg = i >= 0 ? t.Substring(i) : t;

        var m = Regex.Match(seg, "of (\\d[\\d,]*)");
        if (m.Success && int.TryParse(m.Groups[1].Value.Replace(",", ""), out int n) && n > 0)
            return n;

        m = Regex.Match(seg, "data-total=\"(\\d+)\"");
        if (m.Success && int.TryParse(m.Groups[1].Value, out n) && n > 0)
            return n;

        return pg;
    }

    // Detail: khoi related videos (#list_videos_related_videos) dung cung card.
    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("id=\"list_videos_related_videos\"", StringComparison.Ordinal);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }
    #endregion

    #region stream
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var res = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return res;

        (string url, string label)[] keys =
        {
            ("video_url", "video_url_text"),
            ("video_alt_url", "video_alt_url_text"),
            ("video_alt_url2", "video_alt_url2_text")
        };

        foreach (var (key, textKey) in keys)
        {
            var m = Regex.Match(html, key + ":\\s*'([^']+)'");
            if (!m.Success)
                continue;

            string url = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim()).Replace("&amp;", "&");
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;

            string label = Regex.Match(html, textKey + ":\\s*'([^']+)'").Groups[1].Value;
            if (string.IsNullOrWhiteSpace(label))
            {
                var q = Regex.Match(url, "_(\\d{3,4})p\\.mp4");
                label = q.Success ? q.Groups[1].Value + "p" : "auto";
            }
            if (!res.ContainsKey(label))
                res[label] = url;
        }

        return res;
    }
    #endregion

    #region popup chips
    public static List<PlaylistItem> PlaylistDummy() => null;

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

    static void AddChips(List<PopupItem> items, string host, string html, string cls, string kind, string param, int max = 40)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "class=\"" + cls + "\" href=\"https://watchporn\\.to/" + kind + "/([^\"/]+)/\"[^>]*>([^<]*)<"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim().TrimStart('#');
            if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            items.Add(new PopupItem
            {
                title = name,
                url = host + "/watchporn?" + param + "=" + HttpUtility.UrlEncode(slug)
            });
            if (items.Count >= max)
                break;
        }
    }

    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = new List<PopupItem>();
        AddChips(cats, host, html, "wp-vchip", "categories", "c");
        if (cats.Count > 0)
            groups.Add(new PopupGroup { title = "Thể loại", items = cats });

        var models = new List<PopupItem>();
        foreach (Match m in Regex.Matches(html, "class=\"wp-cast\" href=\"https://watchporn\\.to/models/([^\"/]+)/\"[\\s\\S]{0,600}?class=\"wp-cast__n\">([^<]*)<"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name))
                continue;
            models.Add(new PopupItem
            {
                title = name,
                url = host + "/watchporn?m=" + HttpUtility.UrlEncode(slug)
            });
            if (models.Count >= 20)
                break;
        }
        if (models.Count > 0)
            groups.Add(new PopupGroup { title = "Diễn viên", items = models });

        var studios = new List<PopupItem>();
        foreach (Match m in Regex.Matches(html, "href=\"https://watchporn\\.to/sites/([^\"/]+)/\"[^>]*>\\s*<span class=\"wp-studio__lg\"[\\s\\S]{0,600}?<b>([^<]*)</b>"))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name))
                continue;
            studios.Add(new PopupItem
            {
                title = name,
                url = host + "/watchporn?s=" + HttpUtility.UrlEncode(slug)
            });
            break;
        }
        if (studios.Count > 0)
            groups.Add(new PopupGroup { title = "Hãng phim", items = studios });

        var tags = new List<PopupItem>();
        AddChips(tags, host, html, "wp-tag", "tags", "t");
        if (tags.Count > 0)
            groups.Add(new PopupGroup { title = "Thẻ", items = tags });

        if (!string.IsNullOrEmpty(uri))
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
                        url = host + "/watchporn?rel=" + HttpUtility.UrlEncode(uri)
                    }
                }
            });
        }

        return groups.Count > 0 ? new PopupResult { groups = groups } : null;
    }
    #endregion

    #region menu
    public static List<MenuItem> MenuHead(string host, string search, string c, string s, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/watchporn";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return res;

        string keep = "";
        if (!string.IsNullOrEmpty(ClampSlug(c)))
            keep = "&c=" + HttpUtility.UrlEncode(ClampSlug(c));
        else if (!string.IsNullOrEmpty(ClampSlug(s)))
            keep = "&s=" + HttpUtility.UrlEncode(ClampSlug(s));

        string q = keep.Length > 0 ? "?" + keep.TrimStart('&') + "&" : "?";

        var sub = new List<MenuItem>(3)
        {
            new MenuItem("Mới nhất", root + q.TrimEnd('&')),
            new MenuItem("Hay nhất", root + q + "sort=top"),
            new MenuItem("Phổ biến", root + q + "sort=popular")
        };

        res.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort),
            playlist_url = "submenu",
            submenu = sub
        });

        return res;
    }

    // /categories/ : <a class="item thumb" href=".../categories/<slug>/" title="Name">
    // /sites/      : <a class="item thumb" href=".../sites/<slug>/" title="Name">
    public static List<MenuItem> Taxonomy(string host, string html, string kind)
    {
        var res = new List<MenuItem>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "<a class=\"item thumb\" href=\"https://watchporn\\.to/" + kind + "/([^\"/]+)/\" title=\"([^\"]*)\""))
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name) || !seen.Add(slug))
                continue;
            res.Add(new MenuItem(name, host + "/watchporn?" + (kind == "sites" ? "s" : "c") + "=" + HttpUtility.UrlEncode(slug)));
        }
        return res;
    }
    #endregion
}
