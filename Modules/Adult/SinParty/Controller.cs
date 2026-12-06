using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace SinParty;

public class SinPartyController : BaseSisiController
{
    public SinPartyController() : base(ModInit.conf) { }

    static List<HeadersModel> H()
    {
        return HeadersModel.Init(
            ("User-Agent", SpTo.ChromeUA),
            ("Accept", "application/json, text/plain, */*"),
            ("Accept-Language", "en-US,en;q=0.9"),
            ("Referer", SpTo.SiteHost + "/")
        );
    }

    async Task<string> GetText(string url)
    {
        string res = null;
        try
        {
            await httpHydra.GetSpan(url, span => { res = span.ToString(); }, addheaders: H());
        }
        catch { }

        if (string.IsNullOrEmpty(res))
        {
            try
            {
                res = await Http.Get(url, timeoutSeconds: 12, httpversion: init.httpversion, proxy: proxy, headers: H());
            }
            catch { }
        }

        return res;
    }

    // API chon schema ngau nhien (AB): chi schema "default" co playback_url.
    // Goi lai toi 4 lan cho toi khi gap schema dung.
    async Task<string> GetList(string url)
    {
        string last = null;

        for (int i = 0; i < 7; i++)
        {
            string json = await GetText(url + (i > 0 ? "&_r=" + Random.Shared.Next(1000, 9999) : ""));
            if (SpTo.IsOffline(json))
                continue;

            last = json;
            if (SpTo.HasStream(json))
                return json;

            await Task.Delay(200);
        }

        return last;
    }

    // Schema ctr_fixed_v1 khong co "viewers" -> doc "viewCount" tu manifest ICF cua tung model.
    // Chi goi cho card thieu viewers, toi da 6 request song song, cache 1 phut.
    static readonly SemaphoreSlim ViewerGate = new SemaphoreSlim(6);

