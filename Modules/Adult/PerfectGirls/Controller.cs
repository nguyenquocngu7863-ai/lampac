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
using System.Net;
using System.Threading.Tasks;
using System.Web;

namespace PerfectGirls;

public class PerfectGirlsController : BaseSisiController
{
    public PerfectGirlsController() : base(ModInit.conf) { }

    [HttpGet, Staticache]
    [Route("perfectgirls")]
    async public Task<ActionResult> Index(string search, string sort, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>($"perfectgirls:v1:{search}:{sort}:{c}:{pg}", 10, async e =>
        {
            string ehost = await goHost(init.host);

            List<PlaylistItem> playlists = null;
            int total_pages = 0;

            await httpHydra.GetSpan(PerfectGirlsTo.Uri(ehost, search, sort, c, pg), span =>
            {
                playlists = PerfectGirlsTo.Playlist("perfectgirls/vidosik", span);
                total_pages = PerfectGirlsTo.Pages(span, pg);
            },
            addheaders: HeadersModel.Init(
                ("sec-fetch-dest", "document"),
                ("sec-fetch-mode", "navigate"),
                ("sec-fetch-site", "same-origin"),
                ("sec-fetch-user", "?1"),
                ("upgrade-insecure-requests", "1")
            ));

            if (playlists == null)
                return e.Fail("playlists", refresh_proxy: string.IsNullOrEmpty(search));

            return e.Success((playlists, total_pages > 0 ? total_pages : pg));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            string.IsNullOrEmpty(search) ? PerfectGirlsTo.Menu(host, sort, c) : null,
            total_pages: cache.Value.total_pages);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("perfectgirls/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string decodedUri = WebUtility.UrlDecode(uri);
        if (string.IsNullOrEmpty(decodedUri)) decodedUri = uri;
        if (string.IsNullOrEmpty(decodedUri)) return OnError("uri");
        if (decodedUri.StartsWith("/"))
            decodedUri = PerfectGirlsTo.HOST + decodedUri;

    rhubFallback:
        var cache = await InvokeCacheResult(ipkey($"perfectgirls:v1:view:{decodedUri}"), 20, jsonContext.StreamItem, async e =>
        {
            string ehost = await goHost(init.host);

            var headers = HeadersModel.Init(
                ("referer", $"{ehost}/"),
                ("sec-fetch-dest", "document"),
                ("sec-fetch-mode", "navigate"),
                ("sec-fetch-site", "same-origin")
            );

            string detailHtml = null;
            await httpHydra.GetSpan(init.cors(decodedUri, headers, requestInfo), span =>
            {
                detailHtml = span.ToString();
            }, addheaders: headers);

            var stream_links = PerfectGirlsTo.StreamLinks(detailHtml);

            if (stream_links?.qualitys == null || stream_links.qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            stream_links.recomends = PerfectGirlsTo.PlaylistRelated("perfectgirls/vidosik", detailHtml, decodedUri);

            return e.Success(stream_links);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        return OnResult(cache);
    }

    #region popup (giữ thẻ -> menu /genres?uri= + "Liên quan")
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime at, List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel)> _infoCache = new();
    static readonly TimeSpan InfoTtl = TimeSpan.FromHours(6);

    [HttpGet]
    [Route("perfectgirls/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri : PerfectGirlsTo.HOST + uri.Trim('/');

        if (!IsSiteUrl(pageUrl))
            return Json(new { items = new object[0], groups = new object[0] });

        if (_infoCache.TryGetValue(pageUrl, out var hit)
            && DateTime.UtcNow - hit.at < InfoTtl && hit.chips != null)
        {
            return InfoResult(hit.chips, hit.rel, uri);
        }

        string html = null;
        await httpHydra.GetSpan(pageUrl, span =>
        {
            html = span.ToString();
        }, addheaders: HeadersModel.Init(
            ("sec-fetch-dest", "document"),
            ("sec-fetch-mode", "navigate"),
            ("sec-fetch-site", "same-origin"),
            ("sec-fetch-user", "?1"),
            ("upgrade-insecure-requests", "1")
        ));

        if (string.IsNullOrEmpty(html))
            return Json(new { items = new object[0], groups = new object[0] });

        var chips = PerfectGirlsTo.Chips(html);
        var rel = PerfectGirlsTo.PlaylistRelated("perfectgirls/vidosik", html, pageUrl);

        if (chips.Count > 0 || rel.Count > 0)
            _infoCache[pageUrl] = (DateTime.UtcNow, chips, rel);

        return InfoResult(chips, rel, uri);
    }

    ActionResult InfoResult(List<(string kind, string slug, string name)> chips,
        List<PlaylistItem> rel, string uri)
    {
        var groups = new List<object>();

        foreach (var (kind, title) in new[] { ("cat", "Thẻ"), ("ch", "Kênh"), ("ps", "Diễn viên") })
        {
            var items = chips?.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/perfectgirls?c={kind}/{HttpUtility.UrlEncode(x.slug)}"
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
                        url = $"{host}/perfectgirls?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        string pageUrl = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? rel : PerfectGirlsTo.HOST + rel.Trim('/');

        if (!IsSiteUrl(pageUrl))
            return OnError("stream_links");

        string html = null;
        await httpHydra.GetSpan(pageUrl, span =>
        {
            html = span.ToString();
        }, addheaders: HeadersModel.Init(
            ("sec-fetch-dest", "document"),
            ("sec-fetch-mode", "navigate"),
            ("sec-fetch-site", "same-origin"),
            ("sec-fetch-user", "?1"),
            ("upgrade-insecure-requests", "1")
        ));

        if (string.IsNullOrEmpty(html))
            return OnError("playlists");

        var playlists = PerfectGirlsTo.PlaylistRelated("perfectgirls/vidosik", html, pageUrl);
        if (playlists == null || playlists.Count == 0)
            return EmptyResult1();

        return PlaylistResult(playlists, false, null, total_pages: 1);
    }

    ActionResult EmptyResult1()
    {
        Response.Headers.CacheControl = "no-cache";
        return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
            "application/json; charset=utf-8");
    }

    static bool IsSiteUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u))
            return false;

        string h = u.Host.ToLowerInvariant();
        return h == "perfectgirls.xxx" || h.EndsWith(".perfectgirls.xxx");
    }
    #endregion

    public static ValueTask<string> goHost(string host, WebProxy proxy = null)
    {
        return ValueTask.FromResult(host);
    }
}
