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
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace HochuTV;

public class HochuTVController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public HochuTVController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

    async Task<string> Fetch(string url, IReadOnlyList<HeadersModel> headers, Func<string, bool> ok = null)
    {
        string res = null;
        try
        {
            await httpHydra.GetSpan(url, span =>
            {
                string t = span.ToString();
                if (ok == null || ok(t))
                    res = t;
            }, addheaders: headers);
        }
        catch { }
        return res;
    }

    [HttpGet, Staticache]
    [Route("hochutv")]
    async public Task<ActionResult> Index(string uri, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel);

        // uri = /<slug>.html -> trang kenh (khong co list phan trang o site nay)
        string page = HochuTVTo.DetailUrl(uri);
        if (page == null)
            return await ChannelsPage();

        return await ChannelPage(page);
    }

    async Task<ActionResult> ChannelsPage()
    {
        var menuTask = MenuAsync();

    rhubFallback:
        var cache = await InvokeCacheResult<List<PlaylistItem>>(
            ipkey("hochutv:home"), 30, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(HochuTVTo.SiteHost + "/", HochuTVTo.SiteHeaders(), t => t.Contains("titchan"));
            var playlists = HochuTVTo.Playlist("hochutv", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);
            return e.Success(playlists);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (!cache.IsSuccess || cache.Value == null || cache.Value.Count == 0)
            return Json(new { count = 0, total_pages = 1, menu = await menuTask, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value, cache.ISingleCache, await menuTask, total_pages: 1);
    }

    async Task<ActionResult> ChannelPage(string page)
    {
        var menuTask = MenuAsync();

    rhubFallback:
        var cache = await InvokeCacheResult($"hochutv:ch:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(HochuTVTo.SiteHost + page, HochuTVTo.SiteHeaders(), t => t.Contains("/iframes/") || t.Contains("hochpleer"));
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            string iframe = HochuTVTo.IframeUrl(detail);
            if (iframe == null)
                return e.Fail("stream_links", refresh_proxy: true);

            string iframeHtml = await Fetch(HochuTVTo.SiteHost + iframe, HochuTVTo.SiteHeaders(), t => t.Contains("playerjs.php"));
            string player = HochuTVTo.PlayerUrl(iframeHtml ?? "");
            if (player == null)
                return e.Fail("stream_links", refresh_proxy: true);

            string playerHtml = await Fetch(HochuTVTo.SiteHost + player, HochuTVTo.ScriptHeaders(), t => t.Contains("generatedFile"));
            var qualitys = HochuTVTo.StreamLinks(playerHtml ?? "");
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            // wmsAuthSign co timestamp -> tra URL qua route video cua module de resolve tuoi.
            foreach (string q in new List<string>(qualitys.Keys))
            {
                if (!string.IsNullOrEmpty(qualitys[q]))
                    qualitys[q] = $"{host}/hochutv/video.m3u8?uri={HttpUtility.UrlEncode(page)}&q={HttpUtility.UrlEncode(q)}";
            }

            return e.Success(new StreamItem()
            {
                qualitys = qualitys
            });
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        // vidosik dung: tra StreamItem
        return OnResult(cache);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("hochutv/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        string page = HochuTVTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"hochutv:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            string detail = await Fetch(HochuTVTo.SiteHost + page, HochuTVTo.SiteHeaders(), t => t.Contains("/iframes/") || t.Contains("hochpleer"));
            if (string.IsNullOrEmpty(detail))
                return e.Fail("stream_links", refresh_proxy: true);

            string iframe = HochuTVTo.IframeUrl(detail);
            if (iframe == null)
                return e.Fail("stream_links", refresh_proxy: true);

            string iframeHtml = await Fetch(HochuTVTo.SiteHost + iframe, HochuTVTo.SiteHeaders(), t => t.Contains("playerjs.php"));
            string player = HochuTVTo.PlayerUrl(iframeHtml ?? "");
            if (player == null)
                return e.Fail("stream_links", refresh_proxy: true);

            string playerHtml = await Fetch(HochuTVTo.SiteHost + player, HochuTVTo.ScriptHeaders(), t => t.Contains("generatedFile"));
            var qualitys = HochuTVTo.StreamLinks(playerHtml ?? "");
            if (qualitys == null || qualitys.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            foreach (string q in new List<string>(qualitys.Keys))
            {
                if (!string.IsNullOrEmpty(qualitys[q]))
                    qualitys[q] = $"{host}/hochutv/video.m3u8?uri={HttpUtility.UrlEncode(page)}&q={HttpUtility.UrlEncode(q)}";
            }

            return e.Success(new StreamItem()
            {
                qualitys = qualitys
            });
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    // Resolve wmsAuthSign tuoi ngay truoc khi Redirect (token co timestamp) roi proxy HLS.
    [HttpGet]
    [Route("hochutv/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        string page = HochuTVTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links");
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string detail = await Fetch(HochuTVTo.SiteHost + page, HochuTVTo.SiteHeaders(), t => t.Contains("/iframes/"));
        string iframe = HochuTVTo.IframeUrl(detail ?? "");
        if (iframe == null)
            return OnError("stream_links");

        string iframeHtml = await Fetch(HochuTVTo.SiteHost + iframe, HochuTVTo.SiteHeaders(), t => t.Contains("playerjs.php"));
        string player = HochuTVTo.PlayerUrl(iframeHtml ?? "");
        if (player == null)
            return OnError("stream_links");

        string playerHtml = await Fetch(HochuTVTo.SiteHost + player, HochuTVTo.ScriptHeaders(), t => t.Contains("generatedFile"));
        var links = HochuTVTo.StreamLinks(playerHtml ?? "");
        if (links == null || links.Count == 0)
            return OnError("stream_links");

        string link;
        if (!string.IsNullOrEmpty(q) && links.TryGetValue(q, out string exact))
            link = exact;
        else
            links.TryGetValue("auto", out link);

        if (string.IsNullOrEmpty(link))
            link = links.Values.FirstOrDefault();
        if (string.IsNullOrEmpty(link))
            return OnError("stream_links");

        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", HochuTVTo.ChromeUA),
            ("Referer", HochuTVTo.SiteHost + "/")
        ));

        return Redirect(HostStreamProxy(link, headers, force_streamproxy: true));
    }

    [HttpGet]
    [Route("hochutv/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync());
    }

    async Task<List<MenuItem>> MenuAsync()
    {
        string key = ipkey("hochutv:channels");
        if (!hybridCache.TryGetValue(key, out List<PlaylistItem> channels) || channels == null || channels.Count == 0)
        {
            if (!await menuLock.WaitAsync(3000))
                return new List<MenuItem>();

            try
            {
                if (!hybridCache.TryGetValue(key, out channels) || channels == null || channels.Count == 0)
                {
                    string html = await Fetch(HochuTVTo.SiteHost + "/", HochuTVTo.SiteHeaders(), t => t.Contains("titchan"));
                    channels = HochuTVTo.Playlist("hochutv", (html ?? "").AsSpan());
                    if (channels != null && channels.Count > 0)
                        hybridCache.Set(key, channels, cacheTime(720));
                }
            }
            finally
            {
                menuLock.Release();
            }
        }

        var menu = new List<MenuItem>(1);
        if (channels != null && channels.Count > 0)
        {
            var sub = new List<MenuItem>(channels.Count);
            foreach (var x in channels)
            {
                string uri = x.video;
                int i = uri.IndexOf("uri=", StringComparison.OrdinalIgnoreCase);
                if (i >= 0) uri = HttpUtility.UrlDecode(uri.Substring(i + 4));
                sub.Add(new MenuItem(x.name, host + "/hochutv?uri=" + HttpUtility.UrlEncode(uri)));
            }
            menu.Add(new MenuItem()
            {
                title = "Kênh",
                playlist_url = "submenu",
                submenu = sub
            });
        }
        return menu;
    }

    [HttpGet]
    [Route("hochutv/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = HochuTVTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var groups = new List<HochuTVTo.PopupGroup>();
        // Site khong co dien vien/the loai -> chi chip "Liên quan" (danh sach kenh khac).
        groups.Add(new HochuTVTo.PopupGroup
        {
            title = "Liên quan",
            items = new List<HochuTVTo.PopupItem>
            {
                new HochuTVTo.PopupItem
                {
                    title = "Kênh khác",
                    plain = true,
                    url = host + "/hochutv?rel=" + HttpUtility.UrlEncode(uri)
                }
            }
        });

        await Task.CompletedTask;
        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        string page = HochuTVTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"hochutv:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await Fetch(HochuTVTo.SiteHost + "/", HochuTVTo.SiteHeaders(), t => t.Contains("titchan"));
            var playlists = HochuTVTo.Playlist("hochutv", (html ?? "").AsSpan());
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);
            return e.Success(playlists);
        });
        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (!cache.IsSuccess || cache.Value == null || cache.Value.Count == 0)
            return EmptyRel();
        return PlaylistResult(cache.Value, cache.ISingleCache, await MenuAsync(), total_pages: 1);
    }

    ActionResult EmptyRel()
        => Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
}
