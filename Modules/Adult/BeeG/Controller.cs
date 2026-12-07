using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web;

namespace BeeG;

public class BeeGController : BaseSisiController
{
    public BeeGController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("beeg")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string sort = null, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1) pg = 1;

        // whitelist ["created","views"] do truc tiep tu API (2026-12-07)
        sort = BeeGTo.ClampSort(sort);

        // filter cộng dồn: c = "slug1|slug2" -> AND qua API (kiểu Cam4)
        var filters = BeeGTo.FilterList(c);
        string filterKey = string.Join("|", filters);

        var cache = await InvokeCacheResult(ipkey($"beeg:{search}:{filterKey}:{sort}:{pg}"), 10, jsonContext.ListPlaylistItem, async e =>
        {
            string url = BeeGTo.ListUrl(search, filters, pg, sort);
            if (url == null)
                return e.Success(new List<PlaylistItem>()); // search slug hoa ra rong

            string json = null;
            await httpHydra.GetSpan(url, span => { json = span.ToString(); },
                addheaders: HeadersModel.Init(
                    ("User-Agent", BeeGTo.ChromeUA),
                    ("Referer", BeeGTo.SiteHost + "/"),
                    ("Accept", "application/json")
                ));

            var playlists = BeeGTo.Playlist("beeg/vidosik", json);

            // 0 ket qua: search/tag khong co phim la chuyen binh thuong -> success rong;
            // chi Fail khi API that su tra loi loi (json != null nhung parse ra 0 o trang 1)
            if (playlists.Count == 0)
            {
                if (pg > 1 || !string.IsNullOrWhiteSpace(search) || filters.Count > 0)
                    return e.Success(new List<PlaylistItem>());
                return e.Fail("playlists", refresh_proxy: true);
            }

            return e.Success(playlists);
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        // dong 1-3 phu thuoc search/sort/filters -> dung lai moi request (chi dung
        // du lieu taxonomy da cache, khong fetch them); taxonomy lay 1 lan, cache 6h.
        var (brands, tags) = await TaxonomyAsync();
        var menu = BeeGTo.MenuHead(host, search, sort, filters);
        menu.AddRange(BeeGTo.Menu(host, search, sort, brands, tags, filters));

        return PlaylistResult(cache, menu);
    }

    // 2 row chip cua trang chu beeg: /tag/recommends?type=other|brand&slug=index
    // (moi row 100 muc, do Chrome that). Cache 6h; fallback = Brands() tinh.
    async Task<(List<(string slug, string name)> brands, List<(string slug, string name)> tags)> TaxonomyAsync()
    {
        string key = ipkey("beeg:taxonomy");
        if (hybridCache.TryGetValue(key, out (List<(string slug, string name)>, List<(string slug, string name)>) hit)
            && hit.Item1 != null && hit.Item1.Count > 0)
            return (hit.Item1, hit.Item2);

        var tBrands = FetchApiAsync($"{BeeGTo.ApiHost}/tag/recommends?type=brand&slug=index");
        var tTags = FetchApiAsync($"{BeeGTo.ApiHost}/tag/recommends?type=other&slug=index");
        await Task.WhenAll(tBrands, tTags);

        var brands = BeeGTo.RecommendsParse(tBrands.Result);
        var tags = BeeGTo.RecommendsParse(tTags.Result);

        if (brands.Count > 0 || tags.Count > 0)
            hybridCache.Set(key, (brands, tags), cacheTime(360));

        return (brands, tags);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("beeg/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        long? id = BeeGTo.ParseId(uri);
        if (id == null)
            return OnError("stream_links");

        string link = await ResolveAsync(id.Value);
        if (string.IsNullOrEmpty(link))
            return OnError("stream_links", refresh_proxy: true);

        var recomends = await RecomendsAsync(id.Value);

        if (related)
            return PlaylistResult(recomends, false, null, total_pages: 1);

        return Json(new
        {
            qualitys = new Dictionary<string, string>()
            {
                ["HLS"] = $"{host}/beeg/video.m3u8?uri={HttpUtility.UrlEncode(uri)}"
            },
            recomends
        });
    }

    // play_url: 1 GET nhanh (~200ms) -> resolve luon, cache 20 phut
    // (URL signed co end=... nhung dai ngay; 20 phut an toan)
    async Task<string> ResolveAsync(long id)
    {
        string memKey = ipkey($"beeg:play:{id}");
        if (hybridCache.TryGetValue(memKey, out string link) && !string.IsNullOrEmpty(link))
            return link;

        string body = null;
        await httpHydra.GetSpan($"{BeeGTo.ApiHost}/video/play_url/{id}", span =>
        {
            body = span.ToString();
        }, addheaders: HeadersModel.Init(
            ("User-Agent", BeeGTo.ChromeUA),
            ("Referer", BeeGTo.SiteHost + "/"),
            ("Accept", "*/*")
        ));

        link = BeeGTo.StreamLink(body);
        if (!string.IsNullOrEmpty(link))
            hybridCache.Set(memKey, link, cacheTime(20));

        return link;
    }

    [HttpGet]
    [Route("beeg/video")]
    [Route("beeg/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        long? id = BeeGTo.ParseId(uri);
        if (id == null)
            return OnError("stream_links", refresh_proxy: true);

        string link = await ResolveAsync(id.Value);
        if (string.IsNullOrEmpty(link))
            return OnError("stream_links", refresh_proxy: true);

        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", BeeGTo.ChromeUA),
            ("Referer", BeeGTo.SiteHost + "/")
        ));
        return Redirect(HostStreamProxy(link, headers));
    }

    // "Tiep theo" cua player + popup "Lien quan": lay tag dau tien cua phim
    // (uu tien dien vien) -> /tag/videos/<slug> (AND nhieu tag de bi rong).
    async Task<List<PlaylistItem>> RecomendsAsync(long id)
    {
        string memKey = ipkey($"beeg:rec:{id}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> cache))
            return cache;

        var (_, persons, tags) = BeeGTo.DetailParse(await FetchDetailAsync(id));

        string slug = persons.Count > 0 ? persons[0].slug
            : tags.Count > 0 ? tags[0].slug : null;

        var rec = new List<PlaylistItem>();
        if (!string.IsNullOrEmpty(slug))
        {
            string json = await FetchApiAsync($"{BeeGTo.ApiHost}/tag/videos/{slug}?limit=12&offset=0");
            rec = BeeGTo.Playlist("beeg/vidosik", json)
                .Where(x => !x.video.Contains($"uri={HttpUtility.UrlEncode(BeeGTo.DetailUrl(id))}"))
                .ToList();

            // SISI goi thang pl.video -> URL tuyet doi
            foreach (var pl in rec)
            {
                if (pl?.video != null && !pl.video.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    pl.video = $"{host}/{pl.video.TrimStart('/')}";
            }
        }

        if (rec.Count > 0)
            hybridCache.Set(memKey, rec, cacheTime(20));

        return rec;
    }

    #region info (long-press popup menu)
    [HttpGet]
    [Route("beeg/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        long? id = BeeGTo.ParseId(uri);
        if (id == null)
            return Json(new { items = new object[0], groups = new object[0] });

        string cacheKey = ipkey($"beeg:info:{id}");
        if (hybridCache.TryGetValue(cacheKey, out (List<(string slug, string name)> persons, List<(string slug, string name)> tags) hit)
            && hit.persons != null)
        {
            return InfoResult(hit.persons, hit.tags, uri);
        }

        var (_, persons, tags) = BeeGTo.DetailParse(await FetchDetailAsync(id.Value));

        if (persons.Count > 0 || tags.Count > 0)
            hybridCache.Set(cacheKey, (persons, tags), cacheTime(360));

        return InfoResult(persons, tags, uri);
    }

    ActionResult InfoResult(List<(string slug, string name)> persons, List<(string slug, string name)> tags, string uri)
    {
        var groups = new List<object>();

        void AddGroup(string title, List<(string slug, string name)> chips)
        {
            var items = chips.Select(x => new
            {
                title = x.name,
                url = $"{host}/beeg?c={HttpUtility.UrlEncode(x.slug)}"
            }).ToList();

            if (items.Count > 0)
                groups.Add(new { title, items });
        }

        AddGroup("Diễn viên", persons);
        AddGroup("Thể loại", tags);

        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Video liên quan",
                    plain = true,
                    url = $"{host}/beeg?rel={HttpUtility.UrlEncode(uri)}"
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        long? id = BeeGTo.ParseId(rel);
        if (id == null)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult(ipkey($"beeg:rel:{id}"), 180, jsonContext.ListPlaylistItem, async e =>
        {
            var rec = await RecomendsAsync(id.Value);
            return e.Success(rec);
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value, cache.ISingleCache, null, total_pages: 1);
    }
    #endregion

    async Task<string> FetchDetailAsync(long id)
    {
        return await FetchApiAsync($"{BeeGTo.ApiHost}/facts/file/{id}");
    }

    async Task<string> FetchApiAsync(string url)
    {
        try
        {
            string body = null;
            await httpHydra.GetSpan(url, span => { body = span.ToString(); },
                addheaders: HeadersModel.Init(
                    ("User-Agent", BeeGTo.ChromeUA),
                    ("Referer", BeeGTo.SiteHost + "/"),
                    ("Accept", "application/json")
                ));
            return body;
        }
        catch
        {
            return null;
        }
    }
}
