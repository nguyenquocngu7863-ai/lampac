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
using System.Web;

namespace Xasiat;

public static class XasiatTo
{
    #region Uri
    public static string Uri(string host, string search, string sort, string c, int pg)
    {
        var url = StringBuilderPool.ThreadInstance;

        url.Append(host);
        url.Append("/");

        if (!string.IsNullOrWhiteSpace(search))
        {
            url.Append("search/");
            url.Append(HttpUtility.UrlEncode(search));
            url.Append("/");

            if (pg > 1)
            {
                url.Append(pg);
                url.Append("/");
            }

            return url.ToString();
        }

        if (!string.IsNullOrWhiteSpace(c))
        {
            // chip popup: "cat/<slug>" | "tag/<slug>" | "model/<slug>" | "channel/<slug>"
            string kind = "tags";
            string slug = c.Trim('/');

            int slash = slug.IndexOf('/');
            if (slash > 0)
            {
                string pre = slug.Substring(0, slash);
                slug = slug.Substring(slash + 1);
                kind = pre switch
                {
                    "cat" => "categories",
                    "model" => "models",
                    "channel" => "channels",
                    _ => "tags"
                };
            }

            url.Append(kind);
            url.Append("/");
            url.Append(slug.Trim('/'));
            url.Append("/");

            if (pg > 1)
            {
                url.Append(pg);
                url.Append("/");
            }

            return url.ToString();
        }

        url.Append(string.IsNullOrEmpty(sort) ? "latest-updates" : sort.Trim('/'));
        url.Append("/");

        if (pg > 1)
        {
            url.Append(pg);
            url.Append("/");
        }

        return url.ToString();
    }
    #endregion

    #region Playlist
    public static List<PlaylistItem> Playlist(string uri, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        var rx = Rx.Split("<div class=\"item", html, 1);
        if (rx.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(rx.Count);

        foreach (var row in rx.Rows())
        {
            var g = row.Groups("<a href=\"(?:https?://[^/]+)?/(videos/[^\"]+)\" title=\"([^\"]*)\"");

            if (string.IsNullOrWhiteSpace(g[1].Value))
                continue;

            var img = row.Groups("data-original=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img[1].Value))
                img = row.Groups("data-webp=\"([^\"]+)\"");

            var pl = new PlaylistItem()
            {
                video = $"{uri}?uri={g[1].Value}",
                name = HttpUtility.HtmlDecode(g[2].Value),
                picture = img[1].Value,
                quality = row.Match("<span class=\"is-hd[^\"]*\">([^<]+)</span>", trim: true),
                time = row.Match("<div class=\"duration\">([^<]+)</div>", trim: true),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "xas",
                    href = g[1].Value,
                    image = img[1].Value
                }
            };

            if (onplaylist != null)
                pl = onplaylist.Invoke(pl);

            playlists.Add(pl);
        }

        return playlists;
    }
    #endregion

    // Host bi chan o VN (TLS handshake timeout tu IP may) -> di qua worker relay
    // (env XASIAT_RELAY / XNHAU_RELAY).
    static readonly string relayBase = System.Environment.GetEnvironmentVariable("XASIAT_RELAY")?.TrimEnd('/')
        ?? System.Environment.GetEnvironmentVariable("XNHAU_RELAY")?.TrimEnd('/');

    public static string Relay(string url)
    {
        if (string.IsNullOrEmpty(relayBase) || string.IsNullOrEmpty(url)
            || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return url;
        if (url.StartsWith(relayBase, StringComparison.OrdinalIgnoreCase))
            return url;
        try
        {
            var u = new Uri(url);
            if (!u.Host.EndsWith("xasiat.com", StringComparison.OrdinalIgnoreCase))
                return url;
            return $"{relayBase}/{u.Host}{u.PathAndQuery}";
        }
        catch { return url; }
    }

    // uri detail: "videos/<id>/<slug>/" (tương đối) hoặc URL tuyệt đối.
    // Chặn SSRF: chỉ host xasiat.com.
    public static string DetailUrl(string host, string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        if (!uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            string path = uri.Trim('/');
            if (path.Length == 0)
                return null;
            return (host ?? "https://www.xasiat.com").TrimEnd('/') + "/" + path;
        }

        if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var u))
            return null;

        string h = u.Host.ToLowerInvariant();
        if (h != "xasiat.com" && !h.EndsWith(".xasiat.com"))
            return null;

        return uri;
    }

