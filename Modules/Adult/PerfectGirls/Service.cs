using Shared;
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
using System.Web;

namespace PerfectGirls;

public static class PerfectGirlsTo
{
    public const string HOST = "https://www.perfectgirls.xxx";

    public static readonly (string key, string title)[] Sorts =
    {
        ("new", "Mới nhất"),
        ("popular", "Phổ biến"),
        ("trending", "Xu hướng"),
        ("viewed", "Xem nhiều"),
        ("rating", "Đánh giá cao"),
        ("duration", "Dài nhất")
    };

    public static string SortQuery(string sort)
    {
        return sort switch
        {
            "viewed" => "?sort_by=video_viewed&sort_order=desc",
            "rating" => "?sort_by=rating&sort_order=desc",
            "duration" => "?sort_by=duration&sort_order=desc",
            _ => null
        };
    }

    /// <summary>Phần path chứa listing (chưa có trang), dùng chung cho list và phân trang.</summary>
    public static string ListPath(string search, string sort, string c)
    {
        if (!string.IsNullOrWhiteSpace(search))
            return $"/search/{HttpUtility.UrlEncode(search.Trim())}/";

        if (!string.IsNullOrEmpty(c))
        {
            string slug = c.Trim();

            if (slug.StartsWith("cat/", StringComparison.OrdinalIgnoreCase))
                return "/tags/" + slug.Substring(4).Trim('/') + "/";

            if (slug.StartsWith("tag/", StringComparison.OrdinalIgnoreCase))
                return "/tags/" + slug.Substring(4).Trim('/') + "/";

            if (slug.StartsWith("ch/", StringComparison.OrdinalIgnoreCase))
                return "/channels/" + slug.Substring(3).Trim('/') + "/";

            if (slug.StartsWith("ps/", StringComparison.OrdinalIgnoreCase))
                return "/pornstars/" + slug.Substring(3).Trim('/') + "/";

            return "/tags/" + slug.Trim('/') + "/";
        }

        if (sort == "popular")
            return "/popular/";

        if (sort == "trending")
            return "/trending/";

        return "/";
    }

    public static string Uri(string host, string search, string sort, string c, int pg)
    {
        string path = ListPath(search, sort, c);

        var url = StringBuilderPool.ThreadInstance;
        url.Append(host.TrimEnd('/'));

        if (pg > 1)
        {
            if (path == "/")
            {
                url.Append('/').Append(pg).Append('/');
            }
            else
            {
                url.Append(path);
                url.Append(pg).Append('/');
            }
        }
        else
        {
            url.Append(path);
        }

        string sq = string.IsNullOrEmpty(c) && string.IsNullOrWhiteSpace(search) ? SortQuery(sort) : null;
        if (sq != null)
            url.Append(sq);

        return url.ToString();
    }

    public static List<PlaylistItem> Playlist(string uri, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty) return null;

        int start = html.IndexOf("<div id=\"custom_list_videos_custom_videos_items\"");
        string source = start >= 0 ? html.Slice(start).ToString() : html.ToString();

        var cards = Regex.Split(source, "<div class=\"\\s*item thumb-bl thumb-bl-video");
        if (cards.Length <= 1)
            return new List<PlaylistItem>();

