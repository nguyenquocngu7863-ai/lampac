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

namespace Mbbg;

public class MbbgController : BaseSisiController
{
    public MbbgController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("mbbg")]
    async public Task<ActionResult> Index(
        string search, string c, int pg = 1, string q = null, string rel = null)
    {
        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        return await Core(search ?? q, c, pg);
    }

    async Task<ActionResult> Core(string search, string c, int pg)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (pg < 1)
            pg = 1;

        var cache = await InvokeCacheResult(
            ipkey($"mbbg:{search}:{c}:{pg}"),
            10, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await GetPageAsync(MbbgTo.Uri(init.host, search, c, pg));

            var playlists = string.IsNullOrEmpty(html)
                ? null
                : MbbgTo.Playlist("mbbg/vidosik", html);

            // Tim khong co ket qua -> SUCCESS + list rong, khong phai loi.
            if (playlists != null && playlists.Count == 0)
                return e.Success(playlists);

            if (playlists == null && !string.IsNullOrWhiteSpace(search))
                return e.Success(new List<PlaylistItem>());

            if (playlists == null)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        // The/thu muc rong (site tra trang khong co card) -> app cuon vao la
        // 503 "playlists". Tra list rong + menu de app hien "khong co video".
        if (cache.IsSuccess && (cache.Value == null || cache.Value.Count == 0))
            return Json(new { list = new object[0], menu = await MenuAsync(c), total_pages = 0 });

        return PlaylistResult(cache, await MenuAsync(c));
    }

    // App CACHE response DAU CA PHIEN -> phai tra menu day du ngay lan dau.
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 8_000;

    public sealed class Tax
    {
        public List<MbbgTo.TaxItem> genres { get; set; }
        public List<MbbgTo.TaxItem> tags { get; set; }
    }

    async Task<List<MenuItem>> MenuAsync(string c = null)
    {
        string memKey = ipkey("mbbg:taxonomy");

        if (hybridCache.TryGetValue(memKey, out Tax tax) && tax?.genres != null)
            return MbbgTo.Menu(host, ToPairs(tax.genres), ToPairs(tax.tags), c);

        string hostLocal = host;

        if (!await menuLock.WaitAsync(3000))
            return Fallback(hostLocal, c);

        try
        {
            if (hybridCache.TryGetValue(memKey, out tax) && tax?.genres != null)
                return MbbgTo.Menu(hostLocal, ToPairs(tax.genres), ToPairs(tax.tags), c);

            var build = BuildTaxAsync(hostLocal, memKey);

            if (build != await Task.WhenAny(build, Task.Delay(MenuFetchBudget)))
                return Fallback(hostLocal, c);

            var t = await build;
            if (t == null)
                return Fallback(hostLocal, c);
            return MbbgTo.Menu(hostLocal, ToPairs(t.genres), ToPairs(t.tags), c);
        }
        finally
        {
            menuLock.Release();
        }
    }

    static List<(string name, string path)> ToPairs(List<MbbgTo.TaxItem> list)
        => list?.Select(x => (x.name, x.path)).ToList() ?? new List<(string, string)>();

    List<MenuItem> Fallback(string hostLocal, string c)
        => MbbgTo.Menu(hostLocal, MbbgTo.FallbackGenres, MbbgTo.FallbackTags, c);

    async Task<Tax> BuildTaxAsync(string hostLocal, string memKey)
    {
        var genres = MbbgTo.FallbackGenres;
        var tags = MbbgTo.FallbackTags;

        try
        {
            // Trang chu mot lan du ca 7 danh muc (truoc `<article` dau)
            // va 50 tu khoa (tag cloud). Khong co trang index rieng.
            string html = await GetPageAsync(MbbgTo.SiteHost + "/");
            if (!string.IsNullOrEmpty(html))
            {
                var g = MbbgTo.Genres(html);
                var t = MbbgTo.Tags(html);

                if (g.Count > 0) genres = g;
                if (t.Count > 0) tags = t;
            }
        }
        catch { }

        var tax = new Tax
        {
            genres = genres.Select(x => new MbbgTo.TaxItem { name = x.name, path = x.path }).ToList(),
            tags = tags.Select(x => new MbbgTo.TaxItem { name = x.name, path = x.path }).ToList()
        };
        hybridCache.Set(memKey, tax, cacheTime(720), true);
        return tax;
    }

    async Task<string> GetPageAsync(string url)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);

        while (DateTime.UtcNow < deadline)
        {
            double left = (deadline - DateTime.UtcNow).TotalSeconds;
            if (left < 1)
                break;

            string page = await RaceGetAsync(
                url, (int)Math.Ceiling(Math.Min(4, left)));

            if (!string.IsNullOrEmpty(page) && page.Length >= 1000)
                return page;

            await Task.Delay(1000);
        }

        return null;
    }

    async Task<string> RaceGetAsync(string url, int seconds)
    {
        string a = null, b = null;

        var headers = HeadersModel.Init(
            ("User-Agent", MbbgTo.ChromeUA),
            ("Referer", MbbgTo.SiteHost + "/"));

        var t1 = Task.Run(async () =>
        {
            try
            {
                await httpHydra.GetSpan(url, span =>
                {
                    a = span.ToString();
                }, addheaders: headers);
            }
            catch { }
        });

        var t2 = Task.Run(async () =>
        {
            try
            {
                b = await Http.Get(
                    url,
                    timeoutSeconds: Math.Max(6, seconds),
                    httpversion: init.httpversion,
                    proxy: proxy,
                    headers: headers);
            }
            catch { }
        });

        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (!string.IsNullOrEmpty(a))
                return a;

            if (!string.IsNullOrEmpty(b))
                return b;

            if (t1.IsCompleted && t2.IsCompleted)
                break;

            await Task.Delay(200);
        }

        return !string.IsNullOrEmpty(a) ? a : b;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("mbbg/vidosik")]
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

        // HLS di route .m3u8, MP4 di route .mp4 (app bao "no EXTM3U delimiter"
        // neu lan lon).
        return Json(new
        {
            qualitys = links.ToDictionary(k => k.Key, k =>
            {
                string v = k.Value;
                int nl = v.IndexOf('\n');
                if (nl > 0) v = v.Substring(0, nl);
                string route = v.IndexOf(".m3u8", StringComparison.OrdinalIgnoreCase) >= 0
                    || v.IndexOf("/hls/", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "video.m3u8" : "video.mp4";
                return $"{host}/mbbg/{route}?uri={HttpUtility.UrlEncode(uri)}"
                    + $"&q={HttpUtility.UrlEncode(k.Key)}";
            }),
            recomends
        });
    }

    // Khoi "lien quan" cua trang detail -> playlist "tiep theo" trong player
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return new List<PlaylistItem>();

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri : MbbgTo.SiteHost + "/" + uri.Trim('/');

        if (pageUrl.IndexOf("mbbg.", StringComparison.OrdinalIgnoreCase) < 0)
            return new List<PlaylistItem>();

        string memKey = ipkey($"mbbg:rec:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> hit) && hit != null)
            return hit;

        string html = await GetPageAsync(pageUrl);
        var rec = MbbgTo.Related("mbbg/vidosik", html ?? "");

        foreach (var p in rec)
        {
            if (!string.IsNullOrEmpty(p.video) && !p.video.StartsWith("http"))
                p.video = host + "/" + p.video.TrimStart('/');
        }

        if (rec.Count > 0)
            hybridCache.Set(memKey, rec, cacheTime(20));

        return rec;
    }

    // Cong thuc F14 (skill lampac-deobfuscate):
    //   trang chi tiet -> getplayer (ma blogger) -> batchexecute -> googlevideo
    // URL tra ve gan IP client va het han ~8h -> cache 5 phut, phai di qua proxy.
    async Task<Dictionary<string, string>> ResolveAsync(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : MbbgTo.SiteHost + "/" + uri.Trim('/');

        string memKey = ipkey($"mbbg:view:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out Dictionary<string, string> cache)
            && cache != null && cache.Count > 0)
            return cache;

        string html = await GetPageAsync(pageUrl);
        if (string.IsNullOrEmpty(html))
            return null;

        // 2026-11-27: theme moi KHONG con wpst_ajax_var/nonce -> nonce thanh
        // tuy chon, getplayer chi can `source` + `server=1`.
        string nonce = MbbgTo.Nonce(html);
        string sources = MbbgTo.Sources(html);

        if (string.IsNullOrEmpty(sources))
            return null;

        // [1] getplayer — POST dung host cua detail (nonce gan voi host,
        // do 2026-10-09: POST ve host cu an 400 "0").
        string ajaxBase = MbbgTo.HostOf(pageUrl);
        var siteHeaders = HeadersModel.Init(
            ("User-Agent", MbbgTo.ChromeUA),
            ("Referer", ajaxBase + "/"));

        string form = "action=getplayer"
            + "&source=" + HttpUtility.UrlEncode(sources)
            + (string.IsNullOrEmpty(nonce) ? "" : "&nonce=" + HttpUtility.UrlEncode(nonce))
            + "&server=1";

        string aj = await Http.Post(
            ajaxBase + "/wp-admin/admin-ajax.php",
            form,
            headers: siteHeaders,
            timeoutSeconds: 15,
            httpversion: init.httpversion,
            proxy: proxy);

        string token = MbbgTo.Token(MbbgTo.FileFrom(aj));
        if (string.IsNullOrEmpty(token))
        {
            // [1b] mirror (Blogger goc chet): file la iframe cua gateway bat ky
            // (qooglevideo, s1.uproxy.sbs, ...) — trang JWPlayer co san sources
            // (HLS xvideos-cdn + MP4). Do 2026-10-09, mo rong 2026-11-16:
            // gan nua so phim cua site da chuyen sang iframe uproxy, chi nhan
            // rieng "qooglevideo" thi nhung phim do tra stream_links.
            string frame = MbbgTo.FileFrom(aj);
            if (!string.IsNullOrEmpty(frame)
                && frame.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                var qh = await GetMirrorAsync(frame, pageUrl);
                var qs = MbbgTo.QoogleSources(qh ?? "");
                if (qs.Count > 0)
                {
                    var ordered = qs.OrderBy(kv =>
                        kv.Value.IndexOf(".m3u8", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1)
                        .ToDictionary(kv => kv.Key, kv => kv.Value + "\n" + frame);
                    hybridCache.Set(memKey, ordered, cacheTime(5));
                    return ordered;
                }
            }
            return null;
        }

        // [2] batchexecute — doi ma token thanh URL googlevideo (MP4).
        // PHAI dung HTTP thuong: impersonate bi 403 (da do, xem F14).
        var blogHeaders = HeadersModel.Init(
            ("User-Agent", MbbgTo.ChromeUA),
            ("Referer", "https://www.blogger.com/"),
            ("X-Same-Domain", "1"));

        string resp = await Http.Post(
            MbbgTo.BatchUrl,
            MbbgTo.BatchBody(token),
            headers: blogHeaders,
            timeoutSeconds: 15,
            httpversion: init.httpversion,
            proxy: proxy);

        var links = MbbgTo.Formats(resp);
        if (links.Count == 0)
            return null;

        hybridCache.Set(memKey, links, cacheTime(5));
        return links;
    }

    async Task<string> GetMirrorAsync(string url, string referer)
    {
        var headers = HeadersModel.Init(
            ("User-Agent", MbbgTo.ChromeUA),
            ("Referer", referer));
        try
        {
            string h = await Http.Get(url, timeoutSeconds: 12,
                headers: headers, httpversion: init.httpversion);
            if (!string.IsNullOrEmpty(h)) return h;
        }
        catch { }
        try
        {
            return await Http.Get(url, timeoutSeconds: 12,
                headers: headers, proxy: proxy, httpversion: init.httpversion);
        }
        catch { return null; }
    }

    [HttpGet]
    [Route("mbbg/video")]
    [Route("mbbg/video.m3u8")]
    [Route("mbbg/video.mp4")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || string.IsNullOrEmpty(q)
            || !links.TryGetValue(q, out string packed) || string.IsNullOrEmpty(packed))
            return OnError("stream_links", refresh_proxy: true);

        // Pack "url\nreferer" (mirror); Blogger cu chi co url tran.
        string link = packed, referer = "https://www.blogger.com/";
        int nl = packed.IndexOf('\n');
        if (nl > 0)
        {
            link = packed.Substring(0, nl);
            referer = packed.Substring(nl + 1);
        }

        var direct = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", MbbgTo.ChromeUA),
            ("Referer", referer)));

        return Redirect(HostStreamProxy(link, direct));
    }

    #region popup long-press (skill lampac-popup)

    // Cache RAM tinh: (chips, rel) khong qua hybridCache duoc (tuple/list phuc tap).
    static readonly Dictionary<string,
        (DateTime at, List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel)>
        _infoCache = new();

    static readonly TimeSpan InfoTtl = TimeSpan.FromHours(6);

    [HttpGet]
    [Route("mbbg/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : MbbgTo.SiteHost + "/" + uri.Trim('/');

        // Chong SSRF: chi nhan trang cua chinh site nay.
        if (pageUrl.IndexOf("mbbg.", StringComparison.OrdinalIgnoreCase) < 0)
            return Json(new { items = new object[0], groups = new object[0] });

        lock (_infoCache)
        {
            if (_infoCache.TryGetValue(uri, out var hit)
                && DateTime.UtcNow - hit.at < InfoTtl && hit.chips != null)
                return InfoResult(hit.chips, hit.rel, uri);
        }

        // 1 fetch duy nhat cho ca chip lan "Lien quan".
        string html = await GetPageAsync(pageUrl);

        var chips = MbbgTo.Chips(html ?? "");
        var rel = MbbgTo.Related("mbbg/vidosik", html ?? "");

        lock (_infoCache)
        {
            _infoCache[uri] = (DateTime.UtcNow, chips, rel);
        }

        return InfoResult(chips, rel, uri);
    }

    ActionResult InfoResult(
        List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel, string uri)
    {
        var groups = new List<object>();

        foreach (string kind in new[] { "cat", "tag" })
        {
            var items = chips?.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/mbbg?c="
                    + HttpUtility.UrlEncode(kind == "tag" ? "tag/" + x.slug : x.slug)
            }).ToList();

            if (items == null || items.Count == 0)
                continue;

            groups.Add(new { title = kind == "cat" ? "Danh mục" : "Thẻ", items });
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
                        url = $"{host}/mbbg?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    // `?rel=` chi 1 trang -> total_pages = 1 (0 = "con trang vo han" voi SISI).
    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        string relUrl = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? rel : MbbgTo.SiteHost + "/" + rel.Trim('/');

        // Cung guard nhu /genres: khong fetch ra ngoai site.
        if (relUrl.IndexOf("mbbg.", StringComparison.OrdinalIgnoreCase) < 0)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"mbbg:rel:{rel}"), 180, async e =>
        {
            string html = await GetPageAsync(relUrl);
            var playlists = MbbgTo.Related("mbbg/vidosik", html ?? "");

            return e.Success((playlists, 1));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(), total_pages: 1);
    }

    #endregion
}
