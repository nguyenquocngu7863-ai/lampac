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

namespace Pornobriz;

public class PornobrizController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public PornobrizController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", PornobrizTo.ChromeUA),
        ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        ("Accept-Language", "en-US,en;q=0.9,ru;q=0.8"),
        ("Referer", PornobrizTo.SiteHost + "/")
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

    // Tim kiem la POST /search/ (field "query"), GET /search/<q>/ tra 0 ket qua.
    async Task<T> PostSearch<T>(string search, Func<ReadOnlySpan<char>, T> parse) where T : class
    {
        T res = null;

        try
        {
            string body = "query=" + HttpUtility.UrlEncode(search.Trim());
            await httpHydra.PostSpan(PornobrizTo.SearchUrl(init.host), body, span =>
            {
                res = parse(span);
            }, addheaders: Headers());
        }
        catch { }

        return res ?? await FetchChromium(PornobrizTo.SearchUrl(init.host) + "?query=" + HttpUtility.UrlEncode(search.Trim()), parse);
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
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_pornobriz");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
        return res;
    }

    [HttpGet, Staticache]
    [Route("pornobriz")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null, string list = null)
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

        c = PornobrizTo.ClampC(c);
        sort = PornobrizTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, c, sort);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"pornobriz:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html;
            if (isSearch)
            {
                html = await PostSearch(search, span =>
                {
                    string t = span.ToString();
                    return t.Contains("thumb_main") || t.Contains("full-category") ? t : null;
                });
            }
            else
            {
                html = await Fetch(PornobrizTo.Uri(init.host, c, sort, pg), span =>
                {
                    string t = span.ToString();
                    return t.Contains("thumb_main") ? t : null;
                });
            }

            var playlists = PornobrizTo.Playlist("pornobriz/vidosik", (html ?? "").AsSpan());

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));

                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = isSearch ? pg : PornobrizTo.Pages((html ?? "").AsSpan(), pg);
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("pornobriz/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = PornobrizTo.MenuHead(host, search, c, sort);
        res.AddRange(MenuBase(search, c));
        return res;
    }

    // Khong cache MenuItem tinh: dung lai theo `c` moi request.
    List<MenuItem> MenuBase(string search, string c)
    {
        if (!string.IsNullOrWhiteSpace(search))
            return new List<MenuItem>();

        if (pornobrizCategories == null || pornobrizCategories.Count == 0)
            pornobrizCategories = new List<(string name, string slug)>(PornobrizTo.CatsFallback);

        return PornobrizTo.Menu(host, pornobrizCategories, c);
    }

    static List<(string name, string slug)> pornobrizCategories = null;

    [HttpGet, Staticache(manually: true)]
    [Route("pornobriz/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = PornobrizTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"pornobriz:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string embed = PornobrizTo.EmbedUrl(page);
            if (string.IsNullOrEmpty(embed))
                return e.Fail("stream_links", refresh_proxy: true);

            string player = await Fetch(embed, span =>
            {
                string t = span.ToString();
                return t.Contains("type=\"video/mp4\"") ? t : null;
            });

            var qualitys = PornobrizTo.StreamLinks(player ?? "");
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            // Related nam o trang detail (trang embed khong co).
            string detail = await Fetch(PornobrizTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("floats clearfix related") ? t : null;
            });

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = PornobrizTo.PlaylistRelated("pornobriz/vidosik", detail.AsSpan())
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
    [Route("pornobriz/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = PornobrizTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<PornobrizTo.PopupResult>($"pornobriz:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(PornobrizTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("Категории:") || t.Contains("floats clearfix related") ? t : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = PornobrizTo.Popup(host, page, detailHtml);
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
        string page = PornobrizTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"pornobriz:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(PornobrizTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("floats clearfix related") ? t : null;
            });

            var playlists = PornobrizTo.PlaylistRelated("pornobriz/vidosik", (html ?? "").AsSpan());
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
