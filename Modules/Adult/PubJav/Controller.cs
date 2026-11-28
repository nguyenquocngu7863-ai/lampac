using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using Shared.Services.HTTP;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;

namespace PubJav;

public class PubJavController : BaseSisiController
{
    public PubJavController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("pubjav")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        // Popup long-press: muc "Lien quan" tro ?rel=<uri detail>.
        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        var cache = await InvokeCacheResult(ipkey($"pubjav:{search}:{c}:{pg}"), 10, jsonContext.ListPlaylistItem, async e =>
        {
            string page = await GetPageAsync(PubJavTo.Uri(init.host, search, c, pg));
            var playlists = PubJavTo.Playlist("pubjav/vidosik", page);

            // Search ma khong co ket qua (site chi index slug tieng Anh,
            // ten Nhap dien se ra 0 phim) -> `success` + list rong de app
            // hien "khong co ket qua", khong phai loi.
            if (playlists.Count == 0 && !string.IsNullOrWhiteSpace(search))
                return e.Success(new List<PlaylistItem>());

            if (playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: string.IsNullOrEmpty(search));

            return e.Success(playlists);
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        return PlaylistResult(cache, await MenuAsync(search, c));
    }

    // ================= MENU (danh muc) =================

    // Menu mang 627 muc (315 genre + 312 studio) nen dung `hybridCache` 12h
    // va chi tao lai 1 lan; neu khong cache thi phai FETCH.
    async Task<List<MenuItem>> MenuAsync(string search, string c)
    {
        // Base (taxonomy + Chất lượng + Năm) context-free -> cache 1 lần.
        string memKey = ipkey("pubjav:menu3");

        List<MenuItem> baseMenu = null;
        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) &&
            hit != null && hit.Count > 0)
        {
            baseMenu = hit;
        }
        else
        {
            string hostLocal = host;
            try
            {
                var genresTask = TaxonomiesAsync("genres", "genre/");
                var studiosTask = TaxonomiesAsync("studios", "studio/");
                await Task.WhenAll(genresTask, studiosTask);

                var g = await genresTask;
                var s = await studiosTask;

                if (g.Count > 0 || s.Count > 0)
                {
                    baseMenu = PubJavTo.Menu(hostLocal, g, s);
                    hybridCache.Set(memKey, baseMenu, cacheTime(720), true);
                }
            }
            catch { }

            if (baseMenu == null)
                baseMenu = PubJavTo.Menu(hostLocal, null, null);
        }

