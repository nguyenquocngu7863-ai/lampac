using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;
using System;
using System.Net.Http;
using System.Web;
using System.Linq;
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
    async public Task<ActionResult> Index(string search, string sort, string c, string r, int pg = 1, string tags = null)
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
            $"Chaturbate:list:{sort}:{c}:{r}:{pg}:{tags}", 5, async e =>
        {
            List<PlaylistItem> playlists = null;
            int total = 0;

            string listUrl = ChaturbateTo.Uri(init.host, sort, c, r, pg);
            var relTags = (tags ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim().ToLowerInvariant())
                .Where(x => System.Text.RegularExpressions.Regex.IsMatch(x, "^[a-z0-9_]{2,30}$"))
                .Distinct().Take(8).ToArray();

            if (relTags.Length > 0)
                listUrl = ChaturbateTo.UriRelated(init.host, relTags, sort, r, pg);

            await httpHydra.GetSpan(listUrl, span =>
            {
                playlists = ChaturbateTo.Playlist("chu/potok", span, out total, pl => CamCard(pl));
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


    PlaylistItem CamCard(PlaylistItem pl)
    {
        string href = $"{host}/{pl.name}";
        pl.time = "LIVE";
        pl.model = new ModelItem(pl.name, href);
        pl.bookmark = new Bookmark() { site = "chaturbate", href = href, image = pl.picture };
        return pl;
    }

    // Popup: Gioi tinh + "Phong cung the" (hashtag phong) + "Them vao model yeu thich"
    [HttpGet]
    [Route("chu/genres")]
    async public Task<ActionResult> GenresAsync(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var groups = new List<object>();

        groups.Add(new
        {
            title = "Giới tính",
            items = new object[]
            {
                new { title = "Tất cả", url = $"{host}/chu" },
                new { title = "Nữ", url = $"{host}/chu?sort=f" },
                new { title = "Cặp đôi", url = $"{host}/chu?sort=c" },
                new { title = "Nam", url = $"{host}/chu?sort=m" },
                new { title = "Chuyển giới", url = $"{host}/chu?sort=t" }
            }
        });

        string user = (uri ?? "").Trim();
        if (user.Length > 0)
        {
            string[] tags = ChaturbateTo.CachedTags(user);

            if (tags == null || tags.Length == 0)
            {
                string html = null;
                try { await httpHydra.GetSpan($"{host}/{Uri.EscapeDataString(user)}/", span => html = span.ToString()); } catch { }
                tags = ChaturbateTo.RoomTags(html);
                if (Environment.GetEnvironmentVariable("CB_DEBUG") == "1")
                    groups.Add(new { title = "dbg", items = new object[] { new { title = $"len={html?.Length ?? -1} tags={tags.Length}", url = "" } } });
            }
            if (tags.Length > 0)
                groups.Add(new
                {
                    title = "Liên quan",
                    items = new object[]
                    {
                        new { title = "Phòng cùng thẻ", url = $"{host}/chu?tags={HttpUtility.UrlEncode(string.Join(",", tags))}" }
                    }
                });
        }

        return Json(new { items = new object[0], groups });
    }

    [HttpGet, Staticache(manually: true)]
    [Route("chu/potok")]
    async public Task<ActionResult> Vidosik(string baba, string uri)
    {
        if (string.IsNullOrWhiteSpace(baba) && !string.IsNullOrWhiteSpace(uri))
            baba = uri;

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

            string master = stream_links["auto"];

            // Doc master LL-HLS de lay cac variant that (360p/540p/720p/1080p).
            // Chi them quality neu doc duoc; that bai van giu "auto" nhu cu.
            try
            {
                string playlist = null;
                await httpHydra.GetSpan(master, span => { playlist = span.ToString(); });
                var variants = ChaturbateTo.MasterVariants(master, playlist);
                if (variants.Count > 0)
                {
                    var qualitys = new Dictionary<string, string>(variants.Count + 1);
                    foreach (var (q, vurl) in variants.OrderByDescending(x => int.Parse(x.quality.TrimEnd('p'))))
                        qualitys[q] = vurl;
                    qualitys["auto"] = master;
                    return e.Success(qualitys);
                }
            }
            catch { }

            return e.Success(stream_links);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return OnResult(cache);
    }
}
