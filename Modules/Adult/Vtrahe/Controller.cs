using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
namespace Vtrahe;
public class VtraheController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly System.Threading.SemaphoreSlim menuLock = new(1, 1);

    // site là DLE cp1251 -> GetSpan mặc định UTF8 sẽ vỡ tiếng Nga
    static readonly Encoding cp1251 = Encoding.GetEncoding(1251);

    static Task Get(string url, Action<ReadOnlySpan<char>> spanAction)
        => Http.GetSpan(url, spanAction, cp1251, timeoutSeconds: 20, useDefaultHeaders: true);

    public VtraheController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    [HttpGet, Staticache]
    [Route("vtrahe")]
    async public Task<ActionResult> Index(string c, string search, int pg = 1, string rel = null, string list = null)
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

        list = VtraheTo.ClampList(list, search, c);
        var menuTask = MenuAsync(list);

    rhubFallback:
        var cache = await InvokeCacheResult($"vtrahe:{c}:{search}:{list}:{pg}", 60, jsonContext.ListPlaylistItem, async e =>
        {
            List<PlaylistItem> playlists = null;
            await Get(VtraheTo.Uri(init.host, c, search, pg, list), span =>
            {
                playlists = VtraheTo.Playlist(init.host, span);
            });
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);
            return e.Success(playlists);
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        return PlaylistResult(cache, await menuTask);
    }

    [HttpGet]
    [Route("vtrahe/menu")]
    async public Task<ActionResult> Menu()
    {
        var categories = await CategoriesAsync();
        List<MenuItem> menu = new List<MenuItem>()
        {
            new MenuItem() { title = "Danh sách", playlist_url = "submenu", submenu = VtraheStream.ListMenu(host) }
        };
        foreach (var batch in ToChunks(categories, 25))
            menu.Add(new MenuItem { title = "Thể loại", playlist_url = "submenu", submenu = new List<MenuItem>(batch) });
        return Json(menu);
    }

    // dòng 1 Tìm kiếm · KHÔNG có dòng sort (site không có sort) · dòng 3 Danh sách · dòng 4 Thể loại
    async Task<List<MenuItem>> MenuAsync(string list)
    {
        var menu = new List<MenuItem>()
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/vtrahe" }
        };

        menu.Add(new MenuItem()
        {
            title = "Danh sách: " + VtraheTo.ListLabel(list ?? "latest-updates"),
            playlist_url = "submenu",
            submenu = VtraheStream.ListMenu(host)
        });

        var categories = await CategoriesAsync();
        if (categories.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = "Thể loại",
                playlist_url = "submenu",
                submenu = new List<MenuItem>(categories)
            });
        }

        return menu;
    }

    async Task<List<MenuItem>> CategoriesAsync()
    {
        const string memKey = "vtrahe:menu:v1";

        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit != null && hit.Count > 0)
            return hit;

        if (!await menuLock.WaitAsync(3000))
            return new List<MenuItem>();

        try
        {
            if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit2) && hit2 != null && hit2.Count > 0)
                return hit2;

            List<MenuItem> categories = null;
            await Get(VtraheTo.SiteHost + "/", span =>
            {
                categories = VtraheTo.Categories(host, span);
            });

            if (categories != null && categories.Count > 0)
            {
                hybridCache.Set(memKey, categories, cacheTime(720));
                return categories;
            }

            return new List<MenuItem>();
        }
        finally
        {
            menuLock.Release();
        }
    }

    static IEnumerable<List<MenuItem>> ToChunks(List<MenuItem> src, int size)
    {
        for (int i = 0; i < src.Count; i += size)
        {
            int n = System.Math.Min(size, src.Count - i);
            yield return src.GetRange(i, n);
        }
    }

    [HttpGet, Staticache(manually: true)]
    [Route("vtrahe/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = VtraheTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"vtrahe:view:{page}", 180, jsonContext.StreamItem, async e =>
        {
            StreamItem stream = null;
            await Get(VtraheTo.SiteHost + page, span =>
            {
                stream = VtraheStream.Stream(span);
                if (stream != null)
                    stream.recomends = VtraheTo.Related(VtraheTo.SiteHost, span);
            });
            if (stream == null)
                return e.Fail("stream_links", refresh_proxy: true);
            return e.Success(stream);
        });
        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    [HttpGet]
    [Route("vtrahe/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = VtraheTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<VtraheStream.PopupResult>($"vtrahe:info:{page}", 360, async e =>
        {
            string detailHtml = null;
            await Get(VtraheTo.SiteHost + page, span =>
            {
                detailHtml = new string(span);
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);
            var popup = VtraheStream.Popup(host, page, detailHtml.AsSpan());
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

    async Task<ActionResult> RelatedList(string uri)
    {
        string page = VtraheTo.DetailUrl(uri);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"vtrahe:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            List<PlaylistItem> playlists = null;
            await Get(VtraheTo.SiteHost + page, span =>
            {
                playlists = VtraheTo.Related(init.host, span);
            });
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);
            return e.Success(playlists);
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (!cache.IsSuccess)
            return EmptyRel();
        return PlaylistResult(cache, await MenuAsync(null), total_pages: 1);
    }

    ActionResult EmptyRel()
        => Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
}
