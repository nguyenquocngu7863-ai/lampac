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

namespace SunPorno;

public class SunPornoController : BaseSisiController
{
    public SunPornoController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("sunporno")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1)
            pg = 1;

        sort = SunPornoTo.ClampSort(sort);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sunporno:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string html = await FetchHtmlAsync(SunPornoTo.ListUrl(init.host, search, c, sort, pg));

            var playlists = string.IsNullOrEmpty(html)
                ? null
                : SunPornoTo.Playlist("sunporno/vidosik", html, "class=\"list-videos\"");

            // tu khoa trung ten tag: /s/<q>/ 301 sang /tags/<q>/ -> thu thang tag
            if ((playlists == null || playlists.Count == 0) && !string.IsNullOrWhiteSpace(search))
            {
                string tagUrl = SunPornoTo.TagUrl(init.host, search);
                string thtml = await FetchHtmlAsync(tagUrl);
                if (!string.IsNullOrEmpty(thtml))
                    playlists = SunPornoTo.Playlist("sunporno/vidosik", thtml, "class=\"list-videos\"");
            }

            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || !string.IsNullOrWhiteSpace(search))
                    return e.Success((new List<PlaylistItem>(), 1));

                return e.Fail("playlists", refresh_proxy: true);
            }

            int pages = string.IsNullOrWhiteSpace(search) ? SunPornoTo.Pages(html, pg) : 1;
            return e.Success((playlists, pages));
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
                ("User-Agent", SunPornoTo.ChromeUA),
                ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
                ("Accept-Language", "en-US,en;q=0.9"),
                ("Referer", SunPornoTo.SiteHost + "/")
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
        var res = SunPornoTo.MenuHead(host, search, c, sort);
        res.AddRange(await MenuBaseAsync());
        return res;
    }

    async Task<List<MenuItem>> MenuBaseAsync()
    {
        var tags = await TagsAsync();
        return SunPornoTo.Menu(host, tags);
    }

    async Task<List<(string name, string slug)>> TagsAsync()
    {
        string key = ipkey("sunporno:taxonomy:tags");

        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> tags)
            || tags == null || tags.Count == 0)
        {
            string html = await FetchHtmlAsync(SunPornoTo.SiteHost + "/");
            tags = SunPornoTo.Tags(html ?? "");

            if (tags.Count > 0)
                hybridCache.Set(key, tags, cacheTime(720));
        }

        return tags ?? new List<(string name, string slug)>();
    }

    [HttpGet, Staticache(manually: true)]
    [Route("sunporno/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string href = VideoPath(uri);
        if (string.IsNullOrEmpty(href))
            return OnError("stream_links", refresh_proxy: true);

        // acctoken trong URL mp4 co han -> cache ngan
        var cache = await InvokeCacheResult(ipkey($"sunporno:view:{href}"), 10, jsonContext.StreamItem, async e =>
        {
            string html = await FetchHtmlAsync(SunPornoTo.SiteHost + href);
            var qualitys = SunPornoTo.Qualities(html ?? "");

            if (qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(new StreamItem() { qualitys = qualitys });
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        // OnResult (khong phai Json) de qualitys di qua HostStreamProxy: player Chrome
        // gui Referer 127.0.0.1 -> origin 403, phai de Lampac tai ho (khong Referer).
        cache.Value.recomends = await RecomendsAsync(href);
        return OnResult(cache.Value);
    }

    async Task<List<PlaylistItem>> RecomendsAsync(string href)
    {
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sunporno:rel:{href}"), 180, async e =>
        {
            string html = await FetchRelatedAsync(href);
            var playlists = string.IsNullOrEmpty(html)
                ? new List<PlaylistItem>()
                : SunPornoTo.Playlist("sunporno/vidosik", html)
                    .Where(x => x.bookmark != null && x.bookmark.href != href)
                    .ToList();

            return e.Success((playlists, 1));
        });

        return cache.IsSuccess
            ? (cache.Value.playlists ?? new List<PlaylistItem>())
            : new List<PlaylistItem>();
    }

    // /related_videos_html/<id>/ : fragment HTML cung khuon list
    async Task<string> FetchRelatedAsync(string href)
    {
        var m = Regex.Match(href, "^/v/(\\d+)/");
        if (!m.Success)
            return null;

        return await FetchHtmlAsync(SunPornoTo.SiteHost + "/related_videos_html/" + m.Groups[1].Value + "/");
    }

    #region info (long-press popup menu)
    [HttpGet]
    [Route("sunporno/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string href = VideoPath(uri);
        if (string.IsNullOrEmpty(href))
            return Json(new { items = new object[0], groups = new object[0] });

        string cacheKey = ipkey($"sunporno:info:{href}");
        if (hybridCache.TryGetValue(cacheKey, out List<(string slug, string name)> hit)
            && hit != null && hit.Count > 0)
        {
            return InfoResult(hit, uri);
        }

        string html = await FetchHtmlAsync(SunPornoTo.SiteHost + href);
        var chips = SunPornoTo.Chips(html ?? "");

        if (chips.Count > 0)
            hybridCache.Set(cacheKey, chips, cacheTime(360));

        return InfoResult(chips, uri);
    }

    ActionResult InfoResult(List<(string slug, string name)> chips, string uri)
    {
        var groups = new List<object>();

        var tags = (chips ?? new List<(string slug, string name)>())
            .Select(x => new
            {
                title = x.name,
                url = $"{host}/sunporno?c={HttpUtility.UrlEncode("tag:" + x.slug)}"
            }).ToList();

        if (tags.Count > 0)
            groups.Add(new { title = "Thể loại", items = tags });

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
                        url = $"{host}/sunporno?rel={HttpUtility.UrlEncode(uri)}"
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
            ipkey($"sunporno:rel:{href}"), 180, async e =>
        {
            string html = await FetchRelatedAsync(href);
            var playlists = string.IsNullOrEmpty(html)
                ? new List<PlaylistItem>()
                : SunPornoTo.Playlist("sunporno/vidosik", html)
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

    // uri = "/v/88281/slug/" hoac URL tuyet doi
    static string VideoPath(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var u = new Uri(uri);
            uri = u.PathAndQuery;
        }

        var m = Regex.Match(uri, "^(/v/\\d+/[^/?#]+/)");
        return m.Success ? m.Groups[1].Value : null;
    }
}
