using Microsoft.AspNetCore.Mvc;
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

namespace JavhdVn;

public class JavhdVnController : BaseSisiController
{
    public JavhdVnController() : base(ModInit.conf) { }

    static List<HeadersModel> SiteHeaders(string referer = null) =>
        HeadersModel.Init(
            ("User-Agent", JavhdVnTo.ChromeUA),
            ("Referer", referer ?? JavhdVnTo.SiteHost + "/")
        );

    [HttpGet, Staticache(manually: true)]
    [Route("javhdvn")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1) pg = 1;

        var cache = await InvokeCacheResult(
            ipkey($"javhdvn:{search}:{c}:{pg}"), 10,
            jsonContext.ListPlaylistItem, async e =>
            {
                string html = null;
                await httpHydra.GetSpan(JavhdVnTo.Uri(init.host, search, c, pg), span =>
                {
                    html = span.ToString();
                }, addheaders: SiteHeaders());

                var playlists = JavhdVnTo.Playlist("javhdvn/vidosik", html);

                if (playlists == null || playlists.Count == 0)
                    return e.Fail("playlists", refresh_proxy: string.IsNullOrEmpty(search));

                return e.Success(playlists);
            });

        return PlaylistResult(cache, await MenuAsync());
    }

    async Task<List<MenuItem>> MenuAsync()
    {
        string key = ipkey("javhdvn:tags");
        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> tags)
            || tags == null || tags.Count == 0)
        {
            string html = null;
            await httpHydra.GetSpan(JavhdVnTo.SiteHost + "/", span =>
            {
                html = span.ToString();
            }, addheaders: SiteHeaders());

            tags = JavhdVnTo.Tags(html);
            if (tags.Count > 0)
                hybridCache.Set(key, tags, cacheTime(360));
        }

        var res = new List<MenuItem>()
        {
            new MenuItem()
            {
                title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/javhdvn"
            }
        };

        res.AddRange(JavhdVnTo.Menu(host, tags));
        return res;
    }

    async Task<string> DetailHtmlAsync(string uri)
    {
        string memKey = ipkey($"javhdvn:detail:{uri}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;

        string pageUrl = uri;
        if (pageUrl.StartsWith("/"))
            pageUrl = JavhdVnTo.SiteHost + pageUrl;

        string html = null;
        await httpHydra.GetSpan(pageUrl, span =>
        {
            html = span.ToString();
        }, addheaders: SiteHeaders());

        if (!string.IsNullOrEmpty(html))
            hybridCache.Set(memKey, html, cacheTime(360));

        return html;
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
                "application/json; charset=utf-8");

        if (!Uri.TryCreate(rel.StartsWith("/") ? JavhdVnTo.SiteHost + rel : rel,
            UriKind.Absolute, out var u)
            || !u.Host.EndsWith("javhdz.sh", StringComparison.OrdinalIgnoreCase))
            return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
                "application/json; charset=utf-8");

        string html = await DetailHtmlAsync(u.ToString());
        var playlists = JavhdVnTo.Related("javhdvn/vidosik", html);

        if (playlists == null || playlists.Count == 0)
            return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
                "application/json; charset=utf-8");

        return PlaylistResult(playlists, false, null, total_pages: 1);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javhdvn/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        if (string.IsNullOrWhiteSpace(uri)
            || !Uri.TryCreate(uri.StartsWith("/") ? JavhdVnTo.SiteHost + uri : uri, UriKind.Absolute, out var u)
            || !u.Host.EndsWith("javhdz.sh", StringComparison.OrdinalIgnoreCase))
            return Json(new { items = new object[0], groups = new object[0] });

        string html = await DetailHtmlAsync(u.ToString());
        if (string.IsNullOrEmpty(html))
            return Json(new { items = new object[0], groups = new object[0] });

        var chips = JavhdVnTo.Chips(html);
        var groups = new List<object>();

        var cats = chips.Where(x => x.kind == "cat")
            .Select(x => new { title = x.name, url = host + "/javhdvn?c=" + HttpUtility.UrlEncode(x.slug.Trim('/')) })
            .ToList();
        if (cats.Count > 0)
            groups.Add(new { title = "Thể loại", items = cats });

        var tags = chips.Where(x => x.kind == "tag")
            .Select(x => new { title = x.name, url = host + "/javhdvn?c=search/" + HttpUtility.UrlEncode(x.slug) })
            .ToList();
        if (tags.Count > 0)
            groups.Add(new { title = "Thẻ", items = tags });

        groups.Add(new
        {
            title = "Liên quan",
            items = new[] { new { title = "Video liên quan", plain = true, url = host + "/javhdvn?rel=" + HttpUtility.UrlEncode(u.ToString()) } }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<Dictionary<string, string>> ResolveAsync(string uri)
    {
        string memKey = ipkey($"javhdvn:stream:{uri}");
        if (hybridCache.TryGetValue(memKey, out Dictionary<string, string> cached))
            return cached;

        string pageUrl = uri;
        if (pageUrl.StartsWith("/"))
            pageUrl = JavhdVnTo.SiteHost + pageUrl;

        string detail = null;
        await httpHydra.GetSpan(pageUrl, span =>
        {
            detail = span.ToString();
        }, addheaders: SiteHeaders());

        string master = JavhdVnTo.MasterUrl(detail);
        if (string.IsNullOrEmpty(master))
            return null;

        string masterText = null;
        await httpHydra.GetSpan(master, span =>
        {
            masterText = span.ToString();
        }, addheaders: SiteHeaders());

        var links = new Dictionary<string, string>();
        foreach (var (q, url) in JavhdVnTo.Variants(master, masterText))
            links[q] = url;

        // Master hong/khong co variant -> van phat bang master.
        if (links.Count == 0)
            links["Auto"] = master;

        hybridCache.Set(memKey, links, cacheTime(20));
        return links;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javhdvn/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || links.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        return Json(new
        {
            qualitys = links.ToDictionary(k => k.Key, v =>
                $"{host}/javhdvn/video.m3u8?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(v.Key)}"),
            recomends = new List<PlaylistItem>()
        });
    }

    [HttpGet]
    [Route("javhdvn/video")]
    [Route("javhdvn/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var links = await ResolveAsync(uri);
        if (links == null || links.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        string link = null;
        if (!string.IsNullOrEmpty(q))
            links.TryGetValue(q, out link);
        if (string.IsNullOrEmpty(link))
            link = links.FirstOrDefault().Value;
        if (string.IsNullOrEmpty(link))
            return OnError("stream_links", refresh_proxy: true);

        return Redirect(HostStreamProxy(link, httpHeaders(init, SiteHeaders())));
    }
}
