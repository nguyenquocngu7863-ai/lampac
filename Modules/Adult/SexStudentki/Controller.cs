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

namespace SexStudentki;

public class SexStudentkiController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public SexStudentkiController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", SexStudentkiTo.ChromeUA),
        ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        ("Accept-Language", "en-US,en;q=0.9"),
        ("Referer", SexStudentkiTo.SiteHost + "/")
    );

    async Task<string> Fetch(string url, Func<string, bool> ok = null)
    {
        string res = null;
        try
        {
            await httpHydra.GetSpan(url, span =>
            {
                string t = span.ToString();
                if (ok == null || ok(t))
                    res = t;
            }, addheaders: Headers());
        }
        catch { }
        return res;
    }

    [HttpGet, Staticache]
    [Route("sexstudentki")]
    async public Task<ActionResult> Index(string c, string sort = null, int pg = 1, string rel = null)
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

        c = SexStudentkiTo.ClampC(c);
        sort = SexStudentkiTo.ClampSort(sort, c);

        var menuTask = MenuAsync(null, sort, c);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sexstudentki:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html = await Fetch(SexStudentkiTo.Uri(init.host, c, sort, pg), t => t.Contains("class=\"video trailer\""));
            var playlists = SexStudentkiTo.Playlist("sexstudentki/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = SexStudentkiTo.Pages((html ?? "").AsSpan());
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = 1, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("sexstudentki/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string sort, string c)
    {
        var res = SexStudentkiTo.MenuHead(host, search, sort, c);
        res.AddRange(await MenuBaseAsync(c));
        return res;
    }

    async Task<List<MenuItem>> MenuBaseAsync(string c)
    {
        string key = ipkey("sexstudentki:taxonomy");

        if (!hybridCache.TryGetValue(key, out List<SexStudentkiTo.TaxItem> categories)
            || categories == null || categories.Count == 0)
        {
            if (!await menuLock.WaitAsync(3000))
                return SexStudentkiTo.Menu(host, SexStudentkiTo.CategoryList(ReadOnlySpan<char>.Empty), c);

            try
            {
                if (!hybridCache.TryGetValue(key, out categories)
                    || categories == null || categories.Count == 0)
                {
                    categories = SexStudentkiTo.CategoryList(ReadOnlySpan<char>.Empty);
                    hybridCache.Set(key, categories, cacheTime(720));
                }
            }
            finally
            {
                menuLock.Release();
            }
        }

        return SexStudentkiTo.Menu(host, categories, c);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("sexstudentki/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = SexStudentkiTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"sexstudentki:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(SexStudentkiTo.SiteHost + page, t => t.Contains("<source") || t.Contains("<video"));
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var qualitys = SexStudentkiTo.StreamLinks(detail);
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            // Token mp4 co expires (~3h) -> tro ve route proxy module, resolve lai khi phat.
            foreach (string q in new List<string>(qualitys.Keys))
            {
                if (!string.IsNullOrEmpty(qualitys[q]))
                    qualitys[q] = $"{host}/sexstudentki/video.mp4?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(q)}";
            }

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = SexStudentkiTo.PlaylistRelated("sexstudentki/vidosik", detail.AsSpan())
            };
            return e.Success(stream);
        });

        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    // Resolve token tuoi ngay truoc khi Redirect (cache /vidosik co the da cu).
    [HttpGet]
    [Route("sexstudentki/video.mp4")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        string page = SexStudentkiTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links");

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string detail = await Fetch(SexStudentkiTo.SiteHost + page, t => t.Contains("<source") || t.Contains("<video"));
        if (string.IsNullOrEmpty(detail))
            return OnError("stream_links");

        var links = SexStudentkiTo.StreamLinks(detail);
        if (links == null || links.Count == 0)
            return OnError("stream_links");

        string link;
        if (!string.IsNullOrEmpty(q) && links.TryGetValue(q, out string exact))
            link = exact;
        else
            links.TryGetValue("auto", out link);

        if (string.IsNullOrEmpty(link))
            link = links.Values.FirstOrDefault();

        if (string.IsNullOrEmpty(link))
            return OnError("stream_links");

        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", SexStudentkiTo.ChromeUA),
            ("Referer", SexStudentkiTo.SiteHost + "/")
        ));

        return Redirect(HostStreamProxy(link, headers, force_streamproxy: true));
    }

    [HttpGet]
    [Route("sexstudentki/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = SexStudentkiTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<SexStudentkiTo.PopupResult>($"sexstudentki:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(SexStudentkiTo.SiteHost + page, t => t.Contains("tags info-rows"));
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = SexStudentkiTo.Popup(host, page, detailHtml);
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
        string page = SexStudentkiTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"sexstudentki:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(SexStudentkiTo.SiteHost + page, t => t.Contains("videos-page mini"));
            var playlists = SexStudentkiTo.PlaylistRelated("sexstudentki/vidosik", (html ?? "").AsSpan());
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
