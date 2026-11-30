using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace JAVGG;

public static class JavggTo
{
    public static string SiteHost = "https://javgg.com";
    public const string ChromeUA = "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Mobile Safari/537.36";

    // KVS: 24 item/trang, danh sach phan trang bang /<n>/ hoac ajax
    // ?mode=async&function=get_block&block_id=...&from=<n>
    public const int PageSize = 24;

    static readonly Regex rxCard = new(@"<li class=""thumbs__item[^""]*""", RegexOptions.Compiled);
    static readonly Regex rxHref = new(@"href=""(https://javgg\.com/video/(\d+)/[^""]+)""", RegexOptions.Compiled);
    static readonly Regex rxTitle = new(@"title=""([^""]*)""", RegexOptions.Compiled);
    static readonly Regex rxPic = new(@"(?:data-original|data-webp)=""([^""]+)""", RegexOptions.Compiled);
    static readonly Regex rxTime = new(@"thumbs__item-duration"">\s*([^<]+?)\s*<", RegexOptions.Compiled);
    static readonly Regex rxStream = new(@"video_url:\s*'([^']+)'", RegexOptions.Compiled);
    static readonly Regex rxStreamFhd = new(@"video_url_fhd:\s*'([^']+)'", RegexOptions.Compiled);
    static readonly Regex rxSource = new(@"<source[^>]+src=""([^""]+\.mp4[^""]*)""", RegexOptions.Compiled);
    static readonly Regex rxModel = new(@"<a href=""https://javgg\.com/models/([^""/]+)/""[^>]*class=""tag""[^>]*title=""([^""]*)""", RegexOptions.Compiled);
    static readonly Regex rxChannel = new(@"<a href=""https://javgg\.com/channels/([^""/]+)/""[^>]*class=""tag""[^>]*title=""([^""]*)""", RegexOptions.Compiled);
    static readonly Regex rxTag = new(@"<a href=""https://javgg\.com/tags/([^""/]+)/""[^>]*class=""tag""[^>]*>\s*#([^<]+)<", RegexOptions.Compiled);
    static readonly Regex rxCatLink = new(@"<a href=""https://javgg\.com/(categories|channels)/([^""/]+)/""[^>]*class=""categories__item-link""[^>]*title=""([^""]*)""", RegexOptions.Compiled);
    static readonly Regex rxModelLink = new(@"<a href=""https://javgg\.com/models/([^""/]+)/""[^>]*class=""models-swiper__item""[\s\S]*?<div class=""models-swiper__name"">([^<]+)<", RegexOptions.Compiled);
    // /models/ co 2 kieu markup: swiper (40) + list phan trang (60) -> phai gop ca hai.
    static readonly Regex rxModelLink2 = new(@"<a href=""https://javgg\.com/models/([^""/]+)/""[^>]*class=""models__item-name""[^>]*>([^<]+)<", RegexOptions.Compiled);

    static string Clean(string s) => string.IsNullOrEmpty(s) ? "" : WebUtility.HtmlDecode(s).Trim();

    // ========== Listing ==========
    public sealed class Card
    {
        public string id;
        public string path;
        public string title;
        public string poster;
        public string time;
    }

    public static List<Card> ParseCards(string html)
    {
        var res = new List<Card>();
        if (string.IsNullOrEmpty(html)) return res;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parts = rxCard.Split(html);
        for (int i = 1; i < parts.Length; i++)
        {
            string chunk = parts[i];
            var mh = rxHref.Match(chunk);
            if (!mh.Success) continue;
            string id = mh.Groups[2].Value;
            // Giu NGUYEN slug: /video/<id>/ khong kem slug se 404 o trang chi tiet,
            // va related/vidosik chi co id la khong resolve duoc.
            string path = mh.Groups[1].Value;
            if (path.StartsWith(SiteHost, StringComparison.OrdinalIgnoreCase))
                path = path.Substring(SiteHost.Length);
            if (!path.StartsWith('/')) path = "/" + path;
            if (!seen.Add(id)) continue;

            var mt = rxTitle.Match(chunk);
            var mp = rxPic.Match(chunk);
            var ms = rxTime.Match(chunk);
            res.Add(new Card()
            {
                id = id,
                path = path,
                title = Clean(mt.Success ? mt.Groups[1].Value : id),
                poster = mp.Success ? Clean(mp.Groups[1].Value) : null,
                time = ms.Success ? Clean(ms.Groups[1].Value) : null
            });
        }
        return res;
    }

