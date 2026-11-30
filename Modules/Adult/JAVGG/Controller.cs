using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace JAVGG;

public class JavggController : BaseSisiController
{
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 10000;

    public JavggController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("javgg")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel);

        if (pg < 1) pg = 1;
        sort = JavggTo.ClampSort(sort);
        if (string.IsNullOrEmpty(sort)) sort = "post_date";

        var menuTask = MenuAsync(search, c, sort);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"javgg:v1:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string url = JavggTo.PageUrl(search, c, sort, pg);
            string html = await JavggTo.GetHtmlAsync(url, init.host + "/", proxy: proxy, httpversion: init.httpversion);
            if (string.IsNullOrEmpty(html))
                return e.Fail("playlists", refresh_proxy: true);

            var cards = JavggTo.ParseCards(html);
            var playlists = JavggTo.Playlist("javgg/vidosik", cards);
            if (playlists.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(search) || pg > 1)
                    return e.Success((new List<PlaylistItem>(), 0));
                return e.Fail("playlists", refresh_proxy: true);
            }

            // KVS khong tra tong so trang trong fragment async: con du 1 trang
            // (>= PageSize - 4) thi cho phep bam tiep.
            int totalPages = cards.Count >= JavggTo.PageSize - 4 ? pg + 1 : pg;
            return e.Success((playlists, totalPages));
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return EmptyPlaylistResult(await menuTask);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await menuTask, total_pages: cache.Value.total_pages);
    }

    static readonly System.Text.Json.JsonSerializerOptions menuJsonOptions =
        new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);

    ActionResult EmptyPlaylistResult(IReadOnlyList<MenuItem> menu, int total_pages = 1)
    {
        Response.Headers.CacheControl = "no-cache";
        string body = "{\"count\":0,\"total_pages\":" + total_pages
            + ",\"menu\":" + System.Text.Json.JsonSerializer.Serialize(menu ?? new List<MenuItem>(), menuJsonOptions)
            + ",\"list\":[]}";
        return Content(body, "application/json; charset=utf-8");
    }

    // ===== menu =====
    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var head = JavggTo.MenuHead(host, search, c, sort);

        string memKey = ipkey("javgg:menu:v1");
        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit != null && hit.Count > 0)
            return head.Concat(hit).ToList();

        if (!await menuLock.WaitAsync(2000))
            return head;
        try
        {
            if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit2) && hit2 != null && hit2.Count > 0)
                return head.Concat(hit2).ToList();

            var build = BuildMenuAsync();
            if (build != await Task.WhenAny(build, Task.Delay(MenuFetchBudget)))
                return head;
            var baseMenu = await build;
            return head.Concat(baseMenu).ToList();
        }
        finally { menuLock.Release(); }
    }

    async Task<List<MenuItem>> BuildMenuAsync()
    {
        try
        {
            var cTask = JavggTo.GetHtmlAsync(JavggTo.SiteHost + "/categories/", JavggTo.SiteHost + "/", proxy: proxy, httpversion: init.httpversion);
            var mTask = JavggTo.GetHtmlAsync(JavggTo.SiteHost + "/models/", JavggTo.SiteHost + "/", proxy: proxy, httpversion: init.httpversion);
            var kTask = JavggTo.GetHtmlAsync(JavggTo.SiteHost + "/channels/", JavggTo.SiteHost + "/", proxy: proxy, httpversion: init.httpversion);
            await Task.WhenAll(cTask, mTask, kTask);

            var cats = JavggTo.Links(await cTask, "categories");
            var models = JavggTo.Links(await mTask, "models");
            var channels = JavggTo.Links(await kTask, "channels");
            var menu = JavggTo.Menu(host, cats, models, channels);
            if (menu.Count > 0)
            {
                string memKey = ipkey("javgg:menu:v1");
                hybridCache.Set(memKey, menu, cacheTime(360), true);
            }
            Console.WriteLine($"JAVGG: menu cats={cats.Count} models={models.Count} channels={channels.Count}");
            return menu;
        }
        catch { }
        return new List<MenuItem>();
    }

    // ===== detail / stream =====
    async Task<string> DetailHtmlAsync(string uri)
    {
        string pageUrl = JavggTo.DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl)) return null;
        string memKey = ipkey($"javgg:detail:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;
        string html = await JavggTo.GetHtmlAsync(pageUrl, init.host + "/", proxy: proxy, httpversion: init.httpversion);
        if (!string.IsNullOrEmpty(html))
            hybridCache.Set(memKey, html, cacheTime(20));
        return html;
    }

    async Task<string> StreamAsync(string uri)
    {
        string pageUrl = JavggTo.DetailUrl(uri);
        if (!JavggTo.IsSiteUri(pageUrl)) return null;
        string memKey = ipkey($"javgg:stream:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;
        string html = await DetailHtmlAsync(uri);
        string mp4 = JavggTo.StreamUrl(html);
        if (string.IsNullOrEmpty(mp4)) return null;
        hybridCache.Set(memKey, mp4, cacheTime(20));
        return mp4;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javgg/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        string mp4 = await StreamAsync(uri);
        if (string.IsNullOrEmpty(mp4))
            return OnError("stream_links", refresh_proxy: true);

        var dict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Auto"] = $"{host}/javgg/video.mp4?uri={HttpUtility.UrlEncode(uri)}"
        };
        return Json(new { qualitys = dict, recomends = await RecomendsAsync(uri) });
    }

    // "Tiep theo": khoi Related tren trang detail.
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = JavggTo.DetailUrl(uri);
        string memKey = ipkey($"javgg:rel:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> cached) && cached != null)
            return cached;

        string html = await DetailHtmlAsync(uri);
        string self = (uri ?? "").Trim('/');
        if (self.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            self = new Uri(self).AbsolutePath.Trim('/');
        string selfId = self.Split('/').FirstOrDefault(x => x.All(char.IsDigit)) ?? "";

        var cards = JavggTo.ParseCards(html)
            .Where(x => x.id != selfId)
            .Take(12).ToList();
        var list = JavggTo.Playlist("javgg/vidosik", cards);
        if (list.Count > 0)
            hybridCache.Set(memKey, list, cacheTime(60));
        return list;
    }

    [HttpGet]
    [Route("javgg/video")]
    [Route("javgg/video.mp4")]
    async public Task<ActionResult> Video(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;
        if (string.IsNullOrEmpty(uri))
            return OnError("stream_links", refresh_proxy: true);
        if (!uri.StartsWith("/video/", StringComparison.OrdinalIgnoreCase) && !JavggTo.IsSiteUri(uri))
            return OnError("stream_links", refresh_proxy: true);

        string mp4 = await StreamAsync(uri);
        if (string.IsNullOrEmpty(mp4))
            return OnError("stream_links", refresh_proxy: true);

        // KVS get_file co v-acctoken gan IP/UA -> di qua proxy kem UA + Referer.
        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", JavggTo.ChromeUA),
            ("Referer", JavggTo.SiteHost + "/")
        ));
        return Redirect(HostStreamProxy(mp4, headers));
    }

    #region popup (long-press): dien vien / the / kenh + phim lien quan
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime at, List<(string kind, string path, string name)> chips)> _popup = new();
    static readonly TimeSpan PopupTtl = TimeSpan.FromHours(6);

    static string KindLabel(string kind) => kind switch
    {
        "model" => "Diễn viên",
        "chan" => "Kênh",
        "tag" => "Thẻ",
        _ => kind
    };

    [HttpGet]
    [Route("javgg/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || !JavggTo.IsSiteUri(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = JavggTo.DetailUrl(uri);
        if (!_popup.TryGetValue(pageUrl, out var hit) || DateTime.UtcNow - hit.at >= PopupTtl || hit.chips == null)
        {
            string html = await DetailHtmlAsync(uri);
            var chips = JavggTo.Chips(html);
            hit = (DateTime.UtcNow, chips);
            _popup[pageUrl] = hit;
        }
        var groups = new List<object>();
        foreach (string kind in new[] { "model", "tag", "chan" })
        {
            var items = (hit.chips ?? new List<(string kind, string path, string name)>()).Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/javgg?c={HttpUtility.UrlEncode(kind + ":" + x.path)}"
            }).ToList();
            if (items.Count == 0) continue;
            groups.Add(new { title = KindLabel(kind), items });
        }

        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Phim liên quan",
                    plain = true,
                    url = $"{host}/javgg?rel={HttpUtility.UrlEncode(pageUrl)}"
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        var menuTask = MenuAsync(null, null, "post_date");
        var list = await RecomendsAsync(rel);
        if (list == null || list.Count == 0)
            return EmptyPlaylistResult(await menuTask);
        return PlaylistResult(list, false, await menuTask, total_pages: 1);
    }
    #endregion
}
