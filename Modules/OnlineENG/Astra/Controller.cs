using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.Templates;
using Shared.PlaywrightCore;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Astra;

public class AstraController : BaseENGController
{
    const string Site = "https://watched.cv";
    const string ServerId = "astra";

    // slug -> path segment tren box host (xem bang $ trong bundle watched.cv)
    static readonly Dictionary<string, string> Slugs = new(StringComparer.Ordinal)
    {
        ["astra"] = "q",
        ["iris"] = "i",
        ["margiela"] = "g",
        ["kitsune"] = "k",
        ["tanuki"] = "n",
        ["trojan"] = "t"
    };

    sealed record ResolvedStream(string Url, string Quality, List<HeadersModel> Headers);

    public AstraController() : base(ModInit.conf)
    {
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lite/astra")]
    public Task<ActionResult> Index(bool checksearch, long id, long tmdb_id, string imdb_id, string title, string original_title, byte serial, short s = -1, bool rjson = false)
    {
        return ViewTmdb(checksearch, id, tmdb_id, imdb_id, title, original_title, serial, s, rjson, method: "call");
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lite/astra/video")]
    [Route("lite/astra/video.m3u8")]
    public async Task<ActionResult> Video(long id, short s = -1, short e = -1, bool play = false, int srv = 0)
    {
        if (await IsRequestBlocked(rch: false, rch_check: !play))
            return badInitMsg;

        if (id <= 0)
            return OnError();

        var resolved = await Resolve(id, s, e);
        if (resolved == null || resolved.Count == 0)
            return OnError("stream", 502);

        if (play)
        {
            int i = Math.Clamp(srv, 0, resolved.Count - 1);
            return RedirectToPlay(HostStreamProxy(resolved[i].Url, headers: resolved[i].Headers));
        }

        var qualities = new StreamQualityTpl(resolved.Count);
        for (int i = 0; i < resolved.Count; i++)
            qualities.Append(MediaUrl(id, s, e, i), resolved[i].Quality);

        if (qualities.IsEmpty)
            return OnError("stream", 502);

        var first = qualities.Firts();

        return ContentTo(VideoTpl.ToJson(
            "play",
            first.link,
            "English",
            streamquality: qualities,
            vast: init.vast,
            hls_manifest_timeout: 120000,
            httpContext: HttpContext
        ));
    }

    string MediaUrl(long id, short s, short e, int srv)
    {
        string q = $"id={id}&s={s}&e={e}&play=true&srv={srv}";
        return $"{host}/lite/astra/video.m3u8?{q}";
    }

    async Task<List<ResolvedStream>> Resolve(long tmdbId, short season, short episode)
    {
        bool isTv = season > 0;
        string memKey = $"astra:{tmdbId}:{season}:{episode}";
        if (hybridCache.TryGetValue(memKey, out List<ResolvedStream> cached) && cached != null && cached.Count > 0)
            return cached;

        var body = new JObject
        {
            ["mediaType"] = isTv ? "tv" : "movie",
            ["tmdbId"] = tmdbId,
            ["server"] = ServerId
        };
        if (isTv)
        {
            body["season"] = season;
            body["episode"] = episode > 0 ? episode : 1;
        }

        string json = await PostServer(body);
        if (string.IsNullOrWhiteSpace(json) || !json.Contains("\"routes\""))
        {
            // /api/vod/server 503 (site luon tra vay) -> di duong /api/vod/access (can clearance)
            json = await PostAccess(body);
            if (string.IsNullOrWhiteSpace(json))
                json = await PostAccessViaBrowser(body.ToString(Formatting.None));
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            Console.WriteLine($"Astra: empty api response ({memKey})");
            return null;
        }

        JObject root;
        try { root = JObject.Parse(json); }
        catch { return null; }

        var resolved = await ParseAccessStreams(root);
        if (resolved.Count == 0)
        {
            string preview = json.Length > 300 ? json[..300] : json;
            Console.WriteLine($"Astra: no streams ({memKey}): {preview}");
            proxyManager?.Refresh();
            return null;
        }

        hybridCache.Set(memKey, resolved, cacheTime(20));
        proxyManager?.Success();
        Console.WriteLine($"Astra: {resolved.Count} streams ({memKey})");
        return resolved;
    }

    async Task<string> PostServer(JObject body)
    {
        try
        {
            string json = await httpHydra.Post($"{Site}/api/vod/server", body.ToString(Formatting.None), addheaders: apiHeaders(), statusCodeOK: false);
            return string.IsNullOrWhiteSpace(json) ? null : json;
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Astra post server failed");
            return null;
        }
    }

    async Task<string> PostAccess(JObject body)
    {
        try
        {
            var acc = new JObject
            {
                ["kind"] = "vod",
                ["mediaType"] = body.Value<string>("mediaType"),
                ["tmdbId"] = body.Value<long>("tmdbId")
            };
            if (body["season"] != null)
            {
                acc["season"] = body["season"];
                acc["episode"] = body["episode"];
            }
            string json = await httpHydra.Post($"{Site}/api/vod/access", acc.ToString(Formatting.None), addheaders: apiHeaders(), statusCodeOK: false);
            return string.IsNullOrWhiteSpace(json) ? null : json;
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Astra post access failed");
            return null;
        }
    }

    async Task<string> PostAccessViaBrowser(string body)
    {
        if (PlaywrightBrowser.Status == PlaywrightStatus.disabled)
            return null;

        try
        {
            using (var browser = new PlaywrightBrowser(init.priorityBrowser))
            {
                var page = await browser.NewPageAsync(init.plugin, httpHeaders(init)?.ToDictionary(), proxy_data);
                if (page == null)
                    return null;

                await page.GotoAsync($"{Site}/", new() { WaitUntil = Microsoft.Playwright.WaitUntilState.Load, Timeout = 60000 });

                string result = await page.EvaluateAsync<string>(@"async (body) => {
                    try {
                        const b = JSON.parse(body);
                        const acc = { kind: 'vod', mediaType: b.mediaType, tmdbId: b.tmdbId };
                        if (b.season) { acc.season = b.season; acc.episode = b.episode; }
                        let r = await fetch('/api/vod/access', {
                            method: 'POST',
                            headers: { 'content-type': 'application/json' },
                            body: JSON.stringify(acc)
                        });
                        if (r.status === 403) {
                            // clearance needed -> turnstile widget o goc phai duoi; thu bam checkbox
                            const boxes = [...document.querySelectorAll('div')].filter(e => {
                                const cs = getComputedStyle(e);
                                return cs.position === 'fixed' && Number(cs.zIndex) > 100000 && e.getBoundingClientRect().width > 50;
                            });
                            if (boxes.length) {
                                const r2 = boxes[0].getBoundingClientRect();
                                // tuong tac tu phia node se lam o ngoai; o day thu cho cookie
                            }
                        }
                        return await r.text();
                    } catch (e) { return null; }
                }", body);

                return result;
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Astra browser post failed");
            return null;
        }
    }

    async Task<List<ResolvedStream>> ParseAccessStreams(JObject root)
    {
        var list = new List<ResolvedStream>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var access = root["access"] as JObject ?? root;
        var routes = access["routes"] as JObject;
        if (routes == null)
            return list;

        // Thu tu uu tien: astra (q), roi margiela (g) khi astra khong co
        var providerOrder = new[] { "astra", "margiela", "iris" };
        JObject route = null;
        string usedProvider = null;
        foreach (var pid in providerOrder)
        {
            if (routes[pid] is JObject r) { route = r; usedProvider = pid; break; }
        }
        if (route == null)
            return list;

        string ticket = route.Value<string>("ticket") ?? "";
        string path = route.Value<string>("path") ?? "";
        string media = route.Value<string>("media");
        string slug = Slugs.TryGetValue(usedProvider, out var sl) ? sl : "q";

        var allBoxes = access["boxes"] as JArray;
        var boxList = new List<string>();
        if (allBoxes != null)
        {
            foreach (var b in allBoxes)
            {
                string h = b?.ToString();
                if (!string.IsNullOrWhiteSpace(h) && !boxList.Contains(h))
                    boxList.Add(h);
            }
        }

        string edgeBase = "https://watched.cx";
        foreach (var box in boxList)
        {
            string region = box.Split('.')[0];
            string edgeUrl = $"{edgeBase}/{region}/{slug}{path}?server=auto&ticket={Uri.EscapeDataString(ticket)}";
            if (!seen.Add(edgeUrl)) continue;
            try
            {
                string body = await httpHydra.Get(edgeUrl, addheaders: edgeHeaders(), statusCodeOK: false);
                if (string.IsNullOrWhiteSpace(body)) continue;
                var j = JObject.Parse(body);
                if (j.Value<bool?>("ok") != true) continue;
                var streams = j["streams"] as JArray;
                if (streams == null) continue;
                foreach (var st in streams)
                {
                    string kind = st.Value<string>("kind");
                    string url = st.Value<string>("url");
                    if (string.IsNullOrWhiteSpace(url)) continue;
                    string full = url.StartsWith("http") ? url : $"{edgeBase}/{region}/{slug}{url}";
                    if (kind == "hls" || url.Contains("/m/"))
                        full = await ResolvePlaylist(full);
                    if (string.IsNullOrWhiteSpace(full) || !seen.Add(full)) continue;
                    list.Add(new ResolvedStream(full, "auto", edgeHeaders()));
                }
                if (list.Count > 0) break;
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Astra edge call failed {Url}", edgeUrl);
            }
        }
        return list;
    }

    async Task<string> ResolvePlaylist(string url)
    {
        // Neu playlist la decoy (chi tra clip.m2ts), thu lay playlist that tu host da goi
        // bundle watched.cv: sau khi co playlist /m/<id>/ thi player fetch video mp4 grant
        // (vega/astra: mp4 co query grant + ticket), con jycdn/margiela: playlist tra ve stream that.
        try
        {
            string body = await httpHydra.Get(url, addheaders: edgeHeaders(), statusCodeOK: false);
            if (string.IsNullOrWhiteSpace(body)) return url;
            // body hop le la #EXTM3U
            if (body.StartsWith("#EXTM3U") && !body.Contains("decoy/clip.m2ts"))
                return url;
        }
        catch { }
        return url;
    }

    List<HeadersModel> apiHeaders()
    {
        return HeadersModel.Init(
            ("User-Agent", Http.UserAgent),
            ("Accept", "application/json"),
            ("Content-Type", "application/json"),
            ("Origin", Site),
            ("Referer", Site + "/")
        );
    }

    List<HeadersModel> edgeHeaders()
    {
        return HeadersModel.Init(
            ("User-Agent", Http.UserAgent),
            ("Accept", "*/*"),
            ("Referer", Site + "/"),
            ("Origin", Site)
        );
    }
}