    public static List<PlaylistItem> Playlist(string route, List<Card> cards)
    {
        var list = new List<PlaylistItem>();
        if (cards == null) return list;
        foreach (var c in cards)
        {
            list.Add(new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(c.path),
                name = string.IsNullOrEmpty(c.title) ? c.id : c.title,
                picture = c.poster,
                time = c.time,
                json = true,
                bookmark = new Bookmark() { site = "javgg", href = SiteHost + c.path, image = c.poster }
            });
        }
        return list;
    }

    // ========== URL ==========
    public static string ListBase(string search, string c)
    {
        if (!string.IsNullOrWhiteSpace(search))
            return SiteHost + "/search/?q=" + Uri.EscapeDataString(search.Trim());
        string key = (c ?? "").Trim().Trim('/');
        if (key.StartsWith("cat:", StringComparison.OrdinalIgnoreCase))
            return SiteHost + "/categories/" + key.Substring(4).Trim('/') + "/";
        if (key.StartsWith("model:", StringComparison.OrdinalIgnoreCase))
            return SiteHost + "/models/" + key.Substring(6).Trim('/') + "/";
        if (key.StartsWith("chan:", StringComparison.OrdinalIgnoreCase))
            return SiteHost + "/channels/" + key.Substring(5).Trim('/') + "/";
        if (key.StartsWith("tag:", StringComparison.OrdinalIgnoreCase))
            return SiteHost + "/tags/" + key.Substring(4).Trim('/') + "/";
        return SiteHost + "/latest-updates/";
    }

    // KVS ajax: tra ve dung khoi listing, ap dung sort + trang trong 1 request.
    // Search dung block rieng (list_videos_videos_list_search_result) va tham so
    // from_videos/from_albums; block thuong tra 0 byte -> listing se bao "playlists".
    public static string PageUrl(string search, string c, string sort, int pg)
    {
        string s = string.IsNullOrEmpty(sort) ? "post_date" : sort;
        string esort = Uri.EscapeDataString(s);
        if (!string.IsNullOrWhiteSpace(search))
        {
            return SiteHost + "/search/?q=" + Uri.EscapeDataString(search.Trim())
                + "&mode=async&function=get_block&block_id=list_videos_videos_list_search_result"
                + "&sort_by=" + esort + "&from_videos=" + pg + "&from_albums=" + pg;
        }
        string b = ListBase(search, c);
        string sep = b.Contains('?') ? "&" : "?";
        return b + sep + "mode=async&function=get_block&block_id=list_videos_common_videos_list&sort_by="
            + esort + "&from=" + pg;
    }

    // ========== Detail ==========
    public static string StreamUrl(string html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        var m = rxStream.Match(html);
        if (m.Success) return Clean(m.Groups[1].Value).Replace("\\/", "/");
        var mf = rxStreamFhd.Match(html);
        if (mf.Success)
        {
            string u = Clean(mf.Groups[1].Value);
            if (u.StartsWith("http")) return u;
        }
        var ms = rxSource.Match(html);
        return ms.Success ? Clean(ms.Groups[1].Value) : null;
    }

    // chip popup (lay tu trang detail): dien vien / the / kenh
    public static List<(string kind, string path, string name)> Chips(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html)) return res;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in rxModel.Matches(html))
        {
            string slug = m.Groups[1].Value.Trim();
            string name = Clean(m.Groups[2].Value);
            if (slug.Length == 0 || name.Length == 0 || name.Length > 80) continue;
            if (seen.Add("model:" + slug)) res.Add(("model", slug, name));
        }
        foreach (Match m in rxChannel.Matches(html))
        {
            string slug = m.Groups[1].Value.Trim();
            string name = Clean(m.Groups[2].Value);
            if (slug.Length == 0 || name.Length == 0 || name.Length > 80) continue;
            if (seen.Add("chan:" + slug)) res.Add(("chan", slug, name));
        }
        foreach (Match m in rxTag.Matches(html))
        {
            string slug = m.Groups[1].Value.Trim();
            string name = Clean(m.Groups[2].Value);
            if (slug.Length == 0 || name.Length == 0 || name.Length > 60) continue;
            if (seen.Add("tag:" + slug)) res.Add(("tag", slug, name));
        }
        return res;
    }

    public static List<(string slug, string name)> Links(string html, string kind)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html)) return res;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (kind == "categories" || kind == "channels")
        {
            foreach (Match m in rxCatLink.Matches(html))
            {
                if (!m.Groups[1].Value.Equals(kind, StringComparison.OrdinalIgnoreCase)) continue;
                string slug = m.Groups[2].Value.Trim();
                string name = Clean(m.Groups[3].Value);
                if (slug.Length == 0 || name.Length == 0) continue;
                if (seen.Add(slug)) res.Add((slug, name));
            }
        }
        else
        {
            foreach (Match m in rxModelLink.Matches(html))
            {
                string slug = m.Groups[1].Value.Trim();
                string name = Clean(m.Groups[2].Value);
                if (slug.Length == 0 || name.Length == 0) continue;
                if (seen.Add(slug)) res.Add((slug, name));
            }
            foreach (Match m in rxModelLink2.Matches(html))
            {
                string slug = m.Groups[1].Value.Trim();
                string name = Clean(m.Groups[2].Value);
                if (slug.Length == 0 || name.Length == 0) continue;
                if (seen.Add(slug)) res.Add((slug, name));
            }
        }
        return res;
    }

    // ========== Menu ==========
    public static string[] Sorts = { "post_date", "rating_month", "duration" };

    public static string ClampSort(string sort)
        => Array.IndexOf(Sorts, sort) >= 0 ? sort : "post_date";

    public static string SortLabel(string sort) => sort switch
    {
        "rating_month" => "Xếp hạng",
        "duration" => "Dài nhất",
        _ => "Mới nhất"
    };

    static string CatUrl(string host, string key) => host + "/javgg?c=" + HttpUtility.UrlEncode(key);

    // dong 1 (tim kiem) + dong 2 (sap xep) — phu thuoc context hien tai
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        sort = ClampSort(sort);
        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/javgg" }
        };

        var sub = new List<MenuItem>(Sorts.Length);
        foreach (string s in Sorts)
        {
            string q = !string.IsNullOrWhiteSpace(search)
                ? "search=" + HttpUtility.UrlEncode(search)
                : string.IsNullOrEmpty(c) ? "" : "c=" + HttpUtility.UrlEncode(c);
            if (s != "post_date") q += (q.Length > 0 ? "&" : "") + "sort=" + s;
            sub.Add(new MenuItem(SortLabel(s), host + "/javgg" + (q.Length > 0 ? "?" + q : "")));
        }
        res.Add(new MenuItem() { title = $"Sắp xếp: {SortLabel(sort)}", playlist_url = "submenu", submenu = sub });
        return res;
    }

    public static List<MenuItem> Menu(string host,
        List<(string slug, string name)> cats,
        List<(string slug, string name)> models,
        List<(string slug, string name)> channels)
    {
        var res = new List<MenuItem>();
        if (cats != null && cats.Count > 0)
            res.Add(new MenuItem()
            {
                title = $"Thể loại ({cats.Count})",
                playlist_url = "submenu",
                submenu = cats.Select(x => new MenuItem(x.name, CatUrl(host, "cat:" + x.slug))).ToList()
            });
        if (models != null && models.Count > 0)
            res.Add(new MenuItem()
            {
                title = $"Diễn viên ({models.Count})",
                playlist_url = "submenu",
                submenu = models.Select(x => new MenuItem(x.name, CatUrl(host, "model:" + x.slug))).ToList()
            });
        if (channels != null && channels.Count > 0)
            res.Add(new MenuItem()
            {
                title = $"Kênh ({channels.Count})",
                playlist_url = "submenu",
                submenu = channels.Select(x => new MenuItem(x.name, CatUrl(host, "chan:" + x.slug))).ToList()
            });
        return res;
    }

    // ========== Fetch ==========
    public static async Task<string> GetHtmlAsync(string url, string referer, int timeoutSeconds = 20,
        System.Net.WebProxy proxy = null, int httpversion = 1)
    {
        var headers = HeadersModel.Init(
            ("User-Agent", ChromeUA),
            ("Referer", referer ?? SiteHost + "/"),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"));
        string html = null;
        try { html = await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, httpversion: httpversion); } catch { }
        if (!string.IsNullOrEmpty(html) && html.Length > 200) return html;
        try { html = await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, proxy: proxy, httpversion: httpversion); } catch { return null; }
        return string.IsNullOrEmpty(html) ? null : html;
    }

    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri)) return null;
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return uri;
        return SiteHost + (uri.StartsWith("/") ? uri : "/video/" + uri.Trim('/') + "/");
    }

    public static bool IsSiteUri(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return false;
        if (!uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            string h = new Uri(uri).Host;
            return h.Equals("javgg.com", StringComparison.OrdinalIgnoreCase)
                || h.EndsWith(".javgg.com", StringComparison.OrdinalIgnoreCase);
        }
        catch { }
        return false;
    }
}
