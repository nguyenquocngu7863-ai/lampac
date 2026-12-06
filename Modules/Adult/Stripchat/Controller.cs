using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;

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
    async public Task<ActionResult> Index(string sort, string c, string top, string ct, string co, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg, sort, c, top, ct, co);

        if (pg < 1) pg = 1;

        string topType = StripchatTo.TopType(top, ct);

    rhubFallback:
        var cache = await InvokeCacheResult($"stripchat:list:{sort}:{c}:{co}:{topType}:{pg}", 5, jsonContext.ListPlaylistItem, async e =>
        {
            List<PlaylistItem> playlists = null;

            if (topType != null)
            {
                // Bảng xếp hạng: trang /top/* SSR, danh sách top nằm trong __PRELOADED_STATE__
                // (API /api/front/v5/models/top cũ trả 500; getTopModels chỉ có qua websocket).
                string pageUrl = StripchatTo.TopPageUri(init.host, sort, topType);
                await httpHydra.GetSpan(pageUrl, span =>
                {
                    playlists = StripchatTo.TopPlaylist("strip/potok", span, host);
                });

                // fallback: API list sắp theo ranking của site
                if (playlists == null || playlists.Count == 0)
                {
                    string apiUrl = StripchatTo.TopApiUri(init.host, sort, pg);
                    await httpHydra.GetSpan(apiUrl, span =>
                    {
                        playlists = StripchatTo.Playlist("strip/potok", span, host);
                    });
                }

                if (playlists == null || playlists.Count == 0)
                    return pg > 1 ? e.Success(new List<PlaylistItem>()) : e.Fail("playlists", refresh_proxy: true);

                // trang top chỉ có 1 trang (100 model)
                if (pg > 1)
                    playlists = new List<PlaylistItem>();

                return e.Success(playlists);
            }

            string listUrl = StripchatTo.Uri(init.host, sort, c, co, pg);

            string rawList = null;
            await httpHydra.GetSpan(listUrl, span =>
            {
                rawList = span.ToString();
                playlists = StripchatTo.Playlist("strip/potok", span, host);
            });

            if (!string.IsNullOrEmpty(rawList))
                hybridCache.Set("stripchat:ids", StripchatTo.IdMap(rawList), cacheTime(15));

            // stripchat.com chặn TLS client không phải Chrome -> thử reader jina
            if (playlists == null || playlists.Count == 0)
            {
                await httpHydra.GetSpan(StripchatTo.JinaUri(listUrl), span =>
                {
                    rawList = span.ToString();
                    playlists = StripchatTo.Playlist("strip/potok", span, host);
                });

                if (!string.IsNullOrEmpty(rawList))
                    hybridCache.Set("stripchat:ids", StripchatTo.IdMap(rawList), cacheTime(15));
            }

            if (playlists == null || playlists.Count == 0)
                return pg > 1 ? e.Success(new List<PlaylistItem>()) : e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return PlaylistResult(cache, StripchatTo.Menu(host, sort, c, top, ct, co));
    }

    Dictionary<string, (int id, string gender)> Ids()
    {
        if (hybridCache.TryGetValue("stripchat:ids", out Dictionary<string, (int id, string gender)> hit) && hit != null)
            return hit;

        return new Dictionary<string, (int id, string gender)>(StringComparer.OrdinalIgnoreCase);
    }

    static (string username, int id) SplitUri(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return ("", 0);

        int i = uri.IndexOf('~');
        if (i < 0)
            return (uri.Trim(), 0);

        int.TryParse(uri.Substring(i + 1), out int id);
        return (uri.Substring(0, i).Trim(), id);
    }

    async Task<(int id, string gender)> ModelInfo(string username, int idHint = 0)
    {
        if (idHint > 0)
        {
            string gender = Ids().TryGetValue(username, out var g) ? g.gender : "female";
            return (idHint, gender);
        }

        if (Ids().TryGetValue(username, out var hit))
            return hit;

        // fallback: doc trang room (SSR co modelId + broadcastGender)
        string html = await GetApi($"{init.host}/{Uri.EscapeDataString(username)}");
        var info = StripchatTo.ModelIdFromHtml(html);

        if (info.id > 0)
        {
            var map = Ids();
            map[username] = info;
            hybridCache.Set("stripchat:ids", map, cacheTime(15));
        }

        return info;
    }

    static string JsonSlice(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        int a = text.IndexOf('{');
        int b = text.LastIndexOf('}');
        if (a < 0 || b <= a)
            return null;

        return text.Substring(a, b - a + 1);
    }

    async Task<string> GetJson(string url)
    {
        string res = JsonSlice(await GetApi(url));
        if (IsJson(res))
            return res;

        string viaJina = null;
        await httpHydra.GetSpan(StripchatTo.JinaUri(url), span => viaJina = span.ToString());
        viaJina = JsonSlice(viaJina);

        return IsJson(viaJina) ? viaJina : res;
    }

    static bool IsJson(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        try { JObject.Parse(text); return true; }
        catch { return false; }
    }

    async Task<string> GetApi(string url)
    {
        string res = null;
        await httpHydra.GetSpan(url, span => res = span.ToString());

        // JSON API: direct co the tra 403 HTML (stripchat chan TLS) -> thu jina
        if (!string.IsNullOrWhiteSpace(res) && res.IndexOf('{') >= 0)
            return res;

        string viaJina = null;
        await httpHydra.GetSpan(StripchatTo.JinaUri(url), span => viaJina = span.ToString());

        if (!string.IsNullOrWhiteSpace(viaJina))
            return viaJina;

        return res;
    }

    async Task<ActionResult> RelatedList(string username, int pg, string sort, string c, string top, string ct, string co)
    {
        var empty = Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
        (username, int idHint) = SplitUri(username);

        if (pg > 1 || username.Length == 0)
            return empty;

        if (idHint > 0)
        {
            var map = Ids();
            if (!map.ContainsKey(username))
            {
                map[username] = (idHint, "female");
                hybridCache.Set("stripchat:ids", map, cacheTime(15));
            }
        }

        var info = await ModelInfo(username);
        if (info.id == 0)
            return empty;

        string url = $"{init.host}/api/front/models/{info.id}/related?limit=60&offset=0&primaryTag={StripchatTo.PrimaryTag(info.gender)}";
        string json = await GetJson(url);
        var list = StripchatTo.Playlist("strip/potok", json, host) ?? new List<PlaylistItem>();
        list.RemoveAll(x => string.Equals(x.name, username, StringComparison.OrdinalIgnoreCase));

        if (list.Count == 0)
            return empty;

        return PlaylistResult(list, false, StripchatTo.Menu(host, sort, c, top, ct, co), total_pages: 1);
    }

    // Popup: gioi tinh + the that cua phong (/api/front/models/<id>/tags) + model lien quan
    [HttpGet]
    [Route("strip/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        var groups = new List<object>(4);

        groups.Add(new
        {
            title = "Giới tính",
            items = new object[]
            {
                new { title = "Nữ", url = $"{host}/strip?sort=girls" },
                new { title = "Nam", url = $"{host}/strip?sort=men" },
                new { title = "Cặp đôi", url = $"{host}/strip?sort=couples" },
                new { title = "Chuyển giới", url = $"{host}/strip?sort=trans" }
            }
        });

        var (username, idHint) = SplitUri(uri);

        if (username.Length > 0)
        {
            try
            {
                var info = await ModelInfo(username, idHint);

                if (info.id > 0)
                {
                    string tagsJson = await GetJson($"{init.host}/api/front/models/{info.id}/tags");

                    foreach (var (title, tags) in StripchatTo.RoomTagGroups(tagsJson))
                    {
                        var items = new List<object>(tags.Count);
                        foreach (string tag in tags)
                        {
                            // tag ghep "a-b" = 2 tag cua phong -> loc AND ca hai
                            if (tag.Contains('-'))
                            {
                                var parts = tag.Split('-').Where(x => x.Length > 0).ToArray();
                                string label = string.Join(" ", parts.Select(StripchatTo.TagLabel));
                                string q = string.Join("|", parts);
                                items.Add(new { title = label, url = $"{host}/strip?c={HttpUtility.UrlEncode(q)}" });
                            }
                            else
                            {
                                items.Add(new { title = StripchatTo.TagLabel(tag), url = $"{host}/strip?c={HttpUtility.UrlEncode(tag)}" });
                            }
                        }

                        groups.Add(new { title, items });
                    }

                    groups.Add(new
                    {
                        title = "Liên quan",
                        items = new object[]
                        {
                            new { title = "Model liên quan", url = $"{host}/strip?rel={HttpUtility.UrlEncode(username + "~" + info.id)}", plain = true }
                        }
                    });
                }
            }
            catch { }
        }

        return Json(new { items = new object[0], groups });
    }

    [HttpGet, Staticache(manually: true)]
    [Route("strip/potok")]
    [Route("strip/vidosik")]
    async public Task<ActionResult> Vidosik(string id, string baba, string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        // plugin SISI chi parse popup khi video co dang "<route>/vidosik?...uri="
        // -> giu alias /strip/vidosik; uri = "<username>~<modelId>".
        if (string.IsNullOrWhiteSpace(baba) && !string.IsNullOrWhiteSpace(uri))
            baba = uri;

        if (!string.IsNullOrWhiteSpace(baba))
        {
            int t = baba.IndexOf('~');
            if (t >= 0)
                baba = baba.Substring(0, t).Trim();
        }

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

    // ================= Thumbnail live =================
    // img.doppiocdn.org/snapshot/<streamName>/<ts> tra 502 khi KHONG co Referer,
    // nen player/app Android (khong gui referer) phai di qua route nay.
    [HttpGet]
    [Route("strip/img")]
    async public Task<ActionResult> Img(string id, string fb)
    {
        if (string.IsNullOrWhiteSpace(id))
            return NotFound();

        string key = $"stripchat:img:{id}";
        if (hybridCache.TryGetValue(key, out byte[] hit) && hit != null && hit.Length > 200)
            return File(hit, "image/webp");

        long ts = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60) * 60;
        byte[] data = await FetchImage($"https://img.doppiocdn.org/snapshot/{HttpUtility.UrlEncode(id)}/{ts}");

        if ((data == null || data.Length < 200) && !string.IsNullOrWhiteSpace(fb))
            data = await FetchImage(fb);

        if (data == null || data.Length < 200)
            return NotFound();

        hybridCache.Set(key, data, TimeSpan.FromSeconds(90));
        return File(data, "image/webp");
    }

    async Task<byte[]> FetchImage(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Referrer = new Uri("https://vi.stripchat.com/");
            req.Headers.TryAddWithoutValidation("Accept", "image/webp,image/*,*/*");

            using var resp = await http2Client.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                return null;

            return await resp.Content.ReadAsByteArrayAsync();
        }
        catch { return null; }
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
