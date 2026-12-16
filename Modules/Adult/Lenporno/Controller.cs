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

namespace Lenporno;

public class LenpornoController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public LenpornoController() : base(ModInit.conf)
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
                ("User-Agent", LenpornoTo.ChromeUA),
                ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
                ("Accept-Language", "en-US,en;q=0.9"),
                ("Referer", LenpornoTo.SiteHost + "/")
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
                    await page.WaitForSelectorAsync("div.innercont", new Microsoft.Playwright.PageWaitForSelectorOptions()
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
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_lenporno");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
        return res;
    }

    [HttpGet, Staticache]
    [Route("lenporno")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string sort = null, string rel = null)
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

        c = LenpornoTo.ClampC(c);
        sort = LenpornoTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, sort, c);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"lenporno:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html = await Fetch(LenpornoTo.Uri(init.host, search, c, pg, sort), span =>
            {
                string t = span.ToString();
                return t.Contains("preview_link") ? t : null;
            });

            var playlists = LenpornoTo.Playlist("lenporno/vidosik", (html ?? "").AsSpan());

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch)
                    return e.Success((new List<PlaylistItem>(), pg));

                return e.Fail("playlists", refresh_proxy: true);
            }

            return e.Success((playlists, LenpornoTo.Pages((html ?? "").AsSpan())));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("lenporno/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string sort, string c)
    {
        var res = LenpornoTo.MenuHead(host, search, sort, c);
        res.AddRange(await MenuBaseAsync(c));
        return res;
    }

    async Task<List<MenuItem>> MenuBaseAsync(string c)
    {
        string key = ipkey("lenporno:taxonomy");

        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> categories)
            || categories == null || categories.Count == 0)
        {
            if (!await menuLock.WaitAsync(3000))
                return new List<MenuItem>();

            try
            {
                if (!hybridCache.TryGetValue(key, out categories)
                    || categories == null || categories.Count == 0)
                {
                    // Ten the loai lay tu site la tieng Nga -> dung ban dich tieng Viet tinh (dung slug).
                    categories = LenpornoTo.CategoryList(ReadOnlySpan<char>.Empty);
                    hybridCache.Set(key, categories, cacheTime(720));
                }
            }
            finally
            {
                menuLock.Release();
            }
        }

        return LenpornoTo.Menu(host, categories, c);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lenporno/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = LenpornoTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"lenporno:view2:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(LenpornoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("file:") ? t : null;
            });
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var qualitys = LenpornoTo.StreamLinks(detail);
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            // CDN cdnv365.com redirect file_fhd -> file_hq -> file_hd va KHONG tra
            // Access-Control-Allow-Origin -> <video crossOrigin="anonymous"> cua Lampa
            // chet voi Format error. Tro ve route proxy cua module.
            foreach (string q in new List<string>(qualitys.Keys))
            {
                if (!string.IsNullOrEmpty(qualitys[q]))
                    qualitys[q] = $"{(host ?? "").TrimEnd('/')}/lenporno/video.mp4?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(q)}";
            }

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = LenpornoTo.PlaylistRelated("lenporno/vidosik", detail.AsSpan())
            };
            return e.Success(stream);
        });
        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    // Proxy MP4: resolve link tuoi tu trang detail roi Redirect sang HostStreamProxy.
    [HttpGet]
    [Route("lenporno/video.mp4")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        string page = LenpornoTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links");
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string detail = await Fetch(LenpornoTo.SiteHost + page, span =>
        {
            string t = span.ToString();
            return t.Contains("file:") ? t : null;
        });

        var links = LenpornoTo.StreamLinks(detail);
        if (links == null || links.Count == 0)
            return OnError("stream_links");

        string link = null;
        if (!string.IsNullOrEmpty(q) && links.TryGetValue(q, out string exact))
            link = exact;
        else
            links.TryGetValue("auto", out link);
        if (string.IsNullOrEmpty(link) && links.Count > 0)
            link = links.Values.FirstOrDefault();
        if (string.IsNullOrEmpty(link))
            return OnError("stream_links");

        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", LenpornoTo.ChromeUA),
            ("Referer", LenpornoTo.SiteHost + "/")
        ));

        return Redirect(HostStreamProxy(link, headers, force_streamproxy: true));
    }

    [HttpGet]
    [Route("lenporno/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = LenpornoTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<LenpornoTo.PopupResult>($"lenporno:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(LenpornoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("video_categories") ? t : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = LenpornoTo.Popup(host, page, detailHtml);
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
        string page = LenpornoTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"lenporno:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(LenpornoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("Похожее видео") ? t : null;
            });

            var playlists = LenpornoTo.PlaylistRelated("lenporno/vidosik", (html ?? "").AsSpan());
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
