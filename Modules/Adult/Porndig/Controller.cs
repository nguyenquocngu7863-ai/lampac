using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.Services.HTTP;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace Porndig;

public class PorndigController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);
    static List<MenuItem> MenuBase = null;

    public PorndigController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", PorndigTo.ChromeUA),
        ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        ("Accept-Language", "en-US,en;q=0.9")
    );

    async Task<string> Fetch(string url, Func<string, bool> ok = null)
    {
        string res = null;
        try
        {
            await httpHydra.GetSpan(url, span =>
            {
                string t = span.ToString();
                if (ok == null || ok(t))
                    res = t;
            }, addheaders: Headers());
        }
        catch { }
        return res;
    }

    // porndig.com hay dong SSL ngay khi bam (BoringSSL SSL_connect closed) — retry 3 lan, cach nhau chut.
    async Task<string> FetchRetry(string url, Func<string, bool> ok = null)
    {
        for (int i = 0; i < 3; i++)
        {
            string html = await Fetch(url, ok);
            if (!string.IsNullOrEmpty(html))
                return html;
            await Task.Delay(400);
        }
        return null;
    }

    [HttpGet, Staticache]
    [Route("porndig")]
    async public Task<ActionResult> Index(string search, string c, string sort = null, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
        {
            if (pg > 1)
                return EmptyRel();
            return await RelatedList(rel);
        }

        if (pg < 1) pg = 1;
        c = PorndigTo.ClampC(c);
        sort = PorndigTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, c, sort);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"porndig:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string url = PorndigTo.Uri(init.host, search, c, sort, pg);
            string html = await FetchRetry(url, t => t.Contains("video_item_wrapper"));
            var playlists = PorndigTo.Playlist("porndig/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = isSearch ? pg : PorndigTo.Pages((html ?? "").AsSpan(), pg);
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("porndig/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = PorndigTo.MenuHead(host, search, c, sort);
        if (string.IsNullOrWhiteSpace(search))
            res.AddRange(await MenuBaseAsync());
        return res;
    }

    Task<List<MenuItem>> MenuBaseAsync()
    {
        if (MenuBase != null)
            return Task.FromResult(MenuBase);
        // 90 the loai tu yaml NextHUB (channels/{id}/{slug}).
        var categories = new List<(string name, string slug)>(PorndigTo.CatsFallback);
        MenuBase = PorndigTo.Menu(host, categories);
        return Task.FromResult(MenuBase);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("porndig/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = PorndigTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"porndig:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await FetchRetry(PorndigTo.SiteHost + page, t => t.Contains("rel=\"prefetch\"") || t.Contains("video_item_wrapper"));
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            string player = PorndigTo.PlayerUrl(detail);
            if (player == null)
                return e.Fail("stream_links", refresh_proxy: true);

            // Player page (videos.porndig.com/player/index/...) chua JSON "src":[...] (h264 mp4 + master.mpd).
            string playerHtml = await FetchRetry(player, t => t.Contains("\"src\":["));
            var qualitys = PorndigTo.StreamLinks(playerHtml ?? "");
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = PorndigTo.PlaylistRelated("porndig/vidosik", detail.AsSpan())
            };
            return e.Success(stream);
        });

        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    [HttpGet]
    [Route("porndig/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = PorndigTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<PorndigTo.PopupResult>($"porndig:info2:{page}", 360, async e =>
        {
            string detailHtml = await FetchRetry(PorndigTo.SiteHost + page, t => t.Contains("/channels/") || t.Contains("js_content_related_posts"));
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = PorndigTo.Popup(host, page, detailHtml);
            if (popup == null || popup.groups == null || popup.groups.Count == 0)
                return e.Fail("popup", refresh_proxy: true);

            return e.Success(popup);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (cache.IsSuccess && cache.Value != null)
            return Json(cache.Value);
        return Json(new { items = new object[0], groups = new object[0] });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        string page = PorndigTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"porndig:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await FetchRetry(PorndigTo.SiteHost + page, t => t.Contains("js_content_related_posts"));
            var playlists = PorndigTo.PlaylistRelated("porndig/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (!cache.IsSuccess)
            return EmptyRel();
        return PlaylistResult(cache, await MenuAsync(null, null, null), total_pages: 1);
    }

    ActionResult EmptyRel()
        => Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
}
