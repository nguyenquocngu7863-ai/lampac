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
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace Watchporn;

public class WatchpornController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);
    static List<MenuItem> menuBase;
    static DateTime menuBaseAt;

    public WatchpornController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", WatchpornTo.ChromeUA),
        ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        ("Accept-Language", "en-US,en;q=0.9"),
        ("Referer", WatchpornTo.SiteHost + "/")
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
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_watchporn");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
        return res;
    }

    [HttpGet, Staticache]
    [Route("watchporn")]
    async public Task<ActionResult> Index(string search, string c, string s, string m, string t, string sort, int pg = 1, string rel = null)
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

        c = WatchpornTo.ClampSlug(c);
        s = WatchpornTo.ClampSlug(s);
        m = WatchpornTo.ClampSlug(m);
        t = WatchpornTo.ClampSlug(t);
        sort = WatchpornTo.ClampSort(sort);

        if (!string.IsNullOrEmpty(c)) { s = null; m = null; t = null; }
        else if (!string.IsNullOrEmpty(s)) { m = null; t = null; }
        else if (!string.IsNullOrEmpty(m)) { t = null; }

        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, c, s, sort);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"watchporn:{search}:{c}:{s}:{m}:{t}:{sort}:{pg}"), 10, async e =>
        {
            string url;
            if (isSearch)
                url = WatchpornTo.SearchUrl(init.host, search, pg);
            else if (!string.IsNullOrEmpty(c))
                url = WatchpornTo.Uri(init.host, c, null, sort, pg);
            else if (!string.IsNullOrEmpty(s))
                url = WatchpornTo.Uri(init.host, null, s, sort, pg);
            else if (!string.IsNullOrEmpty(m))
                url = $"{init.host.TrimEnd('/')}/models/{m}/{pg}/";
            else if (!string.IsNullOrEmpty(t))
                url = $"{init.host.TrimEnd('/')}/tags/{t}/{pg}/";
            else
                url = WatchpornTo.Uri(init.host, null, null, sort, pg);

            string html = await Fetch(url, span =>
            {
                string x = span.ToString();
                return x.Contains("wp-card__link") ? x : null;
            });

            var playlists = WatchpornTo.Playlist("watchporn/vidosik", (html ?? "").AsSpan());

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c) || !string.IsNullOrEmpty(s) || !string.IsNullOrEmpty(m) || !string.IsNullOrEmpty(t))
                    return e.Success((new List<PlaylistItem>(), pg));

                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = WatchpornTo.Pages((html ?? "").AsSpan(), pg);
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("watchporn/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string s, string sort)
    {
        var res = WatchpornTo.MenuHead(host, search, c, s, sort);
        res.AddRange(await MenuBaseAsync(search));
        return res;
    }

    async Task<List<MenuItem>> MenuBaseAsync(string search)
    {
        if (!string.IsNullOrWhiteSpace(search))
            return new List<MenuItem>();

        if (menuBase != null && (DateTime.UtcNow - menuBaseAt).TotalHours < 6)
            return menuBase;

        await menuLock.WaitAsync();
        try
        {
            if (menuBase != null && (DateTime.UtcNow - menuBaseAt).TotalHours < 6)
                return menuBase;

            var res = new List<MenuItem>(2);

            string cats = await Fetch(WatchpornTo.SiteHost + "/categories/", span =>
            {
                string x = span.ToString();
                return x.Contains("list_categories_categories_list") ? x : null;
            });
            var catItems = WatchpornTo.Taxonomy(host, cats, "categories");
            if (catItems.Count > 0)
                res.Add(new MenuItem() { title = "Thể loại", playlist_url = "submenu", submenu = catItems });

            string studios = await Fetch(WatchpornTo.SiteHost + "/sites/", span =>
            {
                string x = span.ToString();
                return x.Contains("/sites/") ? x : null;
            });
            var studioItems = WatchpornTo.Taxonomy(host, studios, "sites");
            if (studioItems.Count > 0)
                res.Add(new MenuItem() { title = "Hãng phim", playlist_url = "submenu", submenu = studioItems });

            if (res.Count > 0)
            {
                menuBase = res;
                menuBaseAt = DateTime.UtcNow;
            }
        }
        finally
        {
            menuLock.Release();
        }

        return menuBase ?? new List<MenuItem>();
    }

    [HttpGet, Staticache(manually: true)]
    [Route("watchporn/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = WatchpornTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"watchporn:view:{page}", 10, jsonContext.StreamItem, async e =>
        {
            string detail = await WatchpornTo.GetDetailAsync(WatchpornTo.SiteHost + page);
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var raw = WatchpornTo.StreamLinks(detail);
            if (raw.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            var qualitys = new Dictionary<string, string>(raw.Count);
            foreach (var x in raw)
            {
                qualitys[x.Key] = $"{host}/watchporn/video?p={HttpUtility.UrlEncode(WatchpornTo.B64(x.Value))}"
                                + $"&q={HttpUtility.UrlEncode(x.Key)}&d={HttpUtility.UrlEncode(WatchpornTo.B64(page))}";
            }

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = WatchpornTo.PlaylistRelated("watchporn/vidosik", detail.AsSpan())
            };
            return e.Success(stream);
        });

        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    // /get_file/... chi tra 206 khi co cookie `kt_acctoken` cua phien detail => proxy bang
    // HttpClient chung (Session) de giu cookie; 403 thi fetch lai detail roi resolve lai.
    [HttpGet, Staticache(manually: true)]
    [Route("watchporn/video")]
    [Route("watchporn/video.mp4")]
    async public Task<ActionResult> Video(string p, string q, string d)
    {
        string url = WatchpornTo.UnB64(p);
        if (string.IsNullOrEmpty(url) || !url.StartsWith(WatchpornTo.SiteHost + "/get_file/", StringComparison.OrdinalIgnoreCase))
            return OnError("stream_links", refresh_proxy: true);

        var ctx = HttpContext;
        string range = ctx.Request.Headers["Range"].ToString();

        HttpResponseMessage resp = null;
        try { resp = await WatchpornTo.OpenStreamAsync(url, range); }
        catch { }

        if (resp == null || (int)resp.StatusCode == 403)
        {
            resp?.Dispose();
            resp = null;

            string page = WatchpornTo.DetailUrl(WatchpornTo.UnB64(d));
            if (page != null)
            {
                string detail = await WatchpornTo.GetDetailAsync(WatchpornTo.SiteHost + page);
                var raw = WatchpornTo.StreamLinks(detail ?? "");
                string fresh = null;
                if (!string.IsNullOrEmpty(q))
                    raw.TryGetValue(q, out fresh);
                if (string.IsNullOrEmpty(fresh) && raw.Count > 0)
                    fresh = raw.Values.First();

                if (!string.IsNullOrEmpty(fresh))
                {
                    try { resp = await WatchpornTo.OpenStreamAsync(fresh, range); }
                    catch { }
                }
            }
        }

        if (resp == null)
            return OnError("stream_links", refresh_proxy: true);

        using (resp)
        {
            if ((int)resp.StatusCode != 200 && (int)resp.StatusCode != 206)
                return OnError("stream_links", refresh_proxy: true);

            ctx.Response.StatusCode = (int)resp.StatusCode;
            ctx.Response.ContentType = resp.Content.Headers.ContentType?.ToString() ?? "video/mp4";
            ctx.Response.Headers["Accept-Ranges"] = "bytes";

            if (resp.Content.Headers.ContentRange != null)
                ctx.Response.Headers["Content-Range"] = resp.Content.Headers.ContentRange.ToString();
            if (resp.Content.Headers.ContentLength.HasValue)
                ctx.Response.ContentLength = resp.Content.Headers.ContentLength.Value;

            using var input = await resp.Content.ReadAsStreamAsync(ctx.RequestAborted);
            byte[] buf = new byte[131072];
            while (true)
            {
                int n = await input.ReadAsync(buf.AsMemory(0, buf.Length), ctx.RequestAborted);
                if (n <= 0)
                    break;
                await ctx.Response.Body.WriteAsync(buf.AsMemory(0, n), ctx.RequestAborted);
            }
        }

        return new EmptyResult();
    }

    [HttpGet]
    [Route("watchporn/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = WatchpornTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<WatchpornTo.PopupResult>($"watchporn:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(WatchpornTo.SiteHost + page, span =>
            {
                string x = span.ToString();
                return x.Contains("wp-vchip") || x.Contains("wp-cast") ? x : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = WatchpornTo.Popup(host, page, detailHtml);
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
        string page = WatchpornTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"watchporn:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(WatchpornTo.SiteHost + page, span =>
            {
                string x = span.ToString();
                return x.Contains("list_videos_related_videos") ? x : null;
            });

            var playlists = WatchpornTo.PlaylistRelated("watchporn/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (!cache.IsSuccess)
            return EmptyRel();
        return PlaylistResult(cache, await MenuAsync(null, null, null, null), total_pages: 1);
    }

    ActionResult EmptyRel()
        => Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
}
