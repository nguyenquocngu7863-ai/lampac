using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace JavQuick;

public static class JavQuickTo
{
    public static string SiteHost = "https://javquick.com";

    public static string ChromeUA = "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/152.0.0.0 Mobile Safari/537.36";

    // ===== player ma hoa (decryptor.wasm) =====
    // Trang nap /decryptor.wasm; Rust crate `decryptor` co AES-128 hardcode trong data
    // section. Key do duoc o offset 29580 cua wasm: ASCII "7ExuG3hz8CGdVZ5s".
    // Cipher = AES-128-CTR: counter 128-bit big-endian, base = IV (16 ky tu ASCII lay
    // tu field thu 2 cua /watch payload), reset ve IV moi 6 MB (BlockSize).
    //   counter = IV + ((localOffset % BlockSize) / 16)
    public static readonly byte[] EncKey = Encoding.ASCII.GetBytes("7ExuG3hz8CGdVZ5s");

    // 6 MB — moc reset keystream (do bang wasm). Part cua CDN luon la boi so cua moc
    // nay (chunk size cua session = 0x78000000 = 320 block) nen offset trong part
    // cung chinh la offset trong chunk.
    public const long BlockSize = 6291456L;

    public static string Abs(string host, string url)
    {
        if (string.IsNullOrEmpty(url)) return url;
        if (url.StartsWith("http")) return url;
        return (string.IsNullOrEmpty(host) ? SiteHost : host).TrimEnd('/') + url;
    }

    // ===== relay qua Cloudflare Worker (Tools/cf-relay) =====
    // 2026-11-21: javquick.com (sau Cloudflare) cat TLS ngay khi client chao
    // ALPN h2 -> "unexpected eof while reading"; ca html/trang detail/anh
    // deu khong lay duoc tu IP may nay. Do: curl --http1.1 lan dau 200, sau do
    // ca h1.1 cung bi cat (IP bi siet), trong khi jina (egress khac) 200.
    // => wrap moi URL javquick/ie2 qua worker (egress Cloudflare).
    // Bat/tat: env JAVQUICK_RELAY (mac dinh da bat trong run-lampac.sh).
    static readonly string relayBase = System.Environment.GetEnvironmentVariable("JAVQUICK_RELAY")?.TrimEnd('/');

    public static string Relay(string url)
    {
        if (string.IsNullOrEmpty(relayBase) || string.IsNullOrEmpty(url) || !url.StartsWith("http"))
            return url;
        if (url.StartsWith(relayBase, StringComparison.OrdinalIgnoreCase))
            return url;
        if (System.Uri.TryCreate(url, UriKind.Absolute, out var u))
            return $"{relayBase}/{u.Host}{u.PathAndQuery}";
        return url;
    }

    // c: "" | home | release | upcoming | genre/<id>/<slug> | maker/<id>/<slug>
    public static string Uri(string host, string search, string c, int pg)
    {
        if (string.IsNullOrEmpty(host)) host = SiteHost;

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = "/search?q=" + HttpUtility.UrlEncode(search.Trim());
            if (pg > 1) q += "&page=" + pg;
            return host + q;
        }

        if (string.IsNullOrWhiteSpace(c) || c == "home")
            return host + "/" + (pg > 1 ? "?page=" + pg : "");

        if (c == "release" || c == "upcoming")
            return host + "/" + c + (pg > 1 ? "?page=" + pg : "");

        if (c.StartsWith("genre/"))
            return host + "/genres/" + c.Substring(6).Trim('/') + (pg > 1 ? "?page=" + pg : "");

        if (c.StartsWith("maker/"))
            return host + "/maker/" + c.Substring(6).Trim('/') + (pg > 1 ? "?page=" + pg : "");

