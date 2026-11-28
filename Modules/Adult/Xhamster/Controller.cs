using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.PlaywrightCore;
using Microsoft.Playwright;
using Shared.Services.HTTP;
using Shared.Services.Hybrid;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Xhamster;

public class XhamsterController : BaseSisiController
{
    static readonly HttpClient http2Client = FriendlyHttp.CreateHttp2Client();

    public XhamsterController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 2)
                httpHydra.RegisterHttp(http2Client);
        };
    }

    [HttpGet]
    [Staticache(11)]
    [Route("xmr"), Route("xmrgay"), Route("xmrsml")]
    async public Task<ActionResult> Index(string search, string c, string q, string sort = "newest", int pg = 1)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        pg++;
        string plugin = Regex.Match(HttpContext.Request.Path.Value, "^/([a-z]+)").Groups[1].Value;

        SemaphorManager semaphore = null;
        string semaphoreKey = $"{plugin}:{search}:{sort}:{c}:{q}:{pg}";

        List<PlaylistItem> playlists = null;
        HybridCacheEntry<List<PlaylistItem>> entryCache;

        try
        {
        reset: // http запросы последовательно
            if (rch?.enable != true)
            {
                semaphore ??= new SemaphorManager(semaphoreKey, TimeSpan.FromSeconds(30));
                bool _acquired = await semaphore.WaitAsync();
                if (!_acquired)
                    return OnError();
            }

            entryCache = await hybridCache.EntryAsync(semaphoreKey, jsonContext.ListPlaylistItem);

            // fallback cache
            if (!entryCache.success)
            {
                string userKey = headerKeys(semaphoreKey, "accept");

                bool next = rch == null;
                if (!next)
                {
                    // user cache разделенный по ip
                    entryCache = await hybridCache.EntryAsync(userKey, jsonContext.ListPlaylistItem);
                    if (entryCache.success)
                        StatiCacheDisabled = true;
                    next = !entryCache.success;
                }

                if (next)
                {
                    string listHtml = await FetchTextAsync(
                        XhamsterTo.Relay(XhamsterTo.Uri(init.host, plugin, search, c, q, sort, pg)));
                    if (!string.IsNullOrEmpty(listHtml))
                        playlists = XhamsterTo.Playlist("xmr/vidosik", listHtml);

                    if (playlists == null || playlists.Count == 0)
                    {
                        if (IsRhubFallback())
                            goto reset;

                        return OnError("playlists", refresh_proxy: string.IsNullOrEmpty(search));
                    }

                    string memKey = semaphoreKey;

                    if (rch?.enable == true)
                    {
                        memKey = userKey;
                        StatiCacheDisabled = true;
                    }
                    else
                    {
                        proxyManager?.Success();
                    }

                    hybridCache.Set(memKey, playlists, cacheTime(10));
                }
            }
        }
        finally
        {
            semaphore?.Release();
        }

        if (playlists == null)
            playlists = entryCache.value;

        return PlaylistResult(
            playlists,
            entryCache.singleCache,
            string.IsNullOrEmpty(search) ? XhamsterTo.Menu(host, plugin, c, q, sort) : null
        );
    }

    [HttpGet, Staticache(manually: true)]
    [Route("xmr/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"xhamster:view:{uri}", 20, jsonContext.StreamItem, async e =>
        {
            string url = XhamsterTo.StreamLinksUri(init.host, uri);

            if (url == null)
                return e.Fail("uri");

            StreamItem stream_links = null;

            string detailHtml = await FetchTextAsync(XhamsterTo.Relay(url));
            if (!string.IsNullOrEmpty(detailHtml))
                stream_links = XhamsterTo.StreamLinks(init.host, "xmr/vidosik", detailHtml);

            if (stream_links?.qualitys == null || stream_links.qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(stream_links);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        return OnResult(cache);
    }

    // ================= HTTP =================
    // List qua worker relay chay duoc, nhung trang detail bi relay tra 503 (nginx):
    // lay bang Chromium cua Lampac khi HTTP khong ra HTML.
    async Task<string> FetchTextAsync(string url)
    {
        if (string.IsNullOrEmpty(url))
            return null;

        string html = null;
        try
        {
            await httpHydra.GetSpan(url, span => { html = span.ToString(); },
                newheaders: HeadersModel.Init(("Accept-Language", "en-US,en;q=0.9")));
        }
        catch { }

        if (!string.IsNullOrEmpty(html) && html.Length > 2000)
            return html;

        // Trang detail xhamster: m3u8 do JS sinh ra, view-source khong co -> phai mo
        // bang Chromium that (headless), cho DOM render roi moi lay ContentAsync.
        if (Chromium.Status != PlaywrightStatus.disabled)
        {
            try
            {
                using var browser = new PlaywrightBrowser();
                var page = await browser.NewPageAsync(init.plugin, new Dictionary<string, string>
                {
                    ["Accept-Language"] = "en-US,en;q=0.9"
                }, keepopen: true, imitationHuman: true);

                if (page != null)
                {
                    await page.GotoAsync(url, new PageGotoOptions
                    {
                        Timeout = 45_000,
                        WaitUntil = WaitUntilState.DOMContentLoaded
                    });
                    await page.WaitForTimeoutAsync(3000);
                    string dom = await page.ContentAsync();
                    if (!string.IsNullOrEmpty(dom) && dom.Length > 2000)
                        return dom;
                }
            }
            catch { }
        }

        return html;
    }

}
