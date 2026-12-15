using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace KawaiJAV;

public class KawaiJAVController : BaseSisiController
{
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 25000;
    public KawaiJAVController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("kawaijav")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        // Danh sach "Related Videos" tu popup long-press.
        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1) pg = 1;

        sort = KawaiJAVTo.ClampSort(sort, search, c);

        var menuTask = MenuAsync(search, sort, c);

        string listUrl = KawaiJAVTo.Uri(init.host, search, c, sort, pg);
        Console.WriteLine($"KawaiJAV: Index url={listUrl} search={search} c={c} pg={pg}");

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"kawaijav:v1:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html = await GetPageAsync(KawaiJAVTo.Uri(init.host, search, c, sort, pg));
            Console.WriteLine($"KawaiJAV: Index fetch len={html?.Length ?? 0} url={listUrl}");
            var playlists = KawaiJAVTo.Playlist("kawaijav/vidosik", html ?? "");
            if (playlists == null || playlists.Count == 0)
            {
                // Trang VE DUOC ma 0 item = site thuc su khong co ket qua (tag cloud
                // chua chac co phim, vd tag "Tokyohot") -> list rong, KHONG phai loi.
                // Trang khong ve duoc (html null) moi la loi mang -> 503.
                bool pageOk = !string.IsNullOrEmpty(html) && html.Length >= 1000;
                if (pageOk || !string.IsNullOrWhiteSpace(search) || pg > 1)
                    return e.Success((new List<PlaylistItem>(), 0));
                return e.Fail("playlists", refresh_proxy: true);
            }
            return e.Success((playlists, KawaiJAVTo.Pages(html)));
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        // PlaylistResult cua Shared tra 503 khi list rong -> phai tu tra JSON rong
        // (site that su khong co ket qua, vd tag "Tokyohot" trong tag cloud).
        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        return PlaylistResult(
            cache.Value.playlists,
            cache.ISingleCache,
            await menuTask,
            total_pages: cache.Value.total_pages
        );
    }

    async Task<List<MenuItem>> MenuAsync(string search, string sort, string c)
    {
        var menu = KawaiJAVTo.MenuHead(host, search, sort, c);
        var baseGroups = await MenuBaseAsync(c);
        if (baseGroups != null && baseGroups.Count > 0)
            menu.AddRange(baseGroups);
        return menu;
    }

    // Cache CHI phan du lieu taxonomy (cats/tags), khong cache MenuItem: nhan
    // "dang chon" phu thuoc `c` cua tung request nen cache ca menu se dong bang
    // nhan cua request dau tien.
    async Task<List<MenuItem>> MenuBaseAsync(string c)
    {
        var (cats, tags) = await TaxonomyAsync();
        return KawaiJAVTo.Menu(host, cats, tags, c);
    }

    // ValueTuple khong serialize duoc qua hybridCache -> doc lai ra list rong.
    // Luu bang class TaxItem.
    List<KawaiJAVTo.TaxItem> CachedTax(string key)
    {
        hybridCache.TryGetValue(ipkey(key), out List<KawaiJAVTo.TaxItem> hit);
        return hit;
    }

    async Task<(List<KawaiJAVTo.TaxItem> cats, List<KawaiJAVTo.TaxItem> tags)> TaxonomyAsync()
    {
        var cats = CachedTax("kawaijav:tax:cats");
        var tags = CachedTax("kawaijav:tax:tags");
        if ((cats != null && cats.Count > 0) || (tags != null && tags.Count > 0))
            return (cats, tags);

        if (!await menuLock.WaitAsync(2000))
            return (CachedTax("kawaijav:tax:cats"), CachedTax("kawaijav:tax:tags"));

        try
        {
            cats = CachedTax("kawaijav:tax:cats");
            tags = CachedTax("kawaijav:tax:tags");
            if ((cats != null && cats.Count > 0) || (tags != null && tags.Count > 0))
                return (cats, tags);

            var build = BuildTaxonomyAsync();
            if (build != await Task.WhenAny(build, Task.Delay(MenuFetchBudget)))
                return (CachedTax("kawaijav:tax:cats"), CachedTax("kawaijav:tax:tags"));

            return await build;
        }
        finally { menuLock.Release(); }
    }

    async Task<(List<KawaiJAVTo.TaxItem> cats, List<KawaiJAVTo.TaxItem> tags)> BuildTaxonomyAsync()
    {
        long tr = Environment.TickCount64;
        try
        {
            string homeHtml = await GetPageAsync(KawaiJAVTo.SiteHost + "/en/most-view.html");
            var catTask = CategoriesAsync();
            var tagTask = TagsAsync(homeHtml ?? "");
            await Task.WhenAll(catTask, tagTask);
            var cats = await catTask;
            var tags = await tagTask;
            Console.WriteLine($"KawaiJAV: taxo cats={cats?.Count ?? 0} tags={tags?.Count ?? 0} ({Environment.TickCount64 - tr}ms)");
            return (cats, tags);
        }
        catch { }
        Console.WriteLine($"KawaiJAV: taxo fail ({Environment.TickCount64 - tr}ms)");
        return (null, null);
    }

    async Task<List<KawaiJAVTo.TaxItem>> CategoriesAsync()
    {
        string memKey = ipkey("kawaijav:tax:cats");
        if (hybridCache.TryGetValue(memKey, out List<KawaiJAVTo.TaxItem> hit) && hit != null && hit.Count > 0)
            return hit;
        string html = await GetPageAsync(KawaiJAVTo.SiteHost + "/en/categories.html");
        var cats = KawaiJAVTo.Categories(html ?? "");
        if (cats.Count > 0)
            hybridCache.Set(memKey, cats, cacheTime(720), true);
        return cats;
    }

    async Task<List<KawaiJAVTo.TaxItem>> TagsAsync(string homeHtml)
    {
        string memKey = ipkey("kawaijav:tax:tags");
        if (hybridCache.TryGetValue(memKey, out List<KawaiJAVTo.TaxItem> hit) && hit != null && hit.Count > 0)
            return hit;
        var tags = KawaiJAVTo.Tags(homeHtml ?? "");
        if (tags.Count > 0)
            hybridCache.Set(memKey, tags, cacheTime(720), true);
        return tags;
    }

    async Task<string> GetPageAsync(string url)
    {
        Console.WriteLine($"KawaiJAV: GetPageAsync url={url}");
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
        {
            Console.WriteLine($"KawaiJAV: request blocked by rch");
            return null;
        }
        var headers = HeadersModel.Init(
            ("User-Agent", KawaiJAVTo.ChromeUA),
            ("Referer", KawaiJAVTo.SiteHost + "/"),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"));
        var deadline = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                string page = await Http.Get(url, timeoutSeconds: 15, headers: headers);
                Console.WriteLine($"KawaiJAV: direct len={page?.Length ?? 0}");
                if (!string.IsNullOrEmpty(page) && page.Length >= 1000)
                    return page;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"KawaiJAV: direct error={ex.Message}");
            }
            try
            {
                string page = await Http.Get(url, timeoutSeconds: 15, httpversion: init.httpversion, proxy: proxy, headers: headers);
                Console.WriteLine($"KawaiJAV: proxy len={page?.Length ?? 0}");
                if (!string.IsNullOrEmpty(page) && page.Length >= 1000)
                    return page;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"KawaiJAV: proxy error={ex.Message}");
            }
            await Task.Delay(1500);
        }
        Console.WriteLine($"KawaiJAV: GetPageAsync FAILED");
        return null;
    }

    // ========== VIDOSIK: parse videoData từ trang chi tiết ==========
    [HttpGet, Staticache(manually: true)]
    [Route("kawaijav/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;
        if (string.IsNullOrWhiteSpace(uri))
            return OnError("stream_links", refresh_proxy: true);

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? uri : KawaiJAVTo.SiteHost + "/" + uri.Trim('/');

        var recomends = await RecomendsAsync(pageUrl);
        if (related)
            return PlaylistResult(recomends, false, null, total_pages: 1);

        string memKey = ipkey($"kawaijav:vidosik:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return Json(new { qualitys = JsonSerializer.Deserialize<Dictionary<string, string>>(cached), recomends });

        string page = await GetPageAsync(pageUrl);
        if (string.IsNullOrEmpty(page))
            return OnError("stream_links", refresh_proxy: true);

        var (hd, sd) = KawaiJAVTo.ParseVideoData(page);
        if (string.IsNullOrEmpty(hd) && string.IsNullOrEmpty(sd))
            return OnError("stream_links", refresh_proxy: true);

        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(hd))
            dict["HD"] = $"{host}/kawaijav/video?uri={HttpUtility.UrlEncode(uri)}&q=hd";
        if (!string.IsNullOrEmpty(sd))
            dict["SD"] = $"{host}/kawaijav/video?uri={HttpUtility.UrlEncode(uri)}&q=sd";

        string json = JsonSerializer.Serialize(dict);
        hybridCache.Set(memKey, json, cacheTime(10));
        return Json(new { qualitys = dict, recomends });
    }

    // Khoi "lien quan" trang detail -> playlist "tiep theo" trong player
    async Task<List<PlaylistItem>> RecomendsAsync(string pageUrl)
    {
        string memKey = ipkey($"kawaijav:rec:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> cache) && cache != null)
            return cache;

        string page = await GetPageAsync(pageUrl);
        var rec = KawaiJAVTo.Related("kawaijav/vidosik", page ?? "");
        if (rec == null)
            rec = new List<PlaylistItem>();

        foreach (var pl in rec)
        {
            if (pl?.video != null && !pl.video.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                pl.video = $"{host}/{pl.video.TrimStart('/')}";
        }

        if (rec.Count > 0)
            hybridCache.Set(memKey, rec, cacheTime(20));

        return rec;
    }

    // ========== VIDEO: trả link trực tiếp (.mp4) ==========
    [HttpGet]
    [Route("kawaijav/video")]
    [Route("kawaijav/video.mp4")]
    async public Task<ActionResult> Video(string uri, string q, string srv = null)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;
        if (string.IsNullOrEmpty(uri))
            return OnError("stream_links", refresh_proxy: true);

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? uri : KawaiJAVTo.SiteHost + "/" + uri.Trim('/');
        string quality = string.IsNullOrEmpty(q) ? "hd" : q.ToLowerInvariant();

        string streamKey = ipkey($"kawaijav:stream:{pageUrl}:{quality}");
        string packed = null;
        if (hybridCache.TryGetValue(streamKey, out string cachedRaw) && !string.IsNullOrEmpty(cachedRaw))
            packed = cachedRaw;
        else
        {
            string page = await GetPageAsync(pageUrl);
            if (string.IsNullOrEmpty(page))
                return OnError("stream_links", refresh_proxy: true);

            var (hd, sd) = KawaiJAVTo.ParseVideoData(page);
            packed = quality == "sd" && !string.IsNullOrEmpty(sd) ? sd : hd;
            if (string.IsNullOrEmpty(packed))
                packed = hd ?? sd;
            if (string.IsNullOrEmpty(packed))
                return OnError("stream_links", refresh_proxy: true);

            hybridCache.Set(streamKey, packed, cacheTime(10));
        }

        string link = packed, referer = pageUrl;
        int nl = packed.IndexOf('\n');
        if (nl > 0) { link = packed.Substring(0, nl); referer = packed.Substring(nl + 1); }

        var h2 = httpHeaders(init, HeadersModel.Init(
            ("user-agent", KawaiJAVTo.ChromeUA),
            ("referer", referer)));
        return Redirect(HostStreamProxy(link, h2));
    }

    #region info (popup long-press) — chip channel/tag/category + "Related Videos"
    static readonly Dictionary<string, (DateTime at, List<(string kind, string path, string name)> chips, List<PlaylistItem> rel)> _infoCache = new();
    static readonly TimeSpan InfoTtl = TimeSpan.FromHours(6);

    [HttpGet]
    [Route("kawaijav/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        // Popup khong bao gio duoc 500: moi loi -> JSON rong.
        var empty = Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = KawaiJAVTo.SafeDetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return empty;

        lock (_infoCache)
        {
            if (_infoCache.TryGetValue(pageUrl, out var hit) && DateTime.UtcNow - hit.at < InfoTtl)
                return InfoResult(hit.chips, hit.rel, uri);
        }

        string html = null;
        try { html = await GetPageAsync(pageUrl); }
        catch { }

        if (string.IsNullOrEmpty(html))
            return empty;

        var chips = KawaiJAVTo.Chips(html);
        var rel = KawaiJAVTo.Related("kawaijav/vidosik", html);

        lock (_infoCache)
        {
            _infoCache[pageUrl] = (DateTime.UtcNow, chips, rel);
            if (_infoCache.Count > 300)
            {
                var cutoff = DateTime.UtcNow - InfoTtl;
                foreach (string k in _infoCache.Where(x => x.Value.at < cutoff).Select(x => x.Key).ToList())
                    _infoCache.Remove(k);
            }
        }

        return InfoResult(chips, rel, uri);
    }

    ActionResult InfoResult(
        List<(string kind, string path, string name)> chips,
        List<PlaylistItem> rel, string uri)
    {
        var groups = new List<object>();

        // Thu tu co dinh: dien vien -> kenh -> the loai -> the -> lien quan.
        foreach (var (kind, title) in new[]
        {
            ("actor", "Diễn viên"), ("channel", "Kênh"),
            ("cat", "Thể loại"), ("tag", "Thẻ")
        })
        {
            var items = chips?.Where(x => x.kind == kind)
                .Select(x => new
                {
                    title = x.name,
                    url = $"{host}/kawaijav?c={HttpUtility.UrlEncode(x.path)}"
                }).ToList();

            if (items == null || items.Count == 0)
                continue;

            groups.Add(new { title, items });
        }

        if (rel != null && rel.Count > 0)
        {
            groups.Add(new
            {
                title = "Liên quan",
                items = new[]
                {
                    new
                    {
                        title = "Video liên quan",
                        plain = true,
                        url = $"{host}/kawaijav?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        // SISI hieu total_pages:0 = "con trang vo han" -> phai tra 1.
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        string pageUrl = KawaiJAVTo.SafeDetailUrl(rel);
        if (string.IsNullOrEmpty(pageUrl))
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"kawaijav:rel:{pageUrl}"), 180, async e =>
        {
            string html = await GetPageAsync(pageUrl);
            var playlists = KawaiJAVTo.Related("kawaijav/vidosik", html ?? "");

            if (playlists == null || playlists.Count == 0)
                return e.Success((new List<PlaylistItem>(), 1));

            return e.Success((playlists, 1));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(null, null, null), total_pages: 1);
    }
    #endregion
}
