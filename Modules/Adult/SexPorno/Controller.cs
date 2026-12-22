using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.Services.HTTP;
using Shared.Models.Base;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Web;

namespace SexPorno;

public class SexPornoController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public SexPornoController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", SexPornoTo.ChromeUA),
        ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        ("Accept-Language", "ru-RU,ru;q=0.9,en;q=0.8")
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
    [Route("sexporno")]
    async public Task<ActionResult> Index(string search, string c, string sort = null, int pg = 1, string rel = null)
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
        c = SexPornoTo.ClampC(c);
        sort = SexPornoTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);
        if (isSearch) sort = "";

        var menuTask = MenuAsync(search, c, sort);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sexporno:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string url = SexPornoTo.Uri(init.host, search, c, sort, pg);
            string html = await Fetch(url, t => t.Contains("thumb-list__item") || t.Contains("video-thumb__container"));
            var playlists = SexPornoTo.Playlist("sexporno/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = isSearch ? pg : SexPornoTo.Pages((html ?? "").AsSpan(), pg);
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("sexporno/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = SexPornoTo.MenuHead(host, search, c, sort);
        if (string.IsNullOrWhiteSpace(search))
            res.AddRange(await MenuBaseAsync());
        return res;
    }

    static List<MenuItem> MenuBase = null;

    Task<List<MenuItem>> MenuBaseAsync()
    {
        if (MenuBase != null)
            return Task.FromResult(MenuBase);

        // Danh sach the loai tinh (tieng Viet) — on dinh, khong phu thuoc trang /categories/.
        var categories = new List<(string name, string slug)>(SexPornoTo.CatsFallback);
        MenuBase = SexPornoTo.Menu(host, categories);
        return Task.FromResult(MenuBase);
    }

    static readonly HttpClient redirectClient = new(new System.Net.Http.SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true }
    });

    async Task<string> ResolveRedirect(string url)
    {
        for (int hop = 0; hop < 3; hop++)
        {
            try
            {
                using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", SexPornoTo.ChromeUA);
                req.Headers.TryAddWithoutValidation("Range", "bytes=0-0");
                using var resp = await redirectClient.SendAsync(req, System.Net.Http.HttpCompletionOption.ResponseHeadersRead);
                int code = (int)resp.StatusCode;
                if (code != 301 && code != 302 && code != 303 && code != 307 && code != 308)
                    return url;
                var loc = resp.Headers.Location;
                if (loc == null)
                    return null;
                url = loc.IsAbsoluteUri ? loc.ToString() : new System.Uri(new System.Uri(url), loc).ToString();
            }
            catch { return null; }
        }
        return url;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("sexporno/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = SexPornoTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"sexporno:view2:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(SexPornoTo.SiteHost + page, t => t.Contains("<video") || t.Contains("thumb-list__item"));
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var qualitys = SexPornoTo.StreamLinks(detail);
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            // vc.pckcdn.net 302 sang s8/s9.pckcdn.net (CDN con). Player app bao
            // "Format error" khi gap redirect nay => resolve 302 (Range 0-0) lay URL CDN cuoi.
            foreach (var q in qualitys.Keys.ToList())
            {
                string direct = await ResolveRedirect(qualitys[q]);
                if (!string.IsNullOrEmpty(direct))
                    qualitys[q] = direct;
            }

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = SexPornoTo.PlaylistRelated("sexporno/vidosik", detail.AsSpan())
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
    [Route("sexporno/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = SexPornoTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<SexPornoTo.PopupResult>($"sexporno:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(SexPornoTo.SiteHost + page, t => t.Contains("thumb-tags__tag") || t.Contains("Смотри еще"));
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = SexPornoTo.Popup(host, page, detailHtml);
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
        string page = SexPornoTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"sexporno:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(SexPornoTo.SiteHost + page, t => t.Contains("Смотри еще"));
            var playlists = SexPornoTo.PlaylistRelated("sexporno/vidosik", (html ?? "").AsSpan());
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
