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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace Lenkino;

public class LenkinoController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public LenkinoController() : base(ModInit.conf)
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
                ("User-Agent", LenkinoTo.ChromeUA),
                ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
                ("Accept-Language", "en-US,en;q=0.9"),
                ("Referer", LenkinoTo.SiteHost + "/")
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
                    await page.WaitForSelectorAsync("div.item", new Microsoft.Playwright.PageWaitForSelectorOptions()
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
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_lenkino");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
        return res;
    }

    [HttpGet, Staticache]
    [Route("lenkino")]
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

        c = LenkinoTo.ClampC(c);
        sort = LenkinoTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, sort, c);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"lenkino:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html = await Fetch(LenkinoTo.Uri(init.host, search, c, pg, sort), span =>
            {
                string t = span.ToString();
                return t.Contains("itm-tit") ? t : null;
            });

            var playlists = LenkinoTo.Playlist("lenkino/vidosik", (html ?? "").AsSpan());

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch)
                    return e.Success((new List<PlaylistItem>(), pg));

                return e.Fail("playlists", refresh_proxy: true);
            }

            return e.Success((playlists, LenkinoTo.Pages((html ?? "").AsSpan())));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        // PlaylistResult cua Shared tra 503 khi list rong -> danh muc khong co phim (hoac slug
        // sai) thanh loi. Trang ve duoc ma 0 card thi tra JSON rong.
        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = 1, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("lenkino/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string sort, string c)
    {
        var res = LenkinoTo.MenuHead(host, search, sort, c);
        res.AddRange(await MenuBaseAsync(c));
        return res;
    }

    // CHI cache du lieu taxonomy, KHONG cache MenuItem: nhan "Thể loại: <dang chon>"
    // phu thuoc `c` cua tung request nen cache ca menu se dong bang nhan request dau.
    // ValueTuple khong serialize duoc qua hybridCache -> dung LenkinoTo.TaxItem.
    async Task<List<MenuItem>> MenuBaseAsync(string c)
    {
        string key = ipkey("lenkino:taxonomy:v2");

        if (!hybridCache.TryGetValue(key, out List<LenkinoTo.TaxItem> categories)
            || categories == null || categories.Count == 0)
        {
            if (!await menuLock.WaitAsync(3000))
                return LenkinoTo.Menu(host, LenkinoTo.CategoryList(ReadOnlySpan<char>.Empty), c);

            try
            {
                if (!hybridCache.TryGetValue(key, out categories)
                    || categories == null || categories.Count == 0)
                {
                    // Ten the loai lay tu site la tieng Nga -> dung ban dich tieng Viet tinh (dung slug).
                    categories = LenkinoTo.CategoryList(ReadOnlySpan<char>.Empty);
                    hybridCache.Set(key, categories, cacheTime(720));
                }
            }
            finally
            {
                menuLock.Release();
            }
        }

        return LenkinoTo.Menu(host, categories, c);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lenkino/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = LenkinoTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"lenkino:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(LenkinoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("video_url") ? t : null;
            });
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var qualitys = await ResolveStreamLinks(page, detail);
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            // Token video_file DOI moi lan load detail (~30-60s) -> tra URL tho cho client
            // thi vai phut sau la 404 "Format error". Tro ve route proxy cua module;
            // token tuoi duoc resolve lai ngay truoc khi Redirect.
            foreach (string q in new List<string>(qualitys.Keys))
            {
                if (!string.IsNullOrEmpty(qualitys[q]))
                    qualitys[q] = $"{host}/lenkino/video.mp4?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(q)}";
            }

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = LenkinoTo.PlaylistRelated("lenkino/vidosik", detail.AsSpan())
            };
            return e.Success(stream);
        });
        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    // Do 2026-12-15: link trong trang detail (mob.lenkino.love/video_file/...) tra 302
    // placeholder lenembed.com/static/vid/ahl.mp4 (48288 byte). Trang embed
    // lenembed.com/embed/<id>/ tra link that (video_url 480p -> 206 video/mp4).
    async Task<Dictionary<string, string>> ResolveStreamLinks(string page, string detail)
    {
        var links = new Dictionary<string, string>();

        string embedUrl = LenkinoTo.EmbedUrl(page);
        if (embedUrl != null)
        {
            string embedHtml = await Fetch(embedUrl, span =>
            {
                string t = span.ToString();
                return t.Contains("video_url") ? t : null;
            });
            if (!string.IsNullOrEmpty(embedHtml))
            {
                var emb = LenkinoTo.StreamLinks(embedHtml);
                if (emb != null)
                {
                    foreach (var kv in emb)
                    {
                        if (!LenkinoTo.IsPlaceholder(kv.Value) && !LenkinoTo.IsEmbedHome(kv.Value) && !links.ContainsKey(kv.Key))
                            links[kv.Key] = kv.Value;
                    }
                }
            }
        }

        // Fallback: link trong detail, nhung xac minh khong bi 302 placeholder.
        var det = LenkinoTo.StreamLinks(detail);
        if (det != null)
        {
            foreach (var kv in det)
            {
                if (LenkinoTo.IsPlaceholder(kv.Value) || links.ContainsKey(kv.Key))
                    continue;
                string finalUrl = await ResolveRedirect(kv.Value);
                if (finalUrl != null && !LenkinoTo.IsPlaceholder(finalUrl))
                    links[kv.Key] = kv.Value;
            }
        }

        if (links.Count > 0 && !links.ContainsKey("auto"))
        {
            foreach (string q in new[] { "1080p", "720p", "480p", "360p", "240p" })
            {
                if (links.TryGetValue(q, out string u)) { links["auto"] = u; break; }
            }
        }
        return links;
    }

    // Theo redirect cua CDN de biet link that hay placeholder (ahl.mp4).
    async Task<string> ResolveRedirect(string url)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", LenkinoTo.ChromeUA);
            req.Headers.TryAddWithoutValidation("Referer", LenkinoTo.EmbedHost + "/");
            req.Headers.TryAddWithoutValidation("Range", "bytes=0-0");
            using var res = await httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            return res.RequestMessage?.RequestUri?.ToString() ?? url;
        }
        catch { return null; }
    }

    // Proxy MP4: token video_file chi song ngan, nen resolve lai ngay tai day
    // (khong dung cache StreamItem da cu) -> Redirect sang HostStreamProxy.
    [HttpGet]
    [Route("lenkino/video.mp4")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        string page = LenkinoTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links");

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string detail = await Fetch(LenkinoTo.SiteHost + page, span =>
        {
            string t = span.ToString();
            return t.Contains("video_url") ? t : null;
        });

        var links = await ResolveStreamLinks(page, detail);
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

        // Do 2026-12-15: CDN lenembed chi tra video that (206, ~202MB) khi Referer
        // dung la trang embed; thieu/sai referer -> placeholder ahl.mp4 (48288 byte).
        string embedUrl = LenkinoTo.EmbedUrl(page);
        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", LenkinoTo.ChromeUA),
            ("Referer", embedUrl ?? LenkinoTo.SiteHost + "/")
        ));

        return Redirect(HostStreamProxy(link, headers, force_streamproxy: true));
    }

    [HttpGet]
    [Route("lenkino/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = LenkinoTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<LenkinoTo.PopupResult>($"lenkino:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(LenkinoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("video_url") ? t : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = LenkinoTo.Popup(host, page, detailHtml);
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
        string page = LenkinoTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"lenkino:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(LenkinoTo.SiteHost + page, span =>
            {
                string t = span.ToString();
                return t.Contains("list_videos_related_videos") ? t : null;
            });

            var playlists = LenkinoTo.PlaylistRelated("lenkino/vidosik", (html ?? "").AsSpan());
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
