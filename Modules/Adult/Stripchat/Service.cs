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
    public static string Uri(string host, string sort, int pg)
    {
        // API: /api/front/models?limit=60&offset=0&primaryTag=girls
        // primaryTag: girls, couples, men, trans

        var url = StringBuilderPool.ThreadInstance;
        url.Append(host);
        url.Append("/api/front/models?limit=60");

        // Offset for pagination
        if (pg > 1)
        {
            url.Append("&offset=");
            url.Append((pg - 1) * 60);
        }
        else
        {
            url.Append("&offset=0");
        }

        // Primary tag (gender)
        string primaryTag = "girls";
        if (!string.IsNullOrWhiteSpace(sort))
        {
            if (sort == "couples" || sort == "men" || sort == "trans")
                primaryTag = sort;
        }
        url.Append("&primaryTag=");
        url.Append(primaryTag);

        return url.ToString();
    }
    #endregion

    #region Playlist
    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> json, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (json.IsEmpty)
            return null;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json.ToString());
            if (!doc.RootElement.TryGetProperty("models", out var models) ||
                models.ValueKind != System.Text.Json.JsonValueKind.Array)
                return null;

            var list = new List<PlaylistItem>();

            foreach (var m in models.EnumerateArray())
            {
                if (m.ValueKind != System.Text.Json.JsonValueKind.Object)
                    continue;

                // Skip non-public shows
                string status = m.TryGetProperty("status", out var s) && s.ValueKind == System.Text.Json.JsonValueKind.String
                    ? s.GetString() : "";
                if (status != "public" && status != "groupShow")
                    continue;

                string username = m.TryGetProperty("username", out var u) && u.ValueKind == System.Text.Json.JsonValueKind.String
                    ? u.GetString().Trim() : "";
                if (string.IsNullOrWhiteSpace(username))
                    continue;

                // HLS stream URL
                string hls = m.TryGetProperty("hlsPlaylist", out var h) && h.ValueKind == System.Text.Json.JsonValueKind.String
                    ? h.GetString() : "";

                // Avatar/snapshot
                string avatar = m.TryGetProperty("avatarUrl", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.String
                    ? a.GetString() : "";

                // Build snapshot URL from ID + timestamp
                string snapshot = "";
                if (m.TryGetProperty("id", out var idEl) && idEl.ValueKind == System.Text.Json.JsonValueKind.Number &&
                    m.TryGetProperty("snapshotTimestamp", out var tsEl) && tsEl.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    string id = idEl.GetInt64().ToString();
                    string ts = tsEl.GetString();
                    snapshot = $"https://img.doppiocdn.net/snapshot/{id}/{ts}";
                }

                // Viewers count
                string viewers = "";
                if (m.TryGetProperty("viewersCount", out var vEl) && vEl.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    int viewersCount = vEl.GetInt32();
                    if (viewersCount > 0)
                        viewers = $"{viewersCount} viewers";
                }

                // Quality from presets
                string quality = "";
                if (m.TryGetProperty("presets", out var presetsEl) && presetsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    var presets = presetsEl.EnumerateArray().Select(p => p.GetString()).Where(p => !string.IsNullOrEmpty(p)).ToList();
                    // Get highest quality
                    if (presets.Contains("1080p")) quality = "1080p";
                    else if (presets.Contains("720p")) quality = "720p";
                    else if (presets.Contains("480p")) quality = "480p";
                }

                var pl = new PlaylistItem()
                {
                    name = username,
                    video = $"{route}?baba={username}",
                    picture = !string.IsNullOrEmpty(snapshot) ? snapshot : avatar,
                    json = true
                };

                if (!string.IsNullOrEmpty(viewers))
                    pl.quality = viewers;
                else if (!string.IsNullOrEmpty(quality))
                    pl.quality = quality;

                if (onplaylist != null)
                    pl = onplaylist.Invoke(pl);

                list.Add(pl);
            }

            return list.Count > 0 ? list : null;
        }
        catch
        {
            return null;
        }
    }

    public static int TotalPages(ReadOnlySpan<char> json, int pageSize = 60)
    {
        if (json.IsEmpty)
            return 1;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json.ToString());
            if (doc.RootElement.TryGetProperty("filteredCount", out var count) && count.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                int total = count.GetInt32();
                if (total > 0)
                    return (total + pageSize - 1) / pageSize;
            }
        }
        catch { }

        return 1;
    }
    #endregion

    #region Menu
    static string ListUrl(string host, string sort)
    {
        if (string.IsNullOrWhiteSpace(sort) || sort == "girls")
            return $"{host}/strip";
        return $"{host}/strip?sort={sort}";
    }

    public static List<MenuItem> Menu(string host, string sort)
    {
        var memoryCache = HybridCache.GetMemory();
        string menuKey = $"Stripchat_menu_{host}_{sort}";

        if (memoryCache.TryGetValue(menuKey, out List<MenuItem> menu))
            return menu;

        var sortmenu = new List<MenuItem>(5)
        {
            new("Nữ", ListUrl(host, "girls")),
            new("Cặp đôi", ListUrl(host, "couples")),
            new("Nam", ListUrl(host, "men")),
            new("Chuyển giới", ListUrl(host, "trans"))
        };

        string genderTitle = string.IsNullOrWhiteSpace(sort) || sort == "girls"
            ? "Nữ"
            : sortmenu.FirstOrDefault(i => i.playlist_url.Contains($"sort={sort}"))?.title ?? "Nữ";

        menu = new List<MenuItem>(1)
        {
            new MenuItem()
            {
                title = $"Giới tính: {genderTitle}",
                playlist_url = "submenu",
                submenu = sortmenu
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

        // API để lấy thông tin 1 model
        return $"{host}/api/front/models?primaryTag=girls&username={baba}";
    }

    public static Dictionary<string, string> StreamLinks(ReadOnlySpan<char> json)
    {
        if (json.IsEmpty)
            return null;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json.ToString());
            
            // API trả về {models: [...]} hoặc {model: {...}}
            System.Text.Json.JsonElement modelEl = default;
            
            if (doc.RootElement.TryGetProperty("models", out var models) && 
                models.ValueKind == System.Text.Json.JsonValueKind.Array &&
                models.GetArrayLength() > 0)
            {
                modelEl = models[0];
            }
            else if (doc.RootElement.TryGetProperty("model", out var model))
            {
                modelEl = model;
            }

            if (modelEl.ValueKind != System.Text.Json.JsonValueKind.Object)
                return null;

            // HLS playlist URL
            string hls = modelEl.TryGetProperty("hlsPlaylist", out var h) && h.ValueKind == System.Text.Json.JsonValueKind.String
                ? h.GetString() : "";

            if (string.IsNullOrEmpty(hls))
                return null;

            // Build multi-quality URLs from presets
            var links = new Dictionary<string, string>();
            
            // Base URL pattern: .../master/{id}_{quality}.m3u8
            // hlsPlaylist thường là .../master/{id}_240p.m3u8
            // Cần extract streamName hoặc id
            
            if (modelEl.TryGetProperty("streamName", out var streamName) && streamName.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                string streamId = streamName.GetString();
                string baseUrl = $"https://edge-hls.doppiocdn.media/hls/{streamId}/master";
                
                if (modelEl.TryGetProperty("presets", out var presets) && presets.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (var preset in presets.EnumerateArray())
                    {
                        if (preset.ValueKind == System.Text.Json.JsonValueKind.String)
                        {
                            string quality = preset.GetString();
                            if (!string.IsNullOrEmpty(quality) && !quality.Contains("blurred"))
                            {
                                links[quality] = $"{baseUrl}/{streamId}_{quality}.m3u8";
                            }
                        }
                    }
                }
            }

            // Fallback: chỉ có 1 link
            if (links.Count == 0)
            {
                links["auto"] = hls;
            }

            return links;
        }
        catch
        {
            return null;
        }
    }
    #endregion
}
