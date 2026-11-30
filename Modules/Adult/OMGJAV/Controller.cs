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

namespace OMGJAV;

public class OmgjavController : BaseSisiController
{
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 10000;

    public OmgjavController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("omgjav")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel);

        if (pg < 1) pg = 1;

        var menuTask = MenuAsync();

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"omgjav:v1:{search}:{c}:{pg}"), 10, async e =>
        {
            if (pg > OmgjavTo.MaxPage)
                return e.Success((new List<PlaylistItem>(), 1));

            string pageUrl = OmgjavTo.PageUrl(search, c);
            var (cards, total) = await FetchListAsync(pageUrl, pg);
            var playlists = OmgjavTo.Playlist("omgjav/vidosik", cards);
            if (playlists == null || playlists.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(search) || pg > 1)
                    return e.Success((new List<PlaylistItem>(), 0));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int totalPages = 1;
            if (total > 0)
            {
                totalPages = Math.Max(1, (total + 35) / 36);
                if (totalPages > OmgjavTo.MaxPage) totalPages = OmgjavTo.MaxPage;
            }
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

    // Trang N phai di tuan tu qua cursor (site khong co ?page=).
    async Task<(List<OmgjavTo.Card> cards, int total)> FetchListAsync(string pageUrl, int pg)
    {
        string html = await OmgjavTo.GetHtmlAsync(pageUrl, init.host + "/", proxy: proxy, httpversion: init.httpversion);
        if (string.IsNullOrEmpty(html))
            return (new List<OmgjavTo.Card>(), 0);

        var cards = OmgjavTo.ParseCards(html);
        int total = OmgjavTo.Total(html);
        if (pg <= 1) return (cards, total);

        string endpoint = OmgjavTo.Endpoint(html);
        string cursor = OmgjavTo.LastCursor(html);
        for (int i = 2; i <= pg; i++)
        {
            string next = OmgjavTo.PartialUrl(endpoint, cursor);
            if (next == null) return (new List<OmgjavTo.Card>(), 0);
            html = await OmgjavTo.GetHtmlAsync(next, pageUrl, proxy: proxy, httpversion: init.httpversion);
            cards = OmgjavTo.ParseCards(html);
            if (cards.Count == 0) return (new List<OmgjavTo.Card>(), 0);
            cursor = OmgjavTo.LastCursor(html);
        }
        return (cards, total);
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
    async Task<List<MenuItem>> MenuAsync()
    {
        string memKey = ipkey("omgjav:menu:v1");
        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit != null && hit.Count > 0)
            return hit;
        string hostLocal = host;
        if (!await menuLock.WaitAsync(2000))
            return OmgjavTo.Menu(hostLocal, null, null, null);
        try
        {
            if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit2) && hit2 != null && hit2.Count > 0)
                return hit2;
            var build = BuildMenuAsync(hostLocal, memKey);
            if (build != await Task.WhenAny(build, Task.Delay(MenuFetchBudget)))
                return OmgjavTo.Menu(hostLocal, null, null, null);
            return await build;
        }
        finally { menuLock.Release(); }
    }

    async Task<List<MenuItem>> BuildMenuAsync(string hostLocal, string memKey)
    {
        try
        {
            var cTask = OmgjavTo.GetHtmlAsync(OmgjavTo.SiteHost + "/categories", OmgjavTo.SiteHost + "/", proxy: proxy, httpversion: init.httpversion);
            var aTask = OmgjavTo.GetHtmlAsync(OmgjavTo.SiteHost + "/actresses", OmgjavTo.SiteHost + "/", proxy: proxy, httpversion: init.httpversion);
            var sTask = OmgjavTo.GetHtmlAsync(OmgjavTo.SiteHost + "/studios", OmgjavTo.SiteHost + "/", proxy: proxy, httpversion: init.httpversion);
            await Task.WhenAll(cTask, aTask, sTask);

            var cats = OmgjavTo.Links(await cTask, "/categories/");
            var actresses = OmgjavTo.Links(await aTask, "/actresses/");
            var studios = OmgjavTo.StudioGroups(await sTask);
            var menu = OmgjavTo.Menu(hostLocal, cats, actresses, studios);
            if (cats.Count > 0 || actresses.Count > 0 || studios.Count > 0)
                hybridCache.Set(memKey, menu, cacheTime(360), true);
            Console.WriteLine($"OMGJAV: menu cats={cats.Count} actresses={actresses.Count} studios={studios.Count}");
            return menu;
        }
        catch { }
        return OmgjavTo.Menu(hostLocal, null, null, null);
    }

    // ===== detail / stream =====
    async Task<string> DetailHtmlAsync(string uri)
    {
        string pageUrl = OmgjavTo.DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl)) return null;
        string memKey = ipkey($"omgjav:detail:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;
        string html = await OmgjavTo.GetHtmlAsync(pageUrl, init.host + "/", proxy: proxy, httpversion: init.httpversion);
        if (!string.IsNullOrEmpty(html))
            hybridCache.Set(memKey, html, cacheTime(20));
        return html;
    }

    async Task<string> StreamAsync(string uri)
    {
        string pageUrl = OmgjavTo.DetailUrl(uri);
        if (!OmgjavTo.IsSiteUri(pageUrl)) return null;
        string memKey = ipkey($"omgjav:stream:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;
        string html = await DetailHtmlAsync(uri);
        string m3u8 = OmgjavTo.StreamUrl(html);
        if (string.IsNullOrEmpty(m3u8)) return null;
        hybridCache.Set(memKey, m3u8, cacheTime(20));
        return m3u8;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("omgjav/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        string m3u8 = await StreamAsync(uri);
        if (string.IsNullOrEmpty(m3u8))
            return OnError("stream_links", refresh_proxy: true);

        var dict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Auto"] = $"{host}/omgjav/video.m3u8?uri={HttpUtility.UrlEncode(uri)}"
        };
        return Json(new { qualitys = dict, recomends = await RecomendsAsync(uri) });
    }

    // "Tiếp theo": cac phim cung khoi Related tren trang detail.
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = OmgjavTo.DetailUrl(uri);
        string memKey = ipkey($"omgjav:rel:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> cached) && cached != null)
            return cached;

        string html = await DetailHtmlAsync(uri);
        var cards = OmgjavTo.ParseCards(html);
        string self = (uri ?? "").Trim('/');
        int slash = self.LastIndexOf('/');
        if (slash >= 0) self = self.Substring(slash + 1);
        var list = OmgjavTo.Playlist("omgjav/vidosik",
            cards.Where(x => !x.code.Equals(self, StringComparison.OrdinalIgnoreCase)).Take(12).ToList());
        if (list.Count > 0)
            hybridCache.Set(memKey, list, cacheTime(60));
        return list ?? new List<PlaylistItem>();
    }

    // Duoi .m3u8 de app chon engine hls.js.
    [HttpGet]
    [Route("omgjav/video")]
    [Route("omgjav/video.m3u8")]
    async public Task<ActionResult> Video(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;
        if (string.IsNullOrEmpty(uri))
            return OnError("stream_links", refresh_proxy: true);
        if (!uri.StartsWith("/v/", StringComparison.OrdinalIgnoreCase) && !OmgjavTo.IsSiteUri(uri))
            return OnError("stream_links", refresh_proxy: true);

        string m3u8 = await StreamAsync(uri);
        if (string.IsNullOrEmpty(m3u8))
            return OnError("stream_links", refresh_proxy: true);

        // CDN (b6.496895712.xyz) bat buoc Referer omgjav -> proxy kem header.
        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", OmgjavTo.ChromeUA),
            ("Referer", OmgjavTo.SiteHost + "/")
        ));
        return Redirect(HostStreamProxy(m3u8, headers));
    }

    #region popup (long-press): the loai / dien vien / hang + phim lien quan
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime at, List<(string kind, string path, string name)> chips)> _popup = new();
    static readonly TimeSpan PopupTtl = TimeSpan.FromHours(6);

    static string KindLabel(string kind) => kind switch
    {
        "actor" => "Diễn viên",
        "studio" => "Hãng phim",
        "category" => "Thể loại",
        _ => kind
    };

    [HttpGet]
    [Route("omgjav/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || !OmgjavTo.IsSiteUri(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = OmgjavTo.DetailUrl(uri);
        if (!_popup.TryGetValue(pageUrl, out var hit) || DateTime.UtcNow - hit.at >= PopupTtl || hit.chips == null)
        {
            string html = await DetailHtmlAsync(uri);
            var chips = OmgjavTo.Chips(html);
            hit = (DateTime.UtcNow, chips);
            _popup[pageUrl] = hit;
        }
        if (hit.chips == null || hit.chips.Count == 0)
            return Json(new { items = new object[0], groups = new object[0] });

        var groups = new List<object>();
        foreach (string kind in new[] { "actor", "category", "studio" })
        {
            var items = hit.chips.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/omgjav?c={HttpUtility.UrlEncode((kind == "actor" ? "act:" : kind == "studio" ? "std:" : "cat:") + x.path)}"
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
                    url = $"{host}/omgjav?rel={HttpUtility.UrlEncode(pageUrl)}"
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        var menuTask = MenuAsync();
        var list = await RecomendsAsync(rel);
        if (list == null || list.Count == 0)
            return EmptyPlaylistResult(await menuTask);
        return PlaylistResult(list, false, await menuTask, total_pages: 1);
    }
    #endregion
}
