using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace Cam4;

public static class Cam4To
{
    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // Giới tính (enum GenderEnum của GraphQL)
    public static readonly (string slug, string label)[] Genders =
    {
        ("female", "Nữ"),
        ("male", "Nam"),
        ("couple", "Cặp đôi"),
        ("transgender", "Chuyển giới"),
        ("all", "Tất cả")
    };

    // Sắp xếp (orderBy của API broadcasts)
    public static readonly (string slug, string label)[] Orders =
    {
        ("trending", "Xu hướng"),
        ("mostViewers", "Xem nhiều"),
        ("leastViewers", "Xem ít"),
        ("youngest", "Mới nhất")
    };

    // Bộ lọc hợp lệ của API broadcasts (slug lấy từ BroadcastFilter của trang).
    // big-ass/masturbation... là tag của model, KHÔNG lọc được -> không đưa vào.
    public static readonly (string title, (string slug, string label)[] items)[] CatGroups =
    {
        ("Loại", new[]
        {
            ("teen", "Teen"),
            ("babe", "Babe"),
            ("milf", "MILF"),
            ("wife", "Vợ"),
            ("emo", "Emo"),
            ("goth", "Goth"),
            ("mature", "Trưởng thành"),
            ("granny", "Bà già"),
            ("domina", "Domina"),
            ("submissive", "Phục tùng"),
            ("pregnant", "Bầu")
        }),
        ("Dân tộc", new[]
        {
            ("arab", "Ả Rập"),
            ("asian", "Châu Á"),
            ("black", "Da đen"),
            ("indian", "Ấn Độ"),
            ("interracial", "Lai"),
            ("white", "Da trắng"),
            ("hispanic", "Latina"),
            ("native-american", "Thổ dân")
        }),
        ("Dáng", new[]
        {
            ("petite-female-body", "Mảnh mai"),
            ("skinny-female-body", "Gầy"),
            ("average-female-body", "Trung bình"),
            ("athletic-female-body", "Thể thao"),
            ("curvy-female-body", "Đầy đặn"),
            ("bbw-female-body", "BBW")
        }),
        ("Ngực", new[]
        {
            ("tiny-breasts", "Ngực nhỏ"),
            ("small-breasts", "Ngực vừa nhỏ"),
            ("medium-breasts", "Ngực vừa"),
            ("big-breasts", "Ngực lớn"),
            ("huge-breasts", "Ngực khủng")
        }),
        ("Tóc", new[]
        {
            ("black-hair", "Tóc đen"),
            ("blonde-hair", "Tóc vàng"),
            ("brown-hair", "Tóc nâu"),
            ("red-hair", "Tóc đỏ"),
            ("grey-hair", "Tóc xám"),
            ("white-hair", "Tóc trắng"),
            ("bald", "Đầu trọc"),
            ("other-hair", "Tóc khác")
        })
    };

    static readonly Regex rxUser = new("^[A-Za-z0-9_.-]{1,64}$", RegexOptions.Compiled);

    #region GraphQL
    const string ListQuery = "query broadcasts($input: BroadcastsInput!) { broadcasts(input:$input){ total items { username profileImageURL viewers preview { src } tags { name slug } } } }";

    // SearchResult_Broadcaster KHÔNG có field viewers/broadcastType -> chỉ lấy field hợp lệ.
    const string SearchQuery = "query getLiveSearchResults($term: String!, $size: Int, $cursor: String, $genderPreference: GenderPreference) { search { id live(term: $term, size: $size, cursor: $cursor, genderPreference: $genderPreference) { items { username profileImageURL preview { src } } } } }";

    const string DetailQuery = "query broadcasts($input: BroadcastsInput!) { broadcasts(input:$input){ items { username profileImageURL viewers gender preview { src } tags { name slug } } } }";

    public static string GraphUrl(string host, string operation)
        => host.TrimEnd('/') + "/graph?operation=" + operation + "&ssr=false";

