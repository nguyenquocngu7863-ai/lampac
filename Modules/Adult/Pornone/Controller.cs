using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Models.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web;

namespace Pornone;

public class PornoneController : BaseSisiController
{
    public PornoneController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("pornone")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1) pg = 1;

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"pornone:v9:{search}:{c}:{pg}"), 10, async e =>
        {
            string target = PornoneTo.Uri(init.host, search, c, pg);
            string html = await FetchHtmlAsync(target);
            var list = PornoneTo.Playlist("pornone/vidosik", html ?? "");
            if (list == null || list.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(search) || pg > 1)
                    return e.Success((new List<PlaylistItem>(), 0));
                return e.Fail("playlists", refresh_proxy: true);
            }
            return e.Success((list, PornoneTo.Pages(html, pg)));
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await MenuAsync(search, c), total_pages: cache.Value.total_pages);
    }

    // Đo 2026-12-09: pornone.com trả body rỗng ~75% request (TLS/edge flaky) — phải retry.
    async Task<string> FetchHtmlAsync(string url)
    {
        for (int i = 0; i < 4; i++)
        {
            try
            {
                string html = null;
                await httpHydra.GetSpan(url, span => html = span.ToString(), addheaders: HeadersModel.Init(
                    ("User-Agent", PornoneTo.ChromeUA),
                    ("Referer", PornoneTo.SiteHost + "/"),
                    ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
                    ("Accept-Language", "en-US,en;q=0.9")
                ));
                if (!string.IsNullOrWhiteSpace(html) && html.Length > 2000)
                    return html;
            }
            catch { }
        }
        return null;
    }

    static readonly System.Threading.SemaphoreSlim menuLock = new(1, 1);

    async Task<List<MenuItem>> MenuAsync(string search, string c)
    {
        string root = host.TrimEnd('/') + "/pornone";
        var menu = new List<MenuItem>
        {
            new() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return menu;

        // Site không có sort thật (/{sort}/week/ đo 35/35 trùng thứ tự) => không có dòng 2.
        menu.Add(new MenuItem
        {
            title = "Danh sách",
            playlist_url = "submenu",
            submenu = new List<MenuItem>
            {
                new("Mới nhất", root)
            }
        });

        string menuKey = ipkey("pornone:v1:cat-menu");
        if (!hybridCache.TryGetValue(menuKey, out List<(string slug, string name)> cats))
            cats = null;

        if (cats == null || cats.Count == 0)
        {
            if (!await menuLock.WaitAsync(8000))
                return menu;
            try
            {
                if (!hybridCache.TryGetValue(menuKey, out cats) || cats == null || cats.Count == 0)
                {
                    string catHtml = await FetchHtmlAsync(PornoneTo.SiteHost + "/categories/");
                    cats = PornoneTo.Categories(catHtml ?? "");
                    if (cats.Count > 0)
                        hybridCache.Set(menuKey, cats, cacheTime(720));
                }
            }
            catch { cats = null; }
            finally { menuLock.Release(); }
        }

        if (cats != null && cats.Count > 0)
            menu.AddRange(PornoneTo.CategoryMenu(host, cats));
        return menu;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("pornone/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1)) return badInitMsg;

        string page = DetailUrl(uri);
        if (page == null) return OnError("stream_links", refresh_proxy: true);

        string key = ipkey("pornone:v1:streams:" + page);
        var links = await InvokeCacheResult(key, 20, jsonContext.StreamItem, async e =>
        {
            string html = await FetchHtmlAsync(page);
            var sources = PornoneTo.Streams(html ?? "");
            if (sources.Count == 0) return e.Fail("stream_links", refresh_proxy: true);

            var qualitys = new Dictionary<string, string>();
            foreach (var (url, label) in sources)
                qualitys[label] = $"{host}/pornone/video.mp4?uri={HttpUtility.UrlEncode(page)}&q={HttpUtility.UrlEncode(label)}";

            return e.Success(new StreamItem { qualitys = qualitys });
        });

        if (!links.IsSuccess)
            return OnError(links.ErrorMsg);

        return Json(new { qualitys = links.Value.qualitys, recomends = await RecomendsAsync(page) });
    }

    async Task<List<PlaylistItem>> RecomendsAsync(string page)
    {
        string key = ipkey("pornone:rel:" + page);
        if (hybridCache.TryGetValue(key, out List<PlaylistItem> hit) && hit != null)
            return hit;

        string html = await FetchHtmlAsync(page);
        var list = PornoneTo.Playlist("pornone/vidosik", html ?? "")
            .Where(x => !x.video.Contains(HttpUtility.UrlEncode(page), StringComparison.OrdinalIgnoreCase))
            .Take(20).ToList();
        if (list.Count > 0)
            hybridCache.Set(key, list, cacheTime(30));
        return list;
    }

    [HttpGet]
    [Route("pornone/video.mp4")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true)) return badInitMsg;
        if (string.IsNullOrWhiteSpace(q)) return OnError("stream_links", refresh_proxy: true);

        string page = DetailUrl(uri);
        if (page == null) return OnError("stream_links", refresh_proxy: true);

        string html = await FetchHtmlAsync(page);
        var sources = PornoneTo.Streams(html ?? "");
        string link = sources.FirstOrDefault(x => string.Equals(x.label, q, StringComparison.OrdinalIgnoreCase)).url
            ?? sources.FirstOrDefault().url;
        if (string.IsNullOrEmpty(link)) return OnError("stream_links", refresh_proxy: true);

        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", PornoneTo.ChromeUA),
            ("Referer", PornoneTo.SiteHost + "/"),
            ("Origin", PornoneTo.SiteHost)
        ));

        return Redirect(HostStreamProxy(link, headers));
    }

    string DetailUrl(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return null;
        string url = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : PornoneTo.SiteHost + "/" + uri.TrimStart('/');
        // Bỏ fragment `#r163` (card category hay dính) — nếu giữ, client decode `%23`
        // thành `#` và cắt mất `&q=` của video.mp4 => 503 stream_links.
        int hash = url.IndexOf('#');
        if (hash >= 0) url = url.Substring(0, hash);
        if (!System.Uri.TryCreate(url, UriKind.Absolute, out var parsed))
            return null;
        if (!parsed.Host.Equals("pornone.com", StringComparison.OrdinalIgnoreCase)
            && !parsed.Host.Equals("www.pornone.com", StringComparison.OrdinalIgnoreCase))
            return null;
        var segs = parsed.AbsolutePath.Trim('/').Split('/');
        if (segs.Length < 3 || !long.TryParse(segs[^1], out _))
            return null;
        return url;
    }

    [HttpGet]
    [Route("pornone/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = DetailUrl(uri);
        if (page == null) return EmptyGenres();

        string cacheKey = ipkey("pornone:v1:info:" + page);
        if (hybridCache.TryGetValue(cacheKey, out List<(string kind, string slug, string name)> hit))
            return InfoResult(hit, page);

        string html = await FetchHtmlAsync(page);
        var chips = PornoneTo.Chips(html ?? "");
        // Chỉ cache khi parse được chip: body rỗng ~75% request (edge flaky) => nếu cache
        // rỗng thì popup hỏng suốt 6 phút. Rỗng thì trả luôn, lần sau fetch lại.
        if (chips.Count > 0)
            hybridCache.Set(cacheKey, chips, cacheTime(360));
        return InfoResult(chips, page);
    }

    static ActionResult EmptyGenres() => new JsonResult(new { items = new object[0], groups = new object[0] });

    ActionResult InfoResult(List<(string kind, string slug, string name)> chips, string page)
    {
        var groups = new List<object>();
        foreach (string kind in new[] { "model", "tag" })
        {
            var items = chips.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = host + "/pornone?c=" + HttpUtility.UrlEncode(x.slug)
            }).ToList();
            if (items.Count == 0) continue;
            groups.Add(new { title = kind == "model" ? "Diễn viên" : "Thể loại", items });
        }
        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Video liên quan",
                    plain = true,
                    url = host + "/pornone?rel=" + HttpUtility.UrlEncode(page)
                }
            }
        });
        return new JsonResult(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1) return EmptyRelated();
        string page = DetailUrl(rel);
        if (page == null) return EmptyRelated();
        string html = await FetchHtmlAsync(page);
        var list = PornoneTo.Playlist("pornone/vidosik", html ?? "").Take(20).ToList();
        if (list.Count == 0) return EmptyRelated();
        return PlaylistResult(list, false, new List<MenuItem>
        {
            new() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host.TrimEnd('/') + "/pornone" }
        }, total_pages: 1);
    }

    static ActionResult EmptyRelated()
        => new JsonResult(new { total_pages = 1, list = new List<PlaylistItem>() });
}
