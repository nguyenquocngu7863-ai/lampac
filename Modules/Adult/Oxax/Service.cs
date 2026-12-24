using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace Oxax;

public static class OxaxTo
{
    // Live TV (RU), HTML server-side. NextHUB oxax.yaml port (2026-12-24).
    //   list   : "/spisok" (40 kenh, 1 trang) — trang /porno-kanaly.html in khung rong roi JS $.get("spisok")
    //   detail : "/<slug>.html" -> inline script:
    //            var kodk="<ch>/index.m3u8?k=<tok>";var kos="<key>";
    //            new Playerjs("#F<b64>")  -> decode -> JSON {id, file:"https://s.oxax.tv/{v1}<x>{v2}<y> or ..."}
    //            {v1}=kodk, {v2}=kos -> URL m3u8 -> 302 /<tok>/<ch>/<ts>/index.m3u8 -> segment .ts
    // Khong co sort / search / category / phan trang -> menu 1 submenu "Kênh" (40 muc).
    public const string SiteHost = "https://ox.oxax.tv";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static IReadOnlyList<HeadersModel> SiteHeaders() => HeadersModel.Init(
        ("User-Agent", ChromeUA),
        ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        ("Accept-Language", "en-US,en;q=0.9"),
        ("Referer", SiteHost + "/")
    );

    // base64 decode b64 (chuan, co the thieu pad)
    static string B64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        int pad = s.Length % 4;
        if (pad == 2) s += "==";
        else if (pad == 3) s += "=";
        else if (pad == 1) return null;
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
        catch { return null; }
    }

    // b1(str) = btoa(encodeURIComponent(str)); bk toan alnum nen = base64(str) co pad.
    static string B1(string str) => Convert.ToBase64String(Encoding.Latin1.GetBytes(Uri.EscapeDataString(str)));

    // bk0..bk4 + file3_separator lay tu player lib (../p_20_02.js) decode o.u — do 2026-12-24.
    // Lib doi version (p_XX_XX.js) -> phai cap nhat: decode o.u -> bk0..bk4, file3_separator.
    static readonly string[] Bk = { "556G3", "556G3D", "556G3DQ", "556G3DQ1", "556G3DQ1V" };
    const string File3Separator = "F";

    // QAETASeQ(x): a = x.substr(2); loop i=4..0 strip separator+b1(bk[i]) (replace first); b2(atob)
    public static string DecodePlayerOptions(string enc)
    {
        if (string.IsNullOrEmpty(enc))
            return null;
        string x = enc.Trim();
        if (x.StartsWith("#", StringComparison.Ordinal))
            x = x.Substring(1);
        if (x.Length < 2 || x[0] != 'F')
            return null;
        string a = x.Substring(1);

        for (int i = 4; i >= 0; i--)
        {
            if (string.IsNullOrEmpty(Bk[i]))
                continue;
            string tok = File3Separator + B1(Bk[i]);
            int p = a.IndexOf(tok, StringComparison.Ordinal);
            if (p >= 0)
                a = a.Remove(p, tok.Length);
        }

        return B64(a);
    }

    // ===== danh sach kenh (/spisok) =====
    // <div class="tv_sp" title="TEN"><a href="/slug.html">...</a></div>
    const string CardSplit = "<div class=\"tv_sp\" title=\"";

    // Ten kenh tieng Nga -> ban dich tieng Viet tinh (tranh Cyrillic trong menu).
    static readonly Dictionary<string, string> NameVi = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ОХ-АХ HD"] = "OX-AX HD",
        ["Русская ночь"] = "Đêm Nga",
        ["Шалун"] = "Shalun"
    };

    public static string DisplayName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return name;
        name = name.Trim();
        if (NameVi.TryGetValue(name, out string vi))
            return vi;
        if (Regex.IsMatch(name, "[\\u0400-\\u04ff]"))
            return Regex.Replace(name, "[^A-Za-z0-9 .\\-]", "").Trim();
        return name;
    }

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
            string title = card.Match("^([^\"]+)\"");
            string href = card.Match("href=\"(/?[a-z0-9\\-]+\\.html)\"");
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrEmpty(href))
                continue;
            if (!href.StartsWith("/", StringComparison.Ordinal))
                href = "/" + href;
            if (!seen.Add(href))
                continue;

            string name = HttpUtility.HtmlDecode(title).Trim();
            var item = new PlaylistItem()
            {
                name = DisplayName(name),
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                json = true,
                quality = null,
                time = null,
                bookmark = new Bookmark()
                {
                    site = "oxax",
                    href = SiteHost + href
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
            if (!Regex.IsMatch(u.Host, "^(?:[a-z0-9-]+\\.)?oxax\\.tv$", RegexOptions.IgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        if (!Regex.IsMatch(uri, "^/[a-z0-9\\-]+\\.html$", RegexOptions.IgnoreCase))
            return null;
        return uri;
    }

    public static string PageTitle(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        Match m = Regex.Match(html, "<h1>([^<]+)</h1>");
        if (!m.Success)
            return null;
        string t = HttpUtility.HtmlDecode(m.Groups[1].Value);
        int i = t.IndexOf(" смотреть", StringComparison.OrdinalIgnoreCase);
        if (i > 0) t = t.Substring(0, i);
        return DisplayName(t.Trim());
    }

    // new Playerjs("#F...") -> JSON {"id":"pl_ok","file":"https://s.oxax.tv/{v1}..{v2}.. or ..."}
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        Match pm = Regex.Match(html, "new Playerjs\\(\"#([^\"]+)\"\\)");
        if (!pm.Success)
            return qualitys;

        string json = DecodePlayerOptions("#" + pm.Groups[1].Value);
        if (string.IsNullOrEmpty(json) || !json.Contains("\"file\""))
            return qualitys;

        Match fm = Regex.Match(json, "\"file\"\\s*:\\s*\"([^\"]+)\"");
        if (!fm.Success)
            return qualitys;

        string kodk = Regex.Match(html, "kodk=\"([^\"]+)\"").Groups[1].Value;
        string kos = Regex.Match(html, "kos=\"([^\"]+)\"").Groups[1].Value;
        if (string.IsNullOrEmpty(kodk) && string.IsNullOrEmpty(kos))
            return qualitys;

        string file = fm.Groups[1].Value
            .Replace("\\/", "/")
            .Replace("{v1}", kodk)
            .Replace("{v2}", kos);

        var urls = new List<string>();
        foreach (string part in file.Split(new[] { " or " }, StringSplitOptions.RemoveEmptyEntries))
        {
            string u = part.Trim();
            if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                urls.Add(u);
            else if (u.StartsWith("/", StringComparison.Ordinal))
                urls.Add(SiteHost + u);
            else if (u.Contains("index.m3u8", StringComparison.OrdinalIgnoreCase))
                urls.Add("https://s.oxax.tv/" + u.TrimStart('/'));
        }
        if (urls.Count == 0)
            return qualitys;

        qualitys["auto"] = urls[0];
        if (urls.Count > 1 && !string.Equals(urls[1], urls[0], StringComparison.OrdinalIgnoreCase))
            qualitys["M2"] = urls[1];
        return qualitys;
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
