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

namespace BustyBus;

public class BustyBusController : BaseSisiController
{
    public BustyBusController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("bustybus")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1)
            pg = 1;

        sort = BustyBusTo.ClampSort(sort);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"bustybus:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html = await FetchHtmlAsync(BustyBusTo.ListUrl(init.host, search, c, sort, pg));

            var playlists = string.IsNullOrEmpty(html)
                ? null
                : BustyBusTo.Playlist("bustybus/vidosik", html, "id=\"galleries\"");

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || !string.IsNullOrWhiteSpace(search))
                    return e.Success((new List<PlaylistItem>(), 1));

                return e.Fail("playlists", refresh_proxy: true);
            }

            return e.Success((playlists, BustyBusTo.Pages(html, pg)));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(search, c, sort), total_pages: cache.Value.total_pages);
    }

    async Task<string> FetchHtmlAsync(string url)
    {
        try
        {
            string html = null;
            await httpHydra.GetSpan(url, span =>
            {
                html = span.ToString();
            }, addheaders: HeadersModel.Init(
                ("User-Agent", BustyBusTo.ChromeUA),
                ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
                ("Accept-Language", "en-US,en;q=0.9"),
                ("Referer", BustyBusTo.SiteHost + "/")
            ));

            return html;
        }
        catch
        {
            return null;
        }
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = BustyBusTo.MenuHead(host, search, c, sort);
        res.AddRange(await MenuBaseAsync());
        return res;
    }

    async Task<List<MenuItem>> MenuBaseAsync()
    {
        var categories = await CategoriesAsync();
        var pornstars = await PornstarsAsync();
        var channels = await ChannelsAsync();
        return BustyBusTo.Menu(host, categories, pornstars, channels);
    }

    async Task<List<(string name, string slug)>> CategoriesAsync()
    {
        string key = ipkey("bustybus:taxonomy:cat");

        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> categories)
            || categories == null || categories.Count == 0)
        {
            string html = await FetchHtmlAsync(BustyBusTo.SiteHost + "/videos-by-categories/");
            categories = BustyBusTo.Categories(html ?? "");

            if (categories.Count > 0)
                hybridCache.Set(key, categories, cacheTime(720));
        }

        return categories ?? new List<(string name, string slug)>();
    }

    async Task<List<(string name, string slug)>> PornstarsAsync()
    {
        string key = ipkey("bustybus:taxonomy:ps");

        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> pornstars)
            || pornstars == null || pornstars.Count == 0)
        {
            string html = await FetchHtmlAsync(BustyBusTo.SiteHost + "/videos-by-pornstars/");
            pornstars = BustyBusTo.Pornstars(html ?? "");

            if (pornstars.Count > 0)
                hybridCache.Set(key, pornstars, cacheTime(720));
        }

        return pornstars ?? new List<(string name, string slug)>();
    }

    async Task<List<(string name, string slug)>> ChannelsAsync()
    {
        string key = ipkey("bustybus:taxonomy:ch");

        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> channels)
            || channels == null || channels.Count == 0)
        {
            string html = await FetchHtmlAsync(BustyBusTo.SiteHost + "/channels/");
            channels = BustyBusTo.Channels(html ?? "");

            if (channels.Count > 0)
                hybridCache.Set(key, channels, cacheTime(720));
        }

        return channels ?? new List<(string name, string slug)>();
    }

    [HttpGet, Staticache(manually: true)]
    [Route("bustybus/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string href = VideoPath(uri);
        if (string.IsNullOrEmpty(href))
            return OnError("stream_links", refresh_proxy: true);

        // key MP4 co han (data-url-exp) -> cache ngan
        var cache = await InvokeCacheResult(ipkey($"bustybus:view:{href}"), 10, jsonContext.StreamItem, async e =>
        {
            string html = await FetchHtmlAsync(BustyBusTo.SiteHost + href);
            var qualitys = BustyBusTo.Qualities(html ?? "");

            if (qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(new StreamItem() { qualitys = qualitys });
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return Json(new { qualitys = cache.Value.qualitys, recomends = await RecomendsAsync(href) });
    }

    async Task<List<PlaylistItem>> RecomendsAsync(string href)
    {
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"bustybus:rel:{href}"), 180, async e =>
        {
            string html = await FetchHtmlAsync(BustyBusTo.SiteHost + href);
            var playlists = string.IsNullOrEmpty(html)
                ? new List<PlaylistItem>()
                : BustyBusTo.Playlist("bustybus/vidosik", html)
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
    [Route("bustybus/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string href = VideoPath(uri);
        if (string.IsNullOrEmpty(href))
            return Json(new { items = new object[0], groups = new object[0] });

        string cacheKey = ipkey($"bustybus:info:{href}");
        if (hybridCache.TryGetValue(cacheKey, out List<(string slug, string name)> hit)
            && hit != null && hit.Count > 0)
        {
            return InfoResult(hit, uri);
        }

        string html = await FetchHtmlAsync(BustyBusTo.SiteHost + href);
        var chips = BustyBusTo.Chips(html ?? "");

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
                url = $"{host}/bustybus?c={HttpUtility.UrlEncode("cat:" + x.slug)}"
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
                        url = $"{host}/bustybus?rel={HttpUtility.UrlEncode(uri)}"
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
            ipkey($"bustybus:rel:{href}"), 180, async e =>
        {
            string html = await FetchHtmlAsync(BustyBusTo.SiteHost + href);
            var playlists = string.IsNullOrEmpty(html)
                ? new List<PlaylistItem>()
                : BustyBusTo.Playlist("bustybus/vidosik", html)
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

    // uri = "/video?play=<id>" hoac URL tuyet doi
    static string VideoPath(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var u = new Uri(uri);
            uri = u.PathAndQuery;
        }

        var m = Regex.Match(uri, "^(/video\\?play=\\d+)");
        return m.Success ? m.Groups[1].Value : null;
    }
}
