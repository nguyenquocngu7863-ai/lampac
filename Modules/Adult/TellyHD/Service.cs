using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using System.Linq;

namespace TellyHD;

public static class HdTo
{
    // Site doi TLD lien tuc (at -> hk -> ch -> eat -> cl -> in)
    public const string SiteHost = "https://tellyhd.in";

    /// <summary>Host la cua site (bat ky TLD nao cua brand tellyhd).</summary>
    public static bool IsSiteHost(string host)
    {
        if (string.IsNullOrEmpty(host))
            return false;
        host = host.ToLowerInvariant();
        return host == "tellyhd.at" || host == "tellyhd.ch" || host == "tellyhd.in"
            || host == "tellyhd.hk" || host == "tellyhd.cl" || host == "tellyhd.eat"
            || host.EndsWith(".tellyhd.ch") || host.EndsWith(".tellyhd.in");
    }

    // PHAI trung voi Http.UserAgent cua Lampac: proxy /proxy/ luon ghi de
    // User-Agent bang gia tri do, con token CDN (tnmr.org) lai khoa theo UA +
    // Accept-Language cua request embed -> lech UA la 403.
    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Safari/537.36";

    // tnmr.org (LuluStream) da tung bisect: UA Windows -> 403, UA Android -> 200.
    // Thu lan luot trong LuluGet.
    public const string AndroidUA = "Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Mobile Safari/537.36";
    public const string SecChUa = "\"Chromium\";v=\"146\", \"Not-A.Brand\";v=\"24\", \"Google Chrome\";v=\"146\"";

    public const string AcceptLanguage = "en-US,en;q=0.9";

    // Site = WordPress + theme Dooplay (WP-Script), SSR that, khong can Chrome.
    //   /movies/page/N/            archive tat ca phim (45/trang, phan trang that)
    //   /genre/<slug>/page/N/      the loai (319)
    //   /release/<year>/page/N/    nam (56)
    //   /quality/<slug>/page/N/    chat luong/ngon ngu (31)
    //   /?s=<q>                    tim kiem (chi 1 trang, markup KHAC archive)
    // Site KHONG co sort -> khong co dong 2 menu.
    public static string Uri(string host, string search, string c, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
        {
            // /?s= tra 9 ket qua, khong co phan trang -> trang 2 = rong.
            if (pg > 1)
                return null;

            return host + "/?s=" + HttpUtility.UrlEncode(search.Trim());
        }

        string path = IsTaxonomy(c) ? c.Trim('/') : "movies";

        return pg > 1
            ? host + "/" + path + "/page/" + pg + "/"
            : host + "/" + path + "/";
    }

