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

namespace Oxax;

public class OxaxController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();
    static readonly SemaphoreSlim menuLock = new(1, 1);

    public OxaxController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);
        };
    }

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
            }, addheaders: OxaxTo.SiteHeaders());
        }
        catch { }
        return res;
    }

    async Task<List<PlaylistItem>> FetchChannels()
    {
        string html = await Fetch(OxaxTo.SiteHost + "/spisok", t => t.Contains("class=\"tv_sp\""));
        return OxaxTo.Playlist("oxax", (html ?? "").AsSpan());
    }

    [HttpGet, Staticache]
    [Route("oxax")]
    async public Task<ActionResult> Index(string uri, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel);

        string page = OxaxTo.DetailUrl(uri);
        if (page == null)
            return await ChannelsPage();

        return await ChannelPage(page);
    }

    async Task<ActionResult> ChannelsPage()
    {
        var menuTask = MenuAsync();

    rhubFallback:
        var cache = await InvokeCacheResult<List<PlaylistItem>>(
            ipkey("oxax:home"), 30, jsonContext.ListPlaylistItem, async e =>
        {
            var playlists = await FetchChannels();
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
        var cache = await InvokeCacheResult($"oxax:ch:{page}", 30, jsonContext.StreamItem, async e =>
        {
            var stream = await ResolveStream(page);
            if (stream == null)
                return e.Fail("stream_links", refresh_proxy: true);
            return e.Success(stream);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return OnResult(cache);
    }

    async Task<StreamItem> ResolveStream(string page)
    {
        string html = await Fetch(OxaxTo.SiteHost + page, t => t.Contains("new Playerjs") || t.Contains("kodk"));
        if (string.IsNullOrEmpty(html))
            return null;

        var qualitys = OxaxTo.StreamLinks(html);
        if (qualitys == null || qualitys.Count == 0)
            return null;

        foreach (string q in new List<string>(qualitys.Keys))
        {
            if (!string.IsNullOrEmpty(qualitys[q]))
                qualitys[q] = $"{host}/oxax/video.m3u8?uri={HttpUtility.UrlEncode(page)}&q={HttpUtility.UrlEncode(q)}";
        }

        return new StreamItem()
        {
            qualitys = qualitys
        };
    }

    [HttpGet, Staticache(manually: true)]
    [Route("oxax/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        string page = OxaxTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links", refresh_proxy: true);
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"oxax:view:{page}", 30, jsonContext.StreamItem, async e =>
        {
            var stream = await ResolveStream(page);
            if (stream == null)
                return e.Fail("stream_links", refresh_proxy: true);
            return e.Success(stream);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;
        return OnResult(cache);
    }

    // Resolve token (k co timestamp) tuoi roi 302 -> HostStreamProxy (HLS can Referer oxax.tv).
    [HttpGet]
    [Route("oxax/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        string page = OxaxTo.DetailUrl(uri);
        if (page == null)
            return OnError("stream_links");
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string html = await Fetch(OxaxTo.SiteHost + page, t => t.Contains("new Playerjs") || t.Contains("kodk"));
        var links = OxaxTo.StreamLinks(html ?? "");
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
            ("User-Agent", OxaxTo.ChromeUA),
            ("Referer", OxaxTo.SiteHost + "/")
        ));

        return Redirect(HostStreamProxy(link, headers, force_streamproxy: true));
    }

    [HttpGet]
    [Route("oxax/menu")]
    async public Task<ActionResult> Menu()
    {
        return Json(await MenuAsync());
    }

    async Task<List<MenuItem>> MenuAsync()
    {
        string key = ipkey("oxax:channels");
        if (!hybridCache.TryGetValue(key, out List<PlaylistItem> channels) || channels == null || channels.Count == 0)
        {
            if (!await menuLock.WaitAsync(3000))
                return new List<MenuItem>();

            try
            {
                if (!hybridCache.TryGetValue(key, out channels) || channels == null || channels.Count == 0)
                {
                    channels = await FetchChannels();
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
                sub.Add(new MenuItem(x.name, host + "/oxax?uri=" + HttpUtility.UrlEncode(uri)));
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
    [Route("oxax/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string page = OxaxTo.DetailUrl(uri);
        if (page == null)
            return Json(new { items = new object[0], groups = new object[0] });
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var groups = new List<OxaxTo.PopupGroup>();
        groups.Add(new OxaxTo.PopupGroup
        {
            title = "Liên quan",
            items = new List<OxaxTo.PopupItem>
            {
                new OxaxTo.PopupItem
                {
                    title = "Kênh khác",
                    plain = true,
                    url = host + "/oxax?rel=" + HttpUtility.UrlEncode(uri)
                }
            }
        });

        await Task.CompletedTask;
        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        string page = OxaxTo.DetailUrl(rel);
        if (page == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult($"oxax:rel:{page}", 180, jsonContext.ListPlaylistItem, async e =>
        {
            var playlists = await FetchChannels();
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