        // Head (dòng 1 + 2) dựng lại mỗi request — rẻ, phụ thuộc search/c.
        var menu = PubJavTo.MenuHead(host, search, c);
        if (baseMenu != null)
            menu.AddRange(baseMenu);
        return menu;
    }

    async Task<List<(string slug, string name)>> TaxonomiesAsync(string page, string prefix)
    {
        string memKey = ipkey($"pubjav:tax:{page}");

        if (hybridCache.TryGetValue(memKey, out List<(string slug, string name)> hit) &&
            hit != null && hit.Count > 0)
            return hit;

        string html = await GetPageAsync($"{PubJavTo.SiteHost}/{page}");
        var res = PubJavTo.Taxonomies(html, prefix);
        if (res.Count == 0)
            return res;

        // inmemory: List<ValueTuple> qua file cache co the doc lai khong duoc
        // (giong menu), giu object song trong memory la chac nhat.
        hybridCache.Set(memKey, res, cacheTime(720), true);
        return res;
    }

    // ================= INFO POPUP (long-press) =================

    // Tra { items, groups } cho SISI/plugins/sisi.js (menu nhan giu).
    // 1 fetch detail -> parse chip (Studio/Director/Label/Dien vien/The loai)
    // + khoi "You May Also Like?" lam "Lien quan".
    [HttpGet]
    [Route("pubjav/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string pageUrl = PubJavTo.NormalizePageUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return Json(new { items = new object[0], groups = new object[0] });

        string memKey = ipkey($"pubjav:info:{pageUrl}");

        if (hybridCache.TryGetValue(memKey,
            out (List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel) hit)
            && hit.chips != null)
        {
            return InfoResult(hit.chips, hit.rel);
        }

        string html = await GetPageAsync(pageUrl);
        if (string.IsNullOrEmpty(html))
            return Json(new { items = new object[0], groups = new object[0] });

        var chips = PubJavTo.Chips(html);
        var rel = PubJavTo.PlaylistRelated("pubjav/vidosik", html);

        if (chips.Count > 0 || rel.Count > 0)
            hybridCache.Set(memKey, (chips, rel), cacheTime(360));

        return InfoResult(chips, rel);
    }

    ActionResult InfoResult(List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel)
    {
        string uri = Request.Query["uri"].ToString();
        var groups = new List<object>();

        // Thu tu nhom: nguoi -> nha san xuat -> phan loai (bo han nhom rong).
        foreach (var (kind, title) in new[]
        {
            ("actor", "Diễn viên"),
            ("studio", "Nhà sản xuất"),
            ("director", "Đạo diễn"),
            ("label", "Nhãn"),
            ("genre", "Thể loại")
        })
        {
            var items = chips?.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/pubjav?c={kind}/{HttpUtility.UrlEncode(x.slug)}"
            }).ToList();

            if (items == null || items.Count == 0)
                continue;

            groups.Add(new { title, items });
        }

        if (rel != null && rel.Count > 0)
        {
            groups.Add(new
            {
                title = "Liên quan",
                items = new[]
                {
                    new
                    {
                        title = "Video liên quan",
                        plain = true,
                        url = $"{host}/pubjav?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    // Route list 1 trang cho `?rel=`. LUAT: total_pages = 1 (KHONG phai 0 —
    // 0 = "con trang vo han" => app nap lap mai), pg > 1 tra list rong.
    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        string pageUrl = PubJavTo.NormalizePageUrl(rel);
        if (string.IsNullOrEmpty(pageUrl))
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"pubjav:rel:{pageUrl}"), 180, async e =>
        {
            string html = await GetPageAsync(pageUrl);
            var playlists = PubJavTo.PlaylistRelated("pubjav/vidosik", html);

            if (playlists.Count == 0)
                return e.Fail("playlists");

            return e.Success((playlists, 1));
        });

        if (!cache.IsSuccess)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(null, null), total_pages: 1);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("pubjav/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        // §11c2: /vidosik CHI LIET KE (1 fetch detail + Servers()), KHONG
        // POST /ajax/player. POST chain (IframesAsync) cham va token noi tiep
        // nen lam popup mat 10-20s. Loai kind suy tu label (KindByLabel).
        string pageUrl = PubJavTo.NormalizePageUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return OnError("stream_links", refresh_proxy: true);

        string listKey = ipkey($"pubjav:servers:{pageUrl}");
        Dictionary<string, string> labels = null;
        if (hybridCache.TryGetValue(listKey, out Dictionary<string, string> hit)
            && hit != null && hit.Count > 0)
        {
            labels = hit;
        }
        else
        {
            string detail = await GetPageAsync(pageUrl);
            var (filmId, pt, pk) = PubJavTo.Tokens(detail);
            if (string.IsNullOrEmpty(filmId))
                return OnError("stream_links", refresh_proxy: true);
            labels = PubJavTo.Servers(detail, filmId);
            if (labels == null || labels.Count == 0)
                return OnError("stream_links", refresh_proxy: true);
            labels = FilterSupported(labels);
            hybridCache.Set(listKey, labels, cacheTime(15));
        }

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in labels)
        {
            string kind = PubJavTo.KindByLabel(kv.Key);
            result[kv.Key] = StreamRoute(uri, kv.Key, kind);
        }

        // Warm-up nen: chay IframesAsync (POST chain) + resolve server tot
        // nhat de khi bam an lien <1s. Khong await.
        _ = Task.Run(async () =>
        {
            try
            {
                var iframes = await IframesAsync(uri);
                if (iframes == null) return;
                var warm = iframes
                    .Where(s => PubJavTo.Priority(s.Label) <= 2)
                    .OrderBy(s => PubJavTo.Priority(s.Label))
                    .Take(2);
                foreach (var s in warm)
                    await StreamAsync(uri, s, 12000);
            }
            catch { }
        });

        if (rch?.enable == true)
            return OnResult(result);

        var recomends = await RecomendsAsync(uri);
        if (related)
            return PlaylistResult(recomends, false, null, total_pages: 1);

        return Json(new { qualitys = result, recomends });
    }

    // Khoi "You May Also Like" cua trang detail -> playlist "tiep theo" trong player
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return new List<PlaylistItem>();

        string pageUrl = PubJavTo.NormalizePageUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return new List<PlaylistItem>();

        string memKey = ipkey($"pubjav:rec:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> hit) && hit != null)
            return hit;

        string html = await GetPageAsync(pageUrl);
        var rec = PubJavTo.PlaylistRelated("pubjav/vidosik", html);

        foreach (var p in rec)
        {
            if (!string.IsNullOrEmpty(p.video) && !p.video.StartsWith("http"))
                p.video = host + "/" + p.video.TrimStart('/');
        }

        if (rec.Count > 0)
            hybridCache.Set(memKey, rec, cacheTime(20));

        return rec;
    }

    static Dictionary<string, string> FilterSupported(Dictionary<string, string> labels)
    {
        var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in labels)
            if (PubJavTo.IsSupported(kv.Key)) r[kv.Key] = kv.Value;
        return r;
    }

    // App bo sau ~30s (thuc te 18s) nen phan trong deadline 22s.
    [HttpGet]
    [Route("pubjav/video.mp4")]
    [Route("pubjav/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q, string srv = null)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        // §11c2: srv (hoac q cu) la server user bam. IframesAsync da duoc
        // warm-up nen trong /vidosik (cache 20p) nen day an nhanh.
        string label = !string.IsNullOrEmpty(srv) ? srv : q;
        var servers = await IframesAsync(uri);
        if (servers == null || servers.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        // Thu `q` user chon truoc, fail thi tu thu server cung dang con lai.
        // KHONG fallback cheo dang: app chon player theo duoi url, tra mp4
        // qua route .m3u8 se ra "no EXTM3U delimiter".
        var ordered = Order(servers, q);
        if (ordered.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        long deadline = Environment.TickCount64 + 22000;

        foreach (var server in ordered)
        {
            long left = deadline - Environment.TickCount64;
            if (left < 3000)
                break;

            var (url, referer) = await StreamAsync(uri, server, (int)Math.Min(left, 12000));
            if (string.IsNullOrEmpty(url))
                continue;

            return Redirect(HostStreamProxy(url, StreamHeaders(server, referer)));
        }

        return OnError("stream_links", refresh_proxy: true);
    }

    // ================= IFRAME (dung chung cho vidosik + video) =================

    // 1 lan fetch detail + N lan POST /ajax/player (noi tiep next_pt) cho ra
    // iframe cua tat ca server. Token pt chi dung MOT LAN nen phai noi tiep,
    // dung lai pt cu se ra 403.
    public async Task<List<PubJavServer>> IframesAsync(string uri)
    {
        string pageUrl = PubJavTo.NormalizePageUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return null;

        string memKey = ipkey($"pubjav:iframe:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PubJavServer> hit) &&
            hit != null && hit.Count > 0)
            return hit;

        SemaphorManager semaphore = null;
        if (rch?.enable != true)
        {
            semaphore = new SemaphorManager($"pubjav:iframe:{pageUrl}", TimeSpan.FromSeconds(20));
            if (!await semaphore.WaitAsync())
                return null;
        }

        try
        {
            if (hybridCache.TryGetValue(memKey, out List<PubJavServer> current) &&
                current != null && current.Count > 0)
                return current;

            string detail = await GetPageAsync(pageUrl);
            var (filmId, pt, pk) = PubJavTo.Tokens(detail);
            if (string.IsNullOrEmpty(filmId) || string.IsNullOrEmpty(pt))
                return null;

            var episodes = PubJavTo.Servers(detail, filmId);
            if (episodes.Count == 0)
                return null;

            var result = new List<PubJavServer>();
            foreach (var (label, episode) in episodes)
            {
                if (!PubJavTo.IsSupported(label))
                    continue;

                string json = await PostPlayerAsync(pageUrl, filmId, episode, pt);
                var (html, nextPt, nextPk) = PubJavTo.DecryptResponse(json, pk);

                if (!string.IsNullOrEmpty(nextPt) && !string.IsNullOrEmpty(nextPk))
                {
                    pt = nextPt;
                    pk = nextPk;
                }

                string iframe = PubJavTo.IframeUrl(html);
                string kind = PubJavTo.Kind(iframe);
                if (string.IsNullOrEmpty(iframe) || string.IsNullOrEmpty(kind))
                    continue;

                result.Add(new PubJavServer()
                {
                    Label = label,
                    Kind = kind,
                    Iframe = iframe
                });
            }

            if (result.Count == 0)
                return null;

            result = Order(result, null);
            proxyManager?.Success();
            hybridCache.Set(memKey, result, cacheTime(20));
            return result;
        }
        finally
        {
            semaphore?.Release();
        }
    }

    // ================= RESOLVE =================

    public async Task<(string url, string referer)> StreamAsync(
        string uri, PubJavServer server, int maxTime)
    {
        string memKey = ipkey($"pubjav:stream:{uri}:{server.Label}");

        if (hybridCache.TryGetValue(memKey, out (string url, string referer) hit) &&
            !string.IsNullOrEmpty(hit.url))
            return hit;

        string url = null;
        string referer = null;

        if (PubJavTo.IsUpn(server.Iframe))
        {
            // US/PP: `.../#<id>` -> GET /api/v1/video?id= -> hex -> AES-CBC
            var upn = await PubJavTo.UpnResolveAsync(server.Iframe,
                Math.Min(maxTime, 10));

            url = upn.url;
            referer = upn.referer;
        }
        else if (PubJavTo.IsPlaymate(server.Iframe))
        {
            // PM: POST /api/s {"c":id} -> `sx` = master .txt
            var pm = await PubJavTo.PlaymateResolveAsync(server.Iframe,
                Math.Min(maxTime, 10));

            url = pm.url;
            referer = pm.referer;
        }
        else if (PubJavTo.IsF4(server.Iframe))
        {
            // F4: embed -> data-api -> JSON url (khong phai packer StreamHg).
            // Token theo IP nen resolve direct (CurlGet).
            url = await PubJavTo.F4SourceAsync(server.Iframe,
                PubJavTo.SiteHost + "/", Math.Min(maxTime, 10));
            referer = server.Iframe;
        }
        else if (server.Kind == "hls")
        {
            // FL/SW: trang player StreamHG, giai packer -> `var links`
            string player = PubJavTo.StreamHgUrl(server.Iframe);
            string html = await PubJavTo.CurlGetRetry(player, PubJavTo.SiteHost + "/",
                null, 2, Math.Min(maxTime, 10));

            var masters = PubJavTo.StreamHgMasters(html, player);
            url = await PubJavTo.FirstWorkingMaster(masters, Math.Min(maxTime, 8));
            referer = PubJavTo.HostOf(player) + "/";
        }
        else if (server.Iframe.IndexOf("strtape", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 server.Iframe.IndexOf("streamtape", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            // ST: trang player Streamtape -> `get_video` -> 302 sang .mp4
            string html = await PubJavTo.CurlGetRetry(server.Iframe, PubJavTo.SiteHost + "/",
                null, 2, Math.Min(maxTime, 10));

            string api = PubJavTo.StreamtapeUrl(html);
            if (!string.IsNullOrEmpty(api))
                url = await PubJavTo.CurlFinalUrl(api, PubJavTo.SiteHost + "/",
                    Math.Min(maxTime, 8));
        }
        else
        {
            // DD: cong thuc DoodStream — referer PHAT sinh theo tung video
            var dood = await PubJavTo.DoodSourceAsync(server.Iframe,
                PubJavTo.SiteHost + "/", Math.Min(maxTime, 10));

            url = dood.url;
            referer = dood.referer;
        }

        // KHONG check duoi file: URL cua DoodStream khong co `.mp4`
        // (`.../cloudatacdn.com/<hash>/<token>`) du CDN tra `Content-Type:
        // video/mp4`. Check `IsMedia` o day se loai nham server DD.
        if (string.IsNullOrEmpty(url) ||
            !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return (null, null);

        // Server mp4 (ST/DD) co the chet san tren upstream — mot so phim
        // tra `{"status":500,"msg":"Sorry, error on our side!"}`. Probe 1KB
        // de lo, app fallback duoc sang server mp4 con lai.
        if (server.Kind == "mp4" &&
            !await PubJavTo.ProbeMediaAsync(url, referer, Math.Min(maxTime, 6)))
        {
            Console.WriteLine($"PubJav: dead media {server.Label}");
            return (null, null);
        }

        // Link co token ngan han -> cache 1 phut, khong cache 10 phut
        hybridCache.Set(memKey, (url, referer), cacheTime(1));
        return (url, referer);
    }

    // Server user chon luon len dau, con lai giu thu tu do do duoc.
    // KHONG lay thu tu xuat hien tren trang HTML: no khong phai thu tu
    // chat luong, ma chi la thu tu nut tren web.
    //
    // Chi giu lai server CUNG DANG voi server da chon. App Lampa chon
    // player theo DUOI url cua route (video.m3u8 vs video.mp4) nen tra
    // mp4 qua route .m3u8 se bao "no EXTM3U delimiter" — thay vi fallback
    // qua dang, thu het server cung dang roi tra loi ro rang.
    static List<PubJavServer> Order(List<PubJavServer> servers, string q)
    {
        var sorted = servers
            .OrderBy(x => PubJavTo.Priority(x.Label))
            .ToList();

        if (string.IsNullOrEmpty(q))
            return sorted;

        var pick = sorted.FirstOrDefault(x =>
            x.Label.Equals(q, StringComparison.OrdinalIgnoreCase));

        if (pick == null)
            return new List<PubJavServer>();

        return new List<PubJavServer>()
        {
            pick
        }.Concat(sorted.Where(x => x.Kind == pick.Kind &&
                                 !x.Label.Equals(q, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    // ================= HTTP =================

    async Task<string> GetPageAsync(string url)
    {
        // Site treo that thuong o ket noi dau, nhung goi lai ngay sau thuong
        // thong (do truc tiep: 000, 200, 000 xen ke). Vong 6s+8s van thua khi
        // ca 2 vong deu roi vao luc treo. Nay chia nho thanh nhieu vong 4s
        // trong cung tran 14s: moi vong la 2 ket noi moi (httpHydra + Http),
        // vong nao ve truoc ma co noi dung thi lay ngay.
        var deadline = DateTime.UtcNow.AddSeconds(14);
        while (DateTime.UtcNow < deadline)
        {
            double left = (deadline - DateTime.UtcNow).TotalSeconds;
            if (left < 1)
                break;

            string page = await RacePageAsync(url, (int)Math.Ceiling(Math.Min(4, left)));
            if (!string.IsNullOrEmpty(page))
                return page;
        }

        // HTTP thuan bi TLS-reset tu IP may (curl_cffi cung vay) nhung Chrome that van
        // vao duoc -> lay HTML bang Chromium cua Lampac (headless), co cache 30'.
        try
        {
            string pwPage = null;
            await PlaywrightHttp.GetSpan(init.plugin, init.cors(url, httpHeaders(init, PageHeaders()), requestInfo), span =>
            {
                pwPage = span.ToString();
            }, httpHeaders(init, PageHeaders()), proxy_data);

            if (!string.IsNullOrEmpty(pwPage) && pwPage.Length > 2000)
                return pwPage;
        }
        catch { }

        return null;
    }

    async Task<string> RacePageAsync(string url, int seconds)
    {
        // Chay song song 2 duong httpHydra + Http.Get thang nao ve truoc ma
        // co noi dung thi lay ngay, tran tong `seconds` giay. Ban cu goi noi
        // tiep (hydra treo het 20s roi Http.Get them 20s) nen trang home lan
        // dau >25s, app timeout ~15s va bao "khong load duoc home".
        string hydraPage = null, directPage = null;

        var t1 = Task.Run(async () =>
        {
            try { await httpHydra.GetSpan(url, span => hydraPage = span.ToString(), addheaders: PageHeaders()); }
            catch { }
        });

        var t2 = Task.Run(async () =>
        {
            try
            {
                directPage = await Http.Get(
                    url,
                    timeoutSeconds: Math.Max(6, seconds),
                    httpversion: init.httpversion,
                    proxy: proxy,
                    headers: PageHeaders());
            }
            catch { }
        });

        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (!string.IsNullOrEmpty(hydraPage))
                return hydraPage;

            if (!string.IsNullOrEmpty(directPage))
                return directPage;

            if (t1.IsCompleted && t2.IsCompleted)
                break;

            await Task.Delay(200);
        }

        return !string.IsNullOrEmpty(hydraPage) ? hydraPage : directPage;
    }

    async Task<string> PostPlayerAsync(string pageUrl, string filmId,
        string episode, string pt)
    {
        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>()
            {
                ["episode"] = episode,
                ["filmId"] = filmId,
                ["pt"] = pt
            });

            return await Http.Post(
                PubJavTo.PlayerApi,
                content,
                timeoutSeconds: Math.Max(20, init.httptimeout),
                headers: ApiHeaders(pageUrl),
                proxy: proxy,
                httpversion: init.httpversion,
                statusCodeOK: true,
                disposeData: true);
        }
        catch
        {
            return null;
        }
    }

    string StreamRoute(string uri, string label, string kind)
    {
        string route = kind == "hls" ? "video.m3u8" : "video.mp4";
        return $"{host}/pubjav/{route}?uri={HttpUtility.UrlEncode(uri)}" +
               $"&srv={HttpUtility.UrlEncode(label)}";
    }

    static IReadOnlyList<HeadersModel> PageHeaders()
    {
        return HeadersModel.Init(
            ("User-Agent", PubJavTo.ChromeUA),
            ("Referer", PubJavTo.SiteHost + "/"),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8")
        );
    }

    static IReadOnlyList<HeadersModel> ApiHeaders(string referer)
    {
        return HeadersModel.Init(
            ("User-Agent", PubJavTo.ChromeUA),
            ("Referer", referer),
            ("Origin", PubJavTo.SiteHost),
            ("Accept", "application/json, text/plain, */*"),
            ("X-Requested-With", "XMLHttpRequest")
        );
    }

    // `referer` co the null — CHI dung cho DoodStream (Referer phai dung
    // host API theo tung phim). Khong gan no cho StreamHG/Streamtape.
    static IReadOnlyList<HeadersModel> StreamHeaders(PubJavServer server, string referer)
    {
        var res = new List<HeadersModel>()
        {
            new("User-Agent", PubJavTo.ChromeUA)
        };

        if (!string.IsNullOrEmpty(referer))
            res.Add(new("Referer", referer));

        res.Add(new("Origin", PubJavTo.HostOf(referer ?? server.Iframe)));
        res.Add(new("Accept", "*/*"));

        return res;
    }
}

public class PubJavServer
{
    public string Label { get; set; }
    public string Kind { get; set; }
    public string Iframe { get; set; }
}