    public static string ListBody(string gender, List<string> filters, string orderBy, int pg)
    {
        var input = new Dictionary<string, object>(4)
        {
            ["cursor"] = new { first = 60, offset = (pg - 1) * 60 },
            ["filters"] = filters == null || filters.Count == 0 ? Array.Empty<string>() : filters.ToArray(),
            ["gender"] = gender,
            ["orderBy"] = orderBy
        };

        return JsonSerializer.Serialize(new { operationName = "broadcasts", variables = new { input }, query = ListQuery });
    }

    public static string SearchBody(string term, string gender)
    {
        var variables = new Dictionary<string, object>(3)
        {
            ["term"] = term,
            ["size"] = 48,
            ["genderPreference"] = gender == "all" ? "female" : gender
        };

        return JsonSerializer.Serialize(new { operationName = "getLiveSearchResults", variables, query = SearchQuery });
    }

    public static string DetailBody(string username)
    {
        var input = new Dictionary<string, object>(2)
        {
            ["cursor"] = new { first = 1, offset = 0 },
            ["users"] = new[] { username }
        };

        return JsonSerializer.Serialize(new { operationName = "broadcasts", variables = new { input }, query = DetailQuery });
    }
    #endregion

    #region Playlist
    public static List<PlaylistItem> Playlist(string host, string route, string json, out int total)
    {
        total = 0;
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                return null;
            if (!data.TryGetProperty("broadcasts", out var broadcasts) || broadcasts.ValueKind != JsonValueKind.Object)
                return null;

            if (broadcasts.TryGetProperty("total", out var t) && t.ValueKind == JsonValueKind.Number)
                total = t.GetInt32();

            if (!broadcasts.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                return null;

            var playlists = new List<PlaylistItem>();
            foreach (var item in items.EnumerateArray())
            {
                var pl = PlaylistItemOf(host, route, item);
                if (pl != null)
                    playlists.Add(pl);
            }

            return playlists.Count > 0 ? playlists : null;
        }
        catch
        {
            return null;
        }
    }

    public static List<PlaylistItem> SearchPlaylist(string host, string route, string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                return null;
            if (!data.TryGetProperty("search", out var search) || search.ValueKind != JsonValueKind.Object)
                return null;
            if (!search.TryGetProperty("live", out var live) || live.ValueKind != JsonValueKind.Object)
                return null;
            if (!live.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                return null;

            var playlists = new List<PlaylistItem>();
            foreach (var item in items.EnumerateArray())
            {
                var pl = PlaylistItemOf(host, route, item);
                if (pl != null)
                    playlists.Add(pl);
            }

            return playlists.Count > 0 ? playlists : null;
        }
        catch
        {
            return null;
        }
    }

    static PlaylistItem PlaylistItemOf(string host, string route, JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
            return null;

        string username = Text(item, "username");
        if (string.IsNullOrWhiteSpace(username))
            return null;

        string img = Text(item, "profileImageURL") ?? "";
        int viewers = 0;
        if (item.TryGetProperty("viewers", out var v) && v.ValueKind == JsonValueKind.Number)
            viewers = v.GetInt32();

        return new PlaylistItem()
        {
            name = username.Trim(),
            video = route + "?uri=" + HttpUtility.UrlEncode(username.Trim()),
            picture = img,
            quality = viewers > 0 ? $"{viewers} đang xem" : "LIVE",
            time = "LIVE",
            json = true,
            bookmark = new Bookmark()
            {
                site = "cam4",
                href = host.TrimEnd('/') + "/" + username.Trim(),
                image = img
            }
        };
    }
    #endregion

    #region Detail
    public class DetailInfo
    {
        public string username { get; set; }
        public string master { get; set; }
        public string gender { get; set; }
        public List<string> tags { get; set; } = new List<string>(4);
    }

