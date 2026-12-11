using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;

namespace Xasiat;

public class XasiatController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttp2Client();

    public XasiatController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("xas")]
    async public Task<ActionResult> Index(string search, string sort, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        var cache = await InvokeCacheResult(ipkey($"xasiat:{search}:{sort}:{c}:{pg}"), 10, jsonContext.ListPlaylistItem, async e =>
        {
            // Luon gan client HTTP/2: worker relay tra challenge 403 khi request
            // la HTTP/1.1 (do 2026-12-11). Truoc day RegisterHttp chi chay khi
            // httpversion==1 -> bo qua client http2 da tao o tren.
            httpHydra.RegisterHttp(httpClient);

            List<PlaylistItem> playlists = null;

            string dbgUrl = XasiatTo.Relay(XasiatTo.Uri(init.host, search, sort, c, pg));
            string xhtml = await FetchHtmlAsync2(dbgUrl);
            if (!string.IsNullOrEmpty(xhtml))
                playlists = XasiatTo.Playlist("xas/vidosik", xhtml.AsSpan());
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: string.IsNullOrEmpty(search));

            return e.Success(playlists);
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        return PlaylistResult(cache,
            XasiatTo.Menu(host, search, sort, c)
        );
    }

    #region popup (giữ thẻ -> /xas/genres?uri= + "Related Videos")
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime at, List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel)> _infoCache = new();
    static readonly TimeSpan InfoTtl = TimeSpan.FromHours(6);

    [HttpGet]
    [Route("xas/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return EmptyPopup();

        string pageUrl = XasiatTo.DetailUrl(init.host, uri);
        if (pageUrl == null)
            return EmptyPopup();

        if (_infoCache.TryGetValue(pageUrl, out var hit)
            && DateTime.UtcNow - hit.at < InfoTtl && hit.chips != null)
        {
            return InfoResult(hit.chips, hit.rel, uri);
        }

        string html = await FetchHtmlAsync2(XasiatTo.Relay(pageUrl));

        if (string.IsNullOrEmpty(html))
            return EmptyPopup();

        var chips = XasiatTo.Chips(html);
        var rel = XasiatTo.PlaylistRelated("xas/vidosik", html, uri);

        if (chips.Count > 0 || rel.Count > 0)
            _infoCache[pageUrl] = (DateTime.UtcNow, chips, rel);

        return InfoResult(chips, rel, uri);
    }

    ActionResult InfoResult(List<(string kind, string slug, string name)> chips,
        List<PlaylistItem> rel, string uri)
    {
        var groups = new List<object>();

        foreach (var def in new[] {
            ("cat", "Thể loại"),
            ("model", "Diễn viên"),
            ("channel", "Kênh"),
            ("tag", "Thẻ") })
        {
            var items = chips?.Where(x => x.kind == def.Item1).Select(x => new
            {
                title = x.name,
                url = $"{host}/xas?c={def.Item1}/{HttpUtility.UrlEncode(x.slug)}"
            }).ToList();

            if (items == null || items.Count == 0)
                continue;

            groups.Add(new { title = def.Item2, items });
        }

        if (rel != null && rel.Count > 0)
        {
            groups.Add(new
            {
                title = "Liên quan",
                items = new[]
                {
                    new
                    {
                        title = "Video liên quan",
                        plain = true,
                        url = $"{host}/xas?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        string pageUrl = XasiatTo.DetailUrl(init.host, rel);
        if (pageUrl == null)
            return EmptyJson();

        List<PlaylistItem> playlists = null;

        if (_infoCache.TryGetValue(pageUrl, out var hit) && DateTime.UtcNow - hit.at < InfoTtl)
            playlists = hit.rel;

        if (playlists == null)
        {
            string html = await FetchHtmlAsync2(XasiatTo.Relay(pageUrl));

            if (string.IsNullOrEmpty(html))
                return EmptyJson();

            playlists = XasiatTo.PlaylistRelated("xas/vidosik", html, rel);
        }

        if (playlists == null || playlists.Count == 0)
            return EmptyJson();

        return PlaylistResult(playlists, false, null, total_pages: 1);
    }

    // Relay tra challenge theo luong .NET (TLS/HTTP2 fingerprint) nhung Chrome
    // that thi 200 (do 2026-12-11). HTTP truoc, HTTP loi thi browser (nhu Analdin).
    // Closure catch de tranh bien cuc bo bi capture qua async lambda.
    static async Task<string> FetchHtmlBrowserAsync(string url)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            Environment.SetEnvironmentVariable("DISPLAY", "127.0.0.1:1");
        Shared.PlaywrightCore.Chromium.HeadlessOverride = false;
        try
        {
            await Shared.PlaywrightCore.Chromium.CreateAsync();
            using var browser = new Shared.PlaywrightCore.PlaywrightBrowser();
            Microsoft.Playwright.IPage page = null;
            for (int i = 0; i < 2 && page == null; i++)
            {
                page = await browser.NewPageAsync(default, null, default, keepopen: false);
                if (page == null)
                    await Task.Delay(800);
            }
            if (page == null)
                return null;
            await page.GotoAsync(url, new Microsoft.Playwright.PageGotoOptions()
            {
                Timeout = 20000,
                WaitUntil = Microsoft.Playwright.WaitUntilState.DOMContentLoaded
            });
            try { await page.WaitForSelectorAsync("body", new Microsoft.Playwright.PageWaitForSelectorOptions() { Timeout = 8000 }); } catch { }
            return await page.ContentAsync();
        }
        catch
        {
            return null;
        }
    }

    async Task<string> FetchHtmlAsync2(string url)
    {
        string html = null;
        try
        {
            await httpHydra.GetSpan(url, span =>
            {
                html = span.ToString();
            });
            if (!string.IsNullOrEmpty(html) && html.Length > 3000
                && !html.Contains("Just a moment")
                && (html.Contains("class=\"item") || html.Contains("id=\"player\"") || html.Contains("flashvars")))
                return html;
        }
        catch { }
        return await FetchHtmlBrowserAsync(url);
    }

    ActionResult EmptyJson()
    {
        Response.Headers.CacheControl = "no-cache";
        return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
            "application/json; charset=utf-8");
    }

    ActionResult EmptyPopup() => Json(new { items = new object[0], groups = new object[0] });
    #endregion

    [HttpGet, Staticache(manually: true)]
    [Route("xas/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        string pageUrl = XasiatTo.DetailUrl(init.host, uri);
        if (pageUrl == null)
            return OnError("uri");

        string memKey = ipkey($"xasiat:view:{uri}");

        if (!hybridCache.TryGetValue(memKey, out (Dictionary<string, string> links, List<PlaylistItem> recomends) cache))
        {
            string html = await FetchHtmlAsync2(XasiatTo.Relay(pageUrl));

            if (string.IsNullOrEmpty(html))
                return OnError("html", refresh_proxy: true);

            cache.links = XasiatTo.StreamLinks(html);
            if (cache.links == null || cache.links.Count == 0)
                return OnError("stream_links", refresh_proxy: true);

            cache.recomends = XasiatTo.PlaylistRelated("xas/vidosik", html, uri);

            foreach (var p in cache.recomends)
            {
                if (!string.IsNullOrEmpty(p.video) && !p.video.StartsWith("http"))
                    p.video = host + "/" + p.video.TrimStart('/');
            }

            proxyManager?.Success();
            hybridCache.Set(memKey, cache, cacheTime(20));
        }

        if (related)
            return PlaylistResult(cache.recomends, false, null, total_pages: 1);

        return Json(new
        {
            qualitys = cache.links,
            recomends = cache.recomends
        });
    }
}
