using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.Services.HTTP;
using Shared.Services.Hybrid;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace Ebun;

public class EbunController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static List<(string name, string slug)> categories = null;

    public EbunController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", EbunTo.ChromeUA),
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
    [Route("ebun")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
        {
            if (pg > 1)
                return EmptyRel();
            return await RelatedList(rel);
        }

        // Site khong co URL phan trang (chi nut load-more AJAX ket noi session) => chi trang 1.
        if (pg < 1) pg = 1;
        c = EbunTo.ClampC(c);
        bool isSearch = !string.IsNullOrWhiteSpace(search);

        var menuTask = MenuAsync(search, c);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"ebun:{search}:{c}:{pg}"), 10, async e =>
        {
            if (pg > 1 && !isSearch)
                return e.Success((new List<PlaylistItem>(), pg));
            string url = isSearch ? EbunTo.SearchUrl(init.host, search, pg) : EbunTo.Uri(init.host, c, pg);
            string html = await Fetch(url, t => t.Contains("item th-item"));

            var playlists = EbunTo.Playlist("ebun/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = EbunTo.Pages((html ?? "").AsSpan(), pg);
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("ebun/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c)
    {
        var res = EbunTo.MenuHead(host, search);
        if (string.IsNullOrWhiteSpace(search))
            res.AddRange(EbunTo.Menu(host, await CategoriesAsync(), c));
        return res;
    }

    async Task<List<(string name, string slug)>> CategoriesAsync()
    {
        if (categories != null && categories.Count > 0)
            return categories;

        // Ten the loai tieng Nga -> tra theo bang Viet hoa (luat menu: khong Cyrillic).
        categories = new List<(string, string)>(EbunTo.CatsFallback);
        return categories;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("ebun/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = EbunTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"ebun:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(EbunTo.SiteHost + page, t => t.Contains("iframe") || t.Contains("videos/"));
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            // Stream nam trong embed 666-emded.com/embed/<id> (iframe cua trang detail).
            string embed = EbunTo.EmbedUrl(detail);
            string embedHtml = embed == null ? null : await Fetch(embed, t => t.Contains("video_url") || t.Contains("get_file"));
            var qualitys = EbunTo.StreamLinks(embedHtml ?? "");
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = EbunTo.PlaylistRelated("ebun/vidosik", detail.AsSpan())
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
    [Route("ebun/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = EbunTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<EbunTo.PopupResult>($"ebun:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(EbunTo.SiteHost + page, t => t.Contains("list_videos_related_videos_items"));
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = EbunTo.Popup(host, page, detailHtml);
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
        string page = EbunTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"ebun:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(EbunTo.SiteHost + page, t => t.Contains("list_videos_related_videos_items"));
            var playlists = EbunTo.PlaylistRelated("ebun/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (!cache.IsSuccess)
            return EmptyRel();
        return PlaylistResult(cache, await MenuAsync(null, null), total_pages: 1);
    }

    ActionResult EmptyRel()
        => Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
}
