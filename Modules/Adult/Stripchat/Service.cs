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

namespace Stripchat;

public static class StripchatTo
{
    static readonly Regex SafeTag = new("^[a-z0-9_-]+$", RegexOptions.Compiled);

    #region Uri
    public static string Uri(string host, string sort, string tag, int pg)
    {
        // Stripchat URL patterns:
        // - Girls: /girls/ or /girls/<category>
        // - Couples: /couples
        // - Men: /men
        // - Trans: /trans
        // - Pagination: ?p=<page>

        var url = StringBuilderPool.ThreadInstance;

        if (string.IsNullOrWhiteSpace(sort) || sort == "girls")
        {
            url.Append(host);
            url.Append("/girls");
            if (!string.IsNullOrWhiteSpace(tag) && SafeTag.IsMatch(tag))
            {
                url.Append('/');
                url.Append(tag);
            }
        }
        else if (sort == "couples" || sort == "men" || sort == "trans")
        {
            url.Append(host);
            url.Append('/');
            url.Append(sort);
        }
        else
        {
            // Fallback
            url.Append(host);
            url.Append("/girls");
        }

        if (pg > 1)
        {
            url.Append("?p=");
            url.Append(pg);
        }

        return url.ToString();
    }
    #endregion

    #region Playlist
    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        // Parse model cards from HTML.
        // Pattern: [![Image: username's Live Sex Cam Show](img_url)](https://stripchat.com/username)
        // Or in raw HTML: <a href="https://stripchat.com/username">...<img src="...">...</a>

        var playlists = new List<PlaylistItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Find all model links: https://stripchat.com/<username>
        // Username pattern: alphanumeric + underscore, not starting with digit
        var linkRx = new Regex(@"https?://stripchat\.com/([a-zA-Z_][a-zA-Z0-9_]{2,30})(?:""|'|\s|>)", RegexOptions.IgnoreCase);
        var matches = linkRx.Matches(html.ToString());

