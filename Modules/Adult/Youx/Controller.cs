using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using Shared.Services.Hybrid;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web;

namespace Youx;

public class YouxController : BaseSisiController
{
    public YouxController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            init.kit = false;
            init.rhub = false;
            init.streamproxy = false;
            init.qualitys_proxy = false;
            init.url_reserve = false;
        };
    }

    [HttpGet, Staticache(11)]
    [Route("youx")]
    async public Task<ActionResult> Index(string search, string sort, int pg = 1, string t = null, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        pg += 1;

        sort = YouxTo.ClampSort(sort, search, t);

        SemaphorManager semaphore = null;
        string semaphoreKey = $"youx:{search}:{sort}:{t}:{pg}";

        List<PlaylistItem> playlists = null;
        HybridCacheEntry<List<PlaylistItem>> entryCache;

        try
        {
        reset:
            if (rch?.enable != true)
            {
                semaphore ??= new SemaphorManager(semaphoreKey, TimeSpan.FromSeconds(30));
                bool _acquired = await semaphore.WaitAsync();
                if (!_acquired)
                    return OnError();
            }

            entryCache = await hybridCache.EntryAsync(semaphoreKey, jsonContext.ListPlaylistItem);

            if (!entryCache.success)
            {
                string url = YouxTo.Uri(init.host, search, sort, pg, t);

                string listHtml = await FetchTextAsync(url);
                if (!string.IsNullOrEmpty(listHtml))
                    playlists = YouxTo.Playlist("youx/vidosik", listHtml);

                if (playlists == null || playlists.Count == 0)
                    return OnError("playlists", refresh_proxy: string.IsNullOrEmpty(search));

                hybridCache.Set(semaphoreKey, playlists, cacheTime(10));
                proxyManager?.Success();
            }
        }
        finally
        {
            semaphore?.Release();
        }

        if (playlists == null)
            playlists = entryCache.value;

        return PlaylistResult(
            playlists,
            entryCache.singleCache,
            YouxTo.Menu(host, search, sort, t)
        );
    }

    [HttpGet, Staticache(manually: true)]
    [Route("youx/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || !IsYouxUri(uri))
            return EmptyGenres();

        if (_chips.TryGetValue(uri, out var hit)
            && DateTime.UtcNow - hit.at < TimeSpan.FromMinutes(360)
            && hit.chips.Count > 0)
        {
            return GenresResult(hit.chips, uri);
        }

        List<(string kind, string slug, string name)> chips = null;

        try
        {
            string chipHtml = await FetchTextAsync(PageUrl(uri));
            if (!string.IsNullOrEmpty(chipHtml))
                chips = YouxTo.Chips(chipHtml);
        }
        catch
        {
            return EmptyGenres();
        }

        if (chips == null || chips.Count == 0)
            return EmptyGenres();

        _chips[uri] = (DateTime.UtcNow, chips);

        return GenresResult(chips, uri);
    }

    #region popup
    static readonly System.Collections.Concurrent.ConcurrentDictionary<
        string, (DateTime at, List<(string kind, string slug, string name)> chips)> _chips = new();

    static ActionResult EmptyGenres()
        => new JsonResult(new { items = new object[0], groups = new object[0] });

    string PageUrl(string uri)
        => uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : $"{init.host.TrimEnd('/')}/{uri.Trim('/')}/";

    bool IsYouxUri(string uri)
    {
        if (!uri.Contains("://", StringComparison.Ordinal))
            return !uri.StartsWith("//", StringComparison.Ordinal);

        return System.Uri.TryCreate(uri, UriKind.Absolute, out var u)
            && u.Host.EndsWith("youx.xxx", StringComparison.OrdinalIgnoreCase);
    }

    ActionResult GenresResult(List<(string kind, string slug, string name)> chips, string uri)
    {
        var groups = new List<object>(3);

        var items = chips.Select(x => new
        {
            title = x.name,
            url = $"{host}/youx?t={HttpUtility.UrlEncode(x.slug)}"
        }).ToList();

        if (items.Count > 0)
            groups.Add(new { title = "Thẻ", items });

        if (!string.IsNullOrWhiteSpace(uri))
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
                        url = $"{host}/youx?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return new JsonResult(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Json(new { count = 0, total_pages = 1, list = new List<PlaylistItem>() });

        if (!IsYouxUri(rel))
            return Json(new { count = 0, total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult(ipkey($"youx:rel:{rel}"), 180, jsonContext.ListPlaylistItem, async e =>
        {
            var playlists = await YouxTo.Related(httpHydra, "youx/vidosik", init.host, rel,
                u => FetchTextAsync(u));

            return e.Success(playlists ?? new List<PlaylistItem>());
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        if (cache.Value == null || cache.Value.Count == 0)
            return Json(new { count = 0, total_pages = 1, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value, cache.ISingleCache,
            YouxTo.Menu(host, null, null, allowSort: false), total_pages: 1);
    }
    #endregion

    [HttpGet, Staticache(manually: true)]
    [Route("youx/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var cache = await InvokeCacheResult(ipkey($"youx:view:{uri}"), 20, jsonContext.StreamItem, async e =>
        {
            var stream_links = await YouxTo.StreamLinks(httpHydra, "youx/vidosik", init.host, uri,
                async u => await FetchTextAsync(u));

            if (stream_links?.qualitys == null || stream_links.qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(stream_links);
        });

        if (related)
        {
            var recs = cache.Value?.recomends;

            if (recs == null || recs.Count == 0)
                return Json(new { count = 0, total_pages = 1, list = new List<PlaylistItem>() });

            return PlaylistResult(recs, cache.ISingleCache, null, total_pages: 1);
        }

        return OnResult(cache);
    }

    // ================= HTTP =================
    async Task<string> FetchTextAsync(string url)
    {
        if (string.IsNullOrEmpty(url))
            return null;

        string html = null;
        try
        {
            await httpHydra.GetSpan(url, span => { html = span.ToString(); },
                addheaders: httpHeaders(init));
        }
        catch { }

        return html;
    }
}
