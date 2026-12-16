using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace Manko;

public static class MankoTo
{
    public static string SiteHost = "https://manko.fun";
    public static string ApiHost = "https://healertanker.com";
    public static string ApiFallback = "https://robustx.shop";
    public const string ChromeUA = "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36";

    // Server2 (upload18/helvid): F18 - URL bind dung UA luc tao (chi tiet skill lampac-deobfuscate).
    public const string HelvidUA = Shared.Services.Http.UserAgent;

    static readonly char[] Hidden = { '\uFEFF', '\u200B', '\u200C', '\u200D', '\u200E', '\u200F' };
    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return new string(s.Where(c => !Hidden.Contains(c)).ToArray()).Trim();
    }

    // ========== Uri ==========
    // Home (giong web /home): most_popular, size=24, page=N.
    // Search keyword: keyword=...&size=24&page=N (builder va, by=Title).
    // Search actor: actor=...&size=24&page=N (builder va, by!=Title).
    // Category (builder Rr/br, da do total that):
    //   popular / top_rated / new / subtitle / random / censored / uncensored
    // Genre: genre=<ten> (115 muc tu /common/list-genre, da do Creampie=96506).
    // Studio: country=<ten> (1000 muc tu /common/country-list, da do MOODYZ=7317).
    // type=genre|country + name (route /filter/:type/:name, builder ma).
    const int Size = 24;

    // Site KHONG co sort. Da do ngay 2026-11-06 tren genre=Creampie (98.739 phim):
    //   sort=, sort=-1, sort=rating, sort_by=, order=, order=-1, order_by=,
    //   most_viewed=true  -> total y nguyen + id y het (API bo qua tham so la)
    //   most_popular 15.018 · top_rated 7.477 · best 4.068 · subtitle_link ...
    //                     -> FILTER: doi han tap phim, khong phai doi thu tu.
    // Nen khong dung dong 2 "Sap xep"; cac che do listing cua site nam o dong 3
    // "Danh sach" (moi nhat / pho bien / top danh gia / vietsub / ...).
    public static string Uri(string host, string search, string c, int pg, bool byActor = false)
    {
        if (pg < 1) pg = 1;
        if (!string.IsNullOrWhiteSpace(search))
        {
            string s = System.Uri.EscapeDataString(search.Trim());
            string key = byActor ? "actor=" : "keyword=";
            return ApiHost + "/swx/movie/search?" + key + s + "&size=" + Size + "&page=" + pg + "&can_manko=true";
        }
        string cat = (c ?? "").Trim().Trim('/');
        if (string.IsNullOrEmpty(cat))
            return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&most_popular=true&can_manko=true";
        if (cat.StartsWith("genre/", StringComparison.OrdinalIgnoreCase))
            return ApiHost + "/swx/movie/search?size=" + Size + "&page=" + pg + "&can_manko=true&genre=" + System.Uri.EscapeDataString(cat.Substring(6));
        if (cat.StartsWith("country/", StringComparison.OrdinalIgnoreCase))
            return ApiHost + "/swx/movie/search?size=" + Size + "&page=" + pg + "&can_manko=true&country=" + System.Uri.EscapeDataString(cat.Substring(8));
        if (cat.StartsWith("type/", StringComparison.OrdinalIgnoreCase))
        {
            // type/person_id/4N1Z -> person_id=4N1Z (chip dien vien + "lien quan")
            var parts = cat.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3)
                return ApiHost + "/swx/movie/search?size=" + Size + "&page=" + pg + "&can_manko=true&"
                    + System.Uri.EscapeDataString(parts[1]) + "=" + System.Uri.EscapeDataString(string.Join("/", parts.Skip(2)));
            return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&most_popular=true&can_manko=true";
        }
        switch (cat.ToLowerInvariant())
        {
            case "popular": return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&can_manko=true&most_popular=true";
            case "top_rated": return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&can_manko=true&top_rated=true";
            case "new": return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&can_manko=true";
            case "subtitle": return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&can_manko=true&subtitle_link=true";
            case "random": return ApiHost + "/swx/movie/random-list?page=" + pg + "&size=" + Size + "&can_manko=true";
            case "censored": return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&category=Censored&can_manko=true";
            case "uncensored": return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&category=Uncensored&can_manko=true";
            default: return ApiHost + "/swx/movie/search?page=" + pg + "&size=" + Size + "&most_popular=true&can_manko=true";
        }
    }

    // ========== xn decode (port tu bundle, da verify: search/detail/genre deu giai dung) ==========
    const string Alpha = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!#$%&()*+,./:;<=>?@[]^_`{|}~\"";
    public static string XnDecode(string e)
    {
        if (string.IsNullOrEmpty(e)) return "";
        var bytes = new List<byte>(e.Length);
        int a = 0, i = 0, o = -1;
        foreach (char ch in e)
        {
            int l = Alpha.IndexOf(ch);
            if (l < 0) continue;
            if (o < 0) { o = l; continue; }
            o = o + 91 * l;
            a |= o << i;
            i += ((8191 & o) > 88 ? 13 : 14);
            while (i > 7) { bytes.Add((byte)(255 & a)); a >>= 8; i -= 8; }
            o = -1;
        }
        if (o > -1) bytes.Add((byte)(255 & (a | o << i)));
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    public static (List<JsonElement> items, int total) ParseList(string json)
    {
        var res = new List<JsonElement>();
        if (string.IsNullOrWhiteSpace(json)) return (res, 0);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            int total = 0;
            if (root.TryGetProperty("total", out var t) && t.ValueKind == JsonValueKind.Number)
                total = t.GetInt32();
            if (!root.TryGetProperty("data", out var d)) return (res, total);
            string raw = d.ValueKind == JsonValueKind.String ? d.GetString() : d.GetRawText();
            string dec = XnDecode(raw ?? "");
            if (string.IsNullOrEmpty(dec)) return (res, total);
            using var arr = JsonDocument.Parse(dec);
            if (arr.RootElement.ValueKind != JsonValueKind.Array) return (res, total);
            foreach (var el in arr.RootElement.EnumerateArray())
                res.Add(el.Clone());
            return (res, total);
        }
        catch { return (res, 0); }
    }

    static string Str(JsonElement o, string key)
    {
        try
        {
            if (o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? "";
        }
        catch { }
        return "";
    }

    // ========== Playlist ==========
    // Item list chi co _id/title/title_display_name/maker/startyear/rating/tags/
    // thumbnail_image (KHONG co video_duration -> thumb chi co so phut neu API tra).
    public static List<PlaylistItem> Playlist(string route, List<JsonElement> items)
    {
        var list = new List<PlaylistItem>();
        if (items == null) return list;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in items)
        {
            string id = Str(it, "_id");
            if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
            string title = TitleOf(it);
            if (string.IsNullOrEmpty(title)) continue;
            string poster = Str(it, "thumbnail_image");
            if (string.IsNullOrEmpty(poster)) poster = Str(it, "wide_thumbnail");
            if (string.IsNullOrEmpty(poster)) poster = Str(it, "thumbnail");
            if (string.IsNullOrEmpty(poster)) poster = Str(it, "cover_url");
            string detailUrl = ApiHost + "/swx/movie/detail/" + id;
            list.Add(new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(detailUrl),
                name = title,
                picture = string.IsNullOrEmpty(poster) ? null : poster,
                time = DurationOf(it),
                json = true,
                bookmark = new Bookmark() { site = "manko", href = detailUrl, image = poster }
            });
        }
        return list;
    }

    // Ten hien thi = code tren site (title_display_name uu tien "en" nhu web,
    // fallback title). Site khong co ten mo ta -> KHONG ghep them hang/nam/diem.
    static string TitleOf(JsonElement it)
    {
        string code = "";
        try
        {
            if (it.TryGetProperty("title_display_name", out var tdn) && tdn.ValueKind == JsonValueKind.Array)
            {
                string first = "", en = "";
                foreach (var x in tdn.EnumerateArray())
                {
                    string t = Str(x, "title");
                    if (string.IsNullOrEmpty(t)) continue;
                    if (first.Length == 0) first = t;
                    if (Str(x, "language") == "en") { en = t; break; }
                }
                code = en.Length > 0 ? en : first;
            }
        }
        catch { }
        if (code.Length == 0) code = Str(it, "title");
        return Clean(code);
    }

    // Thoi luong: list API hien KHONG tra -> thuong rong. Neu API bo sung
    // (video_duration/duration, don vi phut nhu detail) thi hien badge tren thumb.
    static string DurationOf(JsonElement it)
    {
        string raw = Clean(Str(it, "video_duration"));
        if (raw.Length == 0) raw = Clean(Str(it, "duration"));
        if (raw.Length == 0) return null;
        if (raw.Contains(':') || raw.Contains('h')) return raw;

        if (double.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double min) && min > 0)
        {
            int m = (int)Math.Round(min);
            return m >= 60 ? $"{m / 60}h{m % 60:00}" : m + "p";
        }
        return null;
    }

    // Cast cua phim: swx/movie/actors/<id>?size=6&page=1 -> person_id + ten.
    public static List<(string name, string personId)> ParseActors(string json)
    {
        var res = new List<(string, string)>();
        var (items, _) = ParseList(json);
        foreach (var a in items)
        {
            string pid = Str(a, "person_id");
            if (string.IsNullOrEmpty(pid)) continue;
            string name = "";
            try
            {
                if (a.TryGetProperty("also_known_as", out var aka) && aka.ValueKind == JsonValueKind.Object)
                {
                    foreach (string lang in new[] { "en", "jp", "kr", "tw" })
                    {
                        string v = Str(aka, lang);
                        if (!string.IsNullOrEmpty(v)) { name = v; break; }
                    }
                }
            }
            catch { }
            if (name.Length == 0) name = Str(a, "name");
            name = Clean(name);
            if (name.Length == 0) name = pid;
            res.Add((name, pid));
        }
        return res;
    }


    public static int TotalPages(int total) => total <= 0 ? 1 : Math.Max(1, (total + Size - 1) / Size);

    // ========== Detail ==========
    public static JsonElement? ParseDetail(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("data", out var d)) return null;
            string raw = d.ValueKind == JsonValueKind.String ? d.GetString() : d.GetRawText();
            string dec = XnDecode(raw ?? "");
            if (string.IsNullOrEmpty(dec)) return null;
            using var o = JsonDocument.Parse(dec);
            return o.RootElement.Clone();
        }
        catch { return null; }
    }

    public static string DetailTitle(JsonElement d)
    {
        string t = Str(d, "title");
        return Clean(t);
    }

    public static string DetailPoster(JsonElement d)
    {
        string p = Str(d, "cover_image");
        return string.IsNullOrEmpty(p) ? null : p;
    }

    // server1 = wasabi_embed_url (/e/<hash>).
    // server2 (upload18_player -> PLAYER_CONFIG m3u8 helvid) DA BO 2026-11-14:
    //   detail API van tra upload18_player=["https://upload18.com/play/index/<id>"],
    //   nhung ca upload18.com va upload18.org deu tra 404 (2979B, "Page not found"
    //   cua project khac) => domain player da het han/bi ban, khong con la player.
    //   Doi lai bang upload18_player that + UA dung luc tao thi moi bat lai.
    // server3 mmtv: CF challenge -> bo.
    public static List<(string label, string kind, string url)> DetailServers(JsonElement d)
    {
        var res = new List<(string, string, string)>();
        string w = Str(d, "wasabi_embed_url");
        if (!string.IsNullOrEmpty(w) && w.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            res.Add(("Server 1", "wasabi", w));
        return res;
    }

    // wasabi embed JS: buildStreamUrl = /stream + query cu + id=hashId
    // -> {"media":{"stream":".../video.m3u8"}}. Da do: 200 voi Referer embed.
    public static string WasabiHashId(string embedUrl)
    {
        if (string.IsNullOrEmpty(embedUrl)) return null;
        var m = Regex.Match(embedUrl, @"/e/([a-zA-Z0-9_]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string WasabiStreamUrl(string embedUrl, string hashId)
    {
        if (string.IsNullOrEmpty(embedUrl) || string.IsNullOrEmpty(hashId)) return null;
        try
        {
            var u = new Uri(embedUrl);
            string api = u.GetLeftPart(UriPartial.Authority) + "/stream" + u.Query;
            api += (u.Query.Contains("?") ? "&" : "?") + "id=" + hashId;
            return api;
        }
        catch { return null; }
    }

    public static string ParseWasabiStream(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("media", out var m)
                && m.TryGetProperty("stream", out var s))
            {
                string u = s.GetString()?.Trim();
                if (!string.IsNullOrEmpty(u) && u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    return u;
            }
        }
        catch { }
        return null;
    }

    // upload18 play page: PLAYER_CONFIG = {"m3u8":"https://helvid.com/m/..."}
    public static string ExtractPlayerConfigM3u8(string html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        try
        {
            var m = Regex.Match(html, @"PLAYER_CONFIG\s*=\s*(\{.*?\});", RegexOptions.Singleline);
            if (!m.Success) return null;
            using var doc = JsonDocument.Parse(m.Groups[1].Value);
            if (doc.RootElement.TryGetProperty("m3u8", out var el))
            {
                string u = el.GetString()?.Trim();
                if (!string.IsNullOrEmpty(u) && u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    return u;
            }
        }
        catch { }
        return null;
    }

    public static string ExtractVideoKey(string html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        try
        {
            var m = Regex.Match(html, @"window\.PLAYER_CONFIG\s*=\s*(\{.*?\});", RegexOptions.Singleline);
            if (!m.Success)
                m = Regex.Match(html, @"PLAYER_CONFIG\s*=\s*(\{.*?\});", RegexOptions.Singleline);
            if (!m.Success) return null;
            using var doc = JsonDocument.Parse(m.Groups[1].Value);
            if (doc.RootElement.TryGetProperty("videoKey", out var el))
            {
                string v = el.GetString()?.Trim();
                return string.IsNullOrWhiteSpace(v) ? null : v;
            }
        }
        catch { }
        return null;
    }

    // ========== Taxonomy: /common/list-genre (plain array) + /common/country-list ==========
    public static List<string> ParsePlainArray(string json)
    {
        var res = new List<string>();
        if (string.IsNullOrWhiteSpace(json)) return res;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var d)) return res;
            if (d.ValueKind != JsonValueKind.Array) return res;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in d.EnumerateArray())
            {
                string s = x.ValueKind == JsonValueKind.String ? Clean(x.GetString() ?? "") : "";
                if (string.IsNullOrEmpty(s) || s.Length > 60 || !seen.Add(s)) continue;
                res.Add(s);
            }
        }
        catch { }
        return res;
    }

    // ========== Menu (chuan 2 tang, §9a) ==========
    // Site khong co sort (thu tu nam trong category) -> khong hien dong 2.
    // Dong 1 (Tim kiem) — site khong co sort nen khong co dong 2.
    public static List<MenuItem> MenuHead(string host, string search)
    {
        host = host.TrimEnd('/');
        string root = host + "/manko";
        return new List<MenuItem>(1)
        {
            new MenuItem(){ title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };
    }

    public static readonly (string slug, string label)[] Lists =
    {
        ("new", "Mới nhất"),
        ("", "Phổ biến"),
        ("top_rated", "Top đánh giá"),
        ("subtitle", "Vietsub"),
        ("random", "Ngẫu nhiên"),
        ("censored", "Có che"),
        ("uncensored", "Không che")
    };

    public static string ListLabel(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return "Tất cả";
        c = c.Trim().ToLowerInvariant();
        foreach (var x in Lists)
        {
            if (x.slug == c)
                return x.label;
        }
        return "Tất cả";
    }

    public static string CatLabel(string c, List<string> list, string prefix)
    {
        if (string.IsNullOrWhiteSpace(c) || list == null || list.Count == 0)
            return "Tất cả";
        c = c.Trim().Trim('/');
        if (c.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
            c = c.Substring(prefix.Length + 1);
        foreach (var x in list)
        {
            if (string.Equals(x, c, StringComparison.OrdinalIgnoreCase))
                return x;
        }
        return "Tất cả";
    }

    public static List<MenuItem> Menu(string host, List<string> genres, List<string> countries, string c = null)
    {
        host = host.TrimEnd('/');
        string url(string c) => host + "/manko?c=" + HttpUtility.UrlEncode(c);

        string raw = string.IsNullOrWhiteSpace(c) ? null : c.Trim().Trim('/');
        bool isList = raw != null && Lists.Any(x => x.slug == raw.ToLowerInvariant());
        string listLabel = isList ? ListLabel(raw) : "Tất cả";
        string genreLabel = raw != null && raw.StartsWith("genre/", StringComparison.OrdinalIgnoreCase)
            ? CatLabel(raw, genres, "genre") : "Tất cả";
        string countryLabel = raw != null && raw.StartsWith("country/", StringComparison.OrdinalIgnoreCase)
            ? CatLabel(raw, countries, "country") : "Tất cả";

        var root = new List<MenuItem>(4)
        {
            new MenuItem(){ title = "Danh sách: " + listLabel, playlist_url = "submenu", submenu = new List<MenuItem>(){
                new("Mới nhất", url("new")),
                new("Phổ biến", host + "/manko"),
                new("Top đánh giá", url("top_rated")),
                new("Vietsub", url("subtitle")),
                new("Ngẫu nhiên", url("random")),
                new("Có che", url("censored")),
                new("Không che", url("uncensored")),
            }},
        };
        if (genres != null && genres.Count > 0)
        {
            var sub = genres.Select(g => new MenuItem(g, url("genre/" + g))).ToList();
            root.Add(new MenuItem() { title = "Thể loại: " + genreLabel, playlist_url = "submenu", submenu = sub });
        }
        if (countries != null && countries.Count > 0)
        {
            var all = countries.Select(n => (name: n, path: "country/" + n)).ToList();
            if (all.Count > 300)
                root.AddRange(DirBuckets(host, "Hãng phim: " + countryLabel, all));
            else
                root.Add(new MenuItem()
                {
                    title = "Hãng phim: " + countryLabel,
                    playlist_url = "submenu",
                    submenu = all.Select(x => new MenuItem(x.name, url(x.path))).ToList()
                });
        }
        return root;
    }

    public const int MaxPerBucket = 300;
    public static List<MenuItem> DirBuckets(
        string host, string title,
        IReadOnlyList<(string name, string path)> all, int maxPer = MaxPerBucket)
    {
        host = host.TrimEnd('/');
        var res = new List<MenuItem>();
        if (all == null || all.Count == 0)
            return res;

        var groups = new Dictionary<char, List<(string name, string path)>>();
        foreach (var it in all)
        {
            if (string.IsNullOrWhiteSpace(it.name))
                continue;
            char c = char.ToUpperInvariant(it.name.Trim()[0]);
            if (c < 'A' || c > 'Z')
                c = '#';
            if (!groups.TryGetValue(c, out var lst))
            {
                lst = new List<(string, string)>();
                groups[c] = lst;
            }
            lst.Add(it);
        }

        var keys = groups.Keys.OrderBy(CharRank).ToList();

        var flat = new List<(char key, string name, string path)>(all.Count);
        foreach (var k in keys)
            foreach (var it in groups[k])
                flat.Add((k, it.name, it.path));

        var from = new List<char>();
        var to = new List<char>();
        var subs = new List<List<MenuItem>>();
        for (int i = 0; i < flat.Count; i += maxPer)
        {
            int n = Math.Min(maxPer, flat.Count - i);
            from.Add(flat[i].key);
            to.Add(flat[i + n - 1].key);
            subs.Add(flat.Skip(i).Take(n).Select(x =>
                new MenuItem(
                    x.name, host + "/manko?c=" + HttpUtility.UrlEncode(x.path))).ToList());
        }

        for (int k = 0; k < from.Count; k++)
        {
            string name = title + " " + from[k]
                + (to[k] == from[k] ? "" : "–" + to[k]);
            if (to[k] == from[k])
            {
                int parts = from.Count(c => c == from[k]);
                if (parts > 1)
                {
                    int nth = 1;
                    for (int q = 0; q < k; q++)
                        if (from[q] == from[k])
                            nth++;
                    name += $" ({nth}/{parts})";
                }
            }
            res.Add(new MenuItem(name, "submenu")
            { submenu = subs[k] });
        }

        return res;
    }

    static int CharRank(char c)
    {
        if (c == '#') return -1;
        if (c >= '0' && c <= '9') return c;
        return 1000 + c;
    }

    // ========== Fetch helpers: direct-first + retry ==========
    public static async Task<string> GetHtmlAsync(string url, string referer, int timeoutSeconds = 25, System.Net.WebProxy proxy = null, int httpversion = 1, string ua = null)
    {
        var headers = HeadersModel.Init(
            ("User-Agent", string.IsNullOrEmpty(ua) ? ChromeUA : ua),
            ("Referer", referer ?? SiteHost + "/"),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"));
        string html = null;
        try { html = await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, httpversion: httpversion); } catch { }
        if (!string.IsNullOrEmpty(html) && html.Length > 200) return html;
        try { html = await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, proxy: proxy, httpversion: httpversion); } catch { return null; }
        if (string.IsNullOrEmpty(html)) return null;
        return html;
    }

    // ---- Host API: site tự khai host đang chạy trong `window.ip2` ở /home (họ đổi tên miền là đổi ở đây) ----
    public static readonly string[] ApiHosts = { "healertanker.com", "alpharomeo.shop", "robustx.shop" };
    // id rác: server KHÔNG trả lời (treo tới hết timeout, đo 40 s vẫn 0 byte) -> 1 host, 1 lần rồi nhớ 10'.
    // Http.Get tự kẹp timeout tối thiểu 8 s.
    public const int DetailTimeout = 8;
    static readonly TimeSpan Ip2Ttl = TimeSpan.FromMinutes(30);
    static readonly TimeSpan NegTtl = TimeSpan.FromMinutes(10);
    static readonly TimeSpan FastFail = TimeSpan.FromSeconds(2);
    static string _ip2;
    static DateTime _ip2At = DateTime.MinValue;
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _apiFail = new();
    static readonly Regex ObjectId = new(@"^[0-9a-f]{24}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    static string HostOf(string url)
    {
        int i = (url ?? "").IndexOf("://", StringComparison.Ordinal);
        return i < 0 ? (url ?? "").Trim('/') : url.Substring(i + 3).Trim('/');
    }

    // Đổi host trong URL API, giữ nguyên path + query. Host lạ -> trả y nguyên.
    public static string WithApiHost(string url, string host)
    {
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(host)) return url;
        int i = url.IndexOf("://", StringComparison.Ordinal);
        if (i < 0) return url;
        bool known = false;
        foreach (var h in ApiHosts) if (url.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0) { known = true; break; }
        if (!known) return url;
        int j = url.IndexOf('/', i + 3);
        return url.Substring(0, i + 3) + host + (j < 0 ? "" : url.Substring(j));
    }

    // ip2 = host API thật của site. Cache 30', chỉ gọi /home 1 lần.
    public static async Task<string> ResolveApiHostAsync(int httpversion = 1)
    {
        if (_ip2 != null && DateTime.UtcNow - _ip2At < Ip2Ttl) return _ip2;
        _ip2At = DateTime.UtcNow;
        try
        {
            var headers = HeadersModel.Init(("User-Agent", ChromeUA), ("Referer", SiteHost + "/home"));
            string html = await Http.Get(SiteHost + "/", timeoutSeconds: DetailTimeout, headers: headers, httpversion: httpversion);
            var m = Regex.Match(html ?? "", @"ip2\s*=\s*['""]([A-Za-z0-9.\-]+)['""]");
            if (m.Success)
            {
                string v = m.Groups[1].Value.Trim().Trim('/');
                if (v != _ip2) Console.WriteLine($"Manko: ip2 -> {v}");
                _ip2 = v;
            }
        }
        catch { }
        return _ip2;
    }

    // Thứ tự thử: host site tự khai -> host dự phòng -> host mặc định trong code.
    static List<string> ApiChain(string primary)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in new[] { primary, HostOf(ApiFallback), HostOf(ApiHost) })
            if (!string.IsNullOrEmpty(h) && seen.Add(h)) list.Add(h);
        return list;
    }

    static async Task<string> ApiGet(string url, int timeoutSeconds, IReadOnlyList<HeadersModel> headers, int httpversion, System.Net.WebProxy proxy)
    {
        try { return await Http.Get(url, timeoutSeconds: timeoutSeconds, headers: headers, proxy: proxy, httpversion: httpversion); }
        catch { return null; }
    }

    // null + elapsed >= FastFail = host sống nhưng treo (id rác) -> đổi host/proxy chỉ tốn thêm timeout.
    static async Task<(string body, bool slowFail)> ApiTimed(string url, int timeoutSeconds, IReadOnlyList<HeadersModel> headers, int httpversion, System.Net.WebProxy proxy)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string body = await ApiGet(url, timeoutSeconds, headers, httpversion, proxy);
        sw.Stop();
        return (body, string.IsNullOrEmpty(body) && sw.Elapsed >= FastFail);
    }

    public static async Task<string> GetApiAsync(string url, System.Net.WebProxy proxy = null, int httpversion = 1, int timeoutSeconds = 15, string ua = null)
    {
        var headers = HeadersModel.Init(
            ("User-Agent", string.IsNullOrEmpty(ua) ? ChromeUA : ua),
            ("Referer", SiteHost + "/home"),
            ("Accept", "application/json"));

        bool detail = url != null && (url.Contains("/swx/movie/detail/") || url.Contains("/swx/movie/actors/"));
        var hosts = ApiChain(await ResolveApiHostAsync(httpversion) ?? HostOf(ApiHost));

        // detail/actors: id rác = server treo im (không phải lỗi mạng). 1 lượt, nhớ 10' để lần sau fail ngay.
        if (detail)
        {
            if (_apiFail.TryGetValue(url, out var at) && DateTime.UtcNow - at < NegTtl) return null;

            // id không đúng dạng ObjectId: gần chắc là rác -> không proxy, không đổi host.
            string id = url.Substring(url.LastIndexOf('/') + 1).Split('?')[0];
            if (!ObjectId.IsMatch(id))
            {
                string junk = await ApiGet(WithApiHost(url, hosts[0]), DetailTimeout, headers, httpversion, null);
                if (!string.IsNullOrEmpty(junk)) { _apiFail.TryRemove(url, out _); return junk; }
                _apiFail[url] = DateTime.UtcNow;
                return null;
            }

            var (body, slow) = await ApiTimed(WithApiHost(url, hosts[0]), DetailTimeout, headers, httpversion, null);
            if (!string.IsNullOrEmpty(body)) { _apiFail.TryRemove(url, out _); return body; }
            if (!slow)
            {
                (body, slow) = await ApiTimed(WithApiHost(url, hosts[0]), DetailTimeout, headers, httpversion, proxy);
                if (!string.IsNullOrEmpty(body)) { _apiFail.TryRemove(url, out _); return body; }
            }
            if (slow) { _apiFail[url] = DateTime.UtcNow; return null; }   // host treo -> host khác cũng treo

            for (int i = 1; i < hosts.Count; i++)                          // host chết (fail nhanh) -> thử host kế
            {
                (body, slow) = await ApiTimed(WithApiHost(url, hosts[i]), DetailTimeout, headers, httpversion, null);
                if (!string.IsNullOrEmpty(body)) { _apiFail.TryRemove(url, out _); return body; }
                if (slow) break;
            }
            _apiFail[url] = DateTime.UtcNow;
            return null;
        }

        for (int i = 0; i < hosts.Count; i++)
        {
            string u = WithApiHost(url, hosts[i]);
            int t = i == 0 ? timeoutSeconds : Math.Min(8, timeoutSeconds);
            var (body, slow) = await ApiTimed(u, t, headers, httpversion, null);
            if (!string.IsNullOrEmpty(body)) return body;
            var (viaProxy, slow2) = await ApiTimed(u, t, headers, httpversion, proxy);
            if (!string.IsNullOrEmpty(viaProxy)) return viaProxy;
            if (slow || slow2) break;                                      // host treo -> đổi host vô ích
        }
        return null;
    }
}
