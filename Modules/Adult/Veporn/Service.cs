using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Veporn;

public static class VepornTo
{
    // Next.js tube (veporn.com). Catalog/category/search deu la 1 batch 24 item,
    // server bo qua ?page= (infinite loading phia client) => total_pages = 1.
    // Stream: JSON-LD "contentUrl":"https://cdn.veporn.com/...mp4" (206 truc tiep, khong 302).
    public const string SiteHost = "https://veporn.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$"))
            return null;
        switch (c)
        {
            case "videos":
            case "search":
            case "category":
            case "dmca":
            case "uploads":
                return null;
        }
        return c;
    }

    public static string Uri(string host, string c)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        c = ClampC(c);
        return !string.IsNullOrEmpty(c) ? $"{host}/category/{c}" : $"{host}/videos";
    }

    public static string SearchUrl(string host, string search)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        return host.TrimEnd('/') + "/search?q=" + HttpUtility.UrlEncode((search ?? "").Trim()).Replace("+", "%20");
    }

    // ===== danh sach video =====
    // <a class="group block" href="/<slug>-<id>">
    //   <img alt="TEN" src="/uploads/thumbnails/<slug>-<id>-<hash>.jpg">
    //   ... <h3>TEN</h3>
    const string CardSplit = "class=\"group block\"";

    // catalog: /<slug>-<id>;  related sidebar: /<slug> (khong co id)
    static readonly Regex VideoPath = new Regex("^/[a-z0-9\\-]{3,}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static bool ReservedPath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return true;
        switch (path.Trim('/').ToLowerInvariant())
        {
            case "":
            case "videos":
            case "search":
            case "category":
            case "dmca":
            case "2257":
            case "uploads":
                return true;
        }
        return path.StartsWith("/_next", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/uploads", StringComparison.OrdinalIgnoreCase);
    }

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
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
            string href = card.Match("href=\"([^\"]+)\"");
            string path = (href ?? "").Trim();
            if (path.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (System.Uri.TryCreate(path, UriKind.Absolute, out var u))
                    path = u.AbsolutePath;
            }
            if (!VideoPath.IsMatch(path) || ReservedPath(path) || !seen.Add(path))
                continue;

            string title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<h3[^>]*>(.*?)</h3>", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", " ").Trim();
            title = HttpUtility.HtmlDecode(title);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;
            else if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            var item = new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "veporn",
                    href = SiteHost + path,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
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
            if (!u.Host.Equals("veporn.com", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".veporn.com", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        return VideoPath.IsMatch(uri) && !ReservedPath(uri) ? uri : null;
    }

    // <script type="application/ld+json"> {"@type":"VideoObject", ... "contentUrl":"https://cdn.veporn.com/...mp4"}
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var m = Regex.Match(html, "\"contentUrl\"\\s*:\\s*\"([^\"]+\\.mp4[^\"]*)\"");
        if (!m.Success)
            return qualitys;

        string url = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim()).Replace("\\/", "/");
        if (url.StartsWith("//", StringComparison.Ordinal))
            url = "https:" + url;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return qualitys;

        qualitys["auto"] = url;
        return qualitys;
    }

    // The loai tren detail = link /category/<slug>
    public static List<string> Categories(string html)
    {
        var res = new List<string>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "href=\"/category/([a-z0-9\\-]+)\"", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[1].Value;
            if (ClampC(slug) != null && seen.Add(slug))
                res.Add(slug);
        }
        return res;
    }

    // ===== related (sidebar "Related Videos" tren detail) =====
    const string RelatedSplit = "Related Videos";

    const string RelCardSplit = "class=\"flex gap-3 group";

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html) && html.IndexOf(RelatedSplit, StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();
        int i = t.IndexOf(RelatedSplit, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;

        var cards = Rx.Split(RelCardSplit, t.AsSpan(i), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("href=\"([^\"]+)\"");
            string path = (href ?? "").Trim();
            if (path.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (System.Uri.TryCreate(path, UriKind.Absolute, out var u))
                    path = u.AbsolutePath;
            }
            if (!VideoPath.IsMatch(path) || ReservedPath(path) || !seen.Add(path))
                continue;

            string title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<h4[^>]*>(.*?)</h4>", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", " ").Trim();
            title = HttpUtility.HtmlDecode(title);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;
            else if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            string dur = card.Match("<span[^>]*>(\\d{1,2}:\\d{2}(?::\\d{2})?)</span>", trim: true);

            var item = new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : dur,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "veporn",
                    href = SiteHost + path,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c)
    {
        host = host.TrimEnd('/');
        string root = host + "/veporn";

        var res = new List<MenuItem>(1)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        // Site khong co sort (catalog chi 1 batch) -> khong co dong "Sắp xếp".
        return res;
    }

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Amateur", "amateur"),
        ("Anal", "anal"),
        ("Asian", "asian"),
        ("Babe", "babe"),
        ("BDSM", "bdsm"),
        ("Beach", "beach"),
        ("Big Ass", "big-ass"),
        ("Big Dick", "big-dick"),
        ("Big Tits", "big-tits"),
        ("Bisexual", "bisexual"),
        ("Blonde", "blonde"),
        ("Blowjob", "blowjob"),
        ("Bondage", "bondage"),
        ("Brunette", "brunette"),
        ("Cartoon", "cartoon"),
        ("Casting", "casting"),
        ("Creampie", "creampie"),
        ("Cumshot", "cumshot"),
        ("Deepthroat", "deepthroat"),
        ("Ebony", "ebony"),
        ("Fetish", "fetish"),
        ("Fingering", "fingering"),
        ("Fisting", "fisting"),
        ("Gangbang", "gangbang"),
        ("Group Sex", "group-sex"),
        ("Hairy", "hairy"),
        ("Handjob", "handjob"),
        ("Interracial", "interracial"),
        ("Japanese", "japanese"),
        ("Latina", "latina"),
        ("Lesbians", "lesbians"),
        ("Long Hair", "long-hair"),
        ("Massage", "massage"),
        ("Masturbation", "masturbation"),
        ("Mature", "mature"),
        ("Milf", "milf"),
        ("Moaning", "moaning"),
        ("Old And Young", "old-and-young"),
        ("Orgasm", "orgasm"),
        ("Orgy", "orgy"),
        ("Outdoor", "outdoor"),
        ("Pickup", "pickup"),
        ("Pov", "pov"),
        ("Public", "public"),
        ("Pussy Licking", "pussy-licking"),
        ("Redhead", "redhead"),
        ("Russian", "russian"),
        ("Sex Party", "sex-party"),
        ("Shaved Pussy", "shaved-pussy"),
        ("Shemales", "shemales"),
        ("Small Tits", "small-tits"),
        ("Squeezing Tits", "squeezing-tits"),
        ("Squirt", "squirt"),
        ("Stockings", "stockings"),
        ("Tattooed", "tattooed"),
        ("Teen", "teen"),
        ("Threesome", "threesome"),
        ("Uncategorized", "uncategorized"),
        ("Undressing", "undressing"),
        ("Uniforms", "uniforms"),
        ("Vibrator", "vibrator")
    };

    static string CatTitle(string slug)
    {
        foreach (var x in CatsFallback)
        {
            if (x.slug == slug)
                return x.name;
        }
        return Regex.Replace((slug ?? "").Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    public static List<MenuItem> Menu(string host)
    {
        host = host.TrimEnd('/');
        string root = host + "/veporn";

        var sub = new List<MenuItem>(CatsFallback.Length);
        foreach (var x in CatsFallback)
            sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));

        return new List<MenuItem>(1)
        {
            new MenuItem() { title = "Thể loại", playlist_url = "submenu", submenu = sub }
        };
    }

    // ===== popup long-press =====
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = Categories(html);
        if (cats.Count > 0)
        {
            var items = new List<PopupItem>(cats.Count);
            foreach (var slug in cats)
            {
                items.Add(new PopupItem
                {
                    title = CatTitle(slug),
                    url = host + "/veporn?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/veporn?rel=" + HttpUtility.UrlEncode(uri)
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
