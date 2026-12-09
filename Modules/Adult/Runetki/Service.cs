using Microsoft.Extensions.Caching.Memory;
using Shared;
using Shared.Models.SISI.Base;
using Shared.Services.Hybrid;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Runetki;

public static class RunetkiTo
{
    public static string Uri(string host, string sort, int pg)
    {
        int offset = pg > 1 ? ((pg - 1) * 72) : 0;
        string tab = "all";
        string tag = null;

        if (!string.IsNullOrWhiteSpace(sort))
        {
            // "<tab>/tags/<slug>" -> livetab=<tab>&tag=<slug>
            // (site KHONG hieu livetab=.../tags/...) — đo 2026-12-08.
            const string marker = "/tags/";
            int idx = sort.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx > 0)
            {
                tab = sort[..idx];
                tag = sort[(idx + marker.Length)..].Trim().Trim('/');
            }
            else
            {
                tab = sort;
            }
        }

        string url = $"{host}/tools/listing_v3.php?livetab={tab}&offset={offset}&limit=72";

        if (!string.IsNullOrWhiteSpace(tag))
            url += $"&tag={System.Uri.EscapeDataString(tag)}";

        return url;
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

            string cleanImg = img.Replace("\\", "").Replace("{ext}", "jpg");
            string pic = cleanImg.StartsWith("http") ? cleanImg : $"https:{cleanImg}";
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
                bookmark = new Bookmark() { site = "runetki", href = href, image = pic }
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

    public static string RoomUriAlt(string host, string username)
        => host.Contains("runetki5", StringComparison.OrdinalIgnoreCase)
            ? $"https://rt.runetki5.com/get-member-chat-data?username={System.Uri.EscapeDataString(username)}&withMiniProfile=1"
            : null;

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
        ["anal-fisting"] = "Anal fisting",
        ["stripping"] = "Thoát y",
        ["masturbation"] = "Tự sướng",
        ["dancing"] = "Nhảy múa",
        ["female-domination"] = "Nữ thống trị",
        ["fisting"] = "Fisting",
        ["chatting"] = "Trò chuyện",
        ["lovense"] = "Lovense",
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
        ["toys"] = "Đồ chơi",
        ["outdoor"] = "Ngoài trời",
        ["tattoo"] = "Xăm",
        ["feet"] = "Chân",
        ["bdsm"] = "BDSM",
        ["hairy"] = "Có lông",
        ["shaven"] = "Cạo",
        ["bigtits"] = "Ngực lớn",
        ["bigass"] = "Mông lớn"
    };

    static string TagLabel(string slug)
        => TagVi.TryGetValue(slug, out string vi) ? vi : slug.Replace('-', ' ');

    #endregion

    public static List<MenuItem> Menu(string host, string sort)
        => LiveCamMenu.Build(host, "runetki", sort);

    static class LiveCamMenu
    {

        public static List<MenuItem> Build(string host, string route, string sort)
        {
            var memoryCache = HybridCache.GetMemory();
            string menuKey = $"LiveCam_menu_{host}_{route}_{sort}";

            if (memoryCache.TryGetValue(menuKey, out List<MenuItem> menu))
                return menu;

            // tab hiện tại (female/male/couples/transsexual/all) để danh mục lọc đúng tab
            string tab = CurrentTab(sort);

            var genderMenu = new List<MenuItem>(6)
            {
                new("Tốt nhất", ListUrl(host, route, null)),
                new("Mới nhất", ListUrl(host, route, "new")),
                new("Nữ", ListUrl(host, route, "female")),
                new("Cặp đôi", ListUrl(host, route, "couples")),
                new("Nam", ListUrl(host, route, "male")),
                new("Chuyển giới", ListUrl(host, route, "transsexual"))
            };

            // The live providers use a female/tags/<tag> listing for their
            // category pages. Keep the tags in one place so both cam sources have
            // the same useful browsing experience as Chaturbate.
            // Chỉ những slug có thật trên site (đo 2026-12-08 bằng total_count của listing_v3);
            // slug sai bị site bỏ qua và trả nguyên danh sách tab.
            var categoryMenu = new List<MenuItem>(26)
            {
                new("Tất cả", CategoryAllUrl(host, route, tab)),
                new("Trò chuyện", TagUrl(host, route, tab, "chatting")),
                new("Nhảy múa", TagUrl(host, route, tab, "dancing")),
                new("Tự sướng", TagUrl(host, route, tab, "masturbation")),
                new("Đồ chơi", TagUrl(host, route, tab, "dildo-play")),
                new("Lovense", TagUrl(host, route, tab, "lovense")),
                new("Bú cu", TagUrl(host, route, tab, "blowjob")),
                new("Bàn chân", TagUrl(host, route, tab, "foot-fetish")),
                new("Dùng ngón", TagUrl(host, route, tab, "fingering")),
                new("Nuốt sâu", TagUrl(host, route, tab, "deepthroat")),
                new("Show cam", TagUrl(host, route, tab, "camshow")),
                new("Chơi hậu", TagUrl(host, route, tab, "anal-play")),
                new("Khoe hàng", TagUrl(host, route, tab, "flashing")),
                new("Squirt", TagUrl(host, route, tab, "squirt")),
                new("Nói bẩn", TagUrl(host, route, tab, "dirty-talk")),
                new("Đụ mông", TagUrl(host, route, tab, "ass-fucking")),
                new("Xuất tinh", TagUrl(host, route, tab, "cumming")),
                new("Nữ thống trị", TagUrl(host, route, tab, "female-domination")),
                new("Đụ", TagUrl(host, route, tab, "fucking")),
                new("Đụ 2 lỗ", TagUrl(host, route, tab, "double-penetration")),
                new("Ngồi mặt", TagUrl(host, route, tab, "facesitting")),
                new("Creampie", TagUrl(host, route, tab, "creampie")),
                new("Bắn mặt", TagUrl(host, route, tab, "facial")),
                new("Fisting", TagUrl(host, route, tab, "fisting")),
                new("Nga", TagUrl(host, route, tab, "russian")),
                new("Hút thuốc", TagUrl(host, route, tab, "smoking")),
                new("BDSM", TagUrl(host, route, tab, "bdsm"))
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

        static string TagUrl(string host, string route, string tab, string tag)
            => ListUrl(host, route, $"{tab}/tags/{tag}");

        static string CategoryAllUrl(string host, string route, string tab)
            => ListUrl(host, route, tab == "all" ? null : tab);

        static string CurrentTab(string sort)
        {
            if (string.IsNullOrWhiteSpace(sort))
                return "all";

            const string marker = "/tags/";
            int idx = sort.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx > 0)
                return sort[..idx];

            return sort switch
            {
                "female" => "female",
                "male" => "male",
                "couples" => "couples",
                "transsexual" => "transsexual",
                _ => "all"
            };
        }

        static string GenderTitle(string sort)
        {
            if (string.IsNullOrWhiteSpace(sort))
                return "Tốt nhất";

            if (sort.Contains("/tags/", StringComparison.OrdinalIgnoreCase))
                return GenderTitle(sort[..sort.LastIndexOf("/tags/", StringComparison.OrdinalIgnoreCase)]);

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
            const string marker = "/tags/";
            int idx = string.IsNullOrWhiteSpace(sort) ? -1 : sort.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx <= 0)
                return "tất cả";

            foreach (var item in categoryMenu)
            {
                if (item.playlist_url.EndsWith($"sort={sort}", StringComparison.OrdinalIgnoreCase))
                    return item.title;
            }

            return sort[(idx + marker.Length)..];
        }
    }
}
