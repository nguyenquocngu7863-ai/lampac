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

namespace P123Porno;

public class P123PornoController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public P123PornoController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    // HTTP thuong duoc (curl_cffi do 2026-12-04). Parse fail moi fallback Chromium headful.
    async Task<T> Fetch<T>(string url, Func<ReadOnlySpan<char>, T> parse) where T : class
    {
        T res = null;

        try
        {
            await httpHydra.GetSpan(url, span =>
            {
                res = parse(span);
            }, addheaders: HeadersModel.Init(
                ("User-Agent", P123PornoTo.ChromeUA),
                ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
                ("Accept-Language", "en-US,en;q=0.9,ru;q=0.8"),
                ("Referer", P123PornoTo.SiteHost + "/")
            ));
        }
        catch { }

        if (res != null)
            return res;

        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            Environment.SetEnvironmentVariable("DISPLAY", "127.0.0.1:1");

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

                try
                {
                    await page.WaitForSelectorAsync("div.video, video, source", new Microsoft.Playwright.PageWaitForSelectorOptions()
                    {
                        Timeout = 4000,
                        State = Microsoft.Playwright.WaitForSelectorState.Attached
                    }).WaitAsync(TimeSpan.FromSeconds(4));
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
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_p123porno");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
        return res;
    }

    [HttpGet, Staticache]
    [Route("p123porno")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string sort = null, string rel = null, string list = null)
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

        c = P123PornoTo.ClampC(c);
        sort = P123PornoTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, c, sort);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"p123porno:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html = await Fetch(P123PornoTo.Uri(init.host, search, c, sort, pg), span =>
            {
                string t = span.ToString();
                return t.Contains("id=\"list_videos_") ? t : null;
            });

            var playlists = P123PornoTo.Playlist("p123porno/vidosik", (html ?? "").AsSpan());

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));

                return e.Fail("playlists", refresh_proxy: true);
            }

            return e.Success((playlists, P123PornoTo.Pages((html ?? "").AsSpan(), pg)));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("p123porno/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = P123PornoTo.MenuHead(host, search, c, sort);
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

        // Danh sach the loai tinh tieng Viet (on dinh, khong phu thuoc menu dong).
        var categories = new List<(string name, string slug)>(P123PornoTo.CatsFallback);
        MenuBase = P123PornoTo.Menu(host, categories);
        return Task.FromResult(MenuBase);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("p123porno/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = P123PornoTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"p123porno:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(P123PornoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("video_url:") && t.Contains(".mp4") ? t : null;
            });
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var qualitys = P123PornoTo.StreamLinks(detail);
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = P123PornoTo.PlaylistRelated("p123porno/vidosik", detail.AsSpan())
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
    [Route("p123porno/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = P123PornoTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<P123PornoTo.PopupResult>($"p123porno:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(P123PornoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("Категории:") || t.Contains("list_videos_related_videos_items") ? t : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = P123PornoTo.Popup(host, page, detailHtml);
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
        string page = P123PornoTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"p123porno:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(P123PornoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("list_videos_related_videos_items") ? t : null;
            });

            var playlists = P123PornoTo.PlaylistRelated("p123porno/vidosik", (html ?? "").AsSpan());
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
