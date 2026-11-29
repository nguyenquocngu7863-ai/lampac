using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Stripchat;

public class StripchatController : BaseSisiController
{
    static readonly HttpClient http2Client = FriendlyHttp.CreateHttp2Client();
    static readonly Regex SafeTag = new("^[a-z0-9_-]+$", RegexOptions.Compiled);

    public StripchatController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 2)
                httpHydra.RegisterHttp(http2Client);
        };
    }

    [HttpGet, Staticache]
    [Route("strip")]
    async public Task<ActionResult> Index(string search, string sort, int pg = 1)
    {
        if (!string.IsNullOrEmpty(search))
            return OnError("no search", false);

        var cache = await InvokeCacheResult($"Stripchat:list:{sort}:{pg}", 5, jsonContext.ListPlaylistItem, async e =>
        {
            List<PlaylistItem> playlists = null;
            string apiUrl = StripchatTo.Uri(init.host, sort, pg);

            await httpHydra.GetSpan(apiUrl, span =>
            {
                playlists = StripchatTo.Playlist("strip/potok", span);
            });

            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists");

            return e.Success(playlists);
        });

        // Get total pages from first request
        int total_pages = 1;
        if (cache.IsSuccess && cache.Value != null)
        {
            string apiUrl = StripchatTo.Uri(init.host, sort, 1);
            await httpHydra.GetSpan(apiUrl, span =>
            {
                total_pages = StripchatTo.TotalPages(span);
            });
        }

        return PlaylistResult(cache, StripchatTo.Menu(host, sort), total_pages: total_pages);
    }


    [HttpGet, Staticache(manually: true)]
    [Route("strip/potok")]
    async public Task<ActionResult> Vidosik(string baba)
    {
        // Live LL-HLS URLs rotate. Never cache.
        var cache = await InvokeCacheResult($"stripchat:stream-live:{baba}", 0, jsonContext.DictionaryStringString, async e =>
        {
            string url = StripchatTo.StreamLinksUri(init.host, baba);
            if (url == null)
                return e.Fail("baba");

            Dictionary<string, string> stream_links = null;

            await httpHydra.GetSpan(url, span =>
            {
                stream_links = StripchatTo.StreamLinks(span);
            });

            if (stream_links == null || stream_links.Count == 0)
                return e.Fail("stream_links");

            return e.Success(stream_links);
        });

        return OnResult(cache);
    }
}
