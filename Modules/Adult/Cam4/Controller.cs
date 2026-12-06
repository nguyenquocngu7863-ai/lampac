using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using Shared.Services.HTTP;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Cam4;

public class Cam4Controller : BaseSisiController
{
    public Cam4Controller() : base(ModInit.conf) { }

    // GraphQL POST: urllib/.NET TLS đều qua được (đo 2026-12-03), không cần Chromium.
    async Task<string> PostJson(string url, string body)
    {
        try
        {
            return await Http.Post(
                url,
                new StringContent(body, Encoding.UTF8, "application/json"),
                timeoutSeconds: 20,
                headers: HeadersModel.Init(
                    ("User-Agent", Cam4To.ChromeUA),
                    ("Origin", init.host.TrimEnd('/')),
                    ("Referer", init.host.TrimEnd('/') + "/"),
                    ("Accept", "*/*")
                ));
        }
        catch
        {
            return null;
        }
    }

    [HttpGet, Staticache]
    [Route("cam4")]
    async public Task<ActionResult> Index(string search, string sort, string c, string g, int pg = 1, string rel = null)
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

        sort = Cam4To.ClampOrder(sort);
        g = Cam4To.ClampGender(g);
        var cf = Cam4To.FilterList(c);
        search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var menuTask = Task.FromResult(Cam4To.Menu(host, sort, Cam4To.JoinFilters(cf), g));

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            $"cam4:list:{g}:{sort}:{Cam4To.JoinFilters(cf)}:{search}:{pg}", 2, async e =>
        {
            if (!string.IsNullOrEmpty(search))
            {
                string searchJson = await PostJson(Cam4To.GraphUrl(init.host, "getLiveSearchResults"), Cam4To.SearchBody(search, g));
                var searchList = Cam4To.SearchPlaylist(host, "cam4/vidosik", searchJson);

                if (searchList == null || searchList.Count == 0)
                    return pg > 1 ? e.Success((new List<PlaylistItem>(), 1)) : e.Fail("playlists", refresh_proxy: true);

                // search không phân trang được (API không trả cursor) -> pg>1 rỗng.
                return pg > 1 ? e.Success((new List<PlaylistItem>(), 1)) : e.Success((searchList, 1));
            }

            string listJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.ListBody(g, cf, sort, pg));
            var playlists = Cam4To.Playlist(host, "cam4/vidosik", listJson, out int total);

            if (playlists == null || playlists.Count == 0)
                return pg > 1 ? e.Success((new List<PlaylistItem>(), 1)) : e.Fail("playlists", refresh_proxy: true);

            int total_pages = Math.Max(1, (int)Math.Ceiling(total / 60.0));
            return e.Success((playlists, total_pages));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("cam4/menu")]
    public ActionResult Menu(string sort, string c, string g)
        => Json(Cam4To.Menu(host, sort, c, g));

    [HttpGet, Staticache(manually: true)]
    [Route("cam4/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string username = Cam4To.SafeUser(uri);
        if (username == null)
            return Json(new { items = new object[0], groups = new object[0] });

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<Cam4To.PopupResult>($"cam4:info:{username}", 300, async e =>
        {
            string detailJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.DetailBody(username));
            var detail = Cam4To.Detail(detailJson);
            if (detail == null)
                return e.Fail("popup", refresh_proxy: true);

            var popup = Cam4To.Popup(host, username, detail);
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

    [HttpGet, Staticache(manually: true)]
    [Route("cam4/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string username = Cam4To.SafeUser(uri);
        if (username == null)
            return OnError("stream_links", refresh_proxy: true);

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"cam4:stream:{username}", 0, jsonContext.DictionaryStringString, async e =>
        {
            string detailJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.DetailBody(username));
            var detail = Cam4To.Detail(detailJson);
            if (detail == null)
                return e.Fail("stream_links", refresh_proxy: true);

            var links = Cam4To.StreamLinks(detail.master);
            if (links == null || links.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(links);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return OnResult(cache);
    }

    async Task<ActionResult> RelatedList(string uri)
    {
        string username = Cam4To.SafeUser(uri);
        if (username == null)
            return EmptyRel();

    rhubFallback:
        var cache = await InvokeCacheResult<List<PlaylistItem>>($"cam4:rel:{username}", 180, async e =>
        {
            string detailJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.DetailBody(username));
            var detail = Cam4To.Detail(detailJson);

            var filter = new List<string>(2);
            if (detail?.tags != null)
            {
                foreach (string tag in detail.tags)
                {
                    if (Cam4To.IsCategory(tag) && !filter.Contains(tag))
                        filter.Add(tag);
                }
            }

            string gender = Cam4To.ClampGender(detail?.gender);
            string listJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.ListBody(gender, filter, "trending", 1));
            var playlists = Cam4To.Playlist(host, "cam4/vidosik", listJson, out _);

            if (playlists != null)
                playlists.RemoveAll(x => string.Equals(x.name, username, StringComparison.OrdinalIgnoreCase));

            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (!cache.IsSuccess)
            return EmptyRel();

        return PlaylistResult(cache, Cam4To.Menu(host, null, null, null), total_pages: 1);
    }

    ActionResult EmptyRel()
        => Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
}