        foreach (Match match in matches)
        {
            string username = match.Groups[1].Value;
            
            // Skip non-model pages
            if (username.Equals("girls", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("couples", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("men", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("trans", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("tags", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("top", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("about", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("blog", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("signup", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("login", StringComparison.OrdinalIgnoreCase))
                continue;

            if (seen.Contains(username))
                continue;
            seen.Add(username);

            // Try to find corresponding image for this username
            // Pattern: img.doppiocdn.net/snapshot/<id>/<timestamp> or /thumbs/ or /blurred/
            string imgPattern = $@"https?://img\.doppiocdn\.net/(?:snapshot|thumbs|blurred)/\d+/\d+";
            string img = null;

            // Look for image near the username mention (within 500 chars)
            int usernamePos = html.IndexOf(username.AsSpan(), StringComparison.OrdinalIgnoreCase);
            if (usernamePos > 0)
            {
                int searchStart = Math.Max(0, usernamePos - 300);
                int searchLen = Math.Min(html.Length - searchStart, 600);
                var context = html.Slice(searchStart, searchLen).ToString();
                
                var imgMatch = Regex.Match(context, imgPattern);
                if (imgMatch.Success)
                {
                    img = imgMatch.Value;
                    // Prefer snapshot over blurred
                    if (img.Contains("/blurred/"))
                    {
                        img = img.Replace("/blurred/", "/snapshot/");
                    }
                }
            }

            if (string.IsNullOrEmpty(img))
            {
                // Fallback: use a default placeholder or skip
                continue;
            }

            var pl = new PlaylistItem()
            {
                name = username,
                video = $"{route}?baba={username}",
                picture = img,
                json = true
            };

            if (onplaylist != null)
                pl = onplaylist.Invoke(pl);

            playlists.Add(pl);

            // Limit to reasonable count
            if (playlists.Count >= 120)
                break;
        }

        return playlists.Count > 0 ? playlists : null;
    }
    #endregion

    #region Menu
    static string ListUrl(string host, string sort, string tag)
    {
        var url = StringBuilderPool.ThreadInstance;
        url.Append(host);
        url.Append("/strip");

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
        append("c", tag);
        return url.ToString();
    }

    public static List<MenuItem> Menu(string host, string sort, string tag)
    {
        var memoryCache = HybridCache.GetMemory();
        string menuKey = $"Stripchat_menu_{host}_{sort}_{tag}";

        if (memoryCache.TryGetValue(menuKey, out List<MenuItem> menu))
            return menu;

        var sortmenu = new List<MenuItem>(5)
        {
            new("Nữ", ListUrl(host, "girls", tag)),
            new("Cặp đôi", ListUrl(host, "couples", tag)),
            new("Nam", ListUrl(host, "men", tag)),
            new("Chuyển giới", ListUrl(host, "trans", tag))
        };

        var catmenu = new List<MenuItem>(35)
        {
            new("Tất cả", ListUrl(host, sort, null)),
            // Age
            new("Teen 18+", ListUrl(host, sort, "teens")),
            new("Young 22+", ListUrl(host, sort, "young")),
            new("MILF", ListUrl(host, sort, "milfs")),
            new("Trưởng thành", ListUrl(host, sort, "mature")),
            new("Granny", ListUrl(host, sort, "grannies")),
            // Ethnicity
            new("Á châu", ListUrl(host, sort, "asian")),
            new("Ả Rập", ListUrl(host, sort, "arab")),
            new("Da đen", ListUrl(host, sort, "ebony")),
            new("Ấn Độ", ListUrl(host, sort, "indian")),
            new("Latinh", ListUrl(host, sort, "latin")),
            new("Lai", ListUrl(host, sort, "mixed")),
            new("Da trắng", ListUrl(host, sort, "white")),
            // Body Type
            new("Nhỏ nhắn", ListUrl(host, sort, "petite")),
            new("Thể thao", ListUrl(host, sort, "athletic")),
            new("Trung bình", ListUrl(host, sort, "medium")),
            new("Cong", ListUrl(host, sort, "curvy")),
            new("BBW", ListUrl(host, sort, "bbw")),
            // Hair
            new("Tóc vàng", ListUrl(host, sort, "blondes")),
            new("Tóc đen", ListUrl(host, sort, "black-hair")),
            new("Tóc nâu", ListUrl(host, sort, "brunettes")),
            new("Tóc đỏ", ListUrl(host, sort, "redheads")),
            new("Tóc màu", ListUrl(host, sort, "colorful")),
            // Popular
            new("Đồ chơi tương tác", ListUrl(host, sort, "interactive-toys")),
            new("Big Tits", ListUrl(host, sort, "big-tits")),
            new("Big Ass", ListUrl(host, sort, "big-ass")),
            new("Anal", ListUrl(host, sort, "anal")),
            new("Squirt", ListUrl(host, sort, "squirt")),
            new("Lesbian", ListUrl(host, sort, "lesbian")),
            new("Masturbation", ListUrl(host, sort, "masturbation")),
            new("Outdoor", ListUrl(host, sort, "outdoor")),
            new("Hairy", ListUrl(host, sort, "hairy")),
            new("Shaven", ListUrl(host, sort, "shaven")),
            new("BDSM", ListUrl(host, sort, "bdsm")),
            new("VR", ListUrl(host, sort, "vr"))
        };

        string genderTitle = string.IsNullOrWhiteSpace(sort) || sort == "girls"
            ? "Nữ"
            : sortmenu.FirstOrDefault(i => i.playlist_url.Contains($"sort={sort}"))?.title ?? "Nữ";

        string catTitle = string.IsNullOrWhiteSpace(tag)
            ? "tất cả"
            : catmenu.FirstOrDefault(i => i.playlist_url.Contains($"c={tag}"))?.title ?? tag;

        menu = new List<MenuItem>(2)
        {
            new MenuItem()
            {
                title = $"Giới tính: {genderTitle}",
                playlist_url = "submenu",
                submenu = sortmenu
            },
            new MenuItem()
            {
                title = $"Danh mục: {catTitle}",
                playlist_url = "submenu",
                submenu = catmenu
            }
        };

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

        return $"{host}/{baba}";
    }

    public static Dictionary<string, string> StreamLinks(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        // Stripchat uses HLS streaming. Look for m3u8 URLs in the page.
        // Common patterns:
        // - https://<cdn>.strpst.com/hls/<username>/...
        // - "hls": "https://..."
        // - streamUrl or similar

        string hls =
            Rx.Match(html, "(https?://[^\"'\\s]+\\.m3u8[^\"'\\s]*)") ??
            Rx.Match(html, "\"hls\"\\s*:\\s*\"([^\"]+)\"") ??
            Rx.Match(html, "\"streamUrl\"\\s*:\\s*\"([^\"]+)\"") ??
            Rx.Match(html, @"\\u0022hls\\u0022:\s*\\u0022([^\\]+)\\u0022");

        if (hls == null)
            return null;

        return new Dictionary<string, string>()
        {
            ["auto"] = Regex.Unescape(hls).Replace("\\", "")
        };
    }
    #endregion
}