    public static DetailInfo Detail(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                return null;
            if (!data.TryGetProperty("broadcasts", out var broadcasts) || broadcasts.ValueKind != JsonValueKind.Object)
                return null;
            if (!broadcasts.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                return null;
            if (items.GetArrayLength() == 0)
                return null;

            var item = items[0];
            string master = null;
            if (item.TryGetProperty("preview", out var preview) && preview.ValueKind == JsonValueKind.Object)
                master = Text(preview, "src");
            if (string.IsNullOrWhiteSpace(master))
                return null;

            var info = new DetailInfo()
            {
                username = Text(item, "username"),
                master = master,
                gender = Text(item, "gender")
            };

            if (item.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
            {
                foreach (var tag in tags.EnumerateArray())
                {
                    string slug = Text(tag, "slug");
                    if (!string.IsNullOrWhiteSpace(slug) && !info.tags.Contains(slug))
                        info.tags.Add(slug);
                }
            }

            return info;
        }
        catch
        {
            return null;
        }
    }

    static string Text(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.String)
            return value.GetString();
        return null;
    }
    #endregion

    #region Stream
    // Master HLS do API trả về (stackvaults-hls.xcdnpro.com). Segment không cần Referer.
    public static Dictionary<string, string> StreamLinks(string master)
    {
        if (string.IsNullOrWhiteSpace(master))
            return null;

        return new Dictionary<string, string>(1)
        {
            ["auto"] = master
        };
    }
    #endregion

    #region Menu
    public static string ClampGender(string g)
        => Array.Exists(Genders, x => x.slug == g) ? g : "female";

    public static string ClampOrder(string sort)
        => Array.Exists(Orders, x => x.slug == sort) ? sort : "trending";

    public static string GenderLabel(string g)
    {
        foreach (var x in Genders)
            if (x.slug == g) return x.label;
        return "Nữ";
    }

    public static string OrderLabel(string sort)
    {
        foreach (var x in Orders)
            if (x.slug == sort) return x.label;
        return "Xu hướng";
    }

    // c = "slug1|slug2|..." (cong don). Tuong thich cu: 1 slug.
    public static List<string> FilterList(string c)
    {
        var res = new List<string>(4);
        if (string.IsNullOrWhiteSpace(c))
            return res;

        foreach (string part in c.Split('|'))
        {
            string slug = part.Trim();
            if (IsCategory(slug) && !res.Contains(slug))
                res.Add(slug);
        }

        return res;
    }

    public static string JoinFilters(List<string> filters)
        => filters == null || filters.Count == 0 ? null : string.Join("|", filters);

    public static bool IsCategory(string slug)
        => !string.IsNullOrEmpty(slug) && CategoryLabel(slug) != null;

    public static string CategoryLabel(string slug)
    {
        foreach (var group in CatGroups)
            foreach (var x in group.items)
                if (x.slug == slug) return x.label;
        return null;
    }

    public static string ListUrl(string host, string sort, string g, List<string> c)
    {
        var query = new List<string>(3)
        {
            "sort=" + Uri.EscapeDataString(ClampOrder(sort)),
            "g=" + Uri.EscapeDataString(ClampGender(g))
        };

        string cJoin = JoinFilters(c);
        if (cJoin != null)
            query.Add("c=" + Uri.EscapeDataString(cJoin));

        return host.TrimEnd('/') + "/cam4?" + string.Join("&", query);
    }

    public static List<MenuItem> Menu(string host, string sort, string c, string g)
    {
        sort = ClampOrder(sort);
        g = ClampGender(g);

        var selected = FilterList(c);
        var selSet = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);

