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
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace JavCt;

public class JavCtController : BaseSisiController
{
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 10_000;
    public JavCtController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("javct")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string sort = null, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (pg < 1)
            pg = 1;

        // Popup "Video lien quan": danh sach rieng, khong dinh search/c/sort.
        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        // Gop sort ve dung tap cua context (home + 3 list amateur/uncensored/
        // censored moi co sort that; category/studio/search thi sort la no-op)
        // — TRUOC khi lap vao cache key. Clamp ve null = khong sort.
        sort = JavCtTo.ClampSort(sort, search, c);

        // Bang xep hang `?sort=` cua site KHONG phan trang duoc — moi trang
        // deu ra cung noi dung. Ep ve trang 1 va khoa total_pages de app
        // khong cuon tiep va lap phim.
        string sortUrl = JavCtTo.UriSort(init.host, c, sort);
        if (sortUrl != null)
            pg = 1;

        // Menu fetch chay SONG SONG voi playlist: tong thoi gian la MAX
        // thay vi TONG (JavCt: 15.9s -> xem log `JavCt: menu`).
        var menuTask = MenuAsync(search, sort, c);

        var cache = await InvokeCacheResult(
            ipkey($"javct:{search}:{c}:{sort}:{pg}"),
            10, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await GetPageAsync(
                sortUrl ?? JavCtTo.Uri(init.host, search, c, pg));
            var playlists = JavCtTo.Playlist("javct/vidosik", html ?? "");

            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success(playlists);
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        return PlaylistResult(cache, await menuTask,
            total_pages: sortUrl != null ? 1 : 0);
    }

    // menu = head (phu thuoc search/sort/c, dung lai moi request — rat re)
    //        + base (taxonomy, cache 1 lan, khong phu thuoc context)
    // Cache TAXONOMY (khong cache MenuItem tĩnh) -> nhãn dòng 2 đổi theo c.
    public sealed class TaxPack
    {
        public List<JavCtTo.TaxItem> cats { get; set; }
        public List<JavCtTo.TaxItem> studios { get; set; }
    }

    static List<(string name, string path)> Pairs(IReadOnlyList<JavCtTo.TaxItem> src)
    {
        var res = new List<(string name, string path)>();
        if (src != null)
            foreach (var x in src)
                res.Add((x.name, x.path));
        return res;
    }

    const string TaxKey = "javct:taxonomy:v2";

    async Task<List<MenuItem>> MenuAsync(string search, string sort, string c)
    {
        var menu = JavCtTo.MenuHead(host, search, sort, c);
        TaxPack pack = await MenuTaxAsync();
        menu.AddRange(JavCtTo.Menu(host, Pairs(pack.cats), Pairs(pack.studios), c));
        return menu;
    }

    async Task<TaxPack> MenuTaxAsync()
    {
        if (hybridCache.TryGetValue(ipkey(TaxKey), out TaxPack hit) &&
            hit != null && ((hit.cats != null && hit.cats.Count > 0) || (hit.studios != null && hit.studios.Count > 0)))
            return hit;

        string hostLocal = host;
        if (!await menuLock.WaitAsync(2000))
            return new TaxPack();

        try
        {
            if (hybridCache.TryGetValue(ipkey(TaxKey), out TaxPack hit2) &&
                hit2 != null && ((hit2.cats != null && hit2.cats.Count > 0) || (hit2.studios != null && hit2.studios.Count > 0)))
                return hit2;

            var build = BuildTaxAsync(hostLocal);
            if (build != await Task.WhenAny(build, Task.Delay(MenuFetchBudget)))
                return new TaxPack();

            return await build;
        }
        finally
        {
            menuLock.Release();
        }
    }

    async Task<TaxPack> BuildTaxAsync(string hostLocal)
    {
        long tr = Environment.TickCount64;

        try
        {
            var catsTask = TaxonomiesAsync("/categories", "category");
            var studiosTask = TaxonomiesAsync("/studios", "studio");
            await Task.WhenAll(catsTask, studiosTask);

            var gotCats = await catsTask;
            var gotStudios = await studiosTask;

            if (gotCats.Count > 0 || gotStudios.Count > 0)
            {
                var pack = new TaxPack
                {
                    cats = gotCats.Count > 0 ? ToItems(gotCats) : null,
                    studios = gotStudios.Count > 0 ? ToItems(gotStudios) : null
                };
                hybridCache.Set(ipkey(TaxKey), pack, cacheTime(720), true);
                Console.WriteLine(
                    $"JavCt: menu cats={gotCats.Count} studios={gotStudios.Count}"
                    + $" ({Environment.TickCount64 - tr}ms)");
                return pack;
            }
        }
        catch { }

        Console.WriteLine(
            $"JavCt: menu that bai ({Environment.TickCount64 - tr}ms)");

        return new TaxPack();
    }

