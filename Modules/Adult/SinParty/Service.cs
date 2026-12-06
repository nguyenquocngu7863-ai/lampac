using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace SinParty;

/// <summary>
/// sinparty.com — cam site, API JSON:
///   list   : /v2/web/live-cams/web-rtc/girls?per_page=24&page=N[&category[]=x]
///   filters: /v2/web/live-cams/list/filters      (category.girls = danh mục)
///   detail : /v2/web/live-cams/web-rtc/bl/<slug>  (cho popup: tag)
///   stream : item.playback_url = master HLS trên edge-cdn2.streamparty.online
///
/// BAY: API tra 2 schema ngau nhien (AB): "default" co playback_url/slug (dung duoc),
/// "ctr_fixed_v1" chi co Nickname, khong co stream -> phai goi lai toi khi gap schema default.
/// </summary>
public static class SpTo
{
    public static string SiteHost = "https://sinparty.com";
    public static string ApiHost = "https://api.sinparty.com";
    public static string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

    // ================= URL =================
    public static string ListUrl(string c, int pg, int perPage = 24, string search = null)
    {
        string u = $"{ApiHost}/v2/web/live-cams/web-rtc/girls?per_page={perPage}&page={pg}";

        if (!string.IsNullOrWhiteSpace(search))
            u += "&sq=" + HttpUtility.UrlEncode(search.Trim());

        foreach (var (key, value) in ParseFilters(c))
            u += "&" + HttpUtility.UrlEncode(key) + "%5B%5D=" + HttpUtility.UrlEncode(value);

        return u;
    }

