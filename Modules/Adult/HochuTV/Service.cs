using Shared.Models.Base;

using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace HochuTV;

public static class HochuTVTo
{
    // Live TV (RU), HTML server-side. NextHUB hochutv.yaml port (2026-12-24).
    //   list   : "/" (~65 kenh, 1 trang, khong phan trang), the loai khac: /porno-kanaly.html? (cung list kenh)
    //   detail : "/<slug>.html", iframe "/iframes/<name>.php" -> playerjs.php?ch=<N> ->
    //            "generatedFile" = "<host>/<ch>/index.m3u8?wmsAuthSign=<hash>-<ts>-<params> or <mirror>"
    // Khong co sort / search / category -> menu chi 1 submenu "Kênh" (65 muc).
    public const string SiteHost = "https://hochu.tv";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // Trang kenh /iframe /playerjs.php chan Apache 403 neu thieu Sec-Fetch-* — do that 2026-12-24.
    public static IReadOnlyList<HeadersModel> SiteHeaders() => HeadersModel.Init(
        ("User-Agent", ChromeUA),
        ("Referer", SiteHost + "/"),
        ("Sec-Fetch-Dest", "iframe"),
        ("Sec-Fetch-Mode", "navigate"),
        ("Sec-Fetch-Site", "same-origin")
    );

    public static IReadOnlyList<HeadersModel> ScriptHeaders() => HeadersModel.Init(
        ("User-Agent", ChromeUA),
        ("Referer", SiteHost + "/iframes/olala.php"),
        ("Sec-Fetch-Dest", "script"),
        ("Sec-Fetch-Mode", "no-cors"),
        ("Sec-Fetch-Site", "same-origin")
    );

    // ===== danh sach kenh =====
    // <td><a href="//<slug>.html"><img alt="TEN смотреть онлайн" src="/images/<x>.png"><div class="titchan">TEN</div></a></td>
    const string CardSplit = "<a target=\"_blank\" href=\"/";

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
            string href = card.Match("^([a-z0-9\\-]+\\.html)");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("class=\"titchan\">([^<]+)</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            if (!string.IsNullOrEmpty(img) && img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            // Live TV: site khong in duration/quality -> null.
            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode("/" + href),
                picture = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img),
                json = true,
                quality = null,
                time = null,
                bookmark = new Bookmark()
                {
                    site = "hochutv",
                    href = SiteHost + "/" + href,
                    image = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img)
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
            var u = new Uri(uri);
            if (!Regex.IsMatch(u.Host, "^(?:www\\.)?hochu\\.tv$", RegexOptions.IgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        if (!Regex.IsMatch(uri, "^/[a-z0-9\\-]+\\.html$", RegexOptions.IgnoreCase))
            return null;
        return uri;
    }

    public static string IframeUrl(string detailHtml)
    {
        if (string.IsNullOrEmpty(detailHtml))
            return null;
        Match m = Regex.Match(detailHtml, "src=\"(/iframes/[^\"]+\\.php)\"");
        if (!m.Success)
            return null;
        return m.Groups[1].Value;
    }

    public static string PlayerUrl(string iframeHtml)
    {
        if (string.IsNullOrEmpty(iframeHtml))
            return null;
        Match m = Regex.Match(iframeHtml, "playerjs\\.php\\?ch=(\\d+)");
        if (!m.Success)
            return null;
        return "/player/playerjs.php?ch=" + m.Groups[1].Value;
    }

    // generatedFile = "https:\/\/tvcdnpotok.com\/17\/index.m3u8?wmsAuthSign=.. or https:\/\/tvlife.live\/.."
    public static Dictionary<string, string> StreamLinks(string playerHtml)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(playerHtml))
            return qualitys;

        Match m = Regex.Match(playerHtml, "generatedFile\\s*=\\s*\"([^\"]+)\"");
        if (!m.Success)
            return qualitys;

        string raw = m.Groups[1].Value
            .Replace("\\/", "/")
            .Replace("\\u0026", "&")
            .Replace("\\x26", "&");
        raw = HttpUtility.HtmlDecode(raw);

        var urls = new List<string>();
        foreach (string part in raw.Split(new[] { " or " }, StringSplitOptions.RemoveEmptyEntries))
        {
            string u = part.Trim();
            if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                urls.Add(u);
        }
        if (urls.Count == 0)
            return qualitys;

        qualitys["auto"] = urls[0];
        if (urls.Count > 1)
            qualitys["M2"] = urls[1];
        return qualitys;
    }

    // ===== popup long-press =====
    // Site khong co dien vien/the loai per-channel; chi co "Liên quan" (danh sach kenh khac).
    public static PopupResult Popup(string host, string uri, string html)
    {
        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        // Popup chi co 1 chip "Liên quan" tro sang kenh khac.
        groups.Add(new PopupGroup
        {
            title = "Liên quan",
            items = new List<PopupItem>
            {
                new PopupItem
                {
                    title = "Kênh khác",
                    plain = true,
                    url = host + "/hochutv?rel=" + HttpUtility.UrlEncode(uri)
                }
            }
        });

        return new PopupResult { groups = groups };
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
