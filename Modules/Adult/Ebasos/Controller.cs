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

namespace Ebasos;

public class EbasosController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static List<MenuItem> MenuBase = null;

    public EbasosController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", EbasosTo.ChromeUA),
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
    [Route("ebasos")]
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
        c = EbasosTo.ClampC(c);
        sort = EbasosTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);
        if (isSearch) sort = "";

        var menuTask = MenuAsync(search, c, sort);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"ebasos:v2:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string url = EbasosTo.Uri(init.host, search, c, sort, pg);
            string html = await Fetch(url, t => t.Contains("list_videos_common_videos_list_items") || t.Contains("list_videos_videos_list_search_result_items"));
            var playlists = EbasosTo.Playlist("ebasos/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = isSearch ? pg : EbasosTo.Pages((html ?? "").AsSpan(), pg);
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = cache.Value.total_pages > 0 ? cache.Value.total_pages : pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("ebasos/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = EbasosTo.MenuHead(host, search, c, sort);
        if (string.IsNullOrWhiteSpace(search))
            res.AddRange(await MenuBaseAsync());
        return res;
    }

    Task<List<MenuItem>> MenuBaseAsync()
    {
        if (MenuBase != null)
            return Task.FromResult(MenuBase);
        var categories = new List<(string name, string slug)>(EbasosTo.CatsFallback);
        MenuBase = EbasosTo.Menu(host, categories);
        return Task.FromResult(MenuBase);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("ebasos/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = EbasosTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"ebasos:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(EbasosTo.SiteHost + page, t => t.Contains("<iframe") || t.Contains("list_videos_related_videos_items"));
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            string embed = EbasosTo.EmbedUrl(detail);
            if (embed == null)
                return e.Fail("stream_links", refresh_proxy: true);

            // bindingToIP: embed phai lay bang cung session cookie (httpHydra giu cookie jar) roi moi goi
            // video_url (get_file 302) — voucher trong flashvars gan voi phien embed.
            string embedHtml = await Fetch(embed, t => t.Contains("video_url"));
            var qualitys = EbasosTo.StreamLinks(embedHtml ?? "");
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = EbasosTo.PlaylistRelated("ebasos/vidosik", detail.AsSpan())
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
    [Route("ebasos/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = EbasosTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<EbasosTo.PopupResult>($"ebasos:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(EbasosTo.SiteHost + page, t => t.Contains("/categories/") && t.Contains("list_videos_related_videos_items"));
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = EbasosTo.Popup(host, page, detailHtml);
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
        string page = EbasosTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"ebasos:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(EbasosTo.SiteHost + page, t => t.Contains("list_videos_related_videos_items"));
            var playlists = EbasosTo.PlaylistRelated("ebasos/vidosik", (html ?? "").AsSpan());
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
