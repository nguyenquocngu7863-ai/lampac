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

        // LUÔN đi browser: httpHydra lúc site chặn TLS treo tới 15s (-> Lampa hết 30s),
        // còn Chrome headful đã warm nên chỉ ~1-5s và ổn định.
        // analdin chỉ qua CF ở chế độ headful (Xvnc :1) — đo 2026-12-03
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

            // List là server-rendered: Commit + chờ đúng selector div.item rồi lấy Content.
            // MỌI await đều bọc WaitAsync cứng: ContentAsync/Goto có thể treo vô hạn khi media
            // bị đóng kết nối (đo 2026-12-03: treo >50s dù đã có timeout của Playwright).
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
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_an4ld1n");
        }
        finally
        {
            Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
        }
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
        int totalPages = 1;
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            $"analdin:{c}:{search}:{list}:{pg}", 60, async e =>
        {
            List<PlaylistItem> playlists = null;
            await Fetch(AnaldinTo.Uri(init.host, c, search, pg, list), span =>
            {
                var l2 = AnaldinTo.Playlist(init.host, span);
                if (l2 != null && l2.Count >= 5)
                {
                    totalPages = AnaldinTo.TotalPages(span);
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
        var cache = await InvokeCacheResult($"analdin:view:{page}", 300, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(AnaldinTo.SiteHost + page, span =>
            {
                string t = new string(span);
                return t.Contains("video_url") ? t : null;
            });
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            var stream = AnaldinTo.Stream(detail.AsSpan());
            if (stream == null)
                return e.Fail("stream_links", refresh_proxy: true);

            stream.recomends = AnaldinTo.Related(AnaldinTo.SiteHost, detail.AsSpan());

            // get_file bị CF chặn với .NET nhưng site 302 -> vcdn -> ahcdn (host cuối tải được).
            // Resolve bằng Chromium rồi trả link ahcdn trực tiếp, KHÔNG proxy qua HttpClient .NET.
            await ResolveStreamAsync(stream);
            return e.Success(stream);
        });
        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    async Task ResolveStreamAsync(StreamItem stream)
    {
        if (stream?.qualitys == null || stream.qualitys.Count == 0)
            return;

        // Resolve 1 quality cao nhất rồi map tất cả về link đó: mỗi navigation ~10-15s,
        // resolve cả 3 sẽ vượt timeout 30s của Lampa.
        string bestKey = null;
        foreach (string q in new[] { "1080p", "720p", "540p", "480p", "360p" })
        {
            if (stream.qualitys.ContainsKey(q)) { bestKey = q; break; }
        }
        if (bestKey == null)
        {
            foreach (var k in stream.qualitys.Keys) { bestKey = k; break; }
        }
        if (bestKey == null)
            return;

        string best = stream.qualitys[bestKey];
        if (best != null && best.Contains("analdin.com/get_file"))
        {
            string r = await RedirectAsync(best);
            if (string.IsNullOrEmpty(r) || r.Contains("analdin.com/get_file"))
                return;
            best = r;
        }
        if (string.IsNullOrEmpty(best))
            return;

        var resolved = new Dictionary<string, string>(stream.qualitys.Count + 1);
        foreach (var k in stream.qualitys.Keys)
            resolved[k] = best;
        resolved["auto"] = best;

        stream.qualitys = resolved;
    }

    // Đi theo chuỗi redirect bằng Chromium: chặn request, chụp URL ahcdn rồi abort (không tải file)
    async Task<string> RedirectAsync(string url)
    {
        try
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
                Environment.SetEnvironmentVariable("DISPLAY", "127.0.0.1:1");

            Shared.PlaywrightCore.Chromium.HeadlessOverride = false;
            try
            {
                await Shared.PlaywrightCore.Chromium.CreateAsync();

                using var browser = new Shared.PlaywrightCore.PlaywrightBrowser(init.priorityBrowser);
                var page = await browser.NewPageAsync(init.plugin, init.headers_stream, default, keepopen: false);
                if (page == null)
                    return null;

                // get_file là media: GotoAsync top-level bị Chrome đóng kết nối (ERR_CONNECTION_CLOSED),
                // nhưng redirect vẫn xảy ra ở tầng network. Nghe CDP Network giống netspy để chụp URL ahcdn.
                string final = null;
                var finalTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                var cdp = await page.Context.NewCDPSessionAsync(page);
                await cdp.SendAsync("Network.enable");
                cdp.Event("Network.requestWillBeSent").OnEvent += (_, ev) =>
                {
                    try
                    {
                        var request = ev.Value.GetProperty("request");
                        string u = request.GetProperty("url").GetString();
                        if (!string.IsNullOrEmpty(u) && u.Contains("ahcdn.com"))
                        {
                            final = u;
                            finalTcs.TrySetResult(u);
                        }
                    }
                    catch { }
                };

                // Return NGAY khi CDP bắt được ahcdn — không chờ GotoAsync (media bị đóng kết nối
                // nên goto treo tới timeout 12s dù redirect đã xong).
                var gotoTask = page.GotoAsync(url, new Microsoft.Playwright.PageGotoOptions()
                {
                    Timeout = 15000,
                    WaitUntil = Microsoft.Playwright.WaitUntilState.Commit
                });

                try
                {
                    await Task.WhenAny(gotoTask, finalTcs.Task).WaitAsync(TimeSpan.FromSeconds(12));
                }
                catch { }

                if (finalTcs.Task.IsCompletedSuccessfully && !string.IsNullOrEmpty(finalTcs.Task.Result))
                    return finalTcs.Task.Result;

                if (!string.IsNullOrEmpty(final))
                    return final;
                if (page.Url != null && page.Url.Contains("ahcdn.com"))
                    return page.Url;
            }
            finally
            {
                Shared.PlaywrightCore.Chromium.HeadlessOverride = null;
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_q7adln2v");
        }
        return null;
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
        var cache = await InvokeCacheResult<AnaldinTo.PopupResult>($"analdin:info:{page}", 360, async e =>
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