        var menu = new List<MenuItem>(12)
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = host.TrimEnd('/') + "/cam4"
            },
            new MenuItem()
            {
                title = "Sắp xếp: " + OrderLabel(sort),
                playlist_url = "submenu",
                submenu = Submenu(Orders, sort, x => ListUrl(host, x, g, selected))
            },
            new MenuItem()
            {
                title = "Giới tính: " + GenderLabel(g),
                playlist_url = "submenu",
                submenu = Submenu(Genders, g, x => ListUrl(host, sort, x, selected))
            }
        };

        if (selected.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = $"Bỏ lọc ({selected.Count})",
                playlist_url = "submenu",
                submenu = new List<MenuItem>()
                {
                    new MenuItem("Xoá tất cả lọc", ListUrl(host, sort, g, new List<string>()))
                }
            });
        }

        // Bo loc cong don: bam 1 muc = bat/tat slug do, cac slug khac giu nguyen;
        // "Tat ca" chi bo cac slug cua nhom nay. Sort ap dung tren tap filter dang chon.
        foreach (var group in CatGroups)
        {
            var groupSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in group.items)
                groupSlugs.Add(x.slug);

            var rest = new List<string>(selected.Count);
            foreach (string slug in selected)
                if (!groupSlugs.Contains(slug))
                    rest.Add(slug);

            var submenu = new List<MenuItem>(group.items.Length + 1)
            {
                new MenuItem("Tất cả", ListUrl(host, sort, g, rest))
            };

            var active = new List<string>(2);

            foreach (var x in group.items)
            {
                bool on = selSet.Contains(x.slug);
                if (on)
                    active.Add(x.label);

                var next = new List<string>(selected);
                if (on)
                    next.RemoveAll(t => string.Equals(t, x.slug, StringComparison.OrdinalIgnoreCase));
                else
                    next.Add(x.slug);

                submenu.Add(new MenuItem((on ? "✓ " : "") + x.label, ListUrl(host, sort, g, next)));
            }

            menu.Add(new MenuItem()
            {
                title = group.title + ": " + (active.Count == 0 ? "tất cả" : string.Join(", ", active)),
                playlist_url = "submenu",
                submenu = submenu
            });
        }

        return menu;
    }

    static List<MenuItem> Submenu((string slug, string label)[] source, string selected, Func<string, string> url)
    {
        var items = new List<MenuItem>(source.Length);
        foreach (var x in source)
            items.Add(new MenuItem(x.label, url(x.slug)));
        return items;
    }
    #endregion

    #region Popup
    public static string SafeUser(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        uri = uri.Trim();

        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var u))
                return null;
            if (!u.Host.EndsWith("cam4.eu", StringComparison.OrdinalIgnoreCase) &&
                !u.Host.EndsWith("cam4.com", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }

        uri = uri.Trim('/');
        if (uri.Contains('/') || !rxUser.IsMatch(uri))
            return null;

        return uri;
    }

    public static PopupResult Popup(string host, string uri, DetailInfo detail)
    {
        var groups = new List<PopupGroup>(3);

        // Giới tính: chip chuyển list
        var genders = new List<PopupItem>(Genders.Length);
        foreach (var x in Genders)
            genders.Add(new PopupItem() { title = x.label, url = ListUrl(host, "trending", x.slug, new List<string>()) });
        groups.Add(new PopupGroup() { title = "Giới tính", items = genders });

        // Thể loại: chỉ tag khớp bộ lọc thật của site
        if (detail?.tags != null)
        {
            var items = new List<PopupItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string slug in detail.tags)
            {
                if (!seen.Add(slug) || !IsCategory(slug))
                    continue;
                items.Add(new PopupItem() { title = CategoryLabel(slug), url = ListUrl(host, "trending", null, new List<string> { slug }) });
            }
            if (items.Count > 0)
                groups.Add(new PopupGroup() { title = "Thể loại", items = items });
        }

        if (!string.IsNullOrWhiteSpace(uri))
        {
            groups.Add(new PopupGroup()
            {
                title = "Liên quan",
                items = new List<PopupItem>()
                {
                    new PopupItem()
                    {
                        title = "Video liên quan",
                        plain = true,
                        url = host.TrimEnd('/') + "/cam4?rel=" + HttpUtility.UrlEncode(uri)
                    }
                }
            });
        }

        return new PopupResult() { groups = groups };
    }

    public class PopupResult
    {
        public object[] items { get; set; } = Array.Empty<object>();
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
    #endregion
}
