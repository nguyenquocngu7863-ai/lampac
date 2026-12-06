using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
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
    public static string ListUrl(string c, int pg)
    {
        string u = $"{ApiHost}/v2/web/live-cams/web-rtc/girls?per_page=24&page={pg}";

        if (!string.IsNullOrWhiteSpace(c))
        {
            string p = c.Trim().Trim('/');
            if (p.StartsWith("cat/", StringComparison.OrdinalIgnoreCase))
                u += "&category%5B%5D=" + HttpUtility.UrlEncode(p.Substring(4));
            else if (p.StartsWith("tag/", StringComparison.OrdinalIgnoreCase))
                u += "&tag%5B%5D=" + HttpUtility.UrlEncode(p.Substring(4));
        }

        return u;
    }

    // ================= Playlist =================
    public static List<PlaylistItem> Playlist(string route, string json)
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

                int viewers = it.TryGetProperty("viewers", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
                string country = Str(it, "country");
                int age = it.TryGetProperty("age", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetInt32() : 0;

                string pageUrl = string.IsNullOrEmpty(slug) ? SiteHost : $"{SiteHost}/{slug}";

                string name = title;
                if (age > 0)
                    name += $" · {age}";
                if (!string.IsNullOrEmpty(country))
                    name += $" · {country}";
                if (viewers > 0)
                    name += $" · {viewers} 👁";

                list.Add(new PlaylistItem()
                {
                    video = route + "?uri=" + HttpUtility.UrlEncode(
                        string.IsNullOrEmpty(stream) ? "icf:" + nick : stream),
                    name = name,
                    picture = poster,
                    json = true,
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

    // ================= Menu (danh muc tu filters) =================
    public static List<(string slug, string name)> Categories(string json)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(json))
            return res;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var f = doc.RootElement.GetProperty("data").GetProperty("filters").GetProperty("category").GetProperty("girls");
            foreach (var x in f.EnumerateArray())
            {
                string s = x.GetString();
                if (!string.IsNullOrEmpty(s))
                    res.Add((s, s.Replace('-', ' ').Replace('_', ' ')));
            }
        }
        catch { }

        return res;
    }

    public static List<MenuItem> Menu(string host, List<(string slug, string name)> cats)
    {
        host = host.TrimEnd('/');
        string root = host + "/sinparty";

        var menu = new List<MenuItem>()
        {
            new MenuItem() { title = "Đang live", playlist_url = root }
        };

        var sub = new List<MenuItem>();
        foreach (var c in cats ?? new List<(string, string)>())
            sub.Add(new MenuItem(c.name, root + "?c=" + HttpUtility.UrlEncode("cat/" + c.slug)));

        if (sub.Count > 0)
            menu.Add(new MenuItem() { title = "Danh mục", playlist_url = "submenu", submenu = sub });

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