    /// c = "f/<key>=<value>|<key>=<value>|..."  (nhieu filter cong don, AND)
    /// tuong thich cu: "cat/<slug>" = category, "f/<key>/<value>" = 1 filter.
    public static List<(string key, string value)> ParseFilters(string c)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(c))
            return res;

        foreach (string part in c.Trim().Trim('/').Split('|'))
        {
            string p = part.Trim();
            if (p.Length == 0)
                continue;

            if (p.StartsWith("cat/", StringComparison.OrdinalIgnoreCase))
            {
                res.Add(("category", p.Substring(4)));
                continue;
            }

            if (!p.StartsWith("f/", StringComparison.OrdinalIgnoreCase))
                continue;

            string rest = p.Substring(2);

            int eq = rest.IndexOf('=');
            if (eq > 0)
            {
                res.Add((rest.Substring(0, eq), rest.Substring(eq + 1)));
                continue;
            }

            int sl = rest.IndexOf('/');
            if (sl > 0)
                res.Add((rest.Substring(0, sl), rest.Substring(sl + 1)));
        }

        return res;
    }

    public static string EncodeFilters(List<(string key, string value)> filters)
    {
        if (filters == null || filters.Count == 0)
            return "";

        return string.Join("|", filters.Select(x => "f/" + x.key + "=" + x.value));
    }
    // ================= Playlist =================
    public static List<PlaylistItem> Playlist(string route, string json, Dictionary<string, int> extraViewers = null)
    {
        var list = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(json))
            return list;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var data))
                return list;
            if (!data.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                return list;

            foreach (var it in items.EnumerateArray())
            {
                string stream = Str(it, "playback_url");
                string nick = Str(it, "Nickname");

                // Schema "default": co playback_url. Schema ctr_fixed_v1: chi co Nickname
                // -> lay HLS qua manifest-server/live/s:<Nickname>.json (xem IcfVariants).
                if (string.IsNullOrEmpty(stream) && string.IsNullOrEmpty(nick))
                    continue;

                string slug = Str(it, "slug") ?? nick;
                string title = Str(it, "title") ?? nick;
                if (!string.IsNullOrEmpty(title))
                    title = title.Replace('_', ' ').Trim();

                string poster = Str(it, "thumbnail_url");
                if (string.IsNullOrEmpty(poster))
                    poster = Str(it, "poster_set_template")?.Replace("{size}", "480");
                if (string.IsNullOrEmpty(poster))
                    poster = Str(it, "Snapshot") ?? Str(it, "Thumbnail");

                // Schema ctr_fixed_v1 khong co "viewers" -> lay viewCount tu manifest ICF
                // (Controller nap san vao extraViewers, key = Nickname).
                int viewers = Int(it, "viewers", "Viewers");
                if (viewers <= 0 && extraViewers != null && !string.IsNullOrEmpty(nick) &&
                    extraViewers.TryGetValue(nick, out int vc))
                    viewers = vc;
                string country = Str(it, "country") ?? Str(it, "Country");
                int age = Int(it, "age", "Age");

                string pageUrl = string.IsNullOrEmpty(slug) ? SiteHost : $"{SiteHost}/{slug}";

                string name = title;
                if (age > 0)
                    name += $" · {age}";
                if (!string.IsNullOrEmpty(country))
                    name += $" · {country}";
                if (viewers > 0)
                    name += $" · {viewers} 👤";

                list.Add(new PlaylistItem()
                {
                    video = route + "?uri=" + HttpUtility.UrlEncode(
                        string.IsNullOrEmpty(stream) ? "icf:" + nick : stream),
                    name = name,
                    picture = poster,
                    time = "LIVE",
                    json = true,
                    model = new ModelItem(title, pageUrl),
                    bookmark = new Bookmark() { site = "sinparty", href = pageUrl, image = poster }
                });
            }
        }
        catch { }

        return list;
    }

    public static int Pages(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var d) &&
                d.TryGetProperty("total", out var t) && t.ValueKind == JsonValueKind.Number)
                return (t.GetInt32() + 23) / 24;
        }
        catch { }
        return 0;
    }

    // Schema "default" moi co playback_url; ctr_fixed_v1 khong co.
    public static bool HasStream(string json)
    {
        if (string.IsNullOrEmpty(json))
            return false;

        int i = json.IndexOf("\"playback_url\"", StringComparison.Ordinal);
        return i > 0;
    }

    // ================= Menu: TOAN BO filters cua site =================
    // Khong bo muc nao: cam site co the rong luc nay nhung co model luc khac
    // (user chot 2026-12-06: lay het, khong loc).
    static readonly Dictionary<string, string> FilterTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["category"] = "Danh mục",
        ["tag"] = "Thẻ",
        ["fetishes"] = "Fetish",
        ["age"] = "Tuổi",
        ["build"] = "Dáng người",
        ["haircolor"] = "Màu tóc",
        ["eyecolor"] = "Màu mắt",
        ["ethnicity"] = "Dân tộc",
        ["region"] = "Khu vực",
        ["language"] = "Ngôn ngữ",
        ["theme"] = "Theme",
        ["zodiac"] = "Cung hoàng đạo",
        ["feature"] = "Đặc điểm",
        ["bodymods"] = "Body mods",
        ["livestate"] = "Trạng thái",
        ["cupsize"] = "Cỡ ngực",
        ["cocksize"] = "Cỡ dương vật",
        ["pubichair"] = "Lông",
        ["bodyhair"] = "Lông cơ thể",
        ["sexpref"] = "Sở thích",
        ["circumcised"] = "Cắt bao quy đầu"
    };

    public static List<(string key, string title, List<(string value, string label)> items)> Filters(string json)
    {
        var res = new List<(string key, string title, List<(string value, string label)> items)>();
        if (string.IsNullOrEmpty(json))
            return res;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var d) ||
                !d.TryGetProperty("filters", out var f) || f.ValueKind != JsonValueKind.Object)
                return res;

            foreach (var prop in f.EnumerateObject())
            {
                var vals = new List<(string, string)>();

                if (prop.Value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var v in prop.Value.EnumerateArray())
                        if (v.ValueKind == JsonValueKind.String)
                            vals.Add((v.GetString(), Prettify(v.GetString())));
                }
                else if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    // build/haircolor co dang { girls:[], guys:[], trans:[] }
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var g in prop.Value.EnumerateObject())
                    {
                        if (g.Value.ValueKind != JsonValueKind.Array)
                            continue;
                        foreach (var v in g.Value.EnumerateArray())
                        {
                            if (v.ValueKind != JsonValueKind.String)
                                continue;
                            string sv = v.GetString();
                            if (seen.Add(sv))
                                vals.Add((sv, Prettify(sv)));
                        }
                    }
                }

                if (vals.Count == 0)
                    continue;

                res.Add((prop.Name, FilterTitles.TryGetValue(prop.Name, out var t) ? t : prop.Name, vals));
            }
        }
        catch { }

        res.Sort((a, b) =>
        {
            if (a.key == "category") return -1;
            if (b.key == "category") return 1;
            return string.Compare(a.title, b.title, StringComparison.Ordinal);
        });

        return res;
    }

    static string Prettify(string s)
    {
        if (string.IsNullOrEmpty(s))
            return s;
        string t = Regex.IsMatch(s, @"^\d+-\d+$")
            ? s
            : s.Replace('_', ' ').Replace('-', ' ').Trim();
        return t.Length > 0 ? char.ToUpperInvariant(t[0]) + t.Substring(1) : t;
    }

    public static List<MenuItem> Menu(string host,
        List<(string key, string title, List<(string value, string label)> items)> groups,
        List<(string key, string value)> current, string search)
    {
        host = host.TrimEnd('/');
        string root = host + "/sinparty";

        current = current ?? new List<(string, string)>();
        var cur = new HashSet<string>(current.Select(x => x.key + "=" + x.value), StringComparer.OrdinalIgnoreCase);

        string qs(string extraC)
        {
            string q = extraC.Length == 0 ? "" : "?c=" + HttpUtility.UrlEncode(extraC);
            if (!string.IsNullOrWhiteSpace(search))
                q += (q.Length == 0 ? "?" : "&") + "search=" + HttpUtility.UrlEncode(search);
            return root + q;
        }

        // SISI 9c: root chi search_on hoac muc co submenu.
        var menu = new List<MenuItem>()
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (current.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = $"Bỏ lọc ({current.Count})",
                playlist_url = "submenu",
                submenu = new List<MenuItem>() { new MenuItem("Xoá tất cả lọc", qs("")) }
            });
        }

        foreach (var g in groups ?? new List<(string key, string title, List<(string value, string label)> items)>())
        {
            var sub = new List<MenuItem>();

            if (g.key == "category" && current.Count == 0)
                sub.Add(new MenuItem("Đang live", qs("")));

            foreach (var (value, label) in g.items)
            {
                bool on = cur.Contains(g.key + "=" + value);

                var next = new List<(string key, string value)>(current);
                if (on)
                    next.RemoveAll(x => x.key == g.key && x.value == value);
                else
                    next.Add((g.key, value));

                sub.Add(new MenuItem((on ? "✓ " : "") + label, qs(EncodeFilters(next))));
            }

            if (sub.Count > 0)
                menu.Add(new MenuItem() { title = g.title, playlist_url = "submenu", submenu = sub });
        }

        return menu;
    }

    // ================= Stream =================
    // master m3u8 -> { "720p": absolute variant url }
    public static Dictionary<string, string> Variants(string master, string baseUrl)
    {
        var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(master))
            return res;

        string pending = null;
        foreach (string raw in master.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase))
            {
                var m = Regex.Match(line, @"RESOLUTION=(\d+)x(\d+)");
                pending = m.Success ? m.Groups[2].Value + "p" : "auto";
                continue;
            }

            if (line.StartsWith("#") || string.IsNullOrEmpty(pending))
                continue;

            string abs = line.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? line
                : new Uri(new Uri(baseUrl), line).ToString();

            string label = pending;
            int n = 2;
            while (res.ContainsKey(label))
                label = pending + "_" + (n++);

            res[label] = abs;
            pending = null;
        }

        return res;
    }

    // ================= Popup =================
    public static List<(string kind, string slug, string name)> Chips(string detailJson)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(detailJson))
            return res;

        try
        {
            using var doc = JsonDocument.Parse(detailJson);
            var tags = doc.RootElement.GetProperty("data").GetProperty("Results").GetProperty("Tags").GetProperty("Counts");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var t in tags.EnumerateArray())
            {
                string name = t.TryGetProperty("tagname", out var tn) ? tn.GetString() : null;
                if (string.IsNullOrEmpty(name))
                    continue;

                string slug = Regex.Replace(name.ToLowerInvariant().Trim(), @"[^a-z0-9]+", "-").Trim('-');
                if (slug.Length == 0 || !seen.Add(slug))
                    continue;

                res.Add(("tag", slug, name));
            }
        }
        catch { }

        return res;
    }


    // ================= ICF (schema cu) =================
    // https://manifest-server.naiadsystems.com/live/s:<Nickname>.json
    //   -> formats["mp4-hls"].encodings[] : { videoHeight, location }
    public const string IcfManifest = "https://manifest-server.naiadsystems.com/live/s:";

    // manifest ICF co "viewCount" = so nguoi dang xem (ca 2 schema deu co the lay).
    public static int ManifestViewers(string json)
    {
        if (string.IsNullOrEmpty(json))
            return 0;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("viewCount", out var v) && v.ValueKind == JsonValueKind.Number &&
                v.TryGetInt32(out int n))
                return n;
        }
        catch { }

        return 0;
    }

    public static Dictionary<string, string> IcfVariants(string json, string nick)
    {
        var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(json))
            return res;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("formats", out var formats))
                return res;
            if (!formats.TryGetProperty("mp4-hls", out var hls) ||
                !hls.TryGetProperty("encodings", out var encs) || encs.ValueKind != JsonValueKind.Array)
                return res;

            foreach (var e in encs.EnumerateArray())
            {
                if (!e.TryGetProperty("location", out var loc) || loc.ValueKind != JsonValueKind.String)
                    continue;

                string url = loc.GetString();
                if (string.IsNullOrEmpty(url))
                    continue;

                int h = e.TryGetProperty("videoHeight", out var vh) && vh.ValueKind == JsonValueKind.Number
                    ? vh.GetInt32() : 0;

                string label = h > 0 ? h + "p" : "auto";
                res.TryAdd(label, url);
            }
        }
        catch { }

        return res;
    }


    static string Norm(string s)
    {
        if (string.IsNullOrEmpty(s))
            return "";
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char ch in s.ToLowerInvariant())
            if (char.IsLetterOrDigit(ch))
                sb.Append(ch);
        return sb.ToString();
    }

    static int Int(JsonElement e, params string[] names)
    {
        foreach (string n in names)
        {
            if (e.TryGetProperty(n, out var v))
            {
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i))
                    return i;
                if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out int j))
                    return j;
            }
        }
        return 0;
    }

    static string Str(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String)
            return null;
        return v.GetString();
    }

    public static bool IsOffline(string json)
    {
        if (string.IsNullOrEmpty(json) || json.Length < 50)
            return true;
        if (json.Contains("\"status\":\"Error\"") || json.Contains("Unauthorized"))
            return true;
        return false;
    }
}