    static List<JavCtTo.TaxItem> ToItems(IReadOnlyList<(string name, string path)> src)
    {
        var res = new List<JavCtTo.TaxItem>();
        foreach (var x in src)
            res.Add(new JavCtTo.TaxItem { name = x.name, path = x.path });
        return res;
    }

    async Task<List<(string name, string path)>> TaxonomiesAsync(string page, string kind, int top = int.MaxValue)
    {
        string memKey = ipkey($"javct:tax:{kind}");

        if (hybridCache.TryGetValue(memKey, out List<(string name, string path)> hit) &&
            hit != null && hit.Count > 0)
            return hit;

        string html = await GetPageAsync($"{JavCtTo.SiteHost}{page}");
        var res = JavCtTo.Taxonomies(html, kind, top);
        if (res.Count == 0)
            return res;

        hybridCache.Set(memKey, res, cacheTime(720), true);
        return res;
    }

    async Task<string> GetPageAsync(string url)
    {
        var deadline = DateTime.UtcNow.AddSeconds(14);
        while (DateTime.UtcNow < deadline)
        {
            double left = (deadline - DateTime.UtcNow).TotalSeconds;
            if (left < 1)
                break;

            string page = await RaceGetAsync(url,
                (int)Math.Ceiling(Math.Min(4, left)));

            if (!string.IsNullOrEmpty(page) && page.Length >= 1000)
                return page;
        }

        return null;
    }

    async Task<string> RaceGetAsync(string url, int seconds)
    {
        string a = null, b = null;

        var headers = HeadersModel.Init(
            ("User-Agent", JavCtTo.ChromeUA),
            ("Referer", JavCtTo.SiteHost + "/"),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"));

        var t1 = Task.Run(async () =>
        {
            try
            {
                await httpHydra.GetSpan(url, span =>
                {
                    a = span.ToString();
                }, addheaders: headers);
            }
            catch { }
        });

        var t2 = Task.Run(async () =>
        {
            try
            {
                b = await Http.Get(
                    url,
                    timeoutSeconds: Math.Max(6, seconds),
                    httpversion: init.httpversion,
                    proxy: proxy,
                    headers: headers);
            }
            catch { }
        });

        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (!string.IsNullOrEmpty(a))
                return a;

            if (!string.IsNullOrEmpty(b))
                return b;

            if (t1.IsCompleted && t2.IsCompleted)
                break;

            await Task.Delay(200);
        }

        return !string.IsNullOrEmpty(a) ? a : b;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javct/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        // Get detail page (cached by the controller’s GetPageAsync)
        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : JavCtTo.SiteHost + "/" + uri.Trim('/');

        string page = await GetPageAsync(pageUrl);
        if (string.IsNullOrEmpty(page))
            return OnError("stream_links", refresh_proxy: true);

        // List servers without resolving
        var servers = JavCtTo.GetDetailServers(page);
        if (servers == null)
            return OnError("stream_links", refresh_proxy: true);

        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (label, episode) in servers)
        {
            // Decide the route – all = /javct/video?uri=…&q=…
            dict[label] = $"{host}/javct/video?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(label)}";
        }

        var recomends = await RecomendsAsync(pageUrl, page);
        if (related)
            return PlaylistResult(recomends, false, null, total_pages: 1);

