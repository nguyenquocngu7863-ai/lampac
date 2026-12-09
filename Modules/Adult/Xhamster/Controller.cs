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
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace Xhamster;

public class XhamsterController : BaseSisiController
{
    static readonly HttpClient http2Client = FriendlyHttp.CreateHttp2Client();

    static readonly System.Collections.Concurrent.ConcurrentDictionary<
        string, (DateTime at, List<(string kind, string slug, string name)> chips)> _chips = new();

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
    async public Task<ActionResult> Index(string search, string c, string kind, string rel, string q, string sort = "newest", int pg = 1)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        // ===== mục "Liên quan": video cùng trang detail =====
        if (!string.IsNullOrWhiteSpace(rel))
        {
            if (!IsDetailUri(rel) || pg > 1)
                return EmptyJson();

            var relList = await InvokeCacheResult($"xhamster:rel:{rel}", 360,
                jsonContext.ListPlaylistItem, async e =>
            {
                string relHtml = await FetchTextAsync(XhamsterTo.StreamLinksUri(init.host, rel));
                var list = XhamsterTo.PlaylistRelated("xmr/vidosik", relHtml, rel);

                if (list == null || list.Count == 0)
                    return e.Fail("empty");

                return e.Success(list);
            });

            if (relList.Value == null || relList.Value.Count == 0)
                return EmptyJson();

            return PlaylistResult(relList.Value, false, null, total_pages: 1);
        }

        pg++;
        string plugin = Regex.Match(HttpContext.Request.Path.Value, "^/([a-z]+)").Groups[1].Value;

        SemaphorManager semaphore = null;
        string semaphoreKey = $"{plugin}:{search}:{sort}:{c}:{kind}:{q}:{pg}";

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
                        !string.IsNullOrEmpty(kind)
                            ? XhamsterTo.ChipUri(init.host, plugin, kind, c, pg)
                            : XhamsterTo.Uri(init.host, plugin, search, c, q, sort, pg));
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

            string detailHtml = await FetchTextAsync(url);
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

    [HttpGet]
    [Staticache(manually: true)]
    [Route("xmr/genres"), Route("xmrgay/genres"), Route("xmrsml/genres")]
    async public Task<ActionResult> Genres(string uri, string rel, string kind, int pg = 1)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return EmptyPopup();

        if (!IsDetailUri(uri))
            return EmptyPopup();

        // ===== mục "Liên quan": list video cùng trang detail =====
        if (!string.IsNullOrEmpty(rel))
        {
            if (pg > 1)
                return EmptyJson();

            if (!IsDetailUri(uri))
                return EmptyJson();

            var relatedVideos = await InvokeCacheResult($"xhamster:rel:{uri}", 360,
                jsonContext.ListPlaylistItem, async e =>
            {
                string relHtml = await FetchTextAsync(XhamsterTo.StreamLinksUri(init.host, uri));
                var list = XhamsterTo.PlaylistRelated("xmr/vidosik", relHtml, uri);

                if (list == null || list.Count == 0)
                    return e.Fail("empty");

                return e.Success(list);
            });

            if (relatedVideos.Value == null || relatedVideos.Value.Count == 0)
                return EmptyJson();

            return PlaylistResult(relatedVideos.Value, false, null, total_pages: 1);
        }

        // ===== mục chip của trang detail (cache RAM 6h theo uri) =====
        if (!_chips.TryGetValue(uri, out var hit)
            || DateTime.UtcNow - hit.at > TimeSpan.FromMinutes(360)
            || hit.chips.Count == 0)
        {
            List<(string kind, string slug, string name)> list = null;

            try
            {
                string html = await FetchTextAsync(XhamsterTo.StreamLinksUri(init.host, uri));
                list = XhamsterTo.Chips(html);
            }
            catch { }

            if (list == null || list.Count == 0)
                return EmptyPopup();

            _chips[uri] = (DateTime.UtcNow, list);
            hit = (DateTime.UtcNow, list);
        }

        var chips = hit.chips;

        if (chips == null || chips.Count == 0)
            return EmptyPopup();

        return GenresResult(chips, uri, kind);

    }

    ActionResult GenresResult(List<(string kind, string slug, string name)> chips, string uri, string kind)
    {
        string plugin = Regex.Match(HttpContext.Request.Path.Value, "^/([a-z]+)").Groups[1].Value;

        // đang lọc theo 1 chip -> ẩn nhóm đó cho đỡ nhiễu
        var groups = new List<object>(4);

        foreach (var def in new[]
        {
            ("cat", "Thể loại"),
            ("model", "Diễn viên"),
            ("channel", "Kênh"),
            ("tag", "Thẻ")
        })
        {
            if (def.Item1 == kind)
                continue;

            var items = chips.Where(x => x.kind == def.Item1).Select(x => new
            {
                title = x.name,
                url = $"{host}/{plugin}?c={HttpUtility.UrlEncode(x.slug)}&kind={x.kind}"
            }).ToList();

            if (items.Count == 0)
                continue;

            groups.Add(new { title = def.Item2, items });
        }

        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Video liên quan",
                    plain = true,
                    url = $"{host}/{plugin}?rel={HttpUtility.UrlEncode(uri)}"
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    /// <summary>
    /// uri popup là path tương đối của trang detail (vd "videos/slug-id") hoặc URL tuyệt đối
    /// cùng host. Chặn SSRF: chỉ nhận path nội bộ hoặc host của site.
    /// </summary>
    bool IsDetailUri(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return false;

        if (!uri.Contains("://", StringComparison.Ordinal))
            return !uri.StartsWith("//", StringComparison.Ordinal)
                && !uri.StartsWith("/", StringComparison.Ordinal);

        return System.Uri.TryCreate(uri, UriKind.Absolute, out var u)
            && init.host.Contains(u.Host, StringComparison.OrdinalIgnoreCase);
    }

    ActionResult EmptyPopup() => Json(new { items = new object[0], groups = new object[0] });

    ActionResult EmptyJson()
    {
        Response.Headers.CacheControl = "no-cache";
        return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
            "application/json; charset=utf-8");
    }


    // ================= HTTP =================
    // lay bang Chromium cua Lampac khi HTTP khong ra HTML.
    async Task<string> FetchTextAsync(string url)
    {
        if (string.IsNullOrEmpty(url))
            return null;

        // xhstream nhớ "section" trong cookie _cfg: sau khi mở /shemale, MỌI request tiếp theo
        // (kể cả /xmr) trả về nội dung shemale. HttpClient dùng chung giữ CookieContainer
        // -> truyền container riêng cho từng request để cô lập phiên.
        CookieContainer cookieJar = new CookieContainer();

        // FriendlyHttp chi dung container rieng khi Count > 0 (neu rong thi roi ve
        // HttpClientFactory dung chung cookie). Them 1 cookie moc de co lap phien.
        try
        {
            var u = new Uri(url);
            cookieJar.Add(new System.Net.Cookie("xmr_iso", "1") { Domain = u.Host });
        }
        catch { }

        string html = null;
        try
        {
            await httpHydra.GetSpan(url, span => { html = span.ToString(); },
                newheaders: HeadersModel.Init(("Accept-Language", "en-US,en;q=0.9")),
                cookieContainer: cookieJar);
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
