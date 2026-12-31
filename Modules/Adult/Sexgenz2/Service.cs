using Shared;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.Services.Hybrid;
using Shared.Services.Pools;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace Sexgenz2;

public static class Sexgenz2To
{
    private static List<(string slug, string title)> _cats;
    private static DateTime _catsTime;

    public static string Uri(string host, string search, string sort, string c, int pg)
    {
        var url = StringBuilderPool.ThreadInstance;

        bool hasQuery = false;

        if (!string.IsNullOrWhiteSpace(search))
        {
            url.Append(host.TrimEnd('/'));
            url.Append("/?search=");
            url.Append(HttpUtility.UrlEncode(search));
            hasQuery = true;
        }
        else if (!string.IsNullOrEmpty(c))
        {
            string kind = "the-loai";
            string slug = c.Trim('/');

            int slash = slug.IndexOf('/');
            if (slash > 0)
            {
                string pre = slug.Substring(0, slash);
                if (pre == "country" || pre == "quoc-gia")
                    kind = "quoc-gia";
                else if (pre == "cat" || pre == "the-loai")
                    kind = "the-loai";

                slug = slug.Substring(slash + 1);
            }

            url.Append(host.TrimEnd('/'));
            url.Append('/').Append(kind).Append('/');
            url.Append(slug.Trim('/'));
            url.Append("/");
        }
        else
        {
            url.Append(host.TrimEnd('/'));
            url.Append("/danh-sach/phim-moi");
        }

        if (pg > 1)
        {
            url.Append(hasQuery ? "&page=" : "?page=");
            url.Append(pg);
        }

        return url.ToString();
    }

    public static List<PlaylistItem> Playlist(string uri, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty) return null;

        var rx = Rx.Split("<div class=\"flw-item\"", html);
        if (rx.Count == 0 || !html.ToString().Contains("/phim/"))
            return ParseRank(html, uri, onplaylist);

        var playlists = new List<PlaylistItem>(rx.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rx.Rows())
        {
            if (row.Contains("/phim/") == false)
                continue;

            string rowHtml = row.ToString();

            string link = row.Match("<a href=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(link) || !link.Contains("/phim/"))
                continue;

            if (link.StartsWith("/"))
                link = "https://x.sexgenz.blog" + link;

            if (!seen.Add(link))
                continue;

            string title = row.Match("title=\"([^\"]+)\"") ?? row.Match("<h3[^>]*>([^<]+)</h3>") ?? row.Match("alt=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = row.Match("data-original=\"([^\"]+)\"") ?? row.Match("data-src=\"([^\"]+)\"") ?? row.Match("src=\"([^\"]+\\.(?:jpg|jpeg|png|webp)[^\"]*)\"");
            if (!string.IsNullOrWhiteSpace(img) && img.StartsWith("/"))
                img = "https://x.sexgenz.blog" + img;

            // Card in badge chat luong: <div class="pick">HD</div>.
            // `pick sub` la quoc gia (Việt Nam), `pick time` de trong khi site
            // khong co thoi luong — chi lay div class chinh xac "pick".
            string quality = null;
            var mq = Regex.Match(rowHtml, "<div class=\"pick\">\\s*([^<]{1,12}?)\\s*</div>");
            if (mq.Success)
                quality = WebUtility.HtmlDecode(mq.Groups[1].Value).Trim();

            var pl = new PlaylistItem()
            {
                name = WebUtility.HtmlDecode(title).Trim(),
                video = $"{uri}?uri={WebUtility.UrlEncode(link)}",
                quality = string.IsNullOrEmpty(quality) ? null : quality,
                picture = img,
                json = true,
                related = true,
                bookmark = new Bookmark()
                {
                    site = "sgz2",
                    href = link,
                    image = img
                }
            };

            if (onplaylist != null)
                pl = onplaylist.Invoke(pl);

            playlists.Add(pl);
        }

        return playlists.Count > 0 ? playlists : ParseRank(html, uri, onplaylist);
    }