        return host + "/" + (pg > 1 ? "?page=" + pg : "");
    }

    // The phim: <article ...> <a href="/movie/<id>/<slug>"> ... <h2|h3 title="TEN">
    public static List<PlaylistItem> Playlist(string route, string html)
    {
        var playlists = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html)) return playlists;

        var seen = new HashSet<string>();

        foreach (Match m in Regex.Matches(html, "<article[^>]*>(.*?)</article>", RegexOptions.Singleline))
        {
            string b = m.Groups[1].Value;

            var hm = Regex.Match(b, "href=\"(/movie/[^\"]+)\"");
            if (!hm.Success) continue;
            string href = SiteHost + hm.Groups[1].Value;
            if (!seen.Add(href)) continue;

            var tm = Regex.Match(b, "<h[23][^>]*\\btitle=\"([^\"]{3,400})\"");
            if (!tm.Success) continue;
            string name = HttpUtility.HtmlDecode(tm.Groups[1].Value.Trim());
            if (name.Length == 0) continue;

            string poster = "";
            var pm = Regex.Match(b, "data-srcset=\"(https?://[^\"\\s]+)\"");
            if (pm.Success)
                poster = pm.Groups[1].Value;
            else
            {
                var sm = Regex.Match(b, "\\bsrc=\"(https?://[^\"]+)\"");
                if (sm.Success) poster = sm.Groups[1].Value;
            }

            playlists.Add(new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                name = name,
                // anh cung bi chan tu IP may nay -> di qua relay (client van nhan /proxyimg)
                picture = Relay(poster),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "javquick",
                    href = href,
                    image = Relay(poster)
                }
            });
        }

        return playlists;
    }

    // ===== menu dong: nhan dong 2 theo lua chon (c) =====
    public static string ListLabel(string c)
    {
        string cc = (c ?? "").Trim();
        if (cc.Equals("release", StringComparison.OrdinalIgnoreCase)) return "Mới nhất";
        if (cc.Equals("upcoming", StringComparison.OrdinalIgnoreCase)) return "Sắp ra mắt";
        return "Tất cả";
    }

    public static string TaxSlug(string kind, string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        if (kind == "genre")
            return path.Length > 8 ? "genre/" + path.Substring(8).Trim('/') : "";
        return path.Trim('/');
    }

    public static string TaxLabel(IReadOnlyList<(string name, string path)> items, string kind, string c)
    {
        string cc = (c ?? "").Trim().Trim('/');
        if (string.IsNullOrEmpty(cc) || items == null) return "Tất cả";
        foreach (var x in items)
        {
            string slug = TaxSlug(kind, x.path);
            if (string.Equals(slug, cc, StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrEmpty(x.name) ? slug : x.name;
        }
        return "Tất cả";
    }

    // /genres va /makers: <a href="/(genres|maker)/<id>/<slug>" ...>Ten</a>
    public static List<(string name, string path)> Taxonomy(string html, string kind)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(html)) return res;

        var seen = new HashSet<string>();

        foreach (Match m in Regex.Matches(html,
            "<a\\s+href=\"(/" + kind + "/[A-Za-z0-9]+/[a-z0-9\\-]+)\"[^>]*>\\s*([^<]{1,120}?)\\s*</a>",
            RegexOptions.Singleline))
        {
            string path = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
            if (name.Length == 0 || !seen.Add(path)) continue;
            res.Add((name, path));
        }

        return res;
    }

    // Trang detail -> data-id cua <video id="video-player" data-id="...">
    public static string DataId(string html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        var m = Regex.Match(html, "id=\"video-player\"[^>]*?data-id=\"([A-Za-z0-9_-]+)\"", RegexOptions.Singleline);
        if (!m.Success)
            m = Regex.Match(html, "data-id=\"([A-Za-z0-9_-]+)\"", RegexOptions.Singleline);
        return m.Success ? m.Groups[1].Value : null;
    }

    static string StripTags(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = Regex.Replace(s, "<[^>]*>", " ");
        return Regex.Replace(HttpUtility.HtmlDecode(s), "\\s+", " ").Trim();
    }

    // Danh sach format + part cua trang detail. Markup moi (2027-01): 1 block
    // video-format, tab chat luong role="tab" (HD / FullHD / Uncensored) + nut part
    // a.video-source-btn data-source-btn="part-N"; muc dang chon co href="#".
    // Tra ve part cua format dang chon; otherTabs (neu truyen) nhan URL trang cac
    // format khac de caller mo them (trang mac dinh chi liet ke part cua format dang chon).
    public static List<(string fmt, int part, string href)> Sources(string html, string pageUrl = null, List<string> otherTabs = null)
    {
        var res = new List<(string, int, string)>();
        if (string.IsNullOrEmpty(html)) return res;

        string seg = html;
        int idx = html.IndexOf("video-source-list", StringComparison.Ordinal);
        if (idx >= 0)
        {
            int end = html.IndexOf("favorite-movie-btn", idx, StringComparison.Ordinal);
            seg = end > idx ? html.Substring(idx, end - idx) : html.Substring(idx, Math.Min(html.Length - idx, 20000));
        }

        var tabs = new List<(string fmt, string href)>();
        var btns = new List<(int part, string href)>();

        foreach (Match m in Regex.Matches(seg, "<a\\b([^>]*)>([\\s\\S]*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            string attrs = m.Groups[1].Value;
            string href = Regex.Match(attrs, "\\bhref=\"([^\"]*)\"", RegexOptions.IgnoreCase).Groups[1].Value;
            if (Regex.IsMatch(attrs, "role=\"tab\"", RegexOptions.IgnoreCase))
            {
                string fmt = StripTags(m.Groups[2].Value);
                if (fmt.Length > 0) tabs.Add((fmt, href));
            }
            else if (Regex.IsMatch(attrs, "video-source-btn", RegexOptions.IgnoreCase))
            {
                string ds = Regex.Match(attrs, "data-source-btn=\"([^\"]*)\"", RegexOptions.IgnoreCase).Groups[1].Value;
                string label = StripTags(m.Groups[2].Value);
                var pm = Regex.Match(ds, "(\\d+)");
                if (!pm.Success) pm = Regex.Match(label, "(\\d+)");
                int part = pm.Success && int.TryParse(pm.Groups[1].Value, out int pv) ? pv : 1;
                btns.Add((part, href));
            }
        }

        var active = tabs.FirstOrDefault(t => string.IsNullOrEmpty(t.href) || t.href == "#");
        if (active.fmt == null)
            active = tabs.Count > 0 ? tabs[0] : ("HD", "#");
        string fmtName = string.IsNullOrEmpty(active.fmt) ? "HD" : active.fmt;

        string AbsHref(string h)
        {
            if (string.IsNullOrEmpty(h) || h == "#") return pageUrl ?? "#";
            h = HttpUtility.HtmlDecode(h);
            return h.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? h : SiteHost + h;
        }

        if (btns.Count > 0)
        {
            foreach (var b in btns)
                res.Add((fmtName, b.part, AbsHref(b.href)));
        }
        else if (!string.IsNullOrEmpty(DataId(html)))
        {
            res.Add((fmtName, 1, pageUrl ?? "#"));
        }

        if (otherTabs != null)
        {
            foreach (var t in tabs)
            {
                if (t == active || string.IsNullOrEmpty(t.href) || t.href == "#") continue;
                string abs = AbsHref(t.href);
                if (!otherTabs.Contains(abs)) otherTabs.Add(abs);
            }
        }

        return res;
    }

    // ===== /watch payload =====
    //  - "https://...mp4"                          -> URL mp4 truc tiep (khong ma hoa)
    //  - "<ticket>|<iv>|<url1>|<url2>|..."         -> nhieu part da ma hoa
    public static Payload ParsePayload(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        raw = raw.Trim();

        if (raw.StartsWith("http://") || raw.StartsWith("https://"))
            return new Payload() { direct = true, url = raw };

        if (!raw.Contains('|'))
        {
            try
            {
                string dec = Encoding.UTF8.GetString(Convert.FromBase64String(raw));
                if (dec.Contains('|') || dec.StartsWith("http"))
                    return ParsePayload(dec);
            }
            catch { }
            return null;
        }

        if (raw.StartsWith("v2|"))
        {
            var fields = raw.Split('|');
            if (fields.Length < 7) return null;

            string pTicket = fields[1].Trim();
            string pIv = fields[2].Trim();
            string pTemplate = string.Join("|", fields.Skip(6)).Trim();

            if (Encoding.ASCII.GetByteCount(pIv) != 16 || pTemplate.Length == 0)
                return null;
            if (!int.TryParse(fields[3].Trim(), out int pBlockSize) || pBlockSize <= 0)
                return null;
            if (!long.TryParse(fields[4].Trim(), out long pChunkSize) || pChunkSize <= 0)
                return null;
            if (!int.TryParse(fields[5].Trim(), out int pChunks) || pChunks <= 0)
                return null;

            return new Payload()
            {
                v2 = true,
                ticket = pTicket,
                iv = pIv,
                blockSize = pBlockSize,
                chunkSize = pChunkSize,
                numChunks = pChunks,
                urlTemplate = pTemplate
            };
        }

        var parts = raw.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        int first = parts.FindIndex(x => x.StartsWith("http"));
        if (first < 1) return null;

        var urls = parts.Skip(first).Where(x => x.StartsWith("http")).ToList();
        if (urls.Count == 0) return null;

        string iv = parts[first - 1];
        if (Encoding.ASCII.GetByteCount(iv) != 16) return null;

        return new Payload() { direct = false, iv = iv, urls = urls };
    }

    public sealed class Payload
    {
        public bool direct;
        public string url;
        public string iv;
        public List<string> urls;

        // v2: ticket|iv|blockSize|chunkSize|numChunks|urlTemplate (chunk co placeholder {chunk})
        public bool v2;
        public string ticket;
        public int blockSize;
        public long chunkSize;
        public int numChunks;
        public string urlTemplate;
    }

    // ===== chips popup (the loai / hang / nhan) =====
    public static List<(string kind, string slug, string name)> Chips(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html)) return res;

        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(html,
            "<a[^>]*href=\"/(genres|maker|label)/([A-Za-z0-9]+/[a-z0-9\\-]+)\"[^>]*>\\s*([^<]{1,120}?)\\s*</a>",
            RegexOptions.Singleline))
        {
            string kind = m.Groups[1].Value == "genres" ? "genre" : m.Groups[1].Value;
            string slug = m.Groups[2].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[3].Value.Trim());
            if (name.Length == 0 || !seen.Add(kind + "/" + slug)) continue;
            res.Add((kind, slug, name));
        }

        return res;
    }

    // ===== AES-CTR (counter 128-bit big-endian) =====
    public static void AddCounter(byte[] c, long add)
    {
        ulong hi = 0, lo = 0;
        for (int i = 0; i < 8; i++) hi = (hi << 8) | c[i];
        for (int i = 8; i < 16; i++) lo = (lo << 8) | c[i];

        ulong nlo = lo + (ulong)add;
        if (nlo < lo) hi++;

        for (int i = 15; i >= 8; i--) { c[i] = (byte)nlo; nlo >>= 8; }
        for (int i = 7; i >= 0; i--) { c[i] = (byte)hi; hi >>= 8; }
    }
}
