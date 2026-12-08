using Microsoft.Extensions.Caching.Memory;
using Shared;
using Shared.Models.SISI.Base;
using Shared.Services.Hybrid;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace BongaCams;

public static class BongaCamsTo
{
    public static string Uri(string host, string sort, int pg)
    {
        // livetab = gender tab (all|female|couples|male|transsexual|new).
        // "female/tags/<tag>"  = freeform room tag (popup chips, ?rel=) -> ?tag=
        // "female/cat/<code>"  = site category (headerCategories code) -> ?category=
        // Sai mã danh mục thì site không báo lỗi mà trả cả tab "Nữ" -> phải dùng đúng code.
        string livetab = "all", filter = null;

        if (!string.IsNullOrWhiteSpace(sort))
        {
            const string tagPrefix = "female/tags/";
            const string catPrefix = "female/cat/";

            if (sort.StartsWith(tagPrefix, StringComparison.OrdinalIgnoreCase))
            {
                livetab = "female";
                filter = $"&tag={System.Uri.EscapeDataString(sort[tagPrefix.Length..])}";
            }
            else if (sort.StartsWith(catPrefix, StringComparison.OrdinalIgnoreCase))
            {
                livetab = "female";
                filter = $"&category={System.Uri.EscapeDataString(sort[catPrefix.Length..])}";
            }
            else
            {
                livetab = sort;
            }
        }

        return $"{host}/tools/listing_v3.php?livetab={livetab}&offset={(pg > 1 ? ((pg - 1) * 72) : 0)}&limit=72{filter}";
    }

    public static List<PlaylistItem> Playlist(string host, string route, ReadOnlySpan<char> html, out int total_pages, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        total_pages = 0;

        if (html.IsEmpty)
            return null;

        var rx = Rx.Split("\"gender\"", html, 1);
        if (rx.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(rx.Count);

        foreach (var row in rx.Rows())
        {
            string baba = row.Match("\"username\":\"([^\"]+)\"");
            if (string.IsNullOrEmpty(baba))
                continue;

            string esid = row.Match("\"esid\":\"([^\"]+)\"");
            if (string.IsNullOrEmpty(esid))
                continue;

            string img = row.Match("\"thumb_image\":\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                continue;

            string title = row.Match("\"display_name\":\"([^\"]+)\"");
            if (string.IsNullOrEmpty(title))
                title = baba;

            string pic = $"https:{img.Replace("\\", "").Replace("{ext}", "jpg")}";
            string href = $"{host}/{baba.ToLowerInvariant()}";

            var pl = new PlaylistItem()
            {
                name = title,
                quality = "LIVE",
                time = "LIVE",
                video = $"{route}/vidosik?uri={baba}~{esid}&id={System.Uri.EscapeDataString(esid)}&baba={System.Uri.EscapeDataString(baba)}",
                picture = pic,
                json = true,
                model = new ModelItem(title, href),
                bookmark = new Bookmark() { site = "bgs", href = href, image = pic }
            };

            if (onplaylist != null)
                pl = onplaylist.Invoke(pl);

            playlists.Add(pl);
        }

        string total_count = Rx.Match(html, "\"total_count\":([0-9]+),");
        if (total_count != null && int.TryParse(total_count, out int total) && total > 0)
        {
            if (72 >= total)
                total_pages = 1;
            else
                total_pages = (total / 72) + 1;
        }

        return playlists;
    }

    #region Room (popup)

    public sealed class RoomInfo
    {
        public List<(string path, string title)> tags { get; } = new();
    }

    public static string RoomUri(string host, string username)
        => $"{host}/get-member-chat-data?username={System.Uri.EscapeDataString(username)}&withMiniProfile=1";

    public static RoomInfo Room(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("result", out var root) ||
                !root.TryGetProperty("miniProfile", out var mini))
                return null;

            var room = new RoomInfo();

            if (mini.TryGetProperty("tags", out var tagBox) &&
                tagBox.TryGetProperty("tags", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var row in arr.EnumerateArray())
                {
                    if (!row.TryGetProperty("link", out var link) ||
                        !link.TryGetProperty("url", out var u) || u.ValueKind != JsonValueKind.String)
                        continue;

                    string path = (u.GetString() ?? "").TrimStart('/');
                    int idx = path.LastIndexOf("/tags/", StringComparison.Ordinal);
                    if (idx < 0)
                        continue;

                    string slug = path[(idx + 6)..].Trim();
                    if (slug.Length == 0 || slug.Contains('/'))
                        continue;

                    room.tags.Add((path, TagLabel(slug)));
                }
            }

            return room;
        }
        catch { return null; }
    }

