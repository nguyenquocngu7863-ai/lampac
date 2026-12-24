using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web;

namespace SexPhim;

public class SexPhimController : BaseSisiController
{
    public SexPhimController() : base(ModInit.conf) { }

    static List<HeadersModel> FetchHeaders()
    {
        return HeadersModel.Init(
            ("User-Agent", SpbTo.ChromeUA),
            ("Accept-Language", "vi-VN,vi;q=0.9,en;q=0.8"),
            ("Referer", SpbTo.SiteHost + "/")
        );
    }

    // Site tra 502 tu Cloudflare khi thieu/ lech host hoac origin chop -> thu 2 vong.
    async Task<string> GetPageAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        var headers = FetchHeaders();
        string last = null;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(500);

            string a = null, b = null;

            var t1 = Task.Run(async () =>
            {
                try
                {
                    await httpHydra.GetSpan(url, span => { a = span.ToString(); }, addheaders: headers);
                }
                catch { }
            });

            var t2 = Task.Run(async () =>
            {
                try
                {
                    b = await Http.Get(url, timeoutSeconds: 12, httpversion: init.httpversion, proxy: proxy, headers: headers);
                }
                catch { }
            });

            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < deadline)
            {
                if ((!string.IsNullOrEmpty(a) && a.Length >= 1000) || (!string.IsNullOrEmpty(b) && b.Length >= 1000))
                    break;
                if (t1.IsCompleted && t2.IsCompleted)
                    break;
                await Task.Delay(200);
            }

            last = !string.IsNullOrEmpty(a) && a.Length >= 1000 ? a : b;

            if (!SpbTo.IsBlocked(last))
                return last;
        }

        return last;
    }

    // ================= Index =================
    [HttpGet, Staticache(manually: true)]
    [Route("sexphim")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null)
    {
        if (!string.IsNullOrWhiteSpace(rel))
            return await Related(rel, pg);

        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (pg < 1)
            pg = 1;

        var menuTask = MenuAsync(c);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sexphim:v1:{search}:{c}:{pg}"), 10, async e =>
        {
            string html = await GetPageAsync(SpbTo.Uri(init.host, search, c, pg));

            if (SpbTo.IsBlocked(html))
                return e.Fail("playlists", refresh_proxy: true);

            var playlists = SpbTo.Playlist("sexphim/vidosik", html);

            if (playlists.Count == 0)
                return (string.IsNullOrEmpty(search) && string.IsNullOrEmpty(c) && pg == 1)
                    ? e.Fail("playlists", refresh_proxy: true)
                    : e.Success((playlists, 0));

            return e.Success((playlists, SpbTo.Pages(html)));
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(
            cache.Value.playlists,
            cache.ISingleCache,
            await menuTask,
            total_pages: cache.Value.total_pages);
    }

    // ================= Menu =================
    async Task<List<MenuItem>> MenuAsync(string c)
    {
        string memKey = ipkey("sexphim:taxonomy:v1");

        if (!hybridCache.TryGetValue(memKey, out List<(string kind, string slug, string name)> tax) || tax == null || tax.Count == 0)
        {
            tax = SpbTo.FallbackTax;

            try
            {
                string html = await GetPageAsync(SpbTo.SiteHost + "/");
                if (!SpbTo.IsBlocked(html))
                {
                    var t = SpbTo.Taxonomy(html);
                    if (t.Count > 0)
                        tax = t;
                }
            }
            catch { }

            hybridCache.Set(memKey, tax, cacheTime(720), true);
        }

        // Khong cache MenuItem tinh: nhan "Danh mục: <dang chon>" phu thuoc `c`.
        return SpbTo.Menu(host, tax, c);
    }

    // ================= Popup =================
    static object EmptyPopup() => new { items = new object[0], groups = new object[0] };

    [HttpGet]
    [Route("sexphim/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return Json(EmptyPopup());

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string pageUrl = SpbTo.DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return Json(EmptyPopup());

        string memKey = ipkey($"sexphim:info:{pageUrl}");
        if (!hybridCache.TryGetValue(memKey,
            out (List<(string name, string path)> countries,
                 List<(string name, string path)> genres,
                 List<(string name, string path)> tags) info))
        {
            string page = await GetPageAsync(pageUrl);
            if (!string.IsNullOrEmpty(page))
            {
                info = SpbTo.Chips(page);
                if ((info.countries?.Count ?? 0) + (info.genres?.Count ?? 0) + (info.tags?.Count ?? 0) > 0)
                    hybridCache.Set(memKey, info, cacheTime(360));
            }
        }

        var groups = new List<object>();

        if (info.countries != null && info.countries.Count > 0)
            groups.Add(new
            {
                title = "Quốc gia",
                items = info.countries.Select(x => new
                {
                    title = x.name,
                    url = $"{host}/sexphim?c={HttpUtility.UrlEncode(x.path)}"
                }).ToList()
            });

        if (info.genres != null && info.genres.Count > 0)
            groups.Add(new
            {
                title = "Thể loại",
                items = info.genres.Select(x => new
                {
                    title = x.name,
                    url = $"{host}/sexphim?c={HttpUtility.UrlEncode(x.path)}"
                }).ToList()
            });

        if (info.tags != null && info.tags.Count > 0)
            groups.Add(new
            {
                title = "Thẻ",
                items = info.tags.Select(x => new
                {
                    title = x.name,
                    url = $"{host}/sexphim?c={HttpUtility.UrlEncode(x.path)}"
                }).ToList()
            });

        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Video liên quan",
                    url = $"{host}/sexphim?rel={HttpUtility.UrlEncode(pageUrl)}",
                    plain = true
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> Related(string uri, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        string pageUrl = SpbTo.DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sexphim:rel:{pageUrl}"), 20, async e =>
        {
            string page = await GetPageAsync(pageUrl);
            var playlists = SpbTo.Related(page ?? "", pageUrl);
            return e.Success((playlists ?? new List<PlaylistItem>(), 1));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, null, total_pages: 1);
    }

    // ================= Vidosik =================
    [HttpGet, Staticache(manually: true)]
    [Route("sexphim/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || links.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        var recomends = await RecomendsAsync(uri);
        if (related)
            return PlaylistResult(recomends, false, null, total_pages: 1);

        string enc = HttpUtility.UrlEncode(uri);

        return Json(new
        {
            qualitys = links.ToDictionary(k => k.Key, k =>
                $"{host}/sexphim/video.m3u8?uri={enc}&q={HttpUtility.UrlEncode(k.Key)}"),
            recomends
        });
    }

    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = SpbTo.DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return new List<PlaylistItem>();

        string memKey = ipkey($"sexphim:rec:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> hit) && hit != null)
            return hit;

        string page = await GetPageAsync(pageUrl);
        var rec = SpbTo.Related(page ?? "", pageUrl);

        foreach (var p in rec)
            if (!string.IsNullOrEmpty(p.video) && !p.video.StartsWith("http"))
                p.video = host + "/" + p.video.TrimStart('/');

        if (rec.Count > 0)
            hybridCache.Set(memKey, rec, cacheTime(20));

        return rec;
    }

    // ================= Video =================
    [HttpGet]
    [Route("sexphim/video")]
    [Route("sexphim/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || string.IsNullOrEmpty(q) || !links.TryGetValue(q, out string link) || string.IsNullOrEmpty(link))
            return OnError("stream_links", refresh_proxy: true);

        var direct = httpHeaders(init, FetchHeaders());

        Response.Headers["Cache-Control"] = "no-cache";
        return Redirect(HostStreamProxy(link, direct, force_streamproxy: true));
    }

    // ================= Resolve =================
    async Task<Dictionary<string, string>> ResolveAsync(string uri)
    {
        string pageUrl = SpbTo.DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return null;

        string memKey = ipkey($"sexphim:view:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out Dictionary<string, string> hit) && hit != null && hit.Count > 0)
            return hit;

        string html = await GetPageAsync(pageUrl);
        if (SpbTo.IsBlocked(html))
            return null;

        var links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (label, type, link) in SpbTo.Servers(html))
        {
            string key = label;
            int n = 2;
            while (links.ContainsKey(key))
                key = label + " " + (n++);
            links[key] = link;
        }

        if (links.Count == 0)
            return null;

        hybridCache.Set(memKey, links, cacheTime(20));
        return links;
    }
}