        var playlists = new List<PlaylistItem>(cards.Length);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 1; i < cards.Length; i++)
        {
            string row = cards[i];

            var mlink = Regex.Match(row, "<a href=\"(/video/(\\d+)/)\" title=\"([^\"]*)\"");
            if (!mlink.Success)
                continue;

            string href = mlink.Groups[1].Value;
            string title = WebUtility.HtmlDecode(mlink.Groups[3].Value).Trim();
            if (string.IsNullOrWhiteSpace(title) || !seen.Add(href))
                continue;

            string img = null;
            var mimg = Regex.Match(row, "data-original=\"(https?://[^\"]+)\"");
            if (mimg.Success)
                img = mimg.Groups[1].Value;

            string duration = null;
            var mdur = Regex.Match(row, "fa-clock-o\"></i>\\s*<span>([^<]{1,20})</span>");
            if (mdur.Success)
                duration = mdur.Groups[1].Value.Trim();

            var pl = new PlaylistItem()
            {
                name = title,
                video = $"{uri}?uri={WebUtility.UrlEncode(HOST + href)}",
                time = string.IsNullOrEmpty(duration) ? null : duration,
                picture = img,
                json = true,
                related = true,
                bookmark = new Bookmark()
                {
                    site = "pgs",
                    href = HOST + href,
                    image = img
                }
            };

            if (onplaylist != null)
                pl = onplaylist.Invoke(pl);

            playlists.Add(pl);
        }

        return playlists;
    }

    /// <summary>
    /// Site dùng phân trang kiểu "cửa sổ trượt": không có trang cuối tuyệt đối, chỉ có
    /// pagination-next và pagination-dots. Khi còn next thì trả pg+1 để SISI còn trang kế.
    /// </summary>
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty) return pg;

        string s = html.ToString();
        int i = s.IndexOf("class=\"pages-bl", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            i = s.IndexOf("class='pages-bl", StringComparison.OrdinalIgnoreCase);

        string block = i >= 0 ? s.Substring(i, Math.Min(3000, s.Length - i)) : s;

        // có trang cuối tuyệt đối (một số listing đặc biệt)
        var m = Regex.Match(block, "pagination-last\"><a[^>]*>\\s*(\\d{1,6})\\s*</a>", RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int last) && last >= pg)
            return last;

        if (block.IndexOf("pagination-next", StringComparison.OrdinalIgnoreCase) >= 0)
            return pg + 1;

        return pg;
    }

    // ===== taxonomy =====

    static readonly HashSet<string> NavSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "videos", "updated", "abc", "rank", "new", "top", "all", "best"
    };

    /// <summary>Chỉ nhận chữ Latin (menu SISI: tiếng Việt hoặc tiếng Anh, không CJK/Cyrillic/Thái).</summary>
    static bool IsLatin(string s)
    {
        foreach (char ch in s)
        {
            if (ch < 128) continue;
            if (ch >= '\u00C0' && ch <= '\u024F') continue;   // Latin-1 supplement + Extended-A/B
            if (ch >= '\u1E00' && ch <= '\u1EFF') continue;   // Latin Extended Additional (tiếng Việt)
            if (ch == '\u0110' || ch == '\u0111') continue;   // Đ đ
            return false;
        }
        return true;
    }

    static List<(string slug, string title)> ScanCards(string html, string section)
    {
        var list = new List<(string, string)>();
        if (string.IsNullOrEmpty(html)) return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string hrefTag = "href=\"/" + section + "/";
        string titleTag = "title=\"";
        string altTag = "alt=\"";

        foreach (Match m in Regex.Matches(html, "<a\\b([^>]*)>", RegexOptions.IgnoreCase))
        {
            string attrs = m.Groups[1].Value;
            int h = attrs.IndexOf(hrefTag, StringComparison.OrdinalIgnoreCase);
            if (h < 0) continue;

            int hstart = h + hrefTag.Length;
            int hend = attrs.IndexOf('"', hstart);
            if (hend <= hstart) continue;

            string slug = attrs.Substring(hstart, hend - hstart).TrimEnd('/');
            if (slug.Length == 0 || slug.Contains('/') || slug.Contains('?')) continue;
            if (slug.All(char.IsDigit)) continue;
            if (NavSlugs.Contains(slug) || !seen.Add(slug)) continue;

            string title = null;
            int t = attrs.IndexOf(titleTag, StringComparison.OrdinalIgnoreCase);
            if (t >= 0)
            {
                t += titleTag.Length;
                int e = attrs.IndexOf('"', t);
                if (e > t) title = attrs.Substring(t, e - t);
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                int a = attrs.IndexOf(altTag, StringComparison.OrdinalIgnoreCase);
                if (a >= 0)
                {
                    a += altTag.Length;
                    int e = attrs.IndexOf('"', a);
                    if (e > a) title = attrs.Substring(a, e - a);
                }
            }

            if (string.IsNullOrWhiteSpace(title))
                title = slug.Replace('-', ' ');

            title = WebUtility.HtmlDecode(title).Trim();
            if (title.Length == 0 || title.Length > 60) continue;

            // menu SISI: chỉ tiếng Việt hoặc tiếng Anh
            if (!IsLatin(title)) continue;

            list.Add((slug, title));
        }

        return list;
    }

    public static List<(string slug, string title)> Tags()
    {
        var list = new List<(string, string)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string html = null;
        try { html = Http.Get(HOST + "/tags/", timeoutSeconds: 25).GetAwaiter().GetResult(); }
        catch { }

        if (string.IsNullOrEmpty(html))
            return list;

        // <a class="item" href="/tags/1080-hd/"><i class="fa fa-tag"></i> 1080 hd (306)</a>
        foreach (Match m in Regex.Matches(html, "<a class=\"item\"[^>]*href=\"/tags/([a-z0-9\\-]+)/\"[^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string slug = m.Groups[1].Value;
            string title = WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ")).Trim();
            title = Regex.Replace(title, "\\s*\\(\\d+\\)\\s*$", "").Trim();
            if (title.Length == 0 || title.Length > 48) continue;
            if (!IsLatin(title)) continue;
            if (!seen.Add(slug)) continue;
            list.Add((slug, title));
        }

        return list;
    }

    public static List<(string slug, string title)> Channels()
    {
        string html = null;
        try { html = Http.Get(HOST + "/channels/", timeoutSeconds: 25).GetAwaiter().GetResult(); }
        catch { }
        return ScanCards(html, "channels");
    }

    public static List<(string slug, string title)> Pornstars()
    {
        string html = null;
        try { html = Http.Get(HOST + "/pornstars/", timeoutSeconds: 25).GetAwaiter().GetResult(); }
        catch { }
        return ScanCards(html, "pornstars");
    }

    // ===== menu =====

    public static List<MenuItem> Menu(string host, string sort, string c)
    {
        string url = $"{host.TrimEnd('/')}/perfectgirls";

        var menu = new List<MenuItem>
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "perfectgirls",
                playlist_url = url
            }
        };

        if (string.IsNullOrWhiteSpace(c))
        {
            string cur = string.IsNullOrEmpty(sort) ? "new" : sort;
            var subs = new List<MenuItem>();
            foreach (var (key, title) in Sorts)
            {
                subs.Add(new MenuItem()
                {
                    title = title,
                    playlist_url = $"{url}?sort={key}"
                });
            }

            menu.Add(new MenuItem()
            {
                title = $"Sắp xếp: {Sorts.FirstOrDefault(x => x.key == cur).title ?? "Mới nhất"}",
                playlist_url = "submenu",
                submenu = subs
            });
        }

        var tags = Tags();
        if (tags.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = "Thẻ",
                playlist_url = "submenu",
                submenu = Bucket(tags, "cat", url, 300)
            });
        }

        var channels = Channels();
        if (channels.Count > 0)
        {
            var subs = channels.Select(x => new MenuItem()
            {
                title = x.title,
                playlist_url = $"{url}?c=ch/{HttpUtility.UrlEncode(x.slug)}"
            }).ToList();

            menu.Add(new MenuItem()
            {
                title = "Kênh",
                playlist_url = "submenu",
                submenu = subs
            });
        }

        var models = Pornstars();
        if (models.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = "Diễn viên",
                playlist_url = "submenu",
                submenu = Bucket(models, "ps", url, 300)
            });
        }

        return menu;
    }

    static List<MenuItem> Bucket(List<(string slug, string title)> items, string prefix, string url, int size)
    {
        var list = new List<MenuItem>();

        if (items.Count <= size)
        {
            foreach (var (slug, title) in items)
            {
                list.Add(new MenuItem()
                {
                    title = title,
                    playlist_url = $"{url}?c={prefix}/{HttpUtility.UrlEncode(slug)}"
                });
            }
            return list;
        }

        for (int i = 0; i < items.Count; i += size)
        {
            var chunk = items.Skip(i).Take(size).ToList();
            list.Add(new MenuItem()
            {
                title = $"{chunk[0].title[0]} … {chunk[chunk.Count - 1].title[0]}",
                playlist_url = "submenu",
                submenu = chunk.Select(x => new MenuItem()
                {
                    title = x.title,
                    playlist_url = $"{url}?c={prefix}/{HttpUtility.UrlEncode(x.slug)}"
                }).ToList()
            });
        }

        return list;
    }

    // ===== popup =====

    public static List<(string kind, string slug, string name)> Chips(string html)
    {
        var list = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return list;

        int i = html.IndexOf("id=\"player_wrap\"", StringComparison.OrdinalIgnoreCase);
        int start = i > 0 ? i : 0;
        int cut = html.IndexOf("custom_list_videos_custom_related_videos", start, StringComparison.OrdinalIgnoreCase);
        string body = cut > start ? html.Substring(start, cut - start) : html.Substring(start);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(body, "href=\"(/tags/([a-z0-9\\-]+)/)\"[^>]*>(?:\\s*<[^>]+>)*\\s*([^<]{1,50})", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[2].Value;
            string name = WebUtility.HtmlDecode(Regex.Replace(m.Groups[3].Value, "<[^>]+>", "")).Trim();
            if (name.Length == 0) name = slug;
            if (!seen.Add("cat/" + slug)) continue;
            list.Add(("cat", slug, name));
        }

        foreach (Match m in Regex.Matches(body, "href=\"(/channels/([a-z0-9\\-]+)/)\"[^>]*>(?:\\s*<[^>]+>)*\\s*([^<]{1,60})", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[2].Value;
            string name = WebUtility.HtmlDecode(Regex.Replace(m.Groups[3].Value, "<[^>]+>", "")).Trim();
            if (name.Length == 0) name = slug;
            if (!seen.Add("ch/" + slug)) continue;
            list.Add(("ch", slug, name));
        }

        foreach (Match m in Regex.Matches(body, "href=\"(/pornstars/([a-z0-9\\-]+)/)\"[^>]*>(?:\\s*<[^>]+>)*\\s*([^<]{1,60})", RegexOptions.IgnoreCase))
        {
            string slug = m.Groups[2].Value;
            string name = WebUtility.HtmlDecode(Regex.Replace(m.Groups[3].Value, "<[^>]+>", "")).Trim();
            if (name.Length == 0) name = slug;
            if (!seen.Add("ps/" + slug)) continue;
            list.Add(("ps", slug, name));
        }

        return list;
    }

    public static List<PlaylistItem> PlaylistRelated(string route, string html, string self)
    {
        if (string.IsNullOrEmpty(html))
            return new List<PlaylistItem>();

        int i = html.IndexOf("custom_list_videos_custom_related_videos_items", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return new List<PlaylistItem>();

        int end = html.IndexOf("</body>", i, StringComparison.OrdinalIgnoreCase);
        string region = end > i ? html.Substring(i, end - i) : html.Substring(i);

        var rel = Playlist(route, region);

        if (rel == null)
            return new List<PlaylistItem>();

        if (!string.IsNullOrEmpty(self))
        {
            string selfPath = self.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? new Uri(self).AbsolutePath : self;

            rel = rel.Where(x => x.bookmark?.href != null &&
                !x.bookmark.href.EndsWith(selfPath.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase) &&
                x.bookmark.href.TrimEnd('/') != selfPath.TrimEnd('/')).ToList();
        }

        return rel;
    }

    // ===== stream =====

    public static StreamItem StreamLinks(string html)
    {
        var stream_links = new StreamItem() { qualitys = new Dictionary<string, string>(), recomends = new List<PlaylistItem>() };

        if (string.IsNullOrEmpty(html))
            return stream_links;

        foreach (Match m in Regex.Matches(html, "<source\\s+src=\"(https?://[^\"]+?/get_file/[^\"]+\\.mp4/?)\"[^>]*?label=\"(\\d{3,4}p)\"", RegexOptions.IgnoreCase))
        {
            string src = m.Groups[1].Value;
            string label = m.Groups[2].Value;
            if (!stream_links.qualitys.ContainsKey(label))
                stream_links.qualitys[label] = src;
        }

        if (stream_links.qualitys.Count == 0)
        {
            foreach (Match m in Regex.Matches(html, "<source\\s+src=\"(https?://[^\"]+/get_file/[^\"]+\\.mp4/?)\"", RegexOptions.IgnoreCase))
            {
                string src = m.Groups[1].Value;
                if (src.Contains("_preview")) continue;
                stream_links.qualitys["auto"] = src;
                break;
            }
        }

        return stream_links;
    }
}
