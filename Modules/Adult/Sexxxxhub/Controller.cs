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

namespace Sexxxxhub;

public class SexxxxhubController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public SexxxxhubController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", SexxxxhubTo.ChromeUA),
        ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        ("Accept-Language", "en-US,en;q=0.9"),
        ("Referer", SexxxxhubTo.SiteHost + "/")
    );

    async Task<T> Fetch<T>(string url, Func<ReadOnlySpan<char>, T> parse) where T : class
    {
        T res = null;

        try
        {
            await httpHydra.GetSpan(url, span =>
            {
                res = parse(span);
            }, addheaders: Headers());
        }
        catch { }

        return res ?? await FetchChromium(url, parse);
    }

    async Task<T> FetchChromium<T>(string url, Func<ReadOnlySpan<char>, T> parse) where T : class
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            Environment.SetEnvironmentVariable("DISPLAY", "127.0.0.1:1");

        T res = null;
        Shared.PlaywrightCore.Chromium.HeadlessOverride = false;
        try
        {
            await Shared.PlaywrightCore.Chromium.CreateAsync();

            using var browser = new Shared.PlaywrightCore.PlaywrightBrowser(init.priorityBrowser);
            Microsoft.Playwright.IPage page = null;
            for (int i = 0; i < 2 && page == null; i++)
            {
                page = await browser.NewPageAsync(init.plugin, null, default, keepopen: false);
                if (page == null) await Task.Delay(1000);
            }
            if (page == null)
                return null;

            for (int attempt = 0; attempt < 2 && res == null; attempt++)
            {
                try
                {
                    await page.GotoAsync(url, new Microsoft.Playwright.PageGotoOptions()
                    {
                        Timeout = 6000,
                        WaitUntil = Microsoft.Playwright.WaitUntilState.Commit
                    }).WaitAsync(TimeSpan.FromSeconds(7));
                }
                catch { }

                string html = null;
                try { html = await page.ContentAsync().WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
                if (!string.IsNullOrEmpty(html))
                {
                    string h = html;
                    try { res = parse(h.AsSpan()); }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_sexxxxhub");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
        return res;
    }

    [HttpGet, Staticache]
    [Route("sexxxxhub")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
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

        c = SexxxxhubTo.ClampC(c);
        sort = SexxxxhubTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, c, sort);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sexxxxhub:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string url = isSearch
                ? SexxxxhubTo.SearchUrl(init.host, search, pg)
                : SexxxxhubTo.Uri(init.host, c, sort, pg);

            string html = await Fetch(url, span =>
            {
                string t = span.ToString();
                return t.Contains("class=\"item th\"") ? t : null;
            });

            var playlists = SexxxxhubTo.Playlist("sexxxxhub/vidosik", (html ?? "").AsSpan());

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));

                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = SexxxxhubTo.Pages((html ?? "").AsSpan(), c, isSearch ? search : null, pg);
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("sexxxxhub/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = SexxxxhubTo.MenuHead(host, search, c, sort);
        res.AddRange(await MenuBaseAsync(search));
        return res;
    }

    static List<MenuItem> MenuBase = null;

    Task<List<MenuItem>> MenuBaseAsync(string search)
    {
        if (!string.IsNullOrWhiteSpace(search))
            return Task.FromResult(new List<MenuItem>());

        if (MenuBase != null)
            return Task.FromResult(MenuBase);

        MenuBase = SexxxxhubTo.Menu(host);
        return Task.FromResult(MenuBase);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("sexxxxhub/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = SexxxxhubTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"sexxxxhub:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(SexxxxhubTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("video_url") ? t : null;
            });

            var qualitys = SexxxxhubTo.StreamLinks(detail ?? "");
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = SexxxxhubTo.PlaylistRelated("sexxxxhub/vidosik", (detail ?? "").AsSpan())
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
    [Route("sexxxxhub/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = SexxxxhubTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<SexxxxhubTo.PopupResult>($"sexxxxhub:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(SexxxxhubTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("watch-meta") || t.Contains("list_videos_related_videos_items") ? t : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = SexxxxhubTo.Popup(host, page, detailHtml);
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
        string page = SexxxxhubTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"sexxxxhub:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(SexxxxhubTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("list_videos_related_videos_items") ? t : null;
            });

            var playlists = SexxxxhubTo.PlaylistRelated("sexxxxhub/vidosik", (html ?? "").AsSpan());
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
