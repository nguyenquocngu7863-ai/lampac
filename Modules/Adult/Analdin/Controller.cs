using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.Services.HTTP;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
namespace Analdin;
public class AnaldinController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly System.Threading.SemaphoreSlim menuLock = new(1, 1);
    public AnaldinController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    // Site chặn theo TLS fingerprint: HttpClient thuần nhận trang rỗng (~5 KB, 0 card).
    // Parse trước; không ra dữ liệu thì fetch lại bằng browser (Playwright, như BongaCams/Spankbang).
    async Task<T> Fetch<T>(string url, Func<ReadOnlySpan<char>, T> parse) where T : class
    {
        T res = null;
        try
        {
            await httpHydra.GetSpan(url, span =>
            {
                res = parse(span);
            });
        }
        catch { }

        if (res != null)
            return res;

        await PlaywrightHttp.GetSpan(init.plugin, init.cors(url, null, requestInfo), span =>
        {
            res = parse(span);
        });
        return res;
    }

    [HttpGet, Staticache]
    [Route("analdin")]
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

        list = AnaldinTo.ClampList(list, search, c);
        var menuTask = MenuAsync(list);

    rhubFallback:
        var cache = await InvokeCacheResult($"analdin:{c}:{search}:{list}:{pg}", 60, jsonContext.ListPlaylistItem, async e =>
        {
            var playlists = await Fetch(AnaldinTo.Uri(init.host, c, search, pg, list), span =>
            {
                var l2 = AnaldinTo.Playlist(init.host, span);
                return l2 != null && l2.Count >= 5 ? l2 : null;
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
    [Route("analdin/menu")]
    async public Task<ActionResult> Menu()
    {
        var categories = await CategoriesAsync();
        List<MenuItem> menu = new List<MenuItem>()
        {
            new MenuItem() { title = "Danh sách", playlist_url = "submenu", submenu = AnaldinTo.ListMenu(host) }
        };
        foreach (var batch in ToChunks(categories, 25))
            menu.Add(new MenuItem { title = "Thể loại", playlist_url = "submenu", submenu = new List<MenuItem>(batch) });
        return Json(menu);
    }

    // dòng 1 Tìm kiếm · KHÔNG dòng 2 (site không có sort) · dòng 3 Danh sách · dòng 4 Thể loại
    async Task<List<MenuItem>> MenuAsync(string list)
    {
        var menu = new List<MenuItem>()
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/analdin" }
        };

        menu.Add(new MenuItem()
        {
            title = "Danh sách: " + AnaldinTo.ListLabel(list ?? "latest-updates"),
            playlist_url = "submenu",
            submenu = AnaldinTo.ListMenu(host)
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

    // 175 category nằm trong popup #popup-categories của trang list, cache 12 giờ
    async Task<List<MenuItem>> CategoriesAsync()
    {
        const string memKey = "analdin:menu:v1";

        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit != null && hit.Count > 0)
            return hit;

        if (!await menuLock.WaitAsync(3000))
            return new List<MenuItem>();

        try
        {
            if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit2) && hit2 != null && hit2.Count > 0)
                return hit2;

            var categories = await Fetch(AnaldinTo.SiteHost + "/latest-updates/", span =>
            {
                var c2 = AnaldinTo.Categories(host, span);
                return c2 != null && c2.Count > 0 ? c2 : null;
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
    [Route("analdin/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = AnaldinTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"analdin:view:{page}", 180, jsonContext.StreamItem, async e =>
        {
            var stream = await Fetch(AnaldinTo.SiteHost + page, span =>
            {
                var s2 = AnaldinTo.Stream(span);
                if (s2 != null)
                    s2.recomends = AnaldinTo.Related(AnaldinTo.SiteHost, span);
                return s2;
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
    [Route("analdin/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = AnaldinTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<Dictionary<string, object>>($"analdin:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(AnaldinTo.SiteHost + page, span =>
            {
                string t = new string(span);
                return t.Contains("video_url") ? t : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var categories = await CategoriesAsync();
            var popup = AnaldinTo.Popup(host, page, detailHtml.AsSpan(), categories);
            if (popup == null || popup.Count == 0)
                return e.Fail("popup", refresh_proxy: true);

            var obj = new Dictionary<string, object>()
            {
                ["items"] = new object[0],
                ["groups"] = popup
            };
            return e.Success(obj);
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (cache.IsSuccess && cache.Value != null)
            return Json(cache.Value);
        return Json(new { items = new object[0], groups = new object[0] });
    }

    async Task<ActionResult> RelatedList(string uri)
    {
        string page = AnaldinTo.DetailUrl(uri);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"analdin:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            var playlists = await Fetch(AnaldinTo.SiteHost + page, span => AnaldinTo.Related(init.host, span));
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
