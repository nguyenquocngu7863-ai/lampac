using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Services.HTTP;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web;

namespace Runetki;

public class RunetkiController : BaseSisiController
{
    public RunetkiController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("runetki")]
    async public Task<ActionResult> Index(string search, string sort, string rel, int pg = 1)
    {
        if (!string.IsNullOrEmpty(search))
            return OnError("no search", false);

        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>($"{init.plugin}:list:{sort}:{rel}:{pg}", 5, async e =>
        {
            string listSort = sort;

            // ?rel=<user> = "Phong cung the": list theo the dau tien cua phong, 1 trang.
            if (!string.IsNullOrWhiteSpace(rel))
            {
                string ru = rel.Trim();
                int sp = ru.IndexOf('~');
                if (sp >= 0)
                    ru = ru[..sp].Trim();

                var room = ru.Length > 0 ? RunetkiTo.Room(await RoomJson(ru)) : null;
                if (room == null || room.tags.Count == 0 || pg > 1)
                    return e.Success((new List<PlaylistItem>(), 1));

                listSort = room.tags[0].path;
            }

            string url = RunetkiTo.Uri(init.host, listSort, pg);

            int total_pages = 1;
            List<PlaylistItem> playlists = null;

            if (rch?.enable == true || init.priorityBrowser == "http")
            {
                await httpHydra.GetSpan(url, span =>
                {
                    playlists = RunetkiTo.Playlist(init.host, "runetki", span, out total_pages);
                });
            }
            else
            {
                var headers = httpHeaders(init);

                await PlaywrightHttp.GetSpan(init.plugin, init.cors(url, headers, requestInfo), span =>
                {
                    playlists = RunetkiTo.Playlist(init.host, "runetki", span, out total_pages);
                }, headers, proxy_data);
            }

            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success((playlists, string.IsNullOrWhiteSpace(rel) ? total_pages : 1));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(
            cache.Value.playlists,
            cache.ISingleCache,
            RunetkiTo.Menu(host, sort),
            total_pages: cache.Value.total_pages
        );
    }

    // Stream: card giu esid (id) + username tu listing -> dung master HLS.
    // OnResult tu boc HostStreamProxy vi init.streamproxy = true.
    [HttpGet, Staticache(manually: true)]
    [Route("runetki/vidosik")]
    public ActionResult Vidosik(string id, string baba, string uri)
    {
        if (string.IsNullOrWhiteSpace(baba) && !string.IsNullOrWhiteSpace(uri))
            baba = uri;

        if (!string.IsNullOrWhiteSpace(baba))
        {
            int t = baba.IndexOf('~');
            if (t >= 0)
            {
                if (string.IsNullOrWhiteSpace(id))
                    id = baba[(t + 1)..].Trim();
                baba = baba[..t].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(baba))
            return OnError("stream_links", refresh_proxy: true);

        var qualitys = new Dictionary<string, string>(1)
        {
            ["auto"] = $"https://{id}.bcvcdn.com/hls/stream_{baba}/playlist.m3u8"
        };

        return OnResult(qualitys);
    }

    // Popup: Gioi tinh + the cua phong + phong cung the
    [HttpGet]
    [Route("runetki/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string user = (uri ?? "").Trim();

        // chi nhan path/username noi bo, uri tuyet doi la -> rong (chong SSRF)
        if (user.Contains("://", StringComparison.Ordinal) || user.StartsWith("//", StringComparison.Ordinal))
            return Json(new { items = new object[0], groups = new List<object>() });

        var groups = new List<object>(4);

        groups.Add(new
        {
            title = "Giới tính",
            items = new object[]
            {
                new { title = "Tất cả", url = $"{host}/runetki" },
                new { title = "Nữ", url = $"{host}/runetki?sort=female" },
                new { title = "Cặp đôi", url = $"{host}/runetki?sort=couples" },
                new { title = "Nam", url = $"{host}/runetki?sort=male" },
                new { title = "Chuyển giới", url = $"{host}/runetki?sort=transsexual" }
            }
        });

        int sep = user.IndexOf('~');
        if (sep >= 0)
            user = user[..sep].Trim();

        if (user.Length > 0)
        {
            var room = RunetkiTo.Room(await RoomJson(user));

            if (room != null && room.tags.Count > 0)
            {
                var tagItems = new List<object>(room.tags.Count);
                foreach (var tag in room.tags)
                    tagItems.Add(new { title = tag.title, url = $"{host}/runetki?sort={HttpUtility.UrlEncode(tag.path)}" });

                groups.Add(new { title = "Thẻ của phòng", items = tagItems });

                groups.Add(new
                {
                    title = "Liên quan",
                    items = new object[]
                    {
                        new { title = "Phòng cùng thẻ", url = $"{host}/runetki?rel={HttpUtility.UrlEncode(user)}", plain = true }
                    }
                });
            }
        }

        return Json(new { items = new object[0], groups });
    }

    async Task<string> RoomJson(string user)
    {
        string key = $"{init.plugin}:room:{user}";
        if (hybridCache.TryGetValue(key, out string hit) && !string.IsNullOrWhiteSpace(hit))
            return hit;

        string json = await FetchJson(RunetkiTo.RoomUri(init.host, user));

        if (RunetkiTo.Room(json) == null)
        {
            string alt = RunetkiTo.RoomUriAlt(init.host, user);
            if (alt != null)
            {
                string json2 = await FetchJson(alt);
                if (RunetkiTo.Room(json2) != null)
                    json = json2;
            }
        }

        if (string.IsNullOrWhiteSpace(json))
            return null;

        hybridCache.Set(key, json, TimeSpan.FromHours(6));
        return json;
    }

    async Task<string> FetchJson(string url)
    {
        string json = null;

        if (rch?.enable == true || init.priorityBrowser == "http")
        {
            await httpHydra.GetSpan(url, span => json = span.ToString());
        }
        else
        {
            var headers = httpHeaders(init);

            await PlaywrightHttp.GetSpan(init.plugin, init.cors(url, headers, requestInfo), span =>
            {
                json = span.ToString();
            }, headers, proxy_data);
        }

        return json;
    }
}
