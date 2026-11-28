using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace Txxx;

public class TxxxController : BaseSisiController
{
    public TxxxController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("txxx")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel);

        if (pg < 1) pg = 1;

        sort = TxxxTo.ClampSort(sort);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"txxx:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string url = string.IsNullOrWhiteSpace(search)
                ? TxxxTo.ListUrl(init.host, c, sort, pg)
                : TxxxTo.SearchUrl(init.host, search, pg);

            string json = await FetchAsync(url, TxxxTo.SiteHost + "/");
            var (playlists, pages) = TxxxTo.Playlist("txxx/vidosik", json ?? "");

            if (playlists == null || playlists.Count == 0)
            {
                // search khong co ket qua -> list rong, khong Fail
                if (pg > 1 || !string.IsNullOrWhiteSpace(search))
                    return e.Success((new List<PlaylistItem>(), 1));

                return e.Fail("playlists", refresh_proxy: true);
            }

            return e.Success((playlists, pages < 1 ? 1 : pages));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(search, c, sort), total_pages: cache.Value.total_pages);
    }

    async Task<string> FetchAsync(string url, string referer)
    {
        var headers = HeadersModel.Init(
            ("User-Agent", TxxxTo.ChromeUA),
            ("Accept", "application/json, text/plain, */*"),
            ("Accept-Language", "en-US,en;q=0.9"),
            ("Referer", referer));

        for (int attempt = 0; attempt < 2; attempt++)
        {
            string json = null;
            try
            {
                await httpHydra.GetSpan(TxxxTo.Relay(url), span =>
                {
                    json = span.ToString();
                }, addheaders: headers);
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(json))
                return json;

            // .NET TLS bi chan (SSL_connect closed) -> gia lap chrome124
            json = await TxxxTo.CffiGet(url, referer);
            if (!string.IsNullOrWhiteSpace(json))
                return json;
        }

        return null;
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = TxxxTo.MenuHead(host, search, c, sort);
        res.AddRange(await MenuBaseAsync());
        return res;
    }

    async Task<List<MenuItem>> MenuBaseAsync()
    {
        string key = ipkey("txxx:taxonomy");

        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> categories)
            || categories == null || categories.Count == 0)
        {
            string json = await FetchAsync(TxxxTo.CategoriesUrl(TxxxTo.SiteHost), TxxxTo.SiteHost + "/");
            categories = TxxxTo.Categories(json ?? "");

            if (categories.Count > 0)
                hybridCache.Set(key, categories, cacheTime(720));
        }

        return TxxxTo.Menu(host, categories);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("txxx/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string videoId = VideoId(uri);
        if (string.IsNullOrEmpty(videoId))
            return OnError("stream_links", refresh_proxy: true);

        var cache = await InvokeCacheResult(ipkey($"txxx:view:{videoId}"), 30, jsonContext.StreamItem, async e =>
        {
            string json = await FetchAsync(TxxxTo.StreamUrl(TxxxTo.SiteHost, videoId), $"{TxxxTo.SiteHost}/videos/{videoId}/");
            var qualitys = TxxxTo.StreamLinks(TxxxTo.SiteHost, json ?? "");

            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(new StreamItem() { qualitys = qualitys });
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        // Khoi "lien quan" cua trang detail -> playlist "tiep theo" trong player
        var recomends = await RecomendsAsync(videoId);

        if (related)
        {
            // Site bi throttle: tra 200 list rong (popup chi an "Lien quan" rong),
            // dung de 503 lam player/popup bao loi.
            if (recomends.Count > 0)
                return PlaylistResult(recomends, cache.ISingleCache, null, total_pages: 1);

            return Json(new { count = 0, total_pages = 1, list = new List<PlaylistItem>(), menu = new List<MenuItem>() });
        }

        cache.Value.recomends = recomends;

        // txxx.com chan TLS .NET o host goc -> /vidosik chi tra route noi bo,
        // /video.mp4 resolve redirect sang CDN (txxx.ahcdn.com) bang curl_cffi.
        var qualitys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in cache.Value.qualitys.Keys)
            qualitys[k] = $"{host}/txxx/video.mp4?uri={HttpUtility.UrlEncode(uri)}";

        return OnResult(new StreamItem() { qualitys = qualitys, recomends = recomends });
    }

    [HttpGet, Staticache(manually: true)]
    [Route("txxx/video.mp4")]
    async public Task<ActionResult> Video(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string videoId = VideoId(uri);
        if (string.IsNullOrEmpty(videoId))
            return OnError("stream_links", refresh_proxy: true);

        string memKey = ipkey($"txxx:final:{videoId}");
        if (!hybridCache.TryGetValue(memKey, out string final) || string.IsNullOrEmpty(final))
        {
            string json = await FetchAsync(TxxxTo.StreamUrl(TxxxTo.SiteHost, videoId), $"{TxxxTo.SiteHost}/videos/{videoId}/");
            var links = TxxxTo.StreamLinks(TxxxTo.SiteHost, json ?? "");
            if (links.Count == 0)
                return OnError("stream_links", refresh_proxy: true);

            string referer = $"{TxxxTo.SiteHost}/videos/{videoId}/";
            final = await TxxxTo.CffiFinalUrl(links.Values.First(), referer);
            if (string.IsNullOrEmpty(final))
                final = links.Values.First();

            hybridCache.Set(memKey, final, cacheTime(30));
        }

        return Redirect(HostStreamProxy(final, httpHeaders(init, HeadersModel.Init(("Referer", $"{TxxxTo.SiteHost}/")))));
    }

    async Task<List<PlaylistItem>> RecomendsAsync(string videoId)
    {
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"txxx:rel:{videoId}"), 180, async e =>
        {
            string json = await FetchAsync(TxxxTo.RelatedUrl(TxxxTo.SiteHost, videoId, 1), $"{TxxxTo.SiteHost}/videos/{videoId}/");
            var (playlists, _) = TxxxTo.Playlist("txxx/vidosik", json ?? "");
            return e.Success((playlists, 1));
        });

        return cache.IsSuccess ? cache.Value.playlists : new List<PlaylistItem>();
    }

    #region info (long-press popup menu)
    [HttpGet]
    [Route("txxx/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string videoId = VideoId(uri);
        if (string.IsNullOrEmpty(videoId))
            return Json(new { items = new object[0], groups = new object[0] });

        string cacheKey = ipkey($"txxx:info:{videoId}");
        if (hybridCache.TryGetValue(cacheKey, out List<(string kind, string slug, string name)> hit)
            && hit != null && hit.Count > 0)
        {
            return InfoResult(hit, uri);
        }

        string json = await FetchAsync(TxxxTo.VideoInfoUrl(TxxxTo.SiteHost, videoId), $"{TxxxTo.SiteHost}/videos/{videoId}/");
        var chips = TxxxTo.Chips(json ?? "");

        if (chips.Count > 0)
            hybridCache.Set(cacheKey, chips, cacheTime(360));

        return InfoResult(chips, uri);
    }

    ActionResult InfoResult(List<(string kind, string slug, string name)> chips, string uri)
    {
        var groups = new List<object>();

        var items = (chips ?? new List<(string kind, string slug, string name)>())
            .Where(x => x.kind == "category")
            .Select(x => new
            {
                title = x.name,
                url = $"{host}/txxx?c={HttpUtility.UrlEncode("categories/" + x.slug)}"
            }).ToList();

        if (items.Count > 0)
            groups.Add(new { title = "Thể loại", items });

        if (!string.IsNullOrEmpty(uri))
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
                        url = $"{host}/txxx?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        string videoId = VideoId(rel);
        if (string.IsNullOrEmpty(videoId))
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"txxx:rel:{videoId}"), 180, async e =>
        {
            string json = await FetchAsync(TxxxTo.RelatedUrl(TxxxTo.SiteHost, videoId, 1), $"{TxxxTo.SiteHost}/videos/{videoId}/");
            var (playlists, _) = TxxxTo.Playlist("txxx/vidosik", json ?? "");
            return e.Success((playlists, 1));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(null, null, null), total_pages: 1);
    }
    #endregion

    // uri = "/videos/18145559/tarzan-x-shame-of-jane/" hoac URL tuyet doi
    static string VideoId(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || !uri.Contains("/videos/", StringComparison.OrdinalIgnoreCase))
            return null;

        var m = Regex.Match(uri, "/videos/(\\d{3,})/");
        return m.Success ? m.Groups[1].Value : null;
    }
}