    static readonly Regex ReTaxo = new Regex(
        "^(movies|genre|release|quality|cast|director)/[a-z0-9][a-z0-9\\-\\.]*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsTaxonomy(string c)
        => !string.IsNullOrWhiteSpace(c) && ReTaxo.IsMatch(c.Trim().Trim('/'));

    // ================= danh sach =================

    // Thu tu attribute khac nhau tuy template:
    //   archive: <article id="post-123" class="item movies">
    //   quality: <article class="item" id="post-123">
    // Bo qua khoi slider trang chu (id="post-featured-...") de khong lap phim.
    static readonly Regex ReItem = new Regex(
        "<article\\b(?=[^>]*\\bid=\"post-\\d+\")(?=[^>]*\\bclass=\"[^\"]*\\bitem\\b)[^>]*>(?<b>[\\s\\S]*?)</article>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex ReItemUrl = new Regex(
        "<a\\s+href=\"(?<u>https?://[^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex ReItemImg = new Regex(
        "<img[^>]+src=\"(?<p>[^\"]+)\"[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex ReItemAlt = new Regex(
        "alt=\"(?<a>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex ReItemQuality = new Regex(
        "class=\"quality\">(?<q>[^<]*)<", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<PlaylistItem> Playlist(string html, string host)
    {
        var list = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // /movies/ va /movies/page/N/ co slider "Featured" o dau trang (10
        // phim, attribute nguoc thu tu) -> chi parse khoi #archive-content
        // de danh sach khong bi lap / doi thu tu.
        int pivot = html.IndexOf("id=\"archive-content\"", StringComparison.OrdinalIgnoreCase);
        if (pivot > 0)
            html = html.Substring(pivot);

        foreach (Match m in ReItem.Matches(html))
        {
            string body = m.Groups["b"].Value;

            var mu = ReItemUrl.Match(body);
            if (!mu.Success)
                continue;

            string uri = mu.Groups["u"].Value.Trim();
            if (uri.IndexOf("/movies/", StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            if (!seen.Add(uri))
                continue;

            string name = "";
            string poster = "";

            var mi = ReItemImg.Match(body);
            if (mi.Success)
            {
                poster = mi.Groups["p"].Value.Trim();

                var ma = ReItemAlt.Match(mi.Value);
                if (ma.Success)
                    name = HttpUtility.HtmlDecode(ma.Groups["a"].Value);
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                // h3 co the khong co <a> hoac co class rieng tuy template
                var h3 = Regex.Match(body, "<h3[^>]*>(?<t>[\\s\\S]*?)</h3>", RegexOptions.IgnoreCase);
                if (h3.Success)
                    name = HttpUtility.HtmlDecode(Regex.Replace(h3.Groups["t"].Value, "<[^>]+>", " "));
            }

            name = Clean(name);
            if (name.Length == 0)
                continue;

            string badge = "";
            var mq = ReItemQuality.Match(body);
            if (mq.Success)
                badge = Clean(mq.Groups["q"].Value);

            if (badge.Length == 0)
            {
                var my = Regex.Match(body, "<span>\\s*(?<y>\\d{4})\\s*</span>", RegexOptions.IgnoreCase);
                if (my.Success)
                    badge = my.Groups["y"].Value;
            }

            list.Add(new PlaylistItem()
            {
                video = "tellyhd/vidosik?uri=" + HttpUtility.UrlEncode(uri),
                name = name,
                picture = Abs(poster),
                time = badge,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "tellyhd",
                    href = uri,
                    image = Abs(poster)
                }
            });
        }

        return list;
    }

    // Trang tim kiem dung markup khac: div.result-item > article
    //   <div class="image">...<img src>...<div class="details">
    //     <div class="title"><a href="...">Ten</a></div>
    //     <div class="meta"><span class="year">2025</span></div>
    static readonly Regex ReSearchItem = new Regex(
        "<div class=\"result-item\">(?<b>[\\s\\S]*?)</article>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<PlaylistItem> Search(string html)
    {
        var list = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in ReSearchItem.Matches(html))
        {
            string body = m.Groups["b"].Value;

            var mt = Regex.Match(body,
                "<div class=\"title\">\\s*<a\\s+href=\"(?<u>[^\"]+)\"[^>]*>(?<t>[^<]+)</a>",
                RegexOptions.IgnoreCase);
            if (!mt.Success)
                continue;

            string uri = mt.Groups["u"].Value.Trim();
            if (!seen.Add(uri))
                continue;

            string name = Clean(HttpUtility.HtmlDecode(mt.Groups["t"].Value));
            if (name.Length == 0)
                continue;

            string poster = "";
            var mi = Regex.Match(body, "<img[^>]+src=\"(?<p>[^\"]+)\"", RegexOptions.IgnoreCase);
            if (mi.Success)
                poster = mi.Groups["p"].Value.Trim();

            string badge = "";
            var my = Regex.Match(body, "class=\"year\">(?<y>\\d{4})<", RegexOptions.IgnoreCase);
            if (my.Success)
                badge = my.Groups["y"].Value;

            list.Add(new PlaylistItem()
            {
                video = "tellyhd/vidosik?uri=" + HttpUtility.UrlEncode(uri),
                name = name,
                picture = Abs(poster),
                time = badge,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "tellyhd",
                    href = uri,
                    image = Abs(poster)
                }
            });
        }

        return list;
    }

    // ================= chi tiet / player =================

    public static string Title(string html)
    {
        var m = Regex.Match(html ?? "", "<h1>(?<t>[^<]+)</h1>", RegexOptions.IgnoreCase);
        return m.Success ? Clean(HttpUtility.HtmlDecode(m.Groups["t"].Value)) : null;
    }

    public static string Poster(string html)
    {
        var m = Regex.Match(html ?? "",
            "<div class=\"poster\">\\s*<img\\s+itemprop=\"image\"\\s+src=\"(?<p>[^\"]+)\"",
            RegexOptions.IgnoreCase);
        return m.Success ? Abs(m.Groups["p"].Value.Trim()) : "";
    }

    public static string Description(string html)
    {
        var m = Regex.Match(html ?? "",
            "itemprop=\"description\"[^>]*>(?<d>[\\s\\S]*?)</div>", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;

        string txt = Regex.Replace(m.Groups["d"].Value, "<br\\s*/?>", "\n", RegexOptions.IgnoreCase);
        txt = Regex.Replace(txt, "<[^>]+>", " ");
        txt = HttpUtility.HtmlDecode(txt);

        var lines = new List<string>();
        foreach (string ln in txt.Split('\n'))
        {
            string s = Clean(ln);
            if (s.Length > 0)
                lines.Add(s);
        }

        string res = string.Join("\n", lines);
        return res.Length > 600 ? res.Substring(0, 600) : res;
    }

    // The loai cua phim: khoi <div class="sgeneros"> ... rel="tag"
    static readonly Regex ReSgeneros = new Regex(
        "<div class=\"sgeneros\">(?<b>[\\s\\S]{0,3000}?)</div>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex ReGenreChip = new Regex(
        "<a\\s+href=\"(?<u>https?://[^\"]*/genre/(?<s>[^/\"]+)/)\"[^>]*rel=\"tag\"[^>]*>(?<n>[^<]*)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<(string slug, string name)> Chips(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var mb = ReSgeneros.Match(html);
        if (!mb.Success)
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in ReGenreChip.Matches(mb.Groups["b"].Value))
        {
            string slug = m.Groups["s"].Value.ToLowerInvariant();
            string name = Clean(HttpUtility.HtmlDecode(m.Groups["n"].Value));

            if (name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((slug, name));
        }

        return res;
    }

    // "Similar titles" — khoi that cua trang chi tiet:
    //   <div class="sbox srelacionados"> <div id="single_relacionados">
    //     <article><a href="..."><img src="..." alt="..." /></a></article>
    static readonly Regex ReSrel = new Regex(
        "<div class=\"sbox srelacionados\">(?<b>[\\s\\S]*?)</div></div>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex ReRelItem = new Regex(
        "<article>\\s*<a\\s+href=\"(?<u>[^\"]+)\"[^>]*>\\s*<img\\s+src=\"(?<p>[^\"]+)\"\\s+alt=\"(?<n>[^\"]*)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<PlaylistItem> Related(string html)
    {
        var list = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return list;

        var mb = ReSrel.Match(html);
        if (!mb.Success)
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in ReRelItem.Matches(mb.Groups["b"].Value))
        {
            string uri = m.Groups["u"].Value.Trim();
            if (!seen.Add(uri))
                continue;

            string name = Clean(HttpUtility.HtmlDecode(m.Groups["n"].Value));
            if (name.Length == 0)
                continue;

            string poster = Abs(m.Groups["p"].Value.Trim());

            list.Add(new PlaylistItem()
            {
                video = "tellyhd/vidosik?uri=" + HttpUtility.UrlEncode(uri),
                name = name,
                picture = poster,
                json = true,
                bookmark = new Bookmark() { site = "tellyhd", href = uri, image = poster }
            });
        }

        return list;
    }

    // Nut server cua trang chi tiet (Dooplay ajax player):
    //   <li id='player-option-1' class='dooplay_player_option'
    //       data-type='movie' data-post='66728' data-nume='1'>
    //     <i ...></i><span class='title'>Ultra Stream</span>
    public sealed class Server
    {
        public string type;
        public string post;
        public string nume;
        public string name;
    }

    // DoodStream tra file mp4 (khong phai HLS) -> route phai la video.mp4,
    // neu khong Lampa bat hls.js va bao "no EXTM3U delimiter".
    public static bool IsMp4Server(string name)
        => !string.IsNullOrEmpty(name)
           && name.IndexOf("dood", StringComparison.OrdinalIgnoreCase) >= 0;

    // Vidara: embed `/e/<code>` -> 302 -> `https://<host>/e/<filecode>`; API
    // `POST /api/stream {"filecode":..,"device":"web"}` -> JSON streaming_url.
    public static (string apiHost, string filecode) VidaraTarget(string location)
    {
        if (string.IsNullOrEmpty(location))
            return (null, null);

        var m = Regex.Match(location, @"(https?://[^/]+)/e/([A-Za-z0-9]+)", RegexOptions.IgnoreCase);

        return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : (null, null);
    }

    public static string VidaraStream(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        var m = Regex.Match(json, @"""streaming_url""\s*:\s*""([^""]+)""", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;

        string v = m.Groups[1].Value.Replace("\\/", "/");
        return v.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? v : null;
    }

    // tnmr.org chi tra 200 voi stack Http cua module + header toi thieu;
    // /proxy/ (defaultFullHeaders) va httpHydra (impersonate) deu 403 -> module
    // phai tu relay playlist/segment, xem Controller.LuluGet.
    public static bool IsLulu(string url)
        => !string.IsNullOrEmpty(url)
           && (url.IndexOf("tnmr.org", StringComparison.OrdinalIgnoreCase) >= 0
               || url.IndexOf("lulustream", StringComparison.OrdinalIgnoreCase) >= 0
               || url.IndexOf("lulu", StringComparison.OrdinalIgnoreCase) >= 0);

    public static string HostOf(string url)
        => System.Uri.TryCreate(url, System.UriKind.Absolute, out var u) ? u.Host : (url ?? "");

    // LuluStream: trang embed la P.A.C.K.E.R, link thuc nam trong jwplayer
    // setup({ sources: [{ file: "https://<host>/hls2/.../master.m3u8?t=..&e=.." }] }).
    // Token nam trong query -> GIU NGUYEN URL.
    public static string LuluMaster(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        string src = Unpack(html) ?? html;
        var m = Regex.Match(src, @"file\s*:\s*[""'](https?://[^""']+?\.m3u8[^""']*)[""']", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;

        string v = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim());
        return v.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? v : null;
    }

    // Vidhide / Filelions / EarnVids: P.A.C.K.E.R -> var links={"hls4":"...","hls3":"...","hls2":"..."}.
    // hls4 la path tuong doi ("/stream/...") tinh theo host embed. Tra link dau tien hop le
    // theo thu tu uu tien hls4 > hls3 > hls2 (giong jwplayer setup trong embed).
    public static string PackedMaster(string html, string baseOrigin)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        string plain = Unpack(html);
        if (string.IsNullOrEmpty(plain))
            return null;

        var lm = Regex.Match(plain, @"links\s*=\s*\{([^}]*)\}", RegexOptions.IgnoreCase);
        if (!lm.Success)
            return null;

        foreach (var key in new[] { "hls4", "hls3", "hls2" })
        {
            var m = Regex.Match(lm.Groups[1].Value,
                @"""" + key + @"""\s*:\s*""([^""]+)""", RegexOptions.IgnoreCase);
            if (!m.Success)
                continue;

            string u = HttpUtility.HtmlDecode(m.Groups[1].Value.Replace("\\/", "/").Trim());
            if (u.StartsWith("/") && !string.IsNullOrEmpty(baseOrigin))
                u = baseOrigin.TrimEnd('/') + u;
            if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return u;
        }
        return null;
    }

    public static string Unpack(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        var m = Regex.Match(html, @"\}\('([\s\S]*?)',(\d+),(\d+),'([\s\S]*?)'\.split\('\|'\)\)", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;

        string p = m.Groups[1].Value;
        if (!int.TryParse(m.Groups[2].Value, out int a) || !int.TryParse(m.Groups[3].Value, out int c))
            return null;

        var k = m.Groups[4].Value.Split('|');
        for (int i = c - 1; i >= 0; i--)
        {
            if (i >= k.Length || string.IsNullOrEmpty(k[i]))
                continue;
            p = Regex.Replace(p, @"\b" + ToBase(i, a) + @"\b", _ => k[i]);
        }

        return p;
    }

    static string ToBase(int value, int b)
    {
        if (value == 0)
            return "0";

        var sb = new StringBuilder();
        while (value > 0)
        {
            int d = value % b;
            sb.Insert(0, (char)(d < 10 ? '0' + d : 'a' + d - 10));
            value /= b;
        }
        return sb.ToString();
    }

    static readonly Regex ReOption = new Regex(
        "<li\\s+id='?player-option-\\d+'?[^>]*dooplay_player_option[^>]*>(?<b>[\\s\\S]{0,300}?)</li>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<Server> Servers(string html)
    {
        var res = new List<Server>();
        if (string.IsNullOrEmpty(html))
            return res;

        foreach (Match m in ReOption.Matches(html))
        {
            string tag = m.Value.Substring(0, m.Value.IndexOf('>') + 1);

            var s = new Server()
            {
                type = Attr(tag, "data-type"),
                post = Attr(tag, "data-post"),
                nume = Attr(tag, "data-nume")
            };

            if (string.IsNullOrEmpty(s.post) || string.IsNullOrEmpty(s.nume))
                continue;

            if (string.IsNullOrEmpty(s.type))
                s.type = "movie";

            var mt = Regex.Match(m.Groups["b"].Value, "<span class='title'>(?<n>[^<]*)</span>",
                RegexOptions.IgnoreCase);
            s.name = mt.Success ? Clean(HttpUtility.HtmlDecode(mt.Groups["n"].Value)) : "";

            if (s.name.Length == 0)
                s.name = "Server " + (res.Count + 1);

            res.Add(s);
        }

        return res;
    }

    static string Attr(string tag, string key)
    {
        var m = Regex.Match(tag, key + "\\s*=\\s*'([^']*)'", RegexOptions.IgnoreCase);
        if (!m.Success)
            m = Regex.Match(tag, key + "\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);

        return m.Success ? HttpUtility.HtmlDecode(m.Groups[1].Value).Trim() : null;
    }

    // admin-ajax tra {"embed_url":"<iframe ... src=\"https:\/\/host\/e\/xxx\" ...>","type":"dtshcode"}
    public static string EmbedUrl(string json)
    {
        if (string.IsNullOrEmpty(json))
            return null;

        var m = Regex.Match(json, "\"embed_url\"\\s*:\\s*\"(?<e>(?:[^\"\\\\]|\\\\.)*)\"");
        if (!m.Success)
            return null;

        string html = m.Groups["e"].Value
            .Replace("\\/", "/")
            .Replace("\\\"", "\"")
            .Replace("\\u0026", "&");

        var mi = Regex.Match(html, "src=\"(?<s>[^\"]+)\"", RegexOptions.IgnoreCase);
        if (mi.Success)
            return HttpUtility.HtmlDecode(mi.Groups["s"].Value.Trim());

        var mi2 = Regex.Match(html, "src='(?<s>[^']+)'", RegexOptions.IgnoreCase);
        return mi2.Success ? HttpUtility.HtmlDecode(mi2.Groups["s"].Value.Trim()) : null;
    }

    // telly.xin/play?v=XXX — player rieng, stream nam trong data-stream-url
    // (JWT tok ~3h, gan voi UA).
    public static string StreamAttr(string html)
    {
        var m = Regex.Match(html ?? "",
            "data-stream-url=\"(?<u>[^\"]+)\"", RegexOptions.IgnoreCase);
        return m.Success ? HttpUtility.HtmlDecode(m.Groups["u"].Value.Trim()) : null;
    }

    // DoodStream: $.get('/pass_md5/<path>/<token>') -> base URL, roi
    // base + 10 ky tu ngau nhien + "?token=<token>&expiry=<ms>"
    public static string DoodPass(string html)
    {
        var m = Regex.Match(html ?? "",
            "\\$\\.get\\('(?<p>[^']*pass_md5[^']*)'", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups["p"].Value.Trim() : null;
    }

    // Filemoon (Byse frontend): /api/videos/<code>/ tra playback {algorithm:"AES-256-GCM",
    // iv, payload, key_parts[], version}. Khoa = base64url(key_parts[version^0-1]) +
    // base64url(key_parts[31-version-1]); payload la ciphertext||tag16 (base64url).
    public static string FilemoonCode(string embed)
    {
        if (string.IsNullOrEmpty(embed))
            return null;
        var m = Regex.Match(embed, "/(?:e|v)/(?<c>[A-Za-z0-9]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups["c"].Value : null;
    }

    public static string FilemoonStream(string json)
    {
        if (string.IsNullOrEmpty(json))
            return null;

        try
        {
            var kp = Regex.Match(json, "\"key_parts\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (!kp.Success)
                return null;

            var parts = Regex.Matches(kp.Groups[1].Value, "\"([^\"]+)\"")
                .Cast<Match>().Select(x => x.Groups[1].Value).ToList();
            if (parts.Count == 0)
                return null;

            var ivM = Regex.Match(json, "\"iv\"\\s*:\\s*\"([^\"]+)\"");
            var payM = Regex.Match(json, "\"payload\"\\s*:\\s*\"([^\"]+)\"");
            if (!ivM.Success || !payM.Success)
                return null;

            int ver = 1;
            var verM = Regex.Match(json, "\"version\"\\s*:\\s*\"?(\\d+)");
            if (verM.Success && int.TryParse(verM.Groups[1].Value, out int vv))
                ver = vv;

            int a = ver, b = 31 - ver;
            var sel = (a >= 1 && b >= 1 && a <= parts.Count && b <= parts.Count)
                ? new[] { parts[a - 1], parts[b - 1] }
                : parts.ToArray();

            byte[] key = sel.SelectMany(B64Url).ToArray();
            byte[] iv = B64Url(ivM.Groups[1].Value);
            byte[] ct = B64Url(payM.Groups[1].Value);
            if (key.Length != 32 || iv.Length != 12 || ct.Length <= 16)
                return null;

            byte[] tag = new byte[16];
            Array.Copy(ct, ct.Length - 16, tag, 0, 16);
            byte[] cipher = new byte[ct.Length - 16];
            Array.Copy(ct, 0, cipher, 0, cipher.Length);

            byte[] plain = new byte[cipher.Length];
            using (var gcm = new System.Security.Cryptography.AesGcm(key, 16))
                gcm.Decrypt(iv, cipher, tag, plain);

            string pt = Encoding.UTF8.GetString(plain);
            var sm = Regex.Match(pt, @"""sources""\s*:\s*\[([\s\S]*?)\]");
            if (!sm.Success)
                return null;

            var um = Regex.Match(sm.Groups[1].Value, "\"url\"\\s*:\\s*\"([^\"]+)\"");
            if (!um.Success)
                return null;

            string url = um.Groups[1].Value.Replace("\\/", "/").Replace("\\u0026", "&");
            return url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? url : null;
        }
        catch
        {
            return null;
        }
    }

    static byte[] B64Url(string s)
    {
        if (string.IsNullOrEmpty(s))
            return Array.Empty<byte>();
        string t = s.Replace('-', '+').Replace('_', '/');
        switch (t.Length % 4)
        {
            case 2: t += "=="; break;
            case 3: t += "="; break;
        }
        return Convert.FromBase64String(t);
    }

    // ================= HLS relay helpers =================

    public static string B64(string s)
        => string.IsNullOrEmpty(s) ? ""
         : Convert.ToBase64String(Encoding.UTF8.GetBytes(s))
                  .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string FromB64(string s)
    {
        if (string.IsNullOrEmpty(s))
            return null;

        try
        {
            string t = s.Replace('-', '+').Replace('_', '/');
            switch (t.Length % 4)
            {
                case 2: t += "=="; break;
                case 3: t += "="; break;
            }
            return Encoding.UTF8.GetString(Convert.FromBase64String(t));
        }
        catch
        {
            return null;
        }
    }

    static readonly Regex ReUriAttr = new Regex("URI=\"(?<u>[^\"]+)\"", RegexOptions.Compiled);

    static bool IsSubtitle(string url)
        => url.IndexOf("serve-vtt", StringComparison.OrdinalIgnoreCase) >= 0
        || url.IndexOf(".vtt", StringComparison.OrdinalIgnoreCase) >= 0;

    // Doi moi URL trong playlist (dong thuong + URI="..." cua EXT-X-MEDIA)
    // sang route relay cua module, giu duoi chuan: .m3u8 cho variant,
    // .vtt cho phu de, .ts cho segment (nguon tra segment duoi `.png`).
    public static string RewriteHls(string playlist, string playlistUrl, string host, string referer)
    {
        if (string.IsNullOrEmpty(playlist) || !System.Uri.TryCreate(playlistUrl, System.UriKind.Absolute, out var baseUri))
            return playlist;

        string r = B64(referer);

        string Link(string raw, string kind)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return raw;

            string abs = raw;
            if (!raw.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                try { abs = new System.Uri(baseUri, raw).ToString(); }
                catch { return raw; }
            }

            if (kind == null)
                kind = abs.IndexOf(".m3u8", StringComparison.OrdinalIgnoreCase) >= 0 ? "m3u8"
                     : IsSubtitle(abs) ? "vtt" : "ts";

            return $"{host}/tellyhd/hls.{kind}?u={B64(abs)}&r={r}";
        }

        var sb = new StringBuilder(playlist.Length + 256);
        bool nextIsPlaylist = false;

        foreach (string line in playlist.Split('\n'))
        {
            string s = line.TrimEnd('\r');

            if (s.StartsWith("#"))
            {
                // Nguon tra subtitle qua PHP (khong phai .vtt that): ffmpeg/
                // mot so player doc phai chuoi loi va huy ca master -> bo group
                // phu de, chi giu video/audio.
                if (s.StartsWith("#EXT-X-MEDIA", StringComparison.OrdinalIgnoreCase)
                    && s.IndexOf("TYPE=SUBTITLES", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                if (s.IndexOf("SUBTITLES=\"", StringComparison.Ordinal) >= 0)
                    s = Regex.Replace(s, ",SUBTITLES=\"[^\"]*\"", "");

                if (s.IndexOf("URI=\"", StringComparison.Ordinal) >= 0)
                    s = ReUriAttr.Replace(s, m => "URI=\"" + Link(m.Groups["u"].Value, null) + "\"");

                if (s.StartsWith("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase))
                    nextIsPlaylist = true;

                sb.Append(s).Append('\n');
                continue;
            }

            if (string.IsNullOrWhiteSpace(s))
            {
                sb.Append(s).Append('\n');
                continue;
            }

            sb.Append(Link(s, nextIsPlaylist ? "m3u8" : null)).Append('\n');
            nextIsPlaylist = false;
        }

        return sb.ToString();
    }

    // ================= menu =================

    public static List<(string name, string path)> Genres(string html)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(html,
            "href=\"(?:https?://[^\"/]+)?/genre/(?<s>[a-z0-9\\-]+)/\"[^>]*>\\s*(?<n>[^<]{1,80}?)\\s*</a>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups["s"].Value.ToLowerInvariant();
            string name = Clean(HttpUtility.HtmlDecode(m.Groups["n"].Value));

            if (name.Length == 0 || !seen.Add(slug))
                continue;

            res.Add((name, "genre/" + slug));
        }

        res.Sort((x, y) => string.Compare(x.Item1, y.Item1, StringComparison.OrdinalIgnoreCase));
        return res;
    }

    // sitemap taxonomy: /dtyear-sitemap.xml -> /release/<year>/
    //                   /dtquality-sitemap.xml -> /quality/<slug>/
    public static List<(string name, string path)> FromSitemap(
        string xml, string kind, bool numericFirst, int cap)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(xml))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(xml,
            "<loc>https?://[^<]*/" + kind + "/(?<s>[a-z0-9][a-z0-9\\-\\.]*)/</loc>",
            RegexOptions.IgnoreCase))
        {
            string slug = m.Groups["s"].Value.ToLowerInvariant();
            if (!seen.Add(slug))
                continue;

            res.Add((slug, kind + "/" + slug));
        }

        if (numericFirst)
            res.Sort((x, y) => string.Compare(y.Item1, x.Item1, StringComparison.OrdinalIgnoreCase));
        else
            res.Sort((x, y) => string.Compare(x.Item1, y.Item1, StringComparison.OrdinalIgnoreCase));

        if (res.Count > cap)
            res = res.GetRange(0, cap);

        return res;
    }

    public static readonly IReadOnlyList<(string name, string path)> FallbackGenres =
        new (string, string)[]
        {
            ("18+",        "genre/18"),
            ("Hindi",      "genre/hindi"),
            ("Indian",     "genre/indian"),
            ("JAV",        "genre/jav"),
            ("MoodX",      "genre/moodx"),
            ("Uncensored", "genre/uncensored"),
            ("Uncut",      "genre/uncut"),
            ("USA",        "genre/usa"),
            ("Ullu",       "genre/ullu"),
        };

    public static readonly IReadOnlyList<(string name, string path)> FallbackYears =
        new (string, string)[]
        {
            ("2026", "release/2026"),
            ("2025", "release/2025"),
            ("2024", "release/2024"),
            ("2023", "release/2023"),
            ("2022", "release/2022"),
            ("2021", "release/2021"),
            ("2020", "release/2020"),
        };

    public static readonly IReadOnlyList<(string name, string path)> FallbackQualities =
        new (string, string)[]
        {
            ("English",  "quality/english"),
            ("Hindi HD", "quality/hindi-hd"),
            ("Uncensored", "quality/uncensored"),
            ("Jav HD",   "quality/javhd"),
        };

    // Nhan "dang chon" cho dong 2 menu: tra ten trong list da co, khong HTTP.
    // `c` co dang "genre/<slug>" | "release/<year>" | "quality/<slug>" .
    static string NormC(string c, string prefix)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        string v = c.Trim().Trim('/');
        if (v.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
            v = v.Substring(prefix.Length + 1);
        return v.Trim('/');
    }

    static string LabelOf(IReadOnlyList<(string name, string path)> list, string c, string prefix)
    {
        string v = NormC(c, prefix);
        if (v == null || list == null)
            return "Tất cả";
        foreach (var (name, path) in list)
        {
            string slug = path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase)
                ? path.Substring(prefix.Length + 1)
                : path;
            if (string.Equals(slug, v, StringComparison.OrdinalIgnoreCase))
                return name;
        }
        return "Tất cả";
    }

    // Menu SISI dung 2 tang: root chi duoc dat "Tim kiem" (search_on),
    // moi muc dieu huong phai co submenu. Site khong sort -> khong dong 2.
    public static List<MenuItem> Menu(
        string host,
        IReadOnlyList<(string name, string path)> genres = null,
        IReadOnlyList<(string name, string path)> years = null,
        IReadOnlyList<(string name, string path)> qualities = null,
        string c = null)
    {
        var root = new List<MenuItem>()
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = host + "/tellyhd"
            }
        };

        root.Add(new MenuItem()
        {
            title = "Phim",
            playlist_url = "submenu",
            submenu = new List<MenuItem>()
            {
                new MenuItem("Mới Nhất", host + "/tellyhd")
            }
        });

        if (genres != null && genres.Count > 0)
        {
            var sub = new List<MenuItem>();
            foreach (var g in genres)
                sub.Add(new MenuItem(g.name, host + "/tellyhd?c=" + HttpUtility.UrlEncode(g.path)));
            root.Add(new MenuItem() { title = "Thể loại: " + LabelOf(genres, c, "genre"), playlist_url = "submenu", submenu = sub });
        }

        if (years != null && years.Count > 0)
        {
            var sub = new List<MenuItem>();
            foreach (var y in years)
                sub.Add(new MenuItem(y.name, host + "/tellyhd?c=" + HttpUtility.UrlEncode(y.path)));
            root.Add(new MenuItem() { title = "Năm: " + LabelOf(years, c, "release"), playlist_url = "submenu", submenu = sub });
        }

        if (qualities != null && qualities.Count > 0)
        {
            var sub = new List<MenuItem>();
            foreach (var q in qualities)
                sub.Add(new MenuItem(q.name, host + "/tellyhd?c=" + HttpUtility.UrlEncode(q.path)));
            root.Add(new MenuItem() { title = "Chất lượng: " + LabelOf(qualities, c, "quality"), playlist_url = "submenu", submenu = sub });
        }

        return root;
    }

    // Chuan hoa URL + chong SSRF: chi nhan trang /movies/ cua chinh site nay.
    public static string PageUrl(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        uri = uri.Trim();

        string u = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : SiteHost + "/" + uri.Trim('/');

        if (!System.Uri.TryCreate(u, System.UriKind.Absolute, out var abs))
            return null;

        // Site doi TLD lien tuc (at/hk/ch/eat/cl/in) -> nhan moi host cua brand,
        // khong thi vidosik/rel tra 503 "stream_links".
        if (!IsSiteHost(abs.Host))
            return null;

        if (!abs.AbsolutePath.StartsWith("/movies/", StringComparison.OrdinalIgnoreCase))
            return null;

        return abs.Scheme + "://" + abs.Authority + abs.AbsolutePath;
    }

    public static string Abs(string u)
    {
        if (string.IsNullOrEmpty(u))
            return "";

        if (u.StartsWith("//"))
            return "https:" + u;
        if (u.StartsWith("/"))
            return SiteHost + u;
        return u;
    }

    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s))
            return "";
        return Regex.Replace(HttpUtility.HtmlDecode(s).Trim(), "\\s+", " ");
    }
}