    #region Popup (giữ thẻ -> /xas/genres?uri= + "Related Videos")
    // Trang detail in khoi `<div class="info-content">` voi cac link
    // /categories/<slug>/, /tags/<slug>/, /models/<slug>/, /channels/<slug>/.
    public static List<(string kind, string slug, string name)> Chips(string html)
    {
        var list = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return list;

        int i = html.IndexOf("<div class=\"info-content\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return list;

        int end = html.IndexOf("</div>", i, StringComparison.OrdinalIgnoreCase);
        if (end < 0)
            return list;

        string region = html.Substring(i, end - i);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(region,
            "<a[^>]*href=\"(?:https?://[^\"]+)?/(categories|tags|models|channels)/([^\"/]+)/?\"[^>]*>([\\s\\S]{0,120}?)</a>",
            RegexOptions.IgnoreCase))
        {
            string kind = m.Groups[1].Value.ToLowerInvariant() switch
            {
                "categories" => "cat",
                "models" => "model",
                "channels" => "channel",
                _ => "tag"
            };

            string slug = m.Groups[2].Value.Trim();
            if (slug.Length == 0 || !seen.Add(kind + "/" + slug))
                continue;

            string name = HttpUtility.HtmlDecode(Regex.Replace(m.Groups[3].Value, "<[^>]+>", "")).Trim();
            if (name.Length == 0)
                name = slug.Replace('-', ' ');

            list.Add((kind, slug, name));
        }

        return list;
    }

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html, string self)
    {
        string s = html.ToString();
        int i = s.IndexOf("list_videos_related_videos_items", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return new List<PlaylistItem>();

        var rel = Playlist(route, s.AsSpan(i));
        if (rel == null)
            return new List<PlaylistItem>();

        if (!string.IsNullOrEmpty(self))
            rel = rel.Where(x => x.bookmark?.href == null ||
                !string.Equals(x.bookmark.href.TrimEnd('/'), self.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)).ToList();

        return rel;
    }
    #endregion

    #region Menu
    static readonly (string slug, string name)[] cats = new[]
    {
        ("asian", "Châu Á"),
        ("japanese", "Nhật Bản"),
        ("chinese", "Trung Quốc"),
        ("korean", "Hàn Quốc"),
        ("thai", "Thái Lan"),
        ("vietnamese", "Việt Nam"),
        ("indian", "Ấn Độ"),
        ("jav", "JAV có che"),
        ("jav-uncensored", "JAV không che"),
        ("amateur", "Nghiệp dư"),
        ("homemade", "Tại nhà"),
        ("cosplay", "Cosplay"),
        ("blowjob", "Khẩu giao"),
        ("anal", "Hậu môn"),
        ("hentai", "Hentai"),
        ("big-tits", "Ngực to"),
        ("cute", "Dễ thương"),
        ("teen", "Tuổi teen"),
        ("wife", "Vợ"),
        ("creampie", "Xuất tinh trong"),
        ("masturbation", "Thủ dâm"),
        ("student", "Sinh viên")
    };

    public static List<MenuItem> Menu(string host, string search, string sort, string c)
    {
        string url = $"{host}/xas";

        if (!string.IsNullOrEmpty(search))
        {
            string encodesearch = HttpUtility.UrlEncode(search);

            return new List<MenuItem>()
            {
                new MenuItem()
                {
                    title = "Tìm kiếm",
                    search_on = "search_on",
                    playlist_url = url,
                },
                new MenuItem()
                {
                    title = $"Sắp xếp: {SortName(sort)}",
                    playlist_url = "submenu",
                    submenu = new List<MenuItem>()
                    {
                        new("Mới nhất", $"{url}?c={c}&search={encodesearch}"),
                        new("Hay nhất", $"{url}?c={c}&sort=top-rated&search={encodesearch}"),
                        new("Phổ biến", $"{url}?c={c}&sort=most-popular&search={encodesearch}")
                    }
                }
            };
        }

        var memoryCache = HybridCache.GetMemory();
        string menuKey = $"Xasiat_menu_{host}_{sort}_{c}";

        if (memoryCache.TryGetValue(menuKey, out List<MenuItem> menu))
            return menu;

        menu = new List<MenuItem>(3)
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = url,
            },
            new MenuItem()
            {
                title = $"Sắp xếp: {SortName(sort)}",
                playlist_url = "submenu",
                submenu = new List<MenuItem>(3)
                {
                    new("Mới nhất", $"{url}?c={c}"),
                    new("Hay nhất", $"{url}?c={c}&sort=top-rated"),
                    new("Phổ biến", $"{url}?c={c}&sort=most-popular")
                }
            }
        };

        var catmenu = new List<MenuItem>(cats.Length + 1)
        {
            new("Tất cả", $"{url}?sort={sort}")
        };

        foreach (var cat in cats)
        {
            catmenu.Add(new MenuItem(cat.name, $"{url}?sort={sort}&c=tag/{cat.slug}"));
        }

        menu.Add(new MenuItem()
        {
            title = $"Danh mục: {catmenu.FirstOrDefault(i => i.playlist_url.EndsWith($"&c={c}"))?.title ?? "tất cả"}",
            playlist_url = "submenu",
            submenu = catmenu
        });

        if (CoreInit.conf.lowMemoryMode == false)
            memoryCache.Set(menuKey, menu, TimeSpan.FromDays(1));

        return menu;
    }

    static string SortName(string sort) => sort switch
    {
        "top-rated" => "hay nhất",
        "most-popular" => "phổ biến",
        _ => "mới nhất"
    };
    #endregion

    #region StreamLinks
    public static string StreamLinksUri(string host, string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        return $"{host}/{uri.TrimStart('/')}";
    }

    // Trang detail (KVS kt_player) in flashvars:
    //   video_url: '...'       + video_url_text: 'SD'
    //   video_alt_url: '...'   + video_alt_url_text: 'Best Quality'
    // Link co token v-acctoken nen phai tra nguyen URL, chi boc relay.
    public static Dictionary<string, string> StreamLinks(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        string alt = Rx.Match(html, "video_alt_url:\\s*'([^']+)'");
        string sd = Rx.Match(html, "video_url:\\s*'([^']+)'");

        var stream_links = new Dictionary<string, string>(3);

        if (!string.IsNullOrEmpty(alt))
            stream_links["Full HD"] = Relay(alt);

        if (!string.IsNullOrEmpty(sd))
            stream_links["SD"] = Relay(sd);

        return stream_links.Count > 0 ? stream_links : null;
    }
    #endregion
}
