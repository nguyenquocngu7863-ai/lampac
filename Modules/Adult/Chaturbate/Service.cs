using Microsoft.Extensions.Caching.Memory;
using Shared;
using Shared.Models.SISI.Base;
using Shared.Services.Hybrid;
using Shared.Services.Pools;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Chaturbate;

public static class ChaturbateTo
{
    static readonly Regex SafeTag = new("^[a-z0-9_-]+$", RegexOptions.Compiled);
    static readonly Regex SafeRegion = new("^(NA|SA|AS|ER|O)$", RegexOptions.Compiled);

    // Ma vung cua API room-list (do 2026-12-03 tu window config: NA,SA,AS,ER,O).
    public static readonly (string slug, string label)[] Regions =
    {
        ("NA", "Bắc Mỹ"),
        ("SA", "Nam Mỹ"),
        ("AS", "Châu Á"),
        ("ER", "Âu/Nga"),
        ("O", "Khác")
    };

    // genders: rong = tat ca (do 2026-12-03: bo param = 8060 phong).
    static readonly (string slug, string label)[] Genders =
    {
        ("", "Tất cả"),
        ("f", "Nữ"),
        ("c", "Cặp đôi"),
        ("m", "Nam"),
        ("t", "Chuyển giới")
    };

    // Chi giu tag da do co ket qua (2026-12-03). Tag chet: korean, interactive,
    // outdoor, shaven, muscular, gangbang -> khong dua vao menu.
    static readonly (string title, (string slug, string label)[] items)[] TagGroups =
    {
        ("Dân tộc", new[]
        {
            ("asian", "Châu Á"),
            ("latina", "Latinh"),
            ("ebony", "Da đen"),
            ("indian", "Ấn Độ"),
            ("arab", "Ả Rập"),
            ("russian", "Nga"),
            ("white", "Da trắng"),
            ("japanese", "Nhật Bản")
        }),
        ("Tóc", new[]
        {
            ("blonde", "Tóc vàng"),
            ("brunette", "Tóc nâu"),
            ("redhead", "Tóc đỏ"),
            ("hairy", "Có lông")
        }),
        ("Dáng", new[]
        {
            ("petite", "Nhỏ nhắn"),
            ("curvy", "Đầy đặn"),
            ("slim", "Mảnh mai"),
            ("bigass", "Mông lớn"),
            ("bigtits", "Ngực lớn"),
            ("athletic", "Thể thao")
        }),
        ("Độ tuổi", new[]
        {
            ("teen", "18–21"),
            ("milf", "MILF"),
            ("mature", "Trưởng thành")
        }),
        ("Hành động", new[]
        {
            ("anal", "Anal"),
            ("squirt", "Squirt"),
            ("masturbation", "Tự sướng"),
            ("lesbian", "Lesbian"),
            ("cum", "Cum"),
            ("bdsm", "BDSM"),
            ("roleplay", "Nhập vai"),
            ("cosplay", "Cosplay")
        }),
        ("Tính năng", new[]
        {
            ("new", "Mới lên sóng"),
            ("lovense", "Lovense"),
            ("toys", "Đồ chơi"),
            ("tattoo", "Xăm"),
            ("feet", "Chân"),
            ("smoking", "Hút thuốc"),
            ("gaming", "Gaming")
        })
    };

    public static bool IsRegion(string r)
        => !string.IsNullOrWhiteSpace(r) && SafeRegion.IsMatch(r);

    public static string ClampGender(string sort)
        => Genders.Any(x => string.Equals(x.slug ?? "", sort ?? "", StringComparison.OrdinalIgnoreCase))
            ? (string.IsNullOrEmpty(sort) ? null : sort)
            : null;

