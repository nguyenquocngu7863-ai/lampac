using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;
using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace Chaturbate;

public class ChaturbateController : BaseSisiController
{
    static readonly HttpClient http2Client = FriendlyHttp.CreateHttp2Client();

    public ChaturbateController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 2)
                httpHydra.RegisterHttp(http2Client);
        };
    }

    [HttpGet, Staticache]
    [Route("chu")]
    async public Task<ActionResult> Index(string search, string sort, string c, string r, int pg = 1)
    {
        if (!string.IsNullOrEmpty(search))
            return OnError("no search", false);

        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        c = ChaturbateTo.ClampTags(c);
        sort = ChaturbateTo.ClampGender(sort);
        if (!ChaturbateTo.IsRegion(r))
            r = null;

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            $"Chaturbate:list:{sort}:{c}:{r}:{pg}", 5, async e =>
        {
            List<PlaylistItem> playlists = null;
            int total = 0;

            await httpHydra.GetSpan(ChaturbateTo.Uri(init.host, sort, c, r, pg), span =>
            {
                playlists = ChaturbateTo.Playlist("chu/potok", span, out total);
            });

            if (playlists == null || playlists.Count == 0)
                return pg > 1 ? e.Success((new List<PlaylistItem>(), 1)) : e.Fail("playlists", refresh_proxy: true);

            int total_pages = total > 0 ? Math.Max(1, (int)Math.Ceiling(total / 90.0)) : pg;
            return e.Success((playlists, total_pages));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, ChaturbateTo.Menu(host, sort, c, r), total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("chu/menu")]
    public ActionResult Menu(string sort, string c, string r)
        => Json(ChaturbateTo.Menu(host, ChaturbateTo.ClampGender(sort), ChaturbateTo.ClampTags(c), ChaturbateTo.IsRegion(r) ? r : null));


    [HttpGet, Staticache(manually: true)]
    [Route("chu/potok")]
    async public Task<ActionResult> Vidosik(string baba)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        // Live LL-HLS URLs are session-bound and can rotate while a room stays
        // online. Never reuse the old one-minute URL cache on replay.
        var cache = await InvokeCacheResult($"chaturbate:stream-live-v2:{baba}", 0, jsonContext.DictionaryStringString, async e =>
        {
            string url = ChaturbateTo.StreamLinksUri(init.host, baba);
            if (url == null)
                return e.Fail("baba");

            Dictionary<string, string> stream_links = null;

            await httpHydra.GetSpan(url, span =>
            {
                stream_links = ChaturbateTo.StreamLinks(span);
            });

            if (stream_links == null || stream_links.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(stream_links);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return OnResult(cache);
    }
}
