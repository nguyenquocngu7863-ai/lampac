using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace DuJav;

public class DuJavController : BaseSisiController
{
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 10_000;
    public DuJavController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("dujav")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string sort = null, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        // danh sach "Video lien quan" (popup long-press)
        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1)
            pg = 1;

        // Gop sort ve dung tap cua context (search thi sort la no-op) —
        // TRUOC khi lap vao cache key. Clamp ve null = khong sort.
        sort = DuJavTo.ClampSort(sort, search, c);

        var menuTask = MenuAsync(search, sort, c);

        var cache = await InvokeCacheResult(
            ipkey($"dujav:{search}:{c}:{sort}:{pg}"),
            10, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await GetPageAsync(
                DuJavTo.Uri(init.host, search, c, pg, sort));
            var playlists = DuJavTo.Playlist("dujav/vidosik", html ?? "");

            // Search khong ra gi la ket qua THAT (hien "khong co phim"),
            // khong phai loi — giong SexTb (e.Success rong), dung Fail.
            if (playlists == null || playlists.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(search))
                    return e.Success(new List<PlaylistItem>());
                return e.Fail("playlists", refresh_proxy: true);
            }

            return e.Success(playlists);
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        return PlaylistResult(cache, await menuTask, total_pages: 0);
    }

    // menu = head (phu thuoc search/sort/c, dung lai moi request — rat re)
    //        + base (taxonomy, cache 1 lan, khong phu thuoc context)
    async Task<List<MenuItem>> MenuAsync(string search, string sort, string c)
    {
        var menu = DuJavTo.MenuHead(host, search, sort, c);
        var baseGroups = await MenuBaseAsync(c);
        if (baseGroups != null && baseGroups.Count > 0)
            menu.AddRange(baseGroups);
        return menu;
    }

    async Task<List<MenuItem>> MenuBaseAsync(string c)
    {
        // Cache taxonomy list (topics); MenuItem KHONG cache vi nhan
        // "Danh sách/Kiểm duyệt/Thể loại: <dang chon>" phu thuoc `c`.
        string memKey = ipkey("dujav:topics");

        if (!hybridCache.TryGetValue(memKey, out List<(string name, string path)> topics)
            || topics == null || topics.Count == 0)
        {
            string hostLocal = host;

            if (!await menuLock.WaitAsync(2000))
                return DuJavTo.Menu(hostLocal, null, c);

            try
            {
                if (!hybridCache.TryGetValue(memKey, out topics) || topics == null || topics.Count == 0)
                {
                    var build = BuildTaxAsync(memKey);

                    if (build != await Task.WhenAny(build, Task.Delay(MenuFetchBudget)))
                        return DuJavTo.Menu(hostLocal, null, c);

                    topics = await build;
                }
            }
            finally
            {
                menuLock.Release();
            }
        }

        return DuJavTo.Menu(host, topics, c);
    }

    async Task<List<(string name, string path)>> BuildTaxAsync(string memKey)
    {
        try
        {
            // Chi 1 request: topics gom het (~500, khong phan trang).
            var topics = await TaxonomiesAsync("/vi/topics", "topics");

            if (topics != null && topics.Count > 0)
            {
                hybridCache.Set(memKey, topics, cacheTime(720), true);
                return topics;
            }
        }
        catch { }

        return null;
    }

    async Task<List<(string name, string path)>> TaxonomiesAsync(string page, string kind, string cacheKey = null)
    {
        string memKey = ipkey($"dujav:tax:{cacheKey ?? kind}");

        if (hybridCache.TryGetValue(memKey, out List<(string name, string path)> hit) &&
            hit != null && hit.Count > 0)
            return hit;

        string html = await GetPageAsync($"{DuJavTo.SiteHost}{page}");
        var res = DuJavTo.Taxonomies(html, kind);
        if (res.Count == 0)
            return res;

        hybridCache.Set(memKey, res, cacheTime(720), true);
        return res;
    }

    async Task<string> GetPageAsync(string url)
    {
        try
        {
            return await Http.Get(url, timeoutSeconds: 15, proxy: proxy,
                headers: HeadersModel.Init(("User-Agent", DuJavTo.ChromeUA)));
        }
        catch
        {
            return null;
        }
    }

    #region info (popup long-press)
    ActionResult EmptyInfo() => Content("{\"items\":[],\"groups\":[]}", "application/json");

    [HttpGet]
    [Route("dujav/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return EmptyInfo();

        string pageUrl = DuJavTo.NormalizePageUrl(uri);
        if (pageUrl == null)
            return EmptyInfo();

        string key = ipkey($"dujav:info:{pageUrl}");
        if (hybridCache.TryGetValue(key, out string hit) && !string.IsNullOrEmpty(hit))
            return Content(hit, "application/json");

        string html = await GetPageAsync(pageUrl);
        var chips = DuJavTo.Chips(html ?? "");
        string json = InfoJson(chips, uri);
        if (chips.Count > 0)
            hybridCache.Set(key, json, cacheTime(360));
        WarmRelated(pageUrl);
        return Content(json, "application/json");
    }

    string InfoJson(List<(string kind, string slug, string name)> chips, string uri)
    {
        var groups = new List<object>();

        void Add(string title, string kind)
        {
            var items = chips.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/dujav?c=" + HttpUtility.UrlEncode(kind + "/" + x.slug)
            }).ToList();
            if (items.Count == 0) return;
            groups.Add(new { title, items });
        }

        Add("Diễn viên", "stars");
        Add("Hãng", "by");
        Add("Thể loại", "topics");

        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Video liên quan",
                    plain = true,
                    url = $"{host}/dujav?rel=" + HttpUtility.UrlEncode(uri)
                }
            }
        });

        return System.Text.Json.JsonSerializer.Serialize(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        string pageUrl = DuJavTo.NormalizePageUrl(rel);
        if (pageUrl == null)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var playlists = await GetRelatedAsync(pageUrl);

        return PlaylistResult(playlists, false,
            DuJavTo.MenuHead(host, null, null, null), total_pages: 1);
    }

    async Task<List<PlaylistItem>> GetRelatedAsync(string pageUrl)
    {
        string key = ipkey($"dujav:rel:{pageUrl}");
        if (hybridCache.TryGetValue(key, out string raw) && !string.IsNullOrEmpty(raw))
        {
            try
            {
                var hit = System.Text.Json.JsonSerializer.Deserialize<List<PlaylistItem>>(raw);
                if (hit != null) return hit;
            }
            catch { }
        }

        var list = DuJavTo.PlaylistRelated("dujav/vidosik", await GetPageAsync(pageUrl) ?? "");
        if (list.Count > 0)
            hybridCache.Set(key, System.Text.Json.JsonSerializer.Serialize(list), cacheTime(180));
        return list;
    }

    // warm nen khi popup mo: bam "Video lien quan" la cache hit
    void WarmRelated(string pageUrl)
    {
        _ = Task.Run(async () =>
        {
            try { await GetRelatedAsync(pageUrl); }
            catch { }
        });
    }
    #endregion

    [HttpGet, Staticache(manually: true)]
    [Route("dujav/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || links.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        var recomends = await RecomendsAsync(uri);
        if (related)
            return PlaylistResult(recomends, false, null, total_pages: 1);

        return Json(new
        {
            qualitys = links.ToDictionary(k => k.Key, k =>
                $"{host}/dujav/video.m3u8?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(k.Key)}"),
            recomends
        });
    }

    // Khoi "lien quan" cua trang detail -> playlist "tiep theo" trong player
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = DuJavTo.NormalizePageUrl(uri);
        if (pageUrl == null)
            return new List<PlaylistItem>();

        var rec = await GetRelatedAsync(pageUrl);

        foreach (var p in rec)
            if (!string.IsNullOrEmpty(p.video) && !p.video.StartsWith("http"))
                p.video = host + "/" + p.video.TrimStart('/');

        return rec;
    }

    async Task<Dictionary<string, string>> ResolveAsync(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : DuJavTo.SiteHost + "/" + uri.Trim('/');

        string memKey = ipkey($"dujav:view:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out Dictionary<string, string> cache) &&
            cache != null && cache.Count > 0)
            return cache;

        // Dinh tuyen backend THEO NOI DUNG token page (bug 2026-10-06: regex
        // loose o backend 1 vot ca URL helvid trong PLAYER_CONFIG -> Video mat
        // cookie -> proxy 404). Helvid uu tien: co PLAYER_CONFIG la di duong
        // cookie, khong bao gio di duong direct.
        string tokenHtml = await DuJavTo.FetchTokenHtml(pageUrl, proxy);
        if (string.IsNullOrEmpty(tokenHtml))
            return null;

        string helvidCfg = DuJavTo.ExtractPlayerConfig(tokenHtml);
        if (!string.IsNullOrEmpty(helvidCfg) && helvidCfg.Contains("helvid"))
        {
            var hel = await ResolveHelvidFromTokenAsync(pageUrl, tokenHtml);
            if (hel.m3u8 == null)
                return null;

            // Cache "cookie\nreferer" giong kieu JavCt giu "url\nreferer" (F5):
            // helvid doi ca 2 tren moi fetch (master + segment).
            // NOTE: luu dang Dictionary (string tran bi miss kho hieu) —
            // view-cache Dictionary hit on dinh, ck string miss lien tuc.
            hybridCache.Set(ipkey($"dujav:ck:{pageUrl}"),
                new Dictionary<string, string>() { { "packed", hel.cookie + "\n" + hel.referer } },
                cacheTime(20), true);

            var res2 = new Dictionary<string, string>() { { "1080p", hel.m3u8 } };
            hybridCache.Set(memKey, res2, cacheTime(20), true);
            return res2;
        }

        // Backend 1 (uncenxcdn): m3u8 truc tiep, khong CF, khong can cookie.
        // VALIDATE bat buoc (bai hoc HeoVl: URL tracker co ".m3u8" trong query).
        string m3u8 = DuJavTo.ExtractDirectM3U8(tokenHtml);
        if (!await ValidM3U8Async(m3u8, null))
            return null;

        var res = new Dictionary<string, string>() { { "1080p", m3u8 } };
        hybridCache.Set(memKey, res, cacheTime(30), true);
        return res;
    }

    // GET nhe: chi nhan link tra 200 + mo dau #EXTM3U (khong tin regex).
    async Task<bool> ValidM3U8Async(string url, List<HeadersModel> headers)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.Contains(".m3u8"))
            return false;
        try
        {
            string body = await Http.Get(url, timeoutSeconds: 12, proxy: proxy,
                headers: HeadersModel.Join(
                    HeadersModel.Init(("User-Agent", DuJavTo.ChromeUA)), headers));
            return !string.IsNullOrEmpty(body) && body.Contains("#EXTM3U");
        }
        catch { return false; }
    }

    // Chuoi helvid (can cookie jar xuyen suot -> HttpClient rieng, khong dung
    // Http.Get tinh). tokenHtml lay san tu FetchTokenHtml (khong fetch lai).
    async Task<(string m3u8, string cookie, string referer)> ResolveHelvidFromTokenAsync(
        string pageUrl, string tokenHtml)
    {
        try
        {
            var jar = new System.Net.CookieContainer();
            var handler = new System.Net.Http.HttpClientHandler { CookieContainer = jar };
            if (proxy != null)
            {
                handler.Proxy = proxy;
                handler.UseProxy = true;
            }
            using var client = new System.Net.Http.HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", DuJavTo.ChromeUA);

            async Task<string> Get(string url, string referer)
            {
                using var req = new System.Net.Http.HttpRequestMessage(
                    System.Net.Http.HttpMethod.Get, url);
                if (!string.IsNullOrEmpty(referer))
                    req.Headers.TryAddWithoutValidation("Referer", referer);
                using var resp = await client.SendAsync(req);
                if (!resp.IsSuccessStatusCode)
                    return null;
                return await resp.Content.ReadAsStringAsync();
            }

            string m3u8 = DuJavTo.ExtractPlayerConfig(tokenHtml);
            if (string.IsNullOrEmpty(m3u8) || !m3u8.Contains("helvid"))
                return (null, null, null);

            // Trang play upload18 cap cookie u18ps (khong can sid/rid).
            // videoKey uy tin hon watch slug (lay san tu PLAYER_CONFIG).
            string vkey = DuJavTo.ExtractVideoKey(tokenHtml);
            if (string.IsNullOrEmpty(vkey))
                return (null, null, null);
            string u18 = "https://upload18.org/play/index/" + vkey;
            await Get(u18, pageUrl);

            // Master playlist: doi Referer=trang play u18 + cookie jar.
            // (Thu truc tiep: Referer u18 + u18ps -> 200 #EXTM3U.)
            string master;
            {
                using var req = new System.Net.Http.HttpRequestMessage(
                    System.Net.Http.HttpMethod.Get, m3u8);
                req.Headers.TryAddWithoutValidation("Referer", u18);
                using var resp = await client.SendAsync(req);
                if (!resp.IsSuccessStatusCode)
                    return (null, null, null);
                master = await resp.Content.ReadAsStringAsync();
            }
            if (string.IsNullOrEmpty(master) || !master.Contains("#EXTM3U"))
                return (null, null, null);

            var parts = new List<string>();
            foreach (System.Net.Cookie c in jar.GetCookies(new System.Uri("https://helvid.com/")))
                parts.Add($"{c.Name}={c.Value}");
            foreach (System.Net.Cookie c in jar.GetCookies(new System.Uri("https://upload18.org/")))
            {
                string kv = $"{c.Name}={c.Value}";
                if (!parts.Contains(kv))
                    parts.Add(kv);
            }
            if (parts.Count == 0)
                return (null, null, null);

            return (m3u8, string.Join("; ", parts), u18);
        }
        catch { return (null, null, null); }
    }

    [HttpGet]
    [Route("dujav/video")]
    [Route("dujav/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || !links.TryGetValue(q, out string link) || string.IsNullOrEmpty(link))
            return OnError("stream_links", refresh_proxy: true);

        // Helvid bat buoc qua PROXY (app khong tai noi manifest truc tiep —
        // manifestLoadError tren app that 2026-10-06). Cookie + referer lay tu
        // cache luc resolve (ck HIT da verify). Uncenxcdn cung duong nay.
        var headers = HeadersModel.Init(
            ("referer", DuJavTo.SiteHost + "/")
        );
        // Backend helvid: kem cookie + referer (trang play upload18) lay luc
        // resolve — thieu la Cloudflare 403 (xem ResolveHelvidFromTokenAsync).
        // Cache dang Dictionary (string tran miss kho hieu — view-cache
        // Dictionary hit on dinh).
        try
        {
            string purl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? uri : DuJavTo.SiteHost + "/" + uri.Trim('/');
            if (hybridCache.TryGetValue(ipkey($"dujav:ck:{purl}"), out Dictionary<string, string> ckhit) &&
                ckhit != null && ckhit.TryGetValue("packed", out string packed2) &&
                !string.IsNullOrEmpty(packed2))
            {
                // packed = "cookie\nreferer" (kieu JavCt giu "url\nreferer")
                int nl = packed2.IndexOf('\n');
                string ck = nl > 0 ? packed2.Substring(0, nl) : packed2;
                string rf = nl > 0 ? packed2.Substring(nl + 1) : null;
                if (!string.IsNullOrEmpty(ck))
                    headers.Add(new HeadersModel("cookie", ck));
                if (!string.IsNullOrEmpty(rf))
                {
                    headers.RemoveAll(h => h.name == "referer");
                    headers.Add(new HeadersModel("referer", rf));
                }
            }
        }
        catch { }

        var direct = httpHeaders(init, headers);
        return Redirect(HostStreamProxy(link, direct));
    }
}