    static bool KnownTag(string slug)
        => TagGroups.Any(g => g.items.Any(x => string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase)));

    // c co the chua nhieu tag ngan cach dau phay (API AND, do 2026-12-03).
    public static string ClampTags(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        var tags = tag.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                      .Where(x => SafeTag.IsMatch(x) && KnownTag(x))
                      .Distinct(StringComparer.OrdinalIgnoreCase)
                      .Take(5);

        string value = string.Join(",", tags);
        return value.Length == 0 ? null : value;
    }


    // Hashtag cua phong nam trong og:description ("#lush #milf ...").
    static readonly Regex rxHashtag = new("#([a-z0-9_]{2,30})", RegexOptions.Compiled);

    public static string[] RoomTags(string html)
    {
        if (string.IsNullOrEmpty(html))
            return new string[0];

        var res = new List<string>(5);
        foreach (Match m in rxHashtag.Matches(html))
        {
            string t = m.Groups[1].Value.ToLowerInvariant();
            if (res.Contains(t))
                continue;
            res.Add(t);
            if (res.Count == 8)
                break;
        }
        return res.ToArray();
    }

    // Danh sach phong cung hashtag (khong qua whitelist tag cua menu).
    public static string UriRelated(string host, string[] tags, string sort, string region, int pg)
    {
        var url = StringBuilderPool.ThreadInstance;
        url.Append(host);
        url.Append("/api/ts/roomlist/room-list/?enable_recommendations=false&limit=90");

        if (!string.IsNullOrWhiteSpace(sort))
        {
            url.Append("&genders=");
            url.Append(sort);
        }

        if (IsRegion(region))
        {
            url.Append("&regions=");
            url.Append(region);
        }

        // lap param => OR (do: AND 1 phong, OR 120 phong)
        foreach (string t in tags)
        {
            url.Append("&hashtags=");
            url.Append(t);
        }

        if (pg > 1)
        {
            url.Append("&offset=");
            url.Append((pg - 1) * 90);
        }

        return url.ToString();
    }

    #region Uri
    public static string Uri(string host, string sort, string tag, string region, int pg)
    {
        var url = StringBuilderPool.ThreadInstance;

        url.Append(host);
        url.Append("/api/ts/roomlist/room-list/?enable_recommendations=false&limit=90");

        if (!string.IsNullOrWhiteSpace(sort))
        {
            url.Append("&genders=");
            url.Append(sort);
        }

        if (IsRegion(region))
        {
            url.Append("&regions=");
            url.Append(region);
        }

        string tags = ClampTags(tag);
        if (tags != null)
        {
            url.Append("&hashtags=");
            url.Append(tags);
        }

        if (pg > 1)
        {
            url.Append("&offset=");
            url.Append((pg - 1) * 90);
        }

        return url.ToString();
    }
    #endregion

    // username -> hashtags (lay tu room-list JSON, dung cho popup "phong cung the")
    static readonly Dictionary<string, string[]> TagCache = new(StringComparer.OrdinalIgnoreCase);
    static readonly object TagLock = new();

    public static string[] CachedTags(string username)
    {
        lock (TagLock)
            return TagCache.TryGetValue(username, out var v) ? v : null;
    }

    static void SaveTags(string username, string[] tags)
    {
        if (string.IsNullOrWhiteSpace(username) || tags == null || tags.Length == 0)
            return;

        lock (TagLock)
        {
            if (TagCache.Count > 4000)
                TagCache.Clear();
            TagCache[username] = tags;
        }
    }

    #region Playlist
    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, out int total, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        total = 0;
        if (html.IsEmpty)
            return null;

        // API room-list tra JSON {rooms:[{username,current_show,img,...}]}.
        // Trang HTML gio chi la age-wall (khong con display_age) -> parse JSON truoc.
        var fromJson = PlaylistJson(route, html, out total, onplaylist);
        if (fromJson != null && fromJson.Count > 0)
            return fromJson;

        var rx = Rx.Split("display_age", html, 1);
        if (rx.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(rx.Count);

        foreach (var row in rx.Rows())
        {
            if (!row.Contains("\"current_show\":\"public\""))
                continue;

            string baba = row.Match("\"username\":\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(baba))
                continue;

            string img = row.Match("\"img\":\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                continue;

            var pl = new PlaylistItem()
            {
                name = baba.Trim(),
                video = $"{route}?uri={baba}&baba={baba}",
                picture = img.Replace("\\", ""),
                json = true
            };

            if (onplaylist != null)
                pl = onplaylist.Invoke(pl);

            playlists.Add(pl);
        }

        return playlists;
    }

    static List<PlaylistItem> PlaylistJson(string route, ReadOnlySpan<char> html, out int total, Func<PlaylistItem, PlaylistItem> onplaylist)
    {
        total = 0;
        string json = html.ToString();
        int at = json.IndexOf("\"rooms\"");
        if (at < 0)
            return null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("rooms", out var rooms) ||
                rooms.ValueKind != System.Text.Json.JsonValueKind.Array)
                return null;
            if (doc.RootElement.TryGetProperty("total_count", out var tc) && tc.ValueKind == System.Text.Json.JsonValueKind.Number)
                total = tc.GetInt32();
            var list = new List<PlaylistItem>();
            foreach (var r in rooms.EnumerateArray())
            {
                if (r.ValueKind != System.Text.Json.JsonValueKind.Object)
                    continue;
                string show = r.TryGetProperty("current_show", out var s) && s.ValueKind == System.Text.Json.JsonValueKind.String ? s.GetString() : "";
                if (!string.Equals(show, "public", StringComparison.OrdinalIgnoreCase))
                    continue;
                string baba = r.TryGetProperty("username", out var u) && u.ValueKind == System.Text.Json.JsonValueKind.String ? u.GetString().Trim() : "";
                if (string.IsNullOrWhiteSpace(baba))
                    continue;
                string img = r.TryGetProperty("img", out var im) && im.ValueKind == System.Text.Json.JsonValueKind.String ? im.GetString() : "";
                if (r.TryGetProperty("tags", out var tg) && tg.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    var tl = new List<string>();
                    foreach (var t in tg.EnumerateArray())
                        if (t.ValueKind == System.Text.Json.JsonValueKind.String && !string.IsNullOrWhiteSpace(t.GetString()))
                            tl.Add(t.GetString().Trim().ToLowerInvariant());
                    SaveTags(baba, tl.ToArray());
                }

                var pl = new PlaylistItem()
                {
                    name = baba,
                    video = $"{route}?uri={baba}&baba={baba}",
                    picture = img,
                    json = true
                };
                if (onplaylist != null)
                    pl = onplaylist.Invoke(pl);
                list.Add(pl);
            }
            return list;
        }
        catch { return null; }
    }
    #endregion

    #region Menu
    static string ListUrl(string host, string sort, string tag, string region)
    {
        var url = StringBuilderPool.ThreadInstance;
        url.Append(host);
        url.Append("/chu");

        bool hasQuery = false;
        void append(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            url.Append(hasQuery ? '&' : '?');
            hasQuery = true;
            url.Append(key);
            url.Append('=');
            url.Append(value);
        }

        append("sort", sort);
        append("r", region);
        append("c", ClampTags(tag));
        return url.ToString();
    }

    static string[] SplitTags(string tag)
        => string.IsNullOrWhiteSpace(tag)
            ? Array.Empty<string>()
            : tag.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static bool InGroup((string slug, string label)[] items, string slug)
        => items.Any(x => string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase));

    static string LabelFor((string slug, string label)[] source, string slug, string fallback)
    {
        foreach (var x in source)
            if (string.Equals(x.slug ?? "", slug ?? "", StringComparison.OrdinalIgnoreCase))
                return x.label;
        return fallback;
    }

    // Giu tag cua nhom khac, thay tag cua nhom dang bam (multi-tag AND).
    static string ComposeTag((string slug, string label)[] group, string tag, string pick)
    {
        var keep = SplitTags(tag).Where(s => !InGroup(group, s)).ToList();
        if (!string.IsNullOrWhiteSpace(pick))
            keep.Add(pick);
        return ClampTags(string.Join(",", keep));
    }

    static string TagLabel((string slug, string label)[] group, string tag)
    {
        var labels = SplitTags(tag)
            .Where(s => InGroup(group, s))
            .Select(s => LabelFor(group, s, s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return labels.Count == 0 ? "tất cả" : string.Join(" + ", labels);
    }

    public static List<MenuItem> Menu(string host, string sort, string tag, string region)
    {
        var memoryCache = HybridCache.GetMemory();
        string menuKey = $"Chaturbate_menu_{host}_{sort}_{tag}_{region}";

        if (memoryCache.TryGetValue(menuKey, out List<MenuItem> menu))
            return menu;

        var sortmenu = new List<MenuItem>(Genders.Length);
        foreach (var x in Genders)
            sortmenu.Add(new MenuItem(x.label, ListUrl(host, x.slug, tag, region)));

        var regionmenu = new List<MenuItem>(Regions.Length + 1)
        {
            new("Tất cả", ListUrl(host, sort, tag, null))
        };
        foreach (var x in Regions)
            regionmenu.Add(new MenuItem(x.label, ListUrl(host, sort, tag, x.slug)));

        menu = new List<MenuItem>(2 + TagGroups.Length)
        {
            new MenuItem()
            {
                title = $"Giới tính: {LabelFor(Genders, sort, "Tất cả")}",
                playlist_url = "submenu",
                submenu = sortmenu
            },
            new MenuItem()
            {
                title = $"Vùng: {LabelFor(Regions, region, "Tất cả")}",
                playlist_url = "submenu",
                submenu = regionmenu
            }
        };

        foreach (var group in TagGroups)
        {
            var submenu = new List<MenuItem>(group.items.Length + 1)
            {
                new("Tất cả", ListUrl(host, sort, ComposeTag(group.items, tag, null), region))
            };

            foreach (var x in group.items)
                submenu.Add(new MenuItem(x.label, ListUrl(host, sort, ComposeTag(group.items, tag, x.slug), region)));

            menu.Add(new MenuItem()
            {
                title = group.title + ": " + TagLabel(group.items, tag),
                playlist_url = "submenu",
                submenu = submenu
            });
        }

        if (CoreInit.conf.lowMemoryMode == false)
            memoryCache.Set(menuKey, menu, TimeSpan.FromDays(1));

        return menu;
    }
    #endregion

    #region StreamLinks
    public static string StreamLinksUri(string host, string baba)
    {
        if (string.IsNullOrWhiteSpace(baba))
            return null;

        return $"{host}/{baba}/";
    }

    public static string MasterSource(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        string hls =
            Rx.Match(html, "(https?://[^ ]+/playlist\\.m3u8)") ??
            Rx.Match(html, @"\\u0022hls_source\\u0022: \\u0022([^, ]+)\\u0022,");

        return hls == null ? null : Regex.Unescape(hls).Replace("\\", "");
    }

    public static Dictionary<string, string> StreamLinks(ReadOnlySpan<char> html)
    {
        string master = MasterSource(html);
        if (master == null)
            return null;

        return new Dictionary<string, string>() { ["auto"] = master };
    }

    // Tách master LL-HLS thành từng quality thật (360p/540p/720p/1080p) theo #EXT-X-STREAM-INF.
    // Trả URL tuyệt đối để OnResult → HostStreamProxy bọc từng variant (cùng IP/phiên với master).
    public static List<(string quality, string url)> MasterVariants(string master, string playlist)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrEmpty(master) || string.IsNullOrEmpty(playlist) || !playlist.Contains("#EXT-X-STREAM-INF"))
            return res;

        try
        {
            var baseUri = new Uri(master);
            string[] lines = playlist.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length - 1; i++)
            {
                string line = lines[i].Trim();
                if (!line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase))
                    continue;

                var rm = Regex.Match(line, @"RESOLUTION=(\d+)x(\d+)", RegexOptions.IgnoreCase);
                if (!rm.Success)
                    continue;

                int h = int.Parse(rm.Groups[2].Value);
                string uri = lines[i + 1].Trim();
                if (string.IsNullOrEmpty(uri) || uri.StartsWith("#"))
                    continue;

                var abs = new Uri(baseUri, uri).ToString();
                res.Add((h + "p", abs));
            }
        }
        catch { }

        return res;
    }
    #endregion
}
