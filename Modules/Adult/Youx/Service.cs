using Microsoft.Extensions.Caching.Memory;
using Shared;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.Services.HTML;
using Shared.Services.Hybrid;
using Shared.Services.Pools;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace Youx;

public static class YouxTo
{
    #region Sort
    // ĐO 2026-12-14:
    //  home    : /?order=date (mặc định, mới nhất) | /?order=popular  -> thứ tự KHÁC (3227385 vs 3220839)
    //  trang   : /2/?order=date  -> khác trang 1 (KHÔNG dùng ?page=2, nó trả lại trang 1)
    //  tag     : /tag/<slug>/video/ | /tag/<slug>/video/?order=date | ?order=popular
    //            /tag/<slug>/video/2/  -> trang 2
    //  search  : /search/?q=<q>  -> 302 sang /tag/<slug>/ (search thật chất là tag lookup)
    static readonly (string id, string name)[] Sorts =
    {
        ("date",    "Mới nhất"),
        ("popular", "Xem nhiều nhất")
    };

    public static (string id, string name)[] SortsFor(string search, string t)
    {
        // search bị redirect sang tag -> sort không giữ; để menu sort cho home và tag
        if (!string.IsNullOrWhiteSpace(search))
            return null;

        return Sorts;
    }

    public static string ClampSort(string sort, string search, string t)
    {
        var ok = SortsFor(search, t);
        if (ok == null)
            return "date";

        if (!string.IsNullOrWhiteSpace(sort))
        {
            sort = sort.Trim().ToLowerInvariant();
            foreach (var s in ok)
                if (s.id == sort)
                    return sort;
        }

        return "date";
    }

    public static string SortLabel(string sort)
    {
        foreach (var s in Sorts)
            if (s.id == (sort ?? ""))
                return s.name;

        return "Mới nhất";
    }
    #endregion

    #region Uri
    public static string Uri(string host, string search, string sort, int pg, string t = null)
    {
        var url = StringBuilderPool.ThreadInstance;

        url.Append(host);

        if (!string.IsNullOrWhiteSpace(search))
        {
            // search -> site redirect sang /tag/<slug>/, giữ ?q= để server tự xử lý
            url.Append("/search/?q=");
            url.Append(HttpUtility.UrlEncode(search));
            return url.ToString();
        }

        if (!string.IsNullOrEmpty(t))
        {
            url.Append("/tag/");
            url.Append(t);
            url.Append("/video/");
        }
        else
        {
            url.Append("/");
        }

        if (pg > 1)
        {
            url.Append(pg);
            url.Append("/");
        }

        if (!string.IsNullOrEmpty(sort))
        {
            url.Append("?order=");
            url.Append(sort);
        }

        return url.ToString();
    }
    #endregion

    #region Playlist
    // Card thật của site (ĐO 2026-12-14 từ /?order=date):
    //  <div class="xrotator-thumbs-item xrotator-thumbs-item-x1 thumb thumb_bordered">
    //    <a class="thumb__link js-pop js-newtab" href="/hit/<id>/0/?url=<ENC 2 LẦN>" data-id="3227385">
    //      <span class="thumb__img-wrapper" ...>
    //        <img data-src="<thumb>" ... alt="<alt>"/>
    //      </span>
    //      <div class="xrotator-thumbs-item-label">►&nbsp;5:24</div>   <-- duration
    //    </a>
    //    <div class="xrotator-thumbs-item-data">
    //      <span class="left">TITLE</span>
    //      <span class="left" ...>18 hours ago</span>                <-- time
    //      <span class="left" ...><a href="/tag/pornalin/">Pornalin</a></span>
    //    </div>
    //  </div>
    const string CardPattern = "<div class=\"xrotator-thumbs-item[ \"]";
    const string HitPattern = "href=\"/hit/[0-9]+/0/\\?url=([^\"]+?)(?:&amp;tag=[^\"]*)?\"";
    const string ImgPattern = "data-src=\"([^\"]+)\"";
    const string RelHrefPattern = "href=\"(https?://[^\"]*?/videos/video[0-9]+/[^\"]+)\"";
    // title = <span class="left">...</span> ĐẦU TIÊN trong xrotator-thumbs-item-data
    const string TitlePattern = "xrotator-thumbs-item-data\">\\s*<span class=\"left\">([^<]+)</span>";
    // time = span.left thứ hai (vd "18 hours ago")
    const string TimePattern = "xrotator-thumbs-item-data\">\\s*<span class=\"left\">[^<]+</span>\\s*<span class=\"left\"[^>]*>([^<]+)</span>";
    // duration = "►&nbsp;5:24"
    const string DurPattern = "xrotator-thumbs-item-label\">[^0-9]*([0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        var playlists = new List<PlaylistItem>(60);

