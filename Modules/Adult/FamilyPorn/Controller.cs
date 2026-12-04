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

namespace FamilyPorn;

public class FamilyPornController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public FamilyPornController() : base(ModInit.conf)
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
                ("User-Agent", FamilyPornTo.ChromeUA),
                ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
                ("Accept-Language", "en-US,en;q=0.9"),
                ("Referer", FamilyPornTo.SiteHost + "/")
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
                    await page.WaitForSelectorAsync("div.thumb-horizontal", new Microsoft.Playwright.PageWaitForSelectorOptions()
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
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_f4m1lyp0rn");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
        return res;
    }

    [HttpGet, Staticache]
    [Route("familyporn")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null, string list = null)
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

        c = FamilyPornTo.ClampC(c);
        list = FamilyPornTo.ClampList(list);
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, c, list);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"familyporn:{search}:{c}:{list}:{pg}"), 10, async e =>
        {
            string url = FamilyPornTo.Uri(init.host, search, c, pg, list);
            string html = await Fetch(url, span =>
            {
                string t = span.ToString();
                return t.Contains("thumb-horizontal") ? t : null;
            });

            var playlists = FamilyPornTo.Playlist("familyporn/vidosik", (html ?? "").AsSpan());

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch)
                    return e.Success((new List<PlaylistItem>(), pg));

                return e.Fail("playlists", refresh_proxy: true);
            }

            return e.Success((playlists, FamilyPornTo.Pages((html ?? "").AsSpan())));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("familyporn/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    static List<MenuItem> MenuBase = null;

    async Task<List<MenuItem>> MenuAsync(string search, string c, string list)
    {
        var res = FamilyPornTo.MenuHead(host, search, c, list);
        res.AddRange(await MenuBaseAsync());
        return res;
    }

    async Task<List<MenuItem>> MenuBaseAsync()
    {
        if (MenuBase != null)
            return MenuBase;

        string key = ipkey("familyporn:taxonomy");

        if (!hybridCache.TryGetValue(key, out (List<(string name, string slug)> categories, List<(string name, string slug)> tags) tax)
            || tax.categories == null || tax.categories.Count == 0)
        {
            if (!await menuLock.WaitAsync(3000))
                return MenuBase ?? new List<MenuItem>();

            try
            {
                if (!hybridCache.TryGetValue(key, out tax)
                    || tax.categories == null || tax.categories.Count == 0)
                {
                    string catHtml = await Fetch(FamilyPornTo.SiteHost + "/categories/", span =>
                        span.Length > 1000 ? span.ToString() : null);

                    var categories = FamilyPornTo.CategoryList((catHtml ?? "").AsSpan());
                    if (categories.Count == 0)
                        categories = new List<(string name, string slug)>(FamilyPornTo.CatsFallback);

                    string tagHtml = await Fetch(FamilyPornTo.SiteHost + "/tags/", span =>
                        span.Length > 1000 ? span.ToString() : null);

                    var tags = FamilyPornTo.TagList((tagHtml ?? "").AsSpan());
                    if (tags.Count == 0)
                        tags = new List<(string name, string slug)>(FamilyPornTo.TagsFallback);

                    tax = (categories, tags);
                    hybridCache.Set(key, tax, cacheTime(720));
                }
            }
            finally
            {
                menuLock.Release();
            }
        }

        var menu = FamilyPornTo.Menu(host, tax.categories, tax.tags);
        if (tax.categories != null && tax.categories.Count > 0)
            MenuBase = menu;
        return menu;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("familyporn/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = FamilyPornTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"familyporn:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(FamilyPornTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("video_url:") ? t : null;
            });
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var qualitys = FamilyPornTo.StreamLinks(detail);
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = FamilyPornTo.PlaylistRelated("familyporn/vidosik", detail.AsSpan())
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
    [Route("familyporn/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = FamilyPornTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<FamilyPornTo.PopupResult>($"familyporn:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(FamilyPornTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("video_url:") ? t : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = FamilyPornTo.Popup(host, page, detailHtml);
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
        string page = FamilyPornTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"familyporn:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(FamilyPornTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("list_videos_related_videos_items") ? t : null;
            });

            var playlists = FamilyPornTo.PlaylistRelated("familyporn/vidosik", (html ?? "").AsSpan());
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
