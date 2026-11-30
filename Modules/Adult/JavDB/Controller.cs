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

namespace JavDB;

public class JavdbController : BaseSisiController
{
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 10000;

    public JavdbController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("javdb")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel);

        if (pg < 1) pg = 1;
        sort = JavdbTo.ClampSort(sort);

        var menuTask = MenuAsync(search, c, sort);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"javdb:v1:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string url = JavdbTo.PageUrl(search, c, sort, pg);
            string html = await JavdbTo.GetHtmlAsync(url, JavdbTo.SiteHost + "/", proxy: proxy, httpversion: init.httpversion);
            if (string.IsNullOrEmpty(html))
                return e.Fail("playlists", refresh_proxy: true);

            var cards = JavdbTo.ParseCards(html);
            var playlists = JavdbTo.Playlist("javdb/vidosik", cards);
            if (playlists.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(search) || pg > 1)
                    return e.Success((new List<PlaylistItem>(), 0));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int totalPages = cards.Count >= JavdbTo.PageSize - 6 ? pg + 1 : pg;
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
        var head = JavdbTo.MenuHead(host, search, c, sort);

        string memKey = ipkey("javdb:menu:v1");
        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit != null && hit.Count > 0)
            return head.Concat(hit).ToList();

        if (!await menuLock.WaitAsync(2000))
            return head;
        try
        {
            if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit2) && hit2 != null && hit2.Count > 0)
                return head.Concat(hit2).ToList();

            var menu = JavdbTo.Menu(host);
            hybridCache.Set(memKey, menu, cacheTime(360), true);
            return head.Concat(menu).ToList();
        }
        finally { menuLock.Release(); }
    }

    // ===== detail / stream =====
    async Task<string> DetailHtmlAsync(string uri)
    {
        string pageUrl = JavdbTo.DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl)) return null;
        string memKey = ipkey($"javdb:detail:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;
        string html = await JavdbTo.GetHtmlAsync(pageUrl, init.host + "/", proxy: proxy, httpversion: init.httpversion);
        if (!string.IsNullOrEmpty(html))
            hybridCache.Set(memKey, html, cacheTime(20));
        return html;
    }

    async Task<string> StreamAsync(string uri)
    {
        string pageUrl = JavdbTo.DetailUrl(uri);
        if (!JavdbTo.IsSiteUri(pageUrl)) return null;
        string memKey = ipkey($"javdb:stream:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;
        string html = await DetailHtmlAsync(uri);
        string mag = JavdbTo.StreamUrl(html);
        if (string.IsNullOrEmpty(mag)) return null;
        hybridCache.Set(memKey, mag, cacheTime(20));
        return mag;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javdb/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        string mag = await StreamAsync(uri);
        if (string.IsNullOrEmpty(mag))
            return OnError("stream_links", refresh_proxy: true);

        var dict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Magnet"] = mag
        };
        return Json(new { qualitys = dict, recomends = await RecomendsAsync(uri) });
    }

    // "Tiep theo": khoi Related tren trang detail.
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = JavdbTo.DetailUrl(uri);
        string memKey = ipkey($"javdb:rel:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> cached) && cached != null)
            return cached;

        string html = await DetailHtmlAsync(uri);
        var self = (uri ?? "").Trim('/');
        if (self.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            self = new Uri(self).AbsolutePath.Trim('/');
        string selfId = self.Split('/').LastOrDefault() ?? "";

        var cards = JavdbTo.ParseCards(html)
            .Where(x => x.id != selfId)
            .Take(12).ToList();
        var list = JavdbTo.Playlist("javdb/vidosik", cards);
        if (list.Count > 0)
            hybridCache.Set(memKey, list, cacheTime(60));
        return list;
    }

    [HttpGet]
    [Route("javdb/video")]
    [Route("javdb/video.mp4")]
    async public Task<ActionResult> Video(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;
        if (string.IsNullOrEmpty(uri))
            return OnError("stream_links", refresh_proxy: true);

        string mag = await StreamAsync(uri);
        if (string.IsNullOrEmpty(mag))
            return OnError("stream_links", refresh_proxy: true);

        // JavDB khong co media stream — tra magnet de client/TorrServer xu ly.
        return Redirect(mag);
    }

    #region popup (long-press): phim lien quan
    [HttpGet]
    [Route("javdb/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || !JavdbTo.IsSiteUri(JavdbTo.DetailUrl(uri)))
            return Json(new { items = new object[0], groups = new object[0] });

        var groups = new List<object>
        {
            new
            {
                title = "Liên quan",
                items = new[]
                {
                    new
                    {
                        title = "Phim liên quan",
                        plain = true,
                        url = $"{host}/javdb?rel={HttpUtility.UrlEncode(JavdbTo.DetailUrl(uri))}"
                    }
                }
            }
        };
        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        var menuTask = MenuAsync(null, null, "relevance");
        var list = await RecomendsAsync(rel);
        if (list == null || list.Count == 0)
            return EmptyPlaylistResult(await menuTask);
        return PlaylistResult(list, false, await menuTask, total_pages: 1);
    }
    #endregion
}