        foreach (var row in Rx.Split(CardPattern, html).Rows())
        {
            string enc = row.Match(HitPattern);

            string videoUrl;

            if (!string.IsNullOrWhiteSpace(enc))
            {
                // url= được encode 2 lớp (%25xx) -> decode 2 lần
                videoUrl = HttpUtility.UrlDecode(HttpUtility.UrlDecode(enc));
            }
            else
            {
                // block/related dùng href tuyệt đối thay vì /hit/...?url=
                videoUrl = row.Match(RelHrefPattern);
            }

            if (string.IsNullOrWhiteSpace(videoUrl))
                continue;

            string uri = ToLocalUri(videoUrl);
            if (string.IsNullOrWhiteSpace(uri))
                continue;

            string img = row.Match(ImgPattern) ?? string.Empty;

            string name = HttpUtility.HtmlDecode(row.Match(TitlePattern) ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(name))
                name = HttpUtility.HtmlDecode(row.Match("alt=\"([^\"]+)\"") ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(name))
                continue;

            // time: ưu tiên duration site in (►5:24); không có thì lấy nhãn thời gian
            string time = row.Match(DurPattern);
            if (string.IsNullOrEmpty(time))
                time = row.Match(TimePattern)?.Trim();

            var pl = new PlaylistItem()
            {
                name = name,
                video = $"{route}?uri={HttpUtility.UrlEncode(uri)}",
                picture = img,
                time = string.IsNullOrWhiteSpace(time) ? null : time,
                quality = null,
                json = true,
                related = true,
                bookmark = new Bookmark()
                {
                    site = "youx",
                    href = uri,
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
    /// Chỉ nhận video nội bộ youx.xxx. List còn trỏ sang pornalin.com / xxxdessert.com
    /// (aggregator) - bỏ qua, không resolve được bằng module này.
    /// </summary>
    /// <summary>
    /// Trang detail không render card related; site nạp động qua
    /// &lt;div class="js-related" data-url="/block/related?tag...">&lt;/div>
    /// </summary>
    public static string RelatedUrl(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        string url = Rx.Match(html, "js-related\"\\s+data-url=\"([^\"]+)\"").ToString();
        if (string.IsNullOrWhiteSpace(url))
            return null;

        return System.Net.WebUtility.HtmlDecode(url.Trim());
    }

    /// <summary>
    /// Trang detail không render sẵn card related; site nạp động qua
    /// &lt;div class="js-related" data-url="/block/related?tag...">. Hàm này mở trang
    /// detail (hoặc nhận HTML đã có), gọi endpoint đó rồi parse card.
    /// </summary>
    public static async Task<List<PlaylistItem>> Related(HttpHydra http, string route, string host,
        string uri, Func<string, Task<string>> fallback = null, string pageHtml = null)
    {
        if (string.IsNullOrWhiteSpace(uri) && string.IsNullOrEmpty(pageHtml))
            return null;

        if (string.IsNullOrEmpty(pageHtml))
        {
            string pageUrl = $"{host.TrimEnd('/')}/{uri.Trim('/')}/";

            await http.GetSpan(pageUrl, html => pageHtml = html.ToString(), addheaders: null);

            if ((string.IsNullOrEmpty(pageHtml) || !pageHtml.Contains("js-related", StringComparison.Ordinal))
                && fallback != null)
            {
                try { pageHtml = await fallback(pageUrl); } catch { }
            }
        }

        if (string.IsNullOrEmpty(pageHtml))
            return null;

        string relUrl = RelatedUrl(pageHtml);
        if (string.IsNullOrWhiteSpace(relUrl))
            return null;

        string full = relUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? relUrl
            : $"{host.TrimEnd('/')}/{relUrl.TrimStart('/')}";

        string relHtml = null;
        try
        {
            await http.GetSpan(full, html => relHtml = html.ToString(), addheaders: null);
        }
        catch { }

        if (string.IsNullOrEmpty(relHtml) && fallback != null)
        {
            try { relHtml = await fallback(full); } catch { }
        }

        if (string.IsNullOrEmpty(relHtml))
            return null;

        var list = Playlist(route, relHtml);

        // GetSpan không kèm header dễ bị Cloudflare trả trang challenge (200 nhưng
        // không có card). Khi đó thử lại bằng fallback có header trình duyệt.
        if ((list == null || list.Count == 0) && fallback != null)
        {
            string retry = null;
            try { retry = await fallback(full); } catch { }

            if (!string.IsNullOrEmpty(retry))
            {
                var again = Playlist(route, retry);
                if (again != null && again.Count > 0)
                    list = again;
            }
        }

        return list;
    }

    public static string ToLocalUri(string absolute)
    {
        if (string.IsNullOrWhiteSpace(absolute))
            return null;

        if (!System.Uri.TryCreate(absolute, UriKind.Absolute, out var u))
            return null;

        if (!u.Host.EndsWith("youx.xxx", StringComparison.OrdinalIgnoreCase))
            return null;

        string path = u.AbsolutePath.Trim('/');
        return string.IsNullOrEmpty(path) ? null : path + "/";
    }
    #endregion

    #region Chips
    public static List<(string kind, string slug, string name)> Chips(ReadOnlySpan<char> html)
    {
        var list = new List<(string kind, string slug, string name)>(40);

        if (html.IsEmpty)
            return list;

        // Tag trong trang detail: <a href="/tag/<slug>/" ...>NAME</a>
        foreach (var m in Regex.Matches(html.ToString(), "<a[^>]+href=\"/tag/([^\"'/]+)/\"[^>]*>([^<]+)</a>").Cast<Match>())
        {
            string slug = m.Groups[1].Value;
            string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();

            if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name))
                continue;

            if (list.Any(i => i.slug == slug))
                continue;

            list.Add(("tag", slug, name));
        }

        return list;
    }
    #endregion

    #region Menu
    public static List<MenuItem> Menu(string host, string search, string sort, string t = null, bool allowSort = true)
    {
        host = string.IsNullOrWhiteSpace(host) ? string.Empty : host.TrimEnd('/');
        string url = host + "/youx";

        var menu = new List<MenuItem>(3)
        {
            new MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = url,
            }
        };

        var sorts = allowSort ? SortsFor(search, t) : null;

        if (sorts != null)
        {
            string link(string s)
            {
                string q = string.IsNullOrWhiteSpace(t)
                    ? ""
                    : "t=" + HttpUtility.UrlEncode(t);

                return q.Length == 0
                    ? $"{url}?sort={s}"
                    : $"{url}?{q}&sort={s}";
            }

            menu.Add(new MenuItem()
            {
                title = $"Sắp xếp: {SortLabel(sort)}",
                playlist_url = "submenu",
                submenu = Enumerable.ToList(Enumerable.Select(sorts, s => new MenuItem(s.name, link(s.id))))
            });
        }

        menu.Add(new MenuItem()
        {
            title = "Danh sách",
            playlist_url = "submenu",
            submenu = new List<MenuItem>(3)
            {
                new("Mới nhất", $"{url}?sort=date"),
                new("Xem nhiều nhất", $"{url}?sort=popular")
            }
        });

        var tags = TagMenu(url);
        if (tags.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = string.IsNullOrEmpty(t) ? "Thẻ" : $"Thẻ: {t}",
                playlist_url = "submenu",
                submenu = tags
            });
        }

        return menu;
    }

    /// <summary>
    /// /tags/ in ra ~900 tag. Chia nhỏ ≤300 mỗi submenu (skill §9a) và cache 12h.
    /// </summary>
    static List<MenuItem> TagMenu(string url)
    {
        var memoryCache = HybridCache.GetMemory();
        string key = $"Youx_tags_{url}";

        if (!memoryCache.TryGetValue(key, out List<MenuItem> cached))
            cached = null;

        if (cached != null)
            return cached;

        var list = new List<MenuItem>(300);

        try
        {
            var http = new System.Net.Http.HttpClient();
            var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, "https://www.youx.xxx/tags/");
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            req.Headers.TryAddWithoutValidation("Referer", "https://www.youx.xxx/");

            using var res = http.Send(req);
            if (res.IsSuccessStatusCode)
            {
                string html = res.Content.ReadAsStringAsync().GetAwaiter().GetResult();

                foreach (var m in Regex.Matches(html, "href=\"/tag/([^\"'/]+)/\"[^>]*>([^<]+)</a>").Cast<Match>())
                {
                    string slug = m.Groups[1].Value;
                    string name = HttpUtility.HtmlDecode(m.Groups[2].Value).Trim();

                    if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name))
                        continue;

                    if (list.Any(i => i.playlist_url.EndsWith($"t={slug}")))
                        continue;

                    list.Add(new MenuItem(name, $"{url}?t={HttpUtility.UrlEncode(slug)}"));

                    if (list.Count >= 300)
                        break;
                }
            }
        }
        catch { }

        if (list.Count > 0 && CoreInit.conf.lowMemoryMode == false)
            memoryCache.Set(key, list, TimeSpan.FromHours(12));

        return list;
    }
    #endregion

    #region StreamLinks
    public static async Task<StreamItem> StreamLinks(HttpHydra http, string route, string host, string uri,
        Func<string, Task<string>> fallback = null)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        string pageHtml = null;
        await http.GetSpan($"{host}/{uri}", html => pageHtml = html.ToString(),
            addheaders: null);

        if (string.IsNullOrEmpty(pageHtml) && fallback != null)
        {
            try { pageHtml = await fallback($"{host}/{uri}"); } catch { }
        }

        if (string.IsNullOrEmpty(pageHtml))
            return null;

        var span = pageHtml.AsSpan();

        // video_url: MP4 trực tiếp, đã kèm token /?br=NNNN
        string mp4 = Rx.Match(span, "video_url[\"']?\\s*[:=]\\s*[\"']([^\"']+)").ToString();
        string hd = Rx.Match(span, "video_url_hd[\"']?\\s*[:=]\\s*[\"']?([0-9]+)").ToString();

        if (string.IsNullOrWhiteSpace(mp4))
            return null;

        mp4 = mp4.Replace("\\/", "/");

        // youx.xxx 302 -> CDN (cdn*.youx1.bhcont.com) co token secure=. CDN cuoi
        // moi co Access-Control-Allow-Origin: * (CDN goc thi khong), nen phai
        // resolve redirect roi tra URL cuoi cho client. .NET TLS bi Cloudflare
        // chan -> resolve bang curl_cffi (process python, giong Gapedk).
        string final = await ResolveFinalAsync(mp4);
        if (!string.IsNullOrWhiteSpace(final))
            mp4 = final;

        var qualitys = new Dictionary<string, string>(2);

        if (hd == "1")
            qualitys.TryAdd("HD", mp4);
        else
            qualitys.TryAdd("SD", mp4);

        // related KHÔNG nằm trong HTML trang detail; site tự nạp /block/related?tag=...
        var recomends = await Related(http, route, host, uri, fallback, pageHtml);

        return new StreamItem()
        {
            qualitys = qualitys,
            recomends = recomends
        };
    }
    #endregion

    #region ResolveFinal
    const string ResolveSource = """
import sys
from curl_cffi import requests

u = sys.argv[1]
try:
    s = requests.Session(impersonate="chrome124")
    r = s.get(u, headers={"Referer": "https://www.youx.xxx/"}, timeout=20, stream=True)
    if r.status_code == 200 and "video" in (r.headers.get("content-type") or ""):
        print(r.url)
    else:
        sys.exit(1)
    r.close()
except Exception:
    sys.exit(1)
""";

    static async Task<string> ResolveFinalAsync(string url)
    {
        try
        {
            string script = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "youx_mp4.py");

            if (!System.IO.File.Exists(script) || new System.IO.FileInfo(script).Length < 100)
                System.IO.File.WriteAllText(script, ResolveSource);

            var psi = new System.Diagnostics.ProcessStartInfo
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            psi.Environment.Remove("LD_PRELOAD");
            psi.Environment.Remove("LD_LIBRARY_PATH");
            psi.Environment["PATH"] = "/data/data/com.termux/files/usr/bin:/system/bin";

            string py = "/data/data/com.termux/files/usr/bin/python3";
            psi.FileName = System.IO.File.Exists(py) ? py : "python3";
            psi.ArgumentList.Add(script);
            psi.ArgumentList.Add(url);

            using var p = System.Diagnostics.Process.Start(psi);
            if (p == null)
                return null;

            string stdout = await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();

            stdout = stdout?.Trim();
            if (p.ExitCode != 0 || string.IsNullOrEmpty(stdout)
                || !stdout.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return null;

            return stdout;
        }
        catch (Exception ex)
        {
            try { System.IO.File.AppendAllText("/data/data/com.termux/files/home/.cache/youx_err.log", DateTime.Now + " " + ex + "\n"); } catch { }
            return null;
        }
    }
    #endregion
}