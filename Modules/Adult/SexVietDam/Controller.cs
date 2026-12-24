using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace SexVietDam;

public class SexVietDamController : BaseSisiController
{
    public SexVietDamController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("sexvietdam")]
    async public Task<ActionResult> Index(
        string search, string c, int pg = 1, string q = null, string rel = null)
    {
        // `?rel=` = danh sach "Video liên quan" cua popup long-press.
        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        return await Core(search ?? q, c, pg);
    }

    // Duong dan thay cho query — app diem manh hon, khong lo query bi
    // mat/chen khi no ghep them `pg=1`:
    //   /sexvietdam/p/the-loai/mong-dep   /sexvietdam/p/tag/xnxx/2
    //   /sexvietdam/p/search/<q>          /sexvietdam/p/2
    [HttpGet, Staticache(manually: true)]
    [Route("sexvietdam/p/{**rest}")]
    async public Task<ActionResult> Path(string rest, int pg = 1)
    {
        if (pg < 1)
            pg = 1;

        string search = null, c = null;
        string[] seg = (rest ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);

        // Trang 2 co the la phan duong dan cuoi (/p/the-loai/x/2)
        if (seg.Length > 0 && seg[seg.Length - 1].All(char.IsDigit)
            && int.TryParse(seg[seg.Length - 1], out int dp) && dp > 1)
        {
            pg = dp;
            seg = seg.Take(seg.Length - 1).ToArray();
        }

        if (seg.Length >= 2 && seg[0].Equals("search", StringComparison.OrdinalIgnoreCase))
        {
            search = string.Join("/", seg.Skip(1));
        }
        else if (seg.Length >= 2 && (seg[0].Equals("the-loai", StringComparison.OrdinalIgnoreCase)
              || seg[0].Equals("tag", StringComparison.OrdinalIgnoreCase)))
        {
            c = string.Join("/", seg).Trim('/');
        }
        else if (seg.Length >= 1)
        {
            c = seg[0];
        }

        return await Core(search, c, pg);
    }

    async Task<ActionResult> Core(string search, string c, int pg)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (pg < 1)
            pg = 1;

        var cache = await InvokeCacheResult(
            ipkey($"svd:{search}:{c}:{pg}"),
            10, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await GetPageAsync(SvdTo.Uri(init.host, search, c, pg));

            var playlists = string.IsNullOrEmpty(html)
                ? null
                : SvdTo.Playlist(html);

            // Tim khong co ket qua / `k` rong -> site tra 404. Day KHONG phai
            // loi -> tra SUCCESS voi list rong cho app hien trong.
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

        return PlaylistResult(cache, await MenuAsync(c));
    }

    // App CACHE response DAU CA PHIEN -> phai tra menu day du ngay lan dau.
    // Fetch qua han / loi -> FALLBACK TINH (16 the loai + 2 tu khoa).
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 8_000;

    sealed class MenuTax
    {
        public IReadOnlyList<(string name, string path)> genres { get; set; }
        public IReadOnlyList<(string name, string path)> tags { get; set; }
    }

    async Task<List<MenuItem>> MenuAsync(string c)
    {
        string memKey = ipkey("svd:taxonomy");

        if (!hybridCache.TryGetValue(memKey, out MenuTax tax) || tax == null)
        {
            string hostLocal = host;

            if (!await menuLock.WaitAsync(3000))
                return Fallback(hostLocal, c);

            try
            {
                if (!hybridCache.TryGetValue(memKey, out tax) || tax == null)
                {
                    var build = BuildTaxAsync(memKey);

                    if (build != await Task.WhenAny(build, Task.Delay(MenuFetchBudget)))
                        return Fallback(hostLocal, c);

                    tax = await build;
                }
            }
            finally
            {
                menuLock.Release();
            }
        }

        // Khong cache MenuItem tinh: nhan "Thể loại/Từ khoá: <dang chon>" phu thuoc `c`.
        return SvdTo.Menu(host, tax.genres, tax.tags, c);
    }

    List<MenuItem> Fallback(string hostLocal, string c)
        => SvdTo.Menu(hostLocal, SvdTo.FallbackGenres, SvdTo.FallbackTags, c);

    async Task<MenuTax> BuildTaxAsync(string memKey)
    {
        var genres = (IReadOnlyList<(string name, string path)>)SvdTo.FallbackGenres;
        var tags = SvdTo.FallbackTags;

        try
        {
            // Trang chu la trang duy nhat co NAV day du (khong co /the-loai
            // hay /tag index — ca hai deu 404).
            string html = await GetPageAsync(SvdTo.SiteHost + "/");
            if (!string.IsNullOrEmpty(html))
            {
                var g = SvdTo.Genres(html);
                var t = SvdTo.Tags(html);

                if (g.Count > 0) genres = g;
                if (t.Count > 0) tags = t;
            }
        }
        catch { }

        var tax = new MenuTax { genres = genres, tags = tags };
        hybridCache.Set(memKey, tax, cacheTime(720), true);
        return tax;
    }

    // Site khong can Chrome nhung hay bi loi SSL lan dau -> retry + dual path
    // giong Jable (httpHydra + Http.Get), moi vong toi da 4s.
    async Task<string> GetPageAsync(string url)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);

        while (DateTime.UtcNow < deadline)
        {
            double left = (deadline - DateTime.UtcNow).TotalSeconds;
            if (left < 1)
                break;

            string page = await RaceGetAsync(url, (int)Math.Ceiling(Math.Min(4, left)));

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
            ("User-Agent", SvdTo.ChromeUA),
            ("Accept-Language", "vi-VN,vi;q=0.9,en;q=0.8"),
            ("Referer", SvdTo.SiteHost + "/"));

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
    [Route("sexvietdam/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || links.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        var qualitys = links.ToDictionary(k => k.Key, k =>
            $"{host}/sexvietdam/video.m3u8?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(k.Key)}");

        return Json(new { qualitys, recomends = await RecomendsAsync(uri) });
    }

    // "Tiep theo" trong player: cung khoi related cua popup (?rel=).
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = SvdTo.PageUrl(uri);
        if (pageUrl == null) return new List<PlaylistItem>();

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"svd:rel:{pageUrl}"), 180, async e =>
        {
            var items = await LoadRelated(pageUrl);
            return e.Success((items, 1));
        });

        return cache.IsSuccess
            ? (cache.Value.playlists ?? new List<PlaylistItem>())
            : new List<PlaylistItem>();
    }

    // Trang chi tien co 3 nút `set-player-source`, moi nut 1 cach lay stream
    // (xem skill lampac-deobfuscate F13). PlayHQ da bo vi CDN chet.
    async Task<Dictionary<string, string>> ResolveAsync(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : SvdTo.SiteHost + "/phim-sex/" + uri.Trim('/');

        string memKey = ipkey($"svd:view:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out Dictionary<string, string> cache) &&
            cache != null && cache.Count > 0)
            return cache;

        string page = await GetPageAsync(pageUrl);
        if (string.IsNullOrEmpty(page))
            return null;

        var links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, src) in SvdTo.Servers(page))
        {
            string url = await ResolveServerAsync(src);
            if (string.IsNullOrEmpty(url))
                continue;

            string key = name;
            int n = 2;
            while (links.ContainsKey(key))
                key = name + " " + (n++);

            links[key] = url;
        }

        if (links.Count == 0)
            return null;

        // master.m3u8 cua wogplayer co `?e=` het han khoang 1h -> cache ngan.
        hybridCache.Set(memKey, links, cacheTime(5));
        return links;
    }

    async Task<string> ResolveServerAsync(string src)
    {
        try
        {
            var u = new Uri(src);

            // PlayHQ: da giai het (POST /playiframe + AES + MD5) nhung segment
            // bi 302 sang host NXDOMAIN -> khong phat duoc, khong dua vao list.
            if (u.Host.IndexOf("playheovl", StringComparison.OrdinalIgnoreCase) >= 0)
                return null;

            // [2] Alias — trang player tu khai `window.videoData.sources`.
            if (u.Host.EndsWith("vcast.name", StringComparison.OrdinalIgnoreCase))
            {
                string pl = await GetPageAsync(src);
                string f = SvdTo.FileUrl(pl);
                if (string.IsNullOrEmpty(f))
                    return null;
                if (f.StartsWith("/"))
                    f = "https://" + u.Host + f;
                return f.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? f : null;
            }

            // [1] StreamQQ — `data-source` tro e.streamforester.name nhung 302
            // sang host that (wogplayer.top). Lay host cuoi bang GetLocation,
            // roi POST /videos/<id>/config?d=<domain> de nhan sources.
            string final = await Http.GetLocation(
                src,
                referer: SvdTo.SiteHost + "/",
                timeoutSeconds: 12,
                httpversion: init.httpversion,
                allowAutoRedirect: true,
                proxy: proxy);

            if (string.IsNullOrEmpty(final))
                return null;

            var fu = new Uri(final);
            string id = SvdTo.VideoId(final);
            if (string.IsNullOrEmpty(id))
                return null;

            string cfg = fu.Scheme + "://" + fu.Authority + "/videos/" + id
                + "/config?d=" + HttpUtility.UrlEncode(SvdTo.Domain);

            var headers = HeadersModel.Init(
                ("User-Agent", SvdTo.ChromeUA),
                ("Referer", fu.Scheme + "://" + fu.Authority + "/"));

            // Endpoint nhan moi kieu body (da do: khong body / json / form deu 200)
            string json = await Http.Post(
                cfg, "",
                headers: headers,
                timeoutSeconds: 12,
                httpversion: init.httpversion,
                proxy: proxy);

            return SvdTo.FileUrl(json);
        }
        catch
        {
            return null;
        }
    }

    [HttpGet]
    [Route("sexvietdam/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || string.IsNullOrEmpty(q) ||
            !links.TryGetValue(q, out string link) || string.IsNullOrEmpty(link))
            return OnError("stream_links", refresh_proxy: true);

        // Referer bat buoc va KHAC NHAU:
        //   vcast.name/sdeli.name : treo Referer sexvietdam -> 403
        //   wogplayer/mio9ecge    : khong can, sexvietdam van 200
        string referer = link.IndexOf("vcast.name", StringComparison.OrdinalIgnoreCase) >= 0
            ? "https://vcast.name/"
            : SvdTo.SiteHost + "/";

        var direct = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", SvdTo.ChromeUA),
            ("Referer", referer)
        ));

        return Redirect(HostStreamProxy(link, direct));
    }

    #region popup long-press (skill lampac-popup)

    // Cache RAM: (chips) khong qua hybridCache duoc (tuple/list phuc tap).
    static readonly Dictionary<string,
        (DateTime at, List<(string kind, string slug, string name)> chips)> _infoCache = new();

    static readonly TimeSpan InfoTtl = TimeSpan.FromHours(6);

    [HttpGet]
    [Route("sexvietdam/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = SvdTo.PageUrl(uri);

        // uri rac / host la -> popup rong, KHONG 500 (skill lampac-popup §2).
        if (pageUrl == null)
            return Json(new { items = new object[0], groups = new object[0] });

        var chips = await ChipsAsync(pageUrl);

        // Warm nen danh sach "Lien quan" -> bam vao la co cache ngay.
        _ = Task.Run(async () =>
        {
            try { await WarmRelated(pageUrl, chips); } catch { }
        });

        return InfoResult(chips, pageUrl);
    }

    // 1 fetch detail duy nhat cho ca chip lan "Lien quan".
    async Task<List<(string kind, string slug, string name)>> ChipsAsync(string pageUrl)
    {
        lock (_infoCache)
        {
            if (_infoCache.TryGetValue(pageUrl, out var hit)
                && DateTime.UtcNow - hit.at < InfoTtl && hit.chips != null)
                return hit.chips;
        }

        string html = await GetPageAsync(pageUrl);
        var chips = SvdTo.Chips(html ?? "");

        lock (_infoCache)
            _infoCache[pageUrl] = (DateTime.UtcNow, chips);

        return chips;
    }

    ActionResult InfoResult(
        List<(string kind, string slug, string name)> chips, string pageUrl)
    {
        var groups = new List<object>();

        foreach (var (kind, title) in new[] { ("cat", "Thể loại"), ("tag", "Thẻ") })
        {
            var items = chips?.Where(x => x.kind == kind)
                .Select(x => new
                {
                    title = x.name,
                    url = $"{host}/sexvietdam?c="
                        + HttpUtility.UrlEncode(kind == "tag" ? "tag/" + x.slug : "the-loai/" + x.slug)
                }).ToList();

            if (items == null || items.Count == 0)
                continue;

            groups.Add(new { title, items });
        }

        // Site khong co block "lien quan" -> "Lien quan" = list cung danh muc.
        if (chips != null && chips.Exists(x => x.kind == "cat" || x.kind == "tag"))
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
                        url = $"{host}/sexvietdam?rel={HttpUtility.UrlEncode(pageUrl)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    // Chi 1 trang -> total_pages = 1 (0 = "con trang vo han" voi SISI,
    // app se nap lai dung list cu mai).
    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        string pageUrl = SvdTo.PageUrl(rel);

        // Cung guard nhu /genres: khong fetch ra ngoai site.
        if (pageUrl == null)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"svd:rel:{pageUrl}"), 180, async e =>
        {
            var items = await LoadRelated(pageUrl);
            return e.Success((items, 1));
        });

        if (!cache.IsSuccess)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        // PlaylistResult coi list rong = loi (503) -> tra JSON rong thang.
        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(null), total_pages: 1);
    }

    async Task<List<PlaylistItem>> LoadRelated(string pageUrl)
    {
        var chips = await ChipsAsync(pageUrl);

        var key = SvdTo.RelKey(chips);
        if (string.IsNullOrEmpty(key.slug))
            return new List<PlaylistItem>();

        string listUrl = SvdTo.Uri(init.host, null,
            (key.kind == "tag" ? "tag/" : "the-loai/") + key.slug, 1);

        string html = await GetPageAsync(listUrl);
        var items = SvdTo.Playlist(html ?? "");

        // Bo chinh video dang xem khoi danh sach lien quan.
        items.RemoveAll(x => SamePage(x, pageUrl));

        return items;
    }

    // Warm nen: nap san cache `svd:rel:*` de bam "Video lien quan" la co ngay.
    async Task WarmRelated(
        string pageUrl, List<(string kind, string slug, string name)> chips)
    {
        var key = SvdTo.RelKey(chips);
        if (string.IsNullOrEmpty(key.slug))
            return;

        string listUrl = SvdTo.Uri(init.host, null,
            (key.kind == "tag" ? "tag/" : "the-loai/") + key.slug, 1);

        await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"svd:rel:{pageUrl}"), 180, async e =>
        {
            string html = await GetPageAsync(listUrl);
            var items = SvdTo.Playlist(html ?? "");
            items.RemoveAll(x => SamePage(x, pageUrl));

            return e.Success((items, 1));
        });
    }

    static bool SamePage(PlaylistItem x, string pageUrl)
    {
        string href = x?.bookmark?.href;
        if (string.IsNullOrEmpty(href))
            return false;

        string u = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? href
            : SvdTo.SiteHost + "/" + href.Trim('/');

        return string.Equals(u.TrimEnd('/'), pageUrl.TrimEnd('/'),
            StringComparison.OrdinalIgnoreCase);
    }

    #endregion
}