    static readonly Dictionary<string, string> TagVi = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chatting"] = "Trò chuyện",
        ["dancing"] = "Nhảy múa",
        ["dreaming"] = "Mơ mộng",
        ["enjoying"] = "Thư giãn",
        ["lovense"] = "Lovense",
        ["bigtits"] = "Ngực lớn",
        ["bigass"] = "Mông lớn",
        ["anal"] = "Anal",
        ["asian"] = "Châu Á",
        ["latina"] = "Latinh",
        ["ebony"] = "Da đen",
        ["blonde"] = "Tóc vàng",
        ["brunette"] = "Tóc nâu",
        ["redhead"] = "Tóc đỏ",
        ["milf"] = "MILF",
        ["mature"] = "Trưởng thành",
        ["petite"] = "Nhỏ nhắn",
        ["squirt"] = "Squirt",
        ["lesbian"] = "Lesbian",
        ["masturbation"] = "Tự sướng",
        ["toys"] = "Đồ chơi",
        ["outdoor"] = "Ngoài trời",
        ["tattoo"] = "Xăm",
        ["feet"] = "Chân",
        ["bdsm"] = "BDSM",
        ["hairy"] = "Có lông",
        ["shaven"] = "Cạo",
        ["couples"] = "Cặp đôi",
        ["japanese"] = "Nhật Bản",
        ["korean"] = "Hàn Quốc",
        ["indian"] = "Ấn Độ",
        ["arab"] = "Ả Rập",
        ["russian"] = "Nga",
        ["white"] = "Da trắng",
        ["interactive"] = "Tương tác"
    };

    static string TagLabel(string slug)
        => TagVi.TryGetValue(slug, out string vi) ? vi : slug.Replace('-', ' ');

    #endregion

    public static List<MenuItem> Menu(string host, string sort)
        => LiveCamMenu.Build(host, "bgs", sort);

    static class LiveCamMenu
    {

        public static List<MenuItem> Build(string host, string route, string sort)
        {
            var memoryCache = HybridCache.GetMemory();
            string menuKey = $"LiveCam_menu_{host}_{route}_{sort}";

            if (memoryCache.TryGetValue(menuKey, out List<MenuItem> menu))
                return menu;

            var genderMenu = new List<MenuItem>(6)
            {
                new("Tốt nhất", ListUrl(host, route, null)),
                new("Mới nhất", ListUrl(host, route, "new")),
                new("Nữ", ListUrl(host, route, "female")),
                new("Cặp đôi", ListUrl(host, route, "couples")),
                new("Nam", ListUrl(host, route, "male")),
                new("Chuyển giới", ListUrl(host, route, "transsexual"))
            };

            // Danh mục lấy đúng theo headerCategories của site (37 mục, thứ tự như
            // dropdown "Kategooriad" trên web). Lọc bằng ?category=<code>; mã cũ
            // (japanese/korean/milf/bigtits...) không tồn tại nên site trả cả tab Nữ.
            var categoryMenu = new List<MenuItem>(38)
            {
                new("Tất cả", CategoryAllUrl(host, route, sort)),
                new("Anal", CatUrl(host, route, "anal")),
                new("Gái xinh", CatUrl(host, route, "babes")),
                new("Ngực lớn", CatUrl(host, route, "big-tits")),
                new("Tóc vàng", CatUrl(host, route, "blonde")),
                new("Tóc nâu", CatUrl(host, route, "brunette")),
                new("Nữ sinh", CatUrl(host, route, "college-girls")),
                new("Lông rậm", CatUrl(host, route, "hairy-pussy")),
                new("Trưởng thành", CatUrl(host, route, "mature")),
                new("Ngực vừa", CatUrl(host, route, "medium-tits")),
                new("Tóc đỏ", CatUrl(host, route, "redhead")),
                new("Cạo lông", CatUrl(host, route, "shaved-pussy")),
                new("Squirt", CatUrl(host, route, "squirt")),
                new("Ngực nhỏ", CatUrl(host, route, "small-tits")),
                new("Teen 18+", CatUrl(host, route, "teens-18")),
                new("Đồ chơi", CatUrl(host, route, "toys")),
                new("BBW", CatUrl(host, route, "bbw")),
                new("Mông lớn", CatUrl(host, route, "big-ass")),
                new("Châu Á", CatUrl(host, route, "asian")),
                new("Da đen", CatUrl(host, route, "ebony")),
                new("Da trắng", CatUrl(host, route, "white-girls")),
                new("Latinh", CatUrl(host, route, "latina")),
                new("Đầy đặn", CatUrl(host, route, "curvy")),
                new("Nhỏ nhắn", CatUrl(host, route, "petite")),
                new("Cơ bắp", CatUrl(host, route, "muscle")),
                new("Granny", CatUrl(host, route, "granny")),
                new("Lesbian", CatUrl(host, route, "lesbian")),
                new("Fetish", CatUrl(host, route, "fetish")),
                new("Hút thuốc", CatUrl(host, route, "smoking")),
                new("Nhóm", CatUrl(host, route, "group-sex")),
                new("Ngực khủng", CatUrl(host, route, "huge-tits")),
                new("Nội trợ", CatUrl(host, route, "housewives")),
                new("Pornstar", CatUrl(host, route, "pornstar")),
                new("Mang bầu", CatUrl(host, route, "pregnant")),
                new("Trói buộc", CatUrl(host, route, "bondage")),
                new("Ả Rập", CatUrl(host, route, "arab")),
                new("Ấn Độ", CatUrl(host, route, "indian")),
                new("Private tốt nhất", CatUrl(host, route, "best-for-privates"))
            };

            string genderTitle = GenderTitle(sort);
            string categoryTitle = CategoryTitle(sort, categoryMenu);

            menu = new List<MenuItem>(2)
            {
                new MenuItem()
                {
                    title = $"Giới tính: {genderTitle}",
                    playlist_url = "submenu",
                    submenu = genderMenu
                },
                new MenuItem()
                {
                    title = $"Danh mục: {categoryTitle}",
                    playlist_url = "submenu",
                    submenu = categoryMenu
                }
            };

            if (CoreInit.conf.lowMemoryMode == false)
                memoryCache.Set(menuKey, menu, TimeSpan.FromDays(1));

            return menu;
        }

        static string ListUrl(string host, string route, string sort)
        {
            return string.IsNullOrWhiteSpace(sort)
                ? $"{host}/{route}"
                : $"{host}/{route}?sort={sort}";
        }

        static string CatUrl(string host, string route, string code)
            => ListUrl(host, route, $"female/cat/{code}");

        static string CategoryAllUrl(string host, string route, string sort)
        {
            if (!string.IsNullOrWhiteSpace(sort))
            {
                if (sort.StartsWith("female/cat/", StringComparison.OrdinalIgnoreCase) ||
                    sort.StartsWith("female/tags/", StringComparison.OrdinalIgnoreCase))
                    sort = "female";
            }

            return ListUrl(host, route, sort);
        }

        static string GenderTitle(string sort)
        {
            if (string.IsNullOrWhiteSpace(sort))
                return "Tốt nhất";

            if (sort.StartsWith("female/tags/", StringComparison.OrdinalIgnoreCase) ||
                sort.StartsWith("female/cat/", StringComparison.OrdinalIgnoreCase))
                return "Nữ";

            return sort switch
            {
                "new" => "Mới nhất",
                "female" => "Nữ",
                "couples" => "Cặp đôi",
                "male" => "Nam",
                "transsexual" => "Chuyển giới",
                _ => sort
            };
        }

        static string CategoryTitle(string sort, List<MenuItem> categoryMenu)
        {
            const string prefix = "female/cat/";
            if (string.IsNullOrWhiteSpace(sort) || !sort.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return "tất cả";

            string tag = sort[prefix.Length..];
            foreach (var item in categoryMenu)
            {
                if (item.playlist_url.EndsWith($"sort={sort}", StringComparison.OrdinalIgnoreCase))
                    return item.title;
            }

            return tag;
        }
    }
}
