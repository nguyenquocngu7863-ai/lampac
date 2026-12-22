using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.Services.HTTP;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Web;

namespace Sosushka;

public class SosushkaController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static List<MenuItem> MenuBase = null;

    public SosushkaController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    static IReadOnlyList<HeadersModel> Headers() => HeadersModel.Init(
        ("User-Agent", SosushkaTo.ChromeUA),
        ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        ("Accept-Language", "ru-RU,ru;q=0.9,en;q=0.8")
    );

    async Task<string> Fetch(string url, Func<string, bool> ok = null)
    {
        string res = null;
        try
        {
            await httpHydra.GetSpan(url, span =>
            {
                string t = span.ToString();
                if (ok == null || ok(t))
                    res = t;
            }, addheaders: Headers());
        }
        catch { }
        return res;
    }

    [HttpGet, Staticache]
    [Route("sosushka")]
    async public Task<ActionResult> Index(string search, string c, string sort = null, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
        {
            if (pg > 1)
                return EmptyRel();
            return await RelatedList(rel);
        }

        if (pg < 1) pg = 1;
        string kind = null;
        string rawC = (c ?? "").Trim();
        string cval = null;
        if (rawC.StartsWith("model:", StringComparison.OrdinalIgnoreCase))
        {
            kind = "model";
            cval = SosushkaTo.ClampC(rawC);
        }
        else if (rawC.StartsWith("tag:", StringComparison.OrdinalIgnoreCase))
        {
            kind = "tag";
            cval = SosushkaTo.ClampC(rawC);
        }
        else
        {
            cval = SosushkaTo.ClampC(rawC);
        }
        c = cval;
        sort = SosushkaTo.ClampSort(sort);
        bool isSearch = !string.IsNullOrWhiteSpace(search);
        if (isSearch) sort = "";

        var menuTask = MenuAsync(search, c, sort);
        string url;
        if (isSearch)
            url = SosushkaTo.Uri(init.host, search, null, "new", 1);
        else if (kind == "model")
            url = init.host.TrimEnd('/') + "/model/" + c + "/";
        else if (kind == "tag")
            url = init.host.TrimEnd('/') + "/tags/" + c + "/";
        else
            url = SosushkaTo.Uri(init.host, null, c, sort, pg);
        // kind (model/tag) khong phan trang truc tiep -> chi trang 1
        if (kind != null && pg > 1)
            url = null;

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sosushka:{search}:{kind}:{c}:{sort}:{pg}"), 10, async e =>
        {
            if (url == null)
                return e.Success((new List<PlaylistItem>(), pg));
            string html = await Fetch(url, t => t.Contains("class=\"thumb\""));
            var playlists = SosushkaTo.Playlist("sosushka/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
            {
                if (pg > 1 || isSearch || !string.IsNullOrEmpty(c))
                    return e.Success((new List<PlaylistItem>(), pg));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int tp = (isSearch || kind != null) ? pg : SosushkaTo.Pages((html ?? "").AsSpan(), pg);
            return e.Success((playlists, tp));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return Json(new { count = 0, total_pages = pg, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("sosushka/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync(null, null, null));
    }

    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var res = SosushkaTo.MenuHead(host, search, c, sort);
        if (string.IsNullOrWhiteSpace(search))
            res.AddRange(await MenuBaseAsync());
        return res;
    }

    Task<List<MenuItem>> MenuBaseAsync()
    {
        if (MenuBase != null)
            return Task.FromResult(MenuBase);
        var categories = new List<(string name, string slug)>(SosushkaTo.CatsFallback);
        MenuBase = SosushkaTo.Menu(host, categories);
        return Task.FromResult(MenuBase);
    }

    static readonly HttpClient redirectClient = new(new System.Net.Http.SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true }
    });

    async Task<string> ResolveRedirect(string url)
    {
        for (int hop = 0; hop < 3; hop++)
        {
            try
            {
                using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", SosushkaTo.ChromeUA);
                req.Headers.TryAddWithoutValidation("Range", "bytes=0-0");
                using var resp = await redirectClient.SendAsync(req, System.Net.Http.HttpCompletionOption.ResponseHeadersRead);
                int code = (int)resp.StatusCode;
                if (code != 301 && code != 302 && code != 303 && code != 307 && code != 308)
                    return url;
                var loc = resp.Headers.Location;
                if (loc == null)
                    return null;
                url = loc.IsAbsoluteUri ? loc.ToString() : new System.Uri(new System.Uri(url), loc).ToString();
            }
            catch { return null; }
        }
        return url;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("sosushka/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string page = SosushkaTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"sosushka:view2:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(SosushkaTo.SiteHost + page, t => t.Contains("frame-player") || t.Contains("embed/"));
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            string embed = SosushkaTo.EmbedUrl(detail);
            string embedHtml = embed == null ? null : await Fetch(embed, t => t.Contains("<source"));
            var qualitys = SosushkaTo.StreamLinks(embedHtml ?? "");
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            // video_*_hd 302 -> ftix.cdngu.top/...mp4; /proxy/ trung gian cung 302 -> /proxy/<hash>.mp4
            // => trinh phat trong WebView/Chrome bao Format error. Resolve 302 lay URL CDN cuoi truoc.
            foreach (var q in qualitys.Keys.ToList())
            {
                string direct = await ResolveRedirect(qualitys[q]);
                if (!string.IsNullOrEmpty(direct))
                    qualitys[q] = direct;
            }

            var stream = new StreamItem()
            {
                qualitys = qualitys,
                recomends = SosushkaTo.PlaylistRelated("sosushka/vidosik", detail.AsSpan())
            };
            return e.Success(stream);
        });

        if (related)
            return PlaylistResult(cache.Value?.recomends, cache.ISingleCache, null, total_pages: 1);

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    [HttpGet]
    [Route("sosushka/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = SosushkaTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<SosushkaTo.PopupResult>($"sosushka:info:{page}", 360, async e =>
        {
            string detailHtml = await Fetch(SosushkaTo.SiteHost + page, t => t.Contains("full-links") || t.Contains("video-related"));
            if (string.IsNullOrEmpty(detailHtml))
                return e.Fail("popup", refresh_proxy: true);

            var popup = SosushkaTo.Popup(host, page, detailHtml);
            if (popup == null || popup.groups == null || popup.groups.Count == 0)
                return e.Fail("popup", refresh_proxy: true);

            return e.Success(popup);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (cache.IsSuccess && cache.Value != null)
            return Json(cache.Value);
        return Json(new { items = new object[0], groups = new object[0] });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        string page = SosushkaTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"sosushka:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(SosushkaTo.SiteHost + page, t => t.Contains("video-related"));
            var playlists = SosushkaTo.PlaylistRelated("sosushka/vidosik", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (!cache.IsSuccess)
            return EmptyRel();
        return PlaylistResult(cache, await MenuAsync(null, null, null), total_pages: 1);
    }

    ActionResult EmptyRel()
        => Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
}