    // Trang the-loai khong co danh sach chinh nhung co khoi xep hang sx-rank
    // (20 the <li><a href=".../phim/..." title="..."><img src="...">).
    static List<PlaylistItem> ParseRank(ReadOnlySpan<char> html, string uri, Func<PlaylistItem, PlaylistItem> onplaylist)
    {
        var playlists = new List<PlaylistItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string text = html.ToString();
        int start = text.IndexOf("<ul class=\"sx-rank\"", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return playlists;

        int end = text.IndexOf("</ul>", start, StringComparison.OrdinalIgnoreCase);
        string region = text.Substring(start, end > start ? end - start : Math.Min(60000, text.Length - start));

        foreach (Match m in Regex.Matches(region,
            "<li>\\s*<a href=\"([^\"]+/phim/[^\"]+)\"[^>]*title=\"([^\"]+)\"[^>]*>(.*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string link = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
            if (link.StartsWith("/"))
                link = "https://x.sexgenz.blog" + link;
            if (!seen.Add(link))
                continue;

            string title = WebUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (string.IsNullOrWhiteSpace(title))
                continue;

            var im = Regex.Match(m.Groups[3].Value, "<img[^>]*src=\"([^\"]+)\"", RegexOptions.IgnoreCase);
            string img = im.Success ? WebUtility.HtmlDecode(im.Groups[1].Value).Trim() : null;
            if (!string.IsNullOrWhiteSpace(img) && img.StartsWith("/"))
                img = "https://x.sexgenz.blog" + img;

            var pl = new PlaylistItem()
            {
                name = title,
                video = $"{uri}?uri={WebUtility.UrlEncode(link)}",
                picture = img,
                json = true,
                related = true,
                bookmark = new Bookmark()
                {
                    site = "sgz2",
                    href = link,
                    image = img
                }
            };

            if (onplaylist != null)
                pl = onplaylist.Invoke(pl);

            playlists.Add(pl);
        }

        return playlists;
    }

    public static List<(string slug, string title)> GetCategories()
    {
        var now = DateTime.UtcNow;
        if (_cats != null && (now - _catsTime).TotalMinutes < 720)
            return _cats;

        try
        {
            var html = Http.Get("https://x.sexgenz.blog/", timeoutSeconds: 20).GetAwaiter().GetResult();
            if (!string.IsNullOrEmpty(html))
            {
                var cats = new List<(string slug, string title)>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                var matches = Regex.Matches(html, "<a[^>]*href=\"(?:/the-loai/|https://x\\.sexgenz\\.blog/the-loai/)([^\"]+)\"[^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                foreach (Match m in matches)
                {
                    string slug = WebUtility.HtmlDecode(m.Groups[1].Value.Trim().TrimEnd('/'));
                    string title = WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", "")).Trim();
                    if (string.IsNullOrEmpty(slug) || string.IsNullOrEmpty(title))
                        continue;
                    if (!seen.Add(slug))
                        continue;
                    cats.Add((slug, title));
                }

                if (cats.Count > 0)
                {
                    _cats = cats;
                    _catsTime = now;
                    return cats;
                }
            }
        }
        catch { }

        return GetFallbackCategories();
    }

    private static List<(string slug, string title)> GetFallbackCategories()
    {
        return new List<(string, string)>
        {
            ("jav-hd", "JAV HD"),
            ("loan-luan", "Loạn Luân"),
            ("tap-the", "Tập Thể"),
            ("hiep-dam", "Hiếp Dâm"),
            ("sexhd", "SexHD"),
            ("xvideos", "Xvideos"),
            ("khong-che", "Không Che"),
            ("vung-trom", "Vùng Trộm"),
            ("vietsub", "Vietsub"),
            ("pornhub", "Pornhub"),
            ("chau-au", "Châu Âu"),
            ("hoc-sinh", "Học Sinh"),
            ("han-quoc-18-", "Hàn Quốc 18+"),
            ("viet-nam-clip", "Việt Nam Clip"),
            ("hentai", "Hentai"),
        };
    }

    public static List<MenuItem> Menu(string host, string sort, string c)
    {
        string url = $"{host.TrimEnd('/')}/sgz2";
        var menu = new List<MenuItem>
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "sgz2",
                playlist_url = url,
            },
            new MenuItem()
            {
                title = $"Sắp xếp: {(string.IsNullOrEmpty(sort) ? "Mặc định" : sort)}",
                playlist_url = url,
            }
        };

        var cats = GetCategories();
        var submenu = new List<MenuItem>();
        foreach (var (slug, title) in cats)
        {
            submenu.Add(new MenuItem()
            {
                title = title,
                playlist_url = $"{url}?c={HttpUtility.UrlEncode(slug)}",
            });
        }

        menu.Add(new MenuItem()
        {
            title = "Thể loại",
            playlist_url = "submenu",
            submenu = submenu,
        });

        return menu;
    }

    // ===== POPUP: chip thể loại/quốc gia + phim tương tự =====
    // Detail có: breadcrumb -> /quoc-gia/<slug>, khối info -> /the-loai/<slug>
    // (link tuyệt đối sang host khác trong cùng network nên chỉ lấy path).
    public static List<(string kind, string slug, string name)> Chips(string html)
    {
        var list = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return list;

        // bỏ nav/sidebar: chỉ lấy từ vùng breadcrumb + watch-block
        int start = html.IndexOf("prebreadcrumb", StringComparison.OrdinalIgnoreCase);
        string body = start > 0 ? html.Substring(start) : html;

        int cut = body.IndexOf("Phim tương tự", StringComparison.OrdinalIgnoreCase);
        if (cut > 0)
            body = body.Substring(0, cut);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(body,
            "<a[^>]*href=\"(?:https?://[^\"]+)?/(the-loai|quoc-gia)/([^\"/]+)/?\"[^>]*>([^<]{1,60})</a>",
            RegexOptions.IgnoreCase))
        {
            string kind = m.Groups[1].Value == "quoc-gia" ? "country" : "cat";
            string slug = m.Groups[2].Value.Trim();
            if (slug.Length == 0 || !seen.Add(kind + "/" + slug))
                continue;

            string name = WebUtility.HtmlDecode(m.Groups[3].Value).Trim();
            list.Add((kind, slug, string.IsNullOrEmpty(name) ? slug : name));
        }

        return list;
    }

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html, string self)
    {
        int i = html.ToString().IndexOf("Phim tương tự", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return new List<PlaylistItem>();

        string region = html.Slice(i, Math.Min(120000, html.Length - i)).ToString();
        var rel = Playlist(route, region);

        if (rel == null)
            return new List<PlaylistItem>();

        if (!string.IsNullOrEmpty(self))
        {
            string selfPath = self.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? new Uri(self).AbsolutePath : self;

            rel = rel.Where(x => x.bookmark?.href != null &&
                x.bookmark.href.TrimEnd('/') != selfPath.TrimEnd('/') &&
                !x.bookmark.href.EndsWith(selfPath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return rel;
    }

    public static StreamItem StreamLinks(string html, string ehost, string host = null)
    {
        var stream_links = new StreamItem() { qualitys = new Dictionary<string, string>() };

        if (string.IsNullOrEmpty(html)) return stream_links;

        var matches = Regex.Matches(html, "data-link=\"(/storage/m3u8/[^\"]*?\\.m3u8[^\"]*)\"", RegexOptions.IgnoreCase);
        foreach (Match m in matches)
        {
            string m3u8 = m.Groups[1].Value;
            if (m3u8.StartsWith("/"))
                m3u8 = "https://x.sexgenz.blog" + m3u8;

            if (!stream_links.qualitys.ContainsKey("720p"))
                stream_links.qualitys["720p"] = m3u8;
        }

        if (stream_links.qualitys.Count == 0)
        {
            var m = Regex.Match(html, "https?://[^\">\\s]+\\.m3u8[^\"]*", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string m3u8 = m.Value;
                stream_links.qualitys["720p"] = m3u8;
            }
        }

        var embed = Regex.Match(html, "data-link=\"([^\"]*blogger\\.com/video\\.g\\?[^\"]+)\"[^>]*data-type=\"embed\"", RegexOptions.IgnoreCase);
        if (embed.Success)
            stream_links.qualitys["Blogger"] = $"{host?.TrimEnd('/')}/sgz2/blogger?token=" + WebUtility.UrlEncode(embed.Groups[1].Value);

        stream_links.recomends = new List<PlaylistItem>();
        return stream_links;
    }

    // Blogger /video.g?token=... tra HTML co googlevideo.com/videoplayback?...itag=18|22
    // (u003d/u0026 la JSON escape). Uu tien itag 22 (720p), fallback itag 18 (360p).
    public static string BloggerStream(string html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        string s = WebUtility.HtmlDecode(html)
            .Replace("\\u003d", "=").Replace("\\u0026", "&")
            .Replace("\\/", "/");
        var matches = Regex.Matches(s, @"https://r[^""\\]+-[a-z0-9\-]+\.googlevideo\.com/videoplayback\?[^""\\]+", RegexOptions.IgnoreCase);
        string itag18 = null;
        foreach (Match m in matches)
        {
            string url = m.Value;
            var q = HttpUtility.ParseQueryString(url.Contains('?') ? url.Substring(url.IndexOf('?') + 1) : "");
            string itag = q.Get("itag");
            if (itag == "22") return url;
            if (itag == "18" && itag18 == null) itag18 = url;
        }
        return itag18;
    }
}
