using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace Xozilla;

public class XozillaController : BaseSisiController
{
    public XozillaController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("xozilla")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1)
            pg = 1;

        sort = XozillaTo.ClampSort(sort);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"xozilla:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html = await FetchHtmlAsync(XozillaTo.ListUrl(init.host, search, c, sort, pg));

            var playlists = string.IsNullOrEmpty(html)
                ? null
                : XozillaTo.Playlist("xozilla/vidosik", html, "id=\"list_videos");

            // tu khoa trung ten category -> /search/ rong thi thu thang /categories/
            if ((playlists == null || playlists.Count == 0) && !string.IsNullOrWhiteSpace(search))
            {
                string catUrl = XozillaTo.TagUrl(init.host, search);
                string chtml = await FetchHtmlAsync(catUrl);
                if (!string.IsNullOrEmpty(chtml))
                    playlists = XozillaTo.Playlist("xozilla/vidosik", chtml, "id=\"list_videos");
            }

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || !string.IsNullOrWhiteSpace(search))
                    return e.Success((new List<PlaylistItem>(), 1));

                return e.Fail("playlists", refresh_proxy: true);
            }

            int pages = string.IsNullOrWhiteSpace(search)
                ? XozillaTo.Pages(html, pg, playlists.Count)
                : 1;

            return e.Success((playlists, pages));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(search, c, sort), total_pages: cache.Value.total_pages);
    }

    // xozilla chan TLS .NET (httpHydra tra rong) -> di curl_cffi impersonate chrome124
    // xozilla chan TLS .NET (httpHydra tra rong) -> di curl_cffi impersonate chrome124
    Task<string> FetchHtmlAsync(string url)
        => XozillaTo.CffiGet(url, XozillaTo.SiteHost + "/");

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = XozillaTo.MenuHead(host, search, c, sort);
        res.AddRange(await MenuBaseAsync());
        return res;
    }

    async Task<List<MenuItem>> MenuBaseAsync()
    {
        var cats = await CategoriesAsync();
        return XozillaTo.Menu(host, cats);
    }

    async Task<List<(string name, string slug)>> CategoriesAsync()
    {
        string key = ipkey("xozilla:taxonomy:cat");

        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> cats)
            || cats == null || cats.Count == 0)
        {
            string html = await FetchHtmlAsync(XozillaTo.SiteHost + "/categories/");
            cats = XozillaTo.Categories(html ?? "");

            if (cats.Count > 0)
                hybridCache.Set(key, cats, cacheTime(720));
        }

        return cats ?? new List<(string name, string slug)>();
    }

    [HttpGet, Staticache(manually: true)]
    [Route("xozilla/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string href = VideoPath(uri);
        if (string.IsNullOrEmpty(href))
            return OnError("stream_links", refresh_proxy: true);

        // acctoken trong URL mp4 co han -> cache ngan
        var cache = await InvokeCacheResult(ipkey($"xozilla:view:{href}"), 10, jsonContext.StreamItem, async e =>
        {
            string html = await FetchHtmlAsync(XozillaTo.SiteHost + href);
            var qualitys = XozillaTo.Qualities(html ?? "");

            if (qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(new StreamItem() { qualitys = qualitys });
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        // OnResult -> qualitys qua HostStreamProxy: origin 403 khi Referer la host Lampac
        cache.Value.recomends = await RecomendsAsync(href);
        return OnResult(cache.Value);
    }

    async Task<List<PlaylistItem>> RecomendsAsync(string href)
    {
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"xozilla:rel:{href}"), 180, async e =>
        {
            string html = await FetchHtmlAsync(XozillaTo.SiteHost + href);
            var playlists = string.IsNullOrEmpty(html)
                ? new List<PlaylistItem>()
                : XozillaTo.Playlist("xozilla/vidosik", html, "related_videos")
                    .Where(x => x.bookmark != null && x.bookmark.href != href)
                    .ToList();

            return e.Success((playlists, 1));
        });

        return cache.IsSuccess
            ? (cache.Value.playlists ?? new List<PlaylistItem>())
            : new List<PlaylistItem>();
    }

    #region info (long-press popup menu)
    [HttpGet]
    [Route("xozilla/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string href = VideoPath(uri);
        if (string.IsNullOrEmpty(href))
            return Json(new { items = new object[0], groups = new object[0] });

        string cacheKey = ipkey($"xozilla:info:{href}");
        if (hybridCache.TryGetValue(cacheKey, out List<(string slug, string name)> hit)
            && hit != null && hit.Count > 0)
        {
            return InfoResult(hit, uri);
        }

        string html = await FetchHtmlAsync(XozillaTo.SiteHost + href);
        var chips = XozillaTo.Chips(html ?? "");

        if (chips.Count > 0)
            hybridCache.Set(cacheKey, chips, cacheTime(360));

        return InfoResult(chips, uri);
    }

    ActionResult InfoResult(List<(string slug, string name)> chips, string uri)
    {
        var groups = new List<object>();

        var cats = (chips ?? new List<(string slug, string name)>())
            .Select(x => new
            {
                title = x.name,
                url = $"{host}/xozilla?c={HttpUtility.UrlEncode("cat:" + x.slug)}"
            }).ToList();

        if (cats.Count > 0)
            groups.Add(new { title = "Thể loại", items = cats });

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
                        url = $"{host}/xozilla?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        string href = VideoPath(rel);
        if (string.IsNullOrEmpty(href) || pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"xozilla:rel:{href}"), 180, async e =>
        {
            string html = await FetchHtmlAsync(XozillaTo.SiteHost + href);
            var playlists = string.IsNullOrEmpty(html)
                ? new List<PlaylistItem>()
                : XozillaTo.Playlist("xozilla/vidosik", html, "related_videos")
                    .Where(x => x.bookmark != null && x.bookmark.href != href)
                    .ToList();

            return e.Success((playlists, 1));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(null, null, null), total_pages: 1);
    }
    #endregion

    // uri = "/videos/<id>/<slug>/" hoac URL tuyet doi
    static string VideoPath(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var u = new Uri(uri);
            uri = u.PathAndQuery;
        }

        var m = Regex.Match(uri, "^(/videos/\\d+/[^/?#]+/)");
        return m.Success ? m.Groups[1].Value : null;
    }
}
