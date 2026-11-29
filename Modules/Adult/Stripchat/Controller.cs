using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;

namespace Stripchat;

public class StripchatController : BaseSisiController
{
    static readonly HttpClient http2Client = FriendlyHttp.CreateHttp2Client();

    public StripchatController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            httpHydra.RegisterHttp(http2Client);
        };
    }

    [HttpGet, Staticache]
    [Route("strip")]
    async public Task<ActionResult> Index(string sort, string c, int pg = 1)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (pg < 1) pg = 1;

    rhubFallback:
        var cache = await InvokeCacheResult($"stripchat:list:{sort}:{c}:{pg}", 5, jsonContext.ListPlaylistItem, async e =>
        {
            List<PlaylistItem> playlists = null;

            string apiUrl = StripchatTo.Uri(init.host, sort, c, pg);

            await httpHydra.GetSpan(apiUrl, span =>
            {
                playlists = StripchatTo.Playlist("strip/potok", span);
            });

            // stripchat.com chặn TLS client không phải Chrome -> thử reader jina
            if (playlists == null || playlists.Count == 0)
            {
                await httpHydra.GetSpan(StripchatTo.JinaUri(apiUrl), span =>
                {
                    playlists = StripchatTo.Playlist("strip/potok", span);
                });
            }

            if (playlists == null || playlists.Count == 0)
                return pg > 1 ? e.Success(new List<PlaylistItem>()) : e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return PlaylistResult(cache, StripchatTo.Menu(host, sort, c));
    }

    [HttpGet, Staticache(manually: true)]
    [Route("strip/potok")]
    async public Task<ActionResult> Vidosik(string id, string baba)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        // id = streamName (API list) -> dựng master trực tiếp, không cần fetch room.
        if (string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(baba))
            id = await ResolveStreamId(baba);

        if (string.IsNullOrWhiteSpace(id))
            return OnError("stream_links", refresh_proxy: true);

    rhubFallback:
        var cache = await InvokeCacheResult($"stripchat:stream:{id}", 0, jsonContext.DictionaryStringString, async e =>
        {
            Dictionary<string, string> links = null;

            foreach (string cdn in new[] { "doppiocdn.org", "doppiocdn.media" })
            {
                string master = null;
                await httpHydra.GetSpan(StripchatTo.MasterUri(id, cdn), span => master = span.ToString());

                if (string.IsNullOrWhiteSpace(master) || !master.Contains("EXT-X-STREAM-INF", System.StringComparison.Ordinal))
                    continue;

                links = StripchatTo.LiveLinks(master);
                if (links != null && links.Count > 0)
                    break;
            }

            if (links == null || links.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(links);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (cache.IsSuccess && cache.Value != null)
        {
            // URL variant kèm psch/pkey -> trả qua route rewrite playlist.
            // Không proxy segment: CDN chặn client lạ (curl/HttpClient nhận 404),
            // còn player thật (browser/ExoPlayer) tải segment trực tiếp được.
            var qualitys = new Dictionary<string, string>(cache.Value.Count);
            foreach (var kv in cache.Value)
                qualitys[kv.Key] = $"{host}/strip/video.m3u8?uri={HttpUtility.UrlEncode(kv.Value)}";

            return Json(new { qualitys });
        }

        return OnResult(cache);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("strip/hls")]
    [Route("strip/video.m3u8")]
    async public Task<ActionResult> Hls(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        if (!StripchatTo.IsCdn(uri))
            return OnError("stream_links", refresh_proxy: true);

        // hls.js reload playlist ~2s/lần; cache ngắn để không dội CDN (dễ bị 403).
        string memKey = "stripchat:hls:" + uri;
        if (hybridCache.TryGetValue(memKey, out string hit) && !string.IsNullOrEmpty(hit))
        {
            Response.Headers["Cache-Control"] = "no-cache";
            return Content(hit, "application/vnd.apple.mpegurl");
        }

        string playlist = null;
        await httpHydra.GetSpan(uri, span => playlist = StripchatTo.Rewrite(span, uri));

        if (string.IsNullOrWhiteSpace(playlist))
            return OnError("stream_links", refresh_proxy: true);

        hybridCache.Set(memKey, playlist, TimeSpan.FromSeconds(2));

        Response.Headers["Cache-Control"] = "no-cache";
        return Content(playlist, "application/vnd.apple.mpegurl");
    }

    async Task<string> ResolveStreamId(string username)
    {
        string url = StripchatTo.RoomUri(init.host, username);
        string id = null;

        await httpHydra.GetSpan(url, span => id = StripchatTo.RoomStreamId(span));

        if (string.IsNullOrWhiteSpace(id))
            await httpHydra.GetSpan(StripchatTo.JinaUri(url), span => id = StripchatTo.RoomStreamId(span));

        return string.IsNullOrWhiteSpace(id) ? null : id;
    }
}