    async Task<Dictionary<string, int>> ViewersAsync(string json)
    {
        var res = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var nicks = new List<string>();

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var it in items.EnumerateArray())
                {
                    if (it.TryGetProperty("viewers", out var v) && v.ValueKind == JsonValueKind.Number)
                        continue;

                    if (it.TryGetProperty("Nickname", out var n) && n.ValueKind == JsonValueKind.String)
                    {
                        string nick = n.GetString();
                        if (!string.IsNullOrEmpty(nick) && !nicks.Contains(nick))
                            nicks.Add(nick);
                    }
                }
            }
        }
        catch { }

        if (nicks.Count == 0)
            return res;

        var tasks = nicks.Select(async nick =>
        {
            await ViewerGate.WaitAsync();
            try
            {
                string key = ipkey($"sinparty:vc:{nick}");
                if (hybridCache.TryGetValue(key, out int hit) && hit > 0)
                {
                    lock (res) res[nick] = hit;
                    return;
                }

                string m = await GetText(SpTo.IcfManifest + HttpUtility.UrlEncode(nick) + ".json");
                int vc = SpTo.ManifestViewers(m);
                if (vc > 0)
                {
                    lock (res) res[nick] = vc;
                    hybridCache.Set(key, vc, cacheTime(1));
                }
            }
            catch { }
            finally { ViewerGate.Release(); }
        });

        await Task.WhenAll(tasks);
        return res;
    }

    // ================= Index =================
    [HttpGet, Staticache(manually: true)]
    [Route("sinparty")]
    async public Task<ActionResult> Index(string c, int pg = 1, string rel = null, string search = null)
    {
        if (!string.IsNullOrWhiteSpace(rel))
            return await Related(rel, pg);

        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (pg < 1)
            pg = 1;

        var menuTask = MenuAsync(c, search);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sinparty:v1:{search}:{c}:{pg}"), 5, async e =>
        {
            string json = await GetList(SpTo.ListUrl(c, pg, 24, search));
            var viewers = await ViewersAsync(json);
            var playlists = SpTo.Playlist("sinparty/vidosik", json, viewers);

            if (playlists.Count == 0)
                return pg > 1 ? e.Success((playlists, 0)) : e.Fail("playlists", refresh_proxy: true);

            return e.Success((playlists, SpTo.Pages(json)));
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await menuTask, total_pages: cache.Value.total_pages);
    }

    async Task<List<MenuItem>> MenuAsync(string c, string search)
    {
        string key = ipkey("sinparty:menu:v4");
        List<(string key, string title, List<(string value, string label)> items)> groups = null;

        if (!hybridCache.TryGetValue(key, out groups) || groups == null || groups.Count == 0)
        {
            try
            {
                string fjson = await GetText(SpTo.ApiHost + "/v2/web/live-cams/list/filters");
                groups = SpTo.Filters(fjson);
                if (groups.Count > 0)
                    hybridCache.Set(key, groups, cacheTime(720), true);
            }
            catch { }
        }

        // Menu phu thuoc filters hien tai (toggle) + search -> khong cache MenuItem.
        return SpTo.Menu(host, groups ?? new List<(string, string, List<(string, string)>)>(),
            SpTo.ParseFilters(c), search);
    }

    async Task<ActionResult> Related(string uri, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        string self = uri ?? "";

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"sinparty:rel:{self}"), 10, async e =>
        {
            string json = await GetList(SpTo.ListUrl(null, 1));
            var viewers = await ViewersAsync(json);
            var list = SpTo.Playlist("sinparty/vidosik", json, viewers);
            list.RemoveAll(x => string.Equals(x.bookmark?.href, self, StringComparison.OrdinalIgnoreCase));
            return e.Success((list.Take(12).ToList(), 1));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, null, total_pages: 1);
    }

    // ================= Popup =================
    // API chi tiet bl/<slug> hay tra rong (33B) -> popup dung danh muc filters
    // (moi chip deu mo ra list co item, da do) + lien quan.
    [HttpGet]
    [Route("sinparty/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        var groups = new List<object>();

        var filters = new List<(string key, string title, List<(string value, string label)> items)>();
        try
        {
            string json = await GetText(SpTo.ApiHost + "/v2/web/live-cams/list/filters");
            filters = SpTo.Filters(json);
        }
        catch { }

        foreach (var g in filters.Take(4))
        {
            groups.Add(new
            {
                title = g.title,
                items = g.items.Select(x => new
                {
                    title = x.label,
                    url = $"{host}/sinparty?c={HttpUtility.UrlEncode("f/" + g.key + "/" + x.value)}"
                }).ToList()
            });
        }

        string pageUrl = uri ?? "";

        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Model đang live khác",
                    url = $"{host}/sinparty?rel={HttpUtility.UrlEncode(pageUrl)}",
                    plain = true
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    // ================= Vidosik =================
    [HttpGet, Staticache(manually: true)]
    [Route("sinparty/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (string.IsNullOrWhiteSpace(uri))
            return OnError("stream_links", refresh_proxy: true);

        var variants = await ResolveAsync(uri);
        if (variants.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        if (related)
            return PlaylistResult(new List<PlaylistItem>(), false, null, total_pages: 1);

        string enc = HttpUtility.UrlEncode(uri);

        return Json(new
        {
            qualitys = variants.ToDictionary(k => k.Key, v =>
                $"{host}/sinparty/video.m3u8?uri={enc}&q={HttpUtility.UrlEncode(v.Key)}")
        });
    }

    // uri = URL master HLS (schema moi) hoac "icf:<Nickname>" (schema cu)
    async Task<Dictionary<string, string>> ResolveAsync(string uri)
    {
        if (uri.StartsWith("icf:", StringComparison.OrdinalIgnoreCase))
        {
            string nick = uri.Substring(4);
            string key = ipkey($"sinparty:icf:{nick}");

            if (hybridCache.TryGetValue(key, out Dictionary<string, string> hit) && hit != null && hit.Count > 0)
                return hit;

            string json = await GetText(SpTo.IcfManifest + HttpUtility.UrlEncode(nick) + ".json");
            var v = SpTo.IcfVariants(json, nick);
            if (v.Count > 0)
                hybridCache.Set(key, v, cacheTime(1));

            return v;
        }

        string master = await Playlist(uri);
        return SpTo.Variants(master, uri);
    }

    async Task<string> Playlist(string url)
    {
        string key = ipkey($"sinparty:pl:{url}");
        if (hybridCache.TryGetValue(key, out string hit) && !string.IsNullOrEmpty(hit))
            return hit;

        string text = await GetText(url);
        if (!string.IsNullOrEmpty(text) && text.Contains("#EXTM3U"))
            hybridCache.Set(key, text, cacheTime(2));

        return text;
    }

    [HttpGet]
    [Route("sinparty/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var variants = await ResolveAsync(uri);
        if (variants.Count == 0 || string.IsNullOrEmpty(q) || !variants.TryGetValue(q, out string link))
            return OnError("stream_links", refresh_proxy: true);

        var direct = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", SpTo.ChromeUA),
            ("Referer", SpTo.SiteHost + "/"),
            ("Origin", SpTo.SiteHost)
        ));

        Response.Headers["Cache-Control"] = "no-cache";
        return Redirect(HostStreamProxy(link, direct, force_streamproxy: true));
    }
}