        return Json(new { qualitys = dict, recomends });
    }

    // /ajax/relatedAjax theo filmId cua trang detail -> playlist "tiep theo" (cache 20 phut)
    async Task<List<PlaylistItem>> RecomendsAsync(string pageUrl, string page)
    {
        string memKey = ipkey($"javct:rel:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> cache) && cache != null)
            return cache;

        var (filmId, _, _) = JavCtTo.GetDetailTokens(page);
        if (string.IsNullOrEmpty(filmId))
            return new List<PlaylistItem>();

        string json = await JavCtTo.RelatedAsync(pageUrl, filmId);
        var rec = JavCtTo.RelatedPlaylist("javct/vidosik", json);
        if (rec == null)
            rec = new List<PlaylistItem>();

        foreach (var pl in rec)
        {
            if (pl?.video != null && !pl.video.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                pl.video = $"{host}/{pl.video.TrimStart('/')}";
        }

        if (rec.Count > 0)
            hybridCache.Set(memKey, rec, cacheTime(20));

        return rec;
    }

    // POST /ajax/player {episode=0, filmId=data-source, pt=__pt} ->
    // {player_enc xor __pk | player} -> iframe embed (playmogo/dood).
    // Giai doan 1: tra link embed; giai ma dood -> m3u8 lam sau.
    async Task<Dictionary<string, string>> ResolveAsync(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : JavCtTo.SiteHost + "/v/" + uri.Trim('/');

        string memKey = ipkey($"javct:view:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out Dictionary<string, string> cache) &&
            cache != null && cache.Count > 0)
            return cache;

        string page = await GetPageAsync(pageUrl);
        if (string.IsNullOrEmpty(page))
            return null;

        var ds = Regex.Match(page, @"data-source\s*=\s*[""']([^""']+)[""']",
            RegexOptions.IgnoreCase);
        var pt = Regex.Match(page, @"window\.__pt\s*=\s*[""']([^""']+)[""']");
        var pk = Regex.Match(page, @"window\.__pk\s*=\s*[""']([^""']+)[""']");

        if (!ds.Success || !pt.Success)
        {
            return null;
        }

        string pkVal = pk.Success ? pk.Groups[1].Value : "";

        // 3 nut server FL/US/PM: cung filmId (data-source), khac episode
        // (data-id). Resolve song song tung server, nhan theo ten nut.
        var servers = new List<(string label, string episode)>();
        foreach (Match b in Regex.Matches(page,
            @"<button\b[^>]*\bdata-id\s*=\s*[""']([^""']+)[""'][^>]*>(.*?)</button\s*>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string label = Regex.Replace(b.Groups[2].Value, "<[^>]+>", " ").Trim();
            if (label.Length > 12)
                label = label.Substring(0, 12);
            if (string.IsNullOrEmpty(label))
                label = "S" + (servers.Count + 1);

            // Giu CA 2 nhanh a/b: nhan trung thi danh so (FL, FL 2...).
            // Moi POST xoay pt 1 vong nen resolve TUAN TU theo thu tu nut.
            string key = label;
            int dup = 2;
            while (servers.Exists(s => s.label == key))
                key = label + " " + (dup++);

            servers.Add((key, b.Groups[1].Value));
        }

        // Player mac dinh (fakeplayer playbox): episode = filmId, khong co data-id.
        // Thuong la DD (dood, song dai) - uu tien resolve TRUOC lam mac dinh.
        // Phim cu chet key se tra "We are updating" (khong iframe) -> tu skip.
        // episode=0 tra E_TOK_MISS, khong dung.
        // Moi POST xoay pt 1 vong nen resolve TUAN TU theo thu tu nut.
        for (int i = 0; i < servers.Count; i++)
        {
            if (string.Equals(servers[i].label, "DD", StringComparison.OrdinalIgnoreCase))
            {
                int n = 2;
                string nk = "DD " + (n++);
                while (servers.Exists(s => s.label == nk)) nk = "DD " + (n++);
                servers[i] = (nk, servers[i].episode);
            }
        }
        servers.Insert(0, ("DD", ds.Groups[1].Value));


        // pt/pk DUNG 1 LAN: response tra next_pt/next_pk cho request KE
        // TIEP. POST song song cung pt thi chi cai dau song (403
        // E_TOK_MISS). Nen resolve TUAN TU, chuyen pt/pk qua tung server.
        var links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string curPt = pt.Groups[1].Value, curPk = pkVal;

        foreach (var (label, episode) in servers)
        {
            var (packed, nextPt, nextPk) = await ResolveServerAsync(
                pageUrl, ds.Groups[1].Value, episode, curPt, curPk, label);


            if (!string.IsNullOrEmpty(packed) && !links.ContainsKey(label))
                links.TryAdd(label, packed);

            if (!string.IsNullOrEmpty(nextPt))
                curPt = nextPt;
            if (!string.IsNullOrEmpty(nextPk))
                curPk = nextPk;
        }

        if (links.Count == 0)
            return null;

        hybridCache.Set(memKey, links, cacheTime(10));
        return links;
    }

    // 1 server: POST episode -> player_enc xor -> embed -> dood mp4.
    // Tra (packed, nextPt, nextPk) de noi pt/pk cho server ke tiep.
    async Task<(string packed, string nextPt, string nextPk)> ResolveServerAsync(
        string pageUrl, string filmId, string episode, string pt, string pk, string label)
    {
        // javct.net mo direct (detail + ajax deu 200 direct) - POST direct truoc,
        // proxy fallback sau (proxy SIN hay timeout).
        string api = null;
        var postHeaders = HeadersModel.Init(
            ("User-Agent", JavCtTo.ChromeUA),
            ("Referer", pageUrl),
            ("Origin", JavCtTo.SiteHost),
            ("X-Requested-With", "XMLHttpRequest"));
        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>()
            {
                ["episode"] = episode,
                ["filmId"] = filmId,
                ["pt"] = pt
            });

            api = await Http.Post(
                JavCtTo.PlayerApi,
                content,
                timeoutSeconds: Math.Max(15, init.httptimeout),
                headers: postHeaders,
                httpversion: init.httpversion,
                statusCodeOK: true,
                disposeData: true);
        }
        catch { api = null; }
        if (string.IsNullOrEmpty(api))
        {
            try
            {
                using var content2 = new FormUrlEncodedContent(new Dictionary<string, string>()
                {
                    ["episode"] = episode,
                    ["filmId"] = filmId,
                    ["pt"] = pt
                });

                api = await Http.Post(
                    JavCtTo.PlayerApi,
                    content2,
                    timeoutSeconds: Math.Max(15, init.httptimeout),
                    headers: postHeaders,
                    proxy: proxy,
                    httpversion: init.httpversion,
                    statusCodeOK: true,
                    disposeData: true);
            }
            catch
            {
                return (null, null, null);
            }
        }

        if (string.IsNullOrEmpty(api))
        {
            return (null, null, null);
        }


        Console.WriteLine($"[JavCt/DBG] POST player: {(api?.Length ?? 0)}b raw={(api?.Length > 120 ? api.Substring(0, 120) : api)}");
        string playerHtml = null, nextPt = null, nextPk = null;
        try
        {
            var doc = System.Text.Json.JsonDocument.Parse(api);
            var root = doc.RootElement;

            if (root.TryGetProperty("error", out var err) &&
                err.ValueKind != System.Text.Json.JsonValueKind.Null &&
                err.ToString().Length > 0)
            {
                return (null, null, null);
            }

            if (root.TryGetProperty("next_pt", out var npt) &&
                npt.ValueKind == System.Text.Json.JsonValueKind.String)
                nextPt = npt.GetString();

            if (root.TryGetProperty("next_pk", out var npk) &&
                npk.ValueKind == System.Text.Json.JsonValueKind.String)
                nextPk = npk.GetString();

            if (root.TryGetProperty("player_enc", out var enc) &&
                enc.ValueKind == System.Text.Json.JsonValueKind.String &&
                enc.GetString().Length > 0)
            {
                // Giong JS: xor bang pk HIEN TAI (trang hoac next_pk cua
                // server truoc), khong phai next_pk cua response nay.
                playerHtml = JavCtTo.XorDecrypt(enc.GetString(), pk);
            }
            else if (root.TryGetProperty("player", out var pl))
            {
                playerHtml = pl.ToString();
            }
        }
        catch
        {
            return (null, null, null);
        }

        string embed = JavCtTo.EmbedUrl(playerHtml);
        Console.WriteLine($"[JavCt/DBG] playerHtml={(playerHtml?.Length ?? 0)}b embed={embed}");
        if (string.IsNullOrEmpty(embed))
        {
            // DD tra thang <video><source src=...> thay vi iframe -> dung luon.
            string media = JavCtTo.MediaUrl(playerHtml);
            if (!string.IsNullOrEmpty(media))
                return (media + "\n" + pageUrl, nextPt, nextPk);
            return (null, nextPt, nextPk);
        }

        // DoodStream: embed -> mp4 + referer per-video (F5). Link mp4 phai
        // di route video.mp4 (tra qua .m3u8 la "no EXTM3U delimiter").
        var (mp4, referer) = await JavCtTo.DoodSourceAsync(embed);
        if (!string.IsNullOrEmpty(mp4))
            return (mp4 + "\n" + referer, nextPt, nextPk);

        // Khong phai dood (ryderjet...): packer base36 -> hls (F1).
        // Embed fetch DIRECT truoc (token bind IP phai cung IP voi stream direct).
        // Truoc fetch qua proxy nhung stream direct -> lech IP/timeout.
        // Nhanh chet (nhu FL #B: 5KB, khong packer/links) -> skip, giu nhanh song.
        try
        {
            string embedHtml = await Http.Get(
                embed,
                timeoutSeconds: 12,
                headers: HeadersModel.Init(
                    ("User-Agent", JavCtTo.ChromeUA),
                    ("Referer", pageUrl)),
                httpversion: init.httpversion);

            var masters = JavCtTo.StreamHgMasters(embedHtml, pageUrl);
            // Probe lan luot: hls3 (*.site/*.shop) 403 "Website Access Blocked" theo IP,
            // hls2 (cdn-centaurus) van 200 -> giu cai dau tien that su tra #EXTM3U.
            foreach (string m in masters)
            {
                string probe = await JavCtTo.CffiGet(m, embed, 6);
                if (string.IsNullOrEmpty(probe) || probe.IndexOf("#EXTM3U", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    Console.WriteLine($"[JavCt/DBG] StreamHg master dead: {m}");
                    continue;
                }
                return (m + "\n" + embed, nextPt, nextPk);
            }

            try
            {
                string embedHtml2 = await Http.Get(
                    embed,
                    timeoutSeconds: 12,
                    headers: HeadersModel.Init(
                        ("User-Agent", JavCtTo.ChromeUA),
                        ("Referer", pageUrl)),
                    proxy: proxy,
                    httpversion: init.httpversion);

                string master2 = JavCtTo.StreamHgMaster(embedHtml2, pageUrl);
                if (!string.IsNullOrEmpty(master2))
                    return (master2 + "\n" + embed, nextPt, nextPk);
            }
            catch { }
        }
        catch { }

        // F4 (f4s.top/f4stream/f4scdn): embed -> data-api -> master m3u8.
        // Do 2026-10-31: site tra embed f4scdn.com (truoc chi check f4s.top/f4stream
        // nen nhanh F4 bi bo qua -> 503), va CDN edge 403 neu thieu Origin f4scdn.com.
        if (embed.IndexOf("f4s.top", StringComparison.OrdinalIgnoreCase) >= 0 ||
            embed.IndexOf("f4stream", StringComparison.OrdinalIgnoreCase) >= 0 ||
            embed.IndexOf("f4scdn", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            string f4 = await JavCtTo.CffiF4Async(embed, Math.Min(10, init.httptimeout));
            if (string.IsNullOrEmpty(f4))
                f4 = await JavCtTo.F4SourceAsync(embed);
            Console.WriteLine($"[JavCt/DBG] F4 result={(f4?.Length > 0 ? f4.Substring(0, Math.Min(140, f4.Length)) : "NULL")}");
            if (!string.IsNullOrEmpty(f4))
                return (f4 + "\n" + embed, nextPt, nextPk);
        }

        // UPN/PP (player.upn.one/#id): API hex + AES (F2).
        if (embed.IndexOf("upn.one", StringComparison.OrdinalIgnoreCase) >= 0 ||
            embed.IndexOf("strp2p.com", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            var (upn, upnRef) = await JavCtTo.UpnSourceAsync(embed);
            if (!string.IsNullOrEmpty(upn))
                return (upn + "\n" + upnRef, nextPt, nextPk);
        }

        // Playmate (playmate.to/embed/id): POST /api/s -> sx (F4).
        if (embed.IndexOf("playmate.to", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            string pm = await JavCtTo.PlaymateSourceAsync(embed);
            if (!string.IsNullOrEmpty(pm))
                return (pm + "\n" + embed, nextPt, nextPk);
        }

        return (null, nextPt, nextPk);
    }

    [HttpGet]
    [Route("javct/video")]
    [Route("javct/video.m3u8")]
    [Route("javct/video.mp4")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        // Get detail page (cached)
        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri
            : JavCtTo.SiteHost + "/" + uri.Trim('/');

        string page = await GetPageAsync(pageUrl);
        if (string.IsNullOrEmpty(page))
            return OnError("stream_links", refresh_proxy: true);

        // Tokens for the page
        var (filmId, pt, pk) = JavCtTo.GetDetailTokens(page);
        if (string.IsNullOrEmpty(filmId) || string.IsNullOrEmpty(pt))
            return OnError("stream_links", refresh_proxy: true);

        // Servers
        var servers = JavCtTo.GetDetailServers(page);
        var pick = servers?.FirstOrDefault(x =>
            string.Equals(x.label, q, StringComparison.OrdinalIgnoreCase));
        if (pick == null || string.IsNullOrEmpty(pick.Value.episode))
            return OnError("stream_links", refresh_proxy: true);

        // Resolve only the chosen server (reuse existing logic)
        var (packed, nextPt, nextPk) = await ResolveServerAsync(
            pageUrl, filmId, pick.Value.episode, pt, pk, pick.Value.label);

        if (string.IsNullOrEmpty(packed))
            return OnError("stream_links", refresh_proxy: true);

        // Cache pack: F4 token song 5 phut (expires_in:300) -> cache 4 phut;
        // server khac 10 phut.
        string streamKey = ipkey($"javct:pack:{uri}:{q}");
        int packMin = q != null && q.StartsWith("F4", StringComparison.OrdinalIgnoreCase) ? 4 : 10;
        hybridCache.Set(streamKey, packed, cacheTime(packMin), true);

        // Cache giu "url\nreferer" (F5): referer per-video, khong gop chung.
        string link = packed, referer = JavCtTo.SiteHost + "/";
        int nl = packed.IndexOf('\n');
        if (nl > 0)
        {
            link = packed.Substring(0, nl);
            referer = packed.Substring(nl + 1);
        }

        // CDN F4 (*.f4scdn.com) 403 neu thieu Origin (do 2026-10-31).
        var direct = link.IndexOf("f4scdn.com", StringComparison.OrdinalIgnoreCase) >= 0
            ? httpHeaders(init, HeadersModel.Init(("referer", referer), ("origin", "https://f4scdn.com")))
            : httpHeaders(init, HeadersModel.Init(("referer", referer)));
        return Redirect(HostStreamProxy(link, direct));
    }

    #region info (popup long-press) — chip dien vien/the loai/hang/nhan + "Lien quan"
    // Route sisi.js goi: GET javct/genres?uri=<uri detail>.
    // Popup phai NHANH: cache chip 360 phut, khong fetch > 1 trang.
    [HttpGet]
    [Route("javct/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri : JavCtTo.SiteHost + "/" + uri.Trim('/');

        // Chong SSRF: chi fetch host cua site.
        if (!pageUrl.Contains("javct.net", StringComparison.OrdinalIgnoreCase))
            return Json(new { items = new object[0], groups = new object[0] });

        string memKey = ipkey($"javct:info:{uri}");
        if (hybridCache.TryGetValue(memKey,
            out List<(string kind, string slug, string name)> hit)
            && hit != null && hit.Count > 0)
        {
            return InfoResult(hit, uri);
        }

        string html = await GetPageAsync(pageUrl);
        var chips = JavCtTo.Chips(html ?? "");

        if (chips.Count > 0)
            hybridCache.Set(memKey, chips, cacheTime(360));

        return InfoResult(chips, uri);
    }

    ActionResult InfoResult(List<(string kind, string slug, string name)> chips, string uri)
    {
        var groups = new List<object>();

        // Thu tu nguoi -> phan loai: Dien vien, The loai, Hang phim, Nhan.
        // Nhom rong bi bo han.
        foreach (string kind in new[] { "model", "cat", "studio", "label" })
        {
            var items = chips?.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/javct?c={JavCtTo.KindPath(kind)}/{HttpUtility.UrlEncode(x.slug)}"
            }).ToList();

            if (items == null || items.Count == 0)
                continue;

            groups.Add(new { title = JavCtTo.KindTitle(kind), items });
        }

        // "Lien quan" = 1 muc plain tro ?rel= (khong nhoi list phim vao popup).
        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Video liên quan",
                    plain = true,
                    url = $"{host}/javct?rel={HttpUtility.UrlEncode(uri)}"
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"javct:rel:{rel}"), 180, async e =>
        {
            string url = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? rel : JavCtTo.SiteHost + "/" + rel.Trim('/');

            string html = await GetPageAsync(url);
            var (filmId, _, _) = JavCtTo.GetDetailTokens(html);
            if (string.IsNullOrEmpty(filmId))
                return e.Success((new List<PlaylistItem>(), 0));

            string json = await JavCtTo.RelatedAsync(url, filmId);
            var playlists = JavCtTo.RelatedPlaylist("javct/vidosik", json);

            if (playlists == null || playlists.Count == 0)
                return e.Success((new List<PlaylistItem>(), 0));

            return e.Success((playlists, 1));
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        var menu = new List<Shared.Models.SISI.Base.MenuItem>()
        {
            new Shared.Models.SISI.Base.MenuItem()
            {
                title = "Tìm kiếm",
                search_on = "search_on",
                playlist_url = host.TrimEnd('/') + "/javct"
            }
        };

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, menu, total_pages: 1);
    }
    #endregion
}
