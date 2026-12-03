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
namespace BigBoss;
public class BigBossController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly System.Threading.SemaphoreSlim menuLock = new(1, 1);
    public BigBossController() : base(ModInit.conf)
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

        // bigboss KHÔNG chặn TLS: HTTP thường + regex là đủ (~1s) — đo 2026-12-03.
        // Parse fail mới fallback Chromium headful (chịu được mirror/JS drift).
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

            // MỌI await đều bọc WaitAsync cứng: ContentAsync/Goto có thể treo vô hạn khi media
            // bị đóng kết nối.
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
                    await page.WaitForSelectorAsync("div.main__ct-item", new Microsoft.Playwright.PageWaitForSelectorOptions()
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
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_b1g8oss");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
        return res;
    }

    [HttpGet, Staticache]
    [Route("bigboss")]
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

        list = BigBossTo.ClampList(list, search, c);
        var menuTask = MenuAsync(list);

    rhubFallback:
        int totalPages = 1;
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            $"bigboss:{c}:{search}:{list}:{pg}", 60, async e =>
        {
            List<PlaylistItem> playlists = null;
            await Fetch(BigBossTo.Uri(init.host, c, search, pg, list), span =>
            {
                var l2 = BigBossTo.Playlist(init.host, span);
                if (l2 != null && l2.Count >= 5)
                {
                    totalPages = BigBossTo.TotalPages(span);
                    playlists = l2;
                }
                return playlists;
            });
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);
            return e.Success((playlists, System.Math.Max(totalPages, pg)));
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("bigboss/menu")]
    async public Task<ActionResult> Menu()
    {
        var categories = await CategoriesAsync();
        List<MenuItem> menu = new List<MenuItem>()
        {
            new MenuItem() { title = "Danh sách", playlist_url = "submenu", submenu = BigBossTo.ListMenu(host) }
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
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/bigboss" }
        };

        menu.Add(new MenuItem()
        {
            title = "Danh sách: " + BigBossTo.ListLabel(list ?? "latest-updates"),
            playlist_url = "submenu",
            submenu = BigBossTo.ListMenu(host)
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
        const string memKey = "bigboss:menu:v1";

        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit != null && hit.Count > 0)
            return hit;

        if (!await menuLock.WaitAsync(3000))
            return new List<MenuItem>();

        try
        {
            if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit2) && hit2 != null && hit2.Count > 0)
                return hit2;

            var categories = await Fetch(BigBossTo.SiteHost + "/latest-updates/", span =>
            {
                var c2 = BigBossTo.Categories(host, span);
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
    [Route("bigboss/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = BigBossTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"bigboss:view:{page}", 300, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(BigBossTo.SiteHost + page, span =>
            {
                string t = new string(span);
                return t.Contains("getvideo") ? t : null;
            });
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var stream = BigBossTo.Stream(BigBossTo.SiteHost, detail.AsSpan());
            if (stream == null)
                return e.Fail("stream_links", refresh_proxy: true);

            stream.recomends = BigBossTo.Related(BigBossTo.SiteHost, detail.AsSpan());

            // getvideo 302 -> cdn*.vids69.com. streamproxy=true + headers_stream (Referer/Origin)
            // => Lampac proxy tự follow redirect, trả mp4 (đo 2026-12-03: 206, decode OK).
            return e.Success(stream);
        });
        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    [HttpGet]
    [Route("bigboss/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = BigBossTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<BigBossTo.PopupResult>($"bigboss:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(BigBossTo.SiteHost + page, span =>
            {
                string t = new string(span);
                return t.Contains("getvideo") ? t : null;
            });
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var categories = await CategoriesAsync();
            var popup = BigBossTo.Popup(host, page, detailHtml, categories);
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
        string page = BigBossTo.DetailUrl(uri);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"bigboss:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            var playlists = await Fetch(BigBossTo.SiteHost + page, span => BigBossTo.Related(init.host, span));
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
