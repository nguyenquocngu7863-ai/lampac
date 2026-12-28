using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace JavGuru;

public class JavGuruController : BaseSisiController
{
    public JavGuruController() : base(ModInit.conf) { }

    // Cloudflare ben jav.guru chan client khong giong trinh duyet (HttpClient .NET
    // va urllib deu 403). Thu httpHydra truoc cho qua proxy, khong co marker thi
    // lui ve curl — curl la thu duoc xac nhan chay duoc tren may nay.
    static long Ms() => Environment.TickCount64;

    async Task<string> FetchHtmlAsync(string url, string marker, int attempts = 3, int maxTime = 25, long deadline = 0)
    {
        long tr = Ms();
        string html = null;
        string fetchUrl = JavGuruTo.Relay(url);

        try
        {
            await httpHydra.GetSpan(fetchUrl, span =>
            {
                html = span.ToString();
            }, addheaders: HeadersModel.Init(
                ("User-Agent", JavGuruTo.ChromeUA),
                ("Referer", "https://jav.guru/")
            ));
        }
        catch { }

        Console.WriteLine($"JavGuru: hydra ({Ms() - tr}ms) len={html?.Length ?? 0}");

        if (!string.IsNullOrEmpty(html) && (string.IsNullOrEmpty(marker) || html.Contains(marker)))
            return html;

        tr = Ms();
        string body = await JavGuruTo.CurlGetRetry(fetchUrl, "https://jav.guru/", marker, attempts, maxTime, deadline);
        Console.WriteLine($"JavGuru: curl ({Ms() - tr}ms) len={body?.Length ?? 0}");

        return body;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javguru")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string sort = null, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        // danh sách "Video liên quan" (mở từ popup long-press)
        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel);

        // gộp sort về đúng tập của site (17 giá trị thử: chỉ views/likes/title
        // là thật; `post__in` trả list rỗng -> 503 nên bắt buộc whitelist)
        sort = JavGuruTo.NormalizeSort(sort);

        // Bat dau fetch taxonomy NGAY, song song voi trang danh sach, va
        // await o cuoi. Truoc day await playlist xong moi den menu -> tong
        // thoi gian la TONG; gio la MAX nen app mo nhanh hon.
        var menuTask = MenuAsync(search, sort, c);

        var cache = await InvokeCacheResult(ipkey($"javguru:{search}:{c}:{sort}:{pg}"), 10, jsonContext.ListPlaylistItem, async e =>
        {
            string html = await FetchHtmlAsync(JavGuruTo.Uri(init.host, search, c, pg, sort), "<div class=\"inside-article\">");
            if (string.IsNullOrEmpty(html))
                return e.Fail("playlists", refresh_proxy: string.IsNullOrEmpty(search));

            var playlists = JavGuruTo.Playlist("javguru/vidosik", html);
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: string.IsNullOrEmpty(search));

            return e.Success(playlists);
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        return PlaylistResult(cache, await menuTask);
    }

    // "Hãng phim" (992) + "Studio" (4663) + "Tags" (553, co so phim) lay tu
    // 3 trang list san cua site — giong JavTsunami boc category tu /categories.
    // Moi trang 1 request (khong phan trang), cache 1 gio trong RAM; makers +
    // studios boc NGAU (lay dau thi toan chu A-C), tags boc TOP theo so phim.
    // Taxonomy fetch phai NHANH — app cache response dau ca phien nen request
    // dau tien chua xong la user thay app treo.
    //
    // Truoc day `MenuAsync` goi THANG `CurlGetRetry` (shell curl, deadline
    // 25s): log ghi `JavGuru: curl (21316ms)` — mot lan treo het 21s, va
    // chi 1/3 trang ra duoc nen `studios=0 tags=0` (mat 2 dong menu).
    // Chuyen sang `FetchHtmlAsync` = hydra truoc (log: `hydra (288ms)`),
    // curl chi la fallback. 3 trang fetch SONG SONG ~1s.
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 8000;

    // menu = head (Tìm kiếm + "Sắp xếp: <sort hiện tại>" — phụ thuộc
    // search/sort/c, dựng lại mỗi request, rất rẻ)
    //        + base (Thể loại + Hãng phim + Studio + Tags, cache 1 lần)
    async Task<List<MenuItem>> MenuAsync(string search, string sort, string c)
    {
        var menu = JavGuruTo.MenuHead(host, search, sort, c);
        var baseGroups = await MenuBaseAsync(c);
        if (baseGroups != null && baseGroups.Count > 0)
            menu.AddRange(baseGroups);
        return menu;
    }

    async Task<List<MenuItem>> MenuBaseAsync(string c)
    {
        string key = ipkey("javguru:dirs");

        if (hybridCache.TryGetValue<List<(string name, string path)>[]>(key,
                out var cached)
            && cached != null && cached.Length == 3)
            return JavGuruTo.Menu(host, cached[0], cached[1], cached[2], c);

        // Request khac dang giu lock: tra menu ngay. `Menu` luon co san
        // dong "The loai" (7 muc hardcode) nen menu khong bao gio rut gon.
        if (!await menuLock.WaitAsync(2000))
            return JavGuruTo.Menu(host, null, null, null, c);

        try
        {
            // Request truoc do da nap xong cache trong luc ta cho lock.
            if (hybridCache.TryGetValue<List<(string name, string path)>[]>(key,
                    out var hit)
                && hit != null && hit.Length == 3)
                return JavGuruTo.Menu(host, hit[0], hit[1], hit[2], c);

            var fetch = FetchDirsAsync(key, c);

            // Het ngan sach -> tra menu toi thieu, fetch chay tiep nen
            // request sau (va lan sau) co du 3 nhom.
            if (fetch != await Task.WhenAny(fetch, Task.Delay(MenuFetchBudget)))
                return JavGuruTo.Menu(host, null, null, null, c);

            return await fetch;
        }
        finally
        {
            menuLock.Release();
        }
    }

    async Task<List<MenuItem>> FetchDirsAsync(string key, string c)
    {
        long dl = Ms() + 12000;

        // Marker = chuoi `jav.guru/<kind>/` chi co trong chinh trang do nen
        // lo duoc HTML sai (trang chu, trang 404) ngay.
        var t1 = FetchHtmlAsync(JavGuruTo.SiteHost + JavGuruTo.MakerPath,
            "jav.guru/maker/", 2, 8, dl);
        var t2 = FetchHtmlAsync(JavGuruTo.SiteHost + JavGuruTo.StudioPath,
            "jav.guru/studio/", 2, 8, dl);
        var t3 = FetchHtmlAsync(JavGuruTo.SiteHost + JavGuruTo.TagsPath,
            "jav.guru/tag/", 2, 8, dl);

        await Task.WhenAll(t1, t2, t3);

        // KHONG cat con 40/992 nua: `DirPick` chon NGAU NHIEN nen user
        // thay "sao lay chi co 40" va khong hieu quy tac nao. Lay HET
        // (992 hang · 4669 studio · 540 tag), `Menu` tu chia nhom theo
        // chu cai <= 300 muc/submenu.
        var makers = JavGuruTo.DirList(await t1, "maker");
        var studios = JavGuruTo.DirList(await t2, "studio");
        var tags = JavGuruTo.TagList(await t3);

        Console.WriteLine(
            $"JavGuru: dirs makers={makers.Count}"
            + $" studios={studios.Count} tags={tags.Count}");

        // 6h thay vi 1h: het cache thi user lai chiu ~8s, ma danh muc
        // jav.guru doi theo ngay lau chứ khong doi theo gio.
        if (makers.Count + studios.Count + tags.Count > 0)
            hybridCache.Set(key,
                new List<(string name, string path)>[]
                    { makers, studios, tags },
                cacheTime(360));

        return JavGuruTo.Menu(host, makers, studios, tags, c);
    }

    // Danh sach server cua video, doc tu trang detail. Cache 15 phut de khi
    // nguoi dung bam server thu hai thi khong tai lai trang detail.
    async Task<List<JavGuruServer>> DetailServersAsync(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        string memKey = ipkey($"javguru:servers:{uri}");
        if (hybridCache.TryGetValue(memKey, out List<JavGuruServer> cached) && cached != null && cached.Count > 0)
            return cached;

        // Timeout ngan + nhieu lan thu: lan thanh cong chi 0.3-0.5s, con lan
        // treo an het --max-time. Deadline 20s de con duoi tran 30s cua client.
        long deadline = Ms() + 20000;
        string detail = await FetchHtmlAsync(JavGuruTo.NormalizePageUrl(uri), "wp-btn-iframe", 4, 4, deadline);
        if (string.IsNullOrEmpty(detail))
            return null;

        var servers = JavGuruTo.Servers(detail);
        if (servers.Count == 0)
            return null;

        // Sap xep theo `Priority` (xem ham duoi) — thu tu nay cung la thu tu
        // app hien trong player, va phan dau la muc mac dinh.
        servers = servers
            .Select((s, i) => new { s, i })
            .OrderBy(x => Priority(x.s.Label))
            .ThenBy(x => x.i)
            .Select(x => x.s)
            .ToList();

        hybridCache.Set(memKey, servers, cacheTime(15));
        return servers;
    }

    // 0 = tot nhat. Thu tu nay KHONG chi dung de fallback: `/vidosik` phat
    // dict theo thu tu nay va app Lampa lay **phan dau** lam muc mac dinh
    // player => doi o day la doi muc mac dinh cua ca module.
    //   SB  - StreamHG. ON DINH NHAT trong 6 server: do qua `/proxy` ra 200
    //         san playlist nhieu variant (hls4/hls3/hls2) nen chon duoc
    //         bitrate cao, khong ton thoi gian resolve.
    //   LU  - lulu, truoc day dat mac dinh do user do nhanh, nhung 2026-10
    //         bi chan, chi lai duoc mot lan ("mo sang hom"). Nen ha xuong
    //         sau SB de mac dinh khong phu thuoc host dang chet.
    //   DD  - DoodStream, ben nhung nhat trong 6 server.
    //   TV  - gateway /searcho hay 520, cham/chop -> sau DD.
    //   JK  - maxstream, token gan voi lan tai browser nen `/proxy` hay 403.
    //   VO  - phao cuu sinh, di Chrome nen 5-8s, chi thu khi 5 server kia
    //         chet het.
    static int Priority(string label)
    {
        if (label.IndexOf("SB", StringComparison.OrdinalIgnoreCase) >= 0)
            return 0;
        if (JavGuruTo.IsDdServer(label))
            return 1;
        if (label.IndexOf("LU", StringComparison.OrdinalIgnoreCase) >= 0)
            return 2;
        if (label.IndexOf("TV", StringComparison.OrdinalIgnoreCase) >= 0)
            return 3;
        if (label.IndexOf("JK", StringComparison.OrdinalIgnoreCase) >= 0)
            return 4;
        return 5;
    }

    // KHONG resolve tai day. Truoc day thu 2-3 server lien tiep ton 20-30s, app
    // bao het thoi gian va popup khong bao gio mo. Nay /vidosik chi tra danh
    // sach server de app hien ra, server nao nguoi dung BAM moi resolve — chi
    // mot server nen 2-13s, luon duoi tran 30s cua client.
    [HttpGet, Staticache(manually: true)]
    [Route("javguru/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        var recomends = await RecomendsAsync(uri);
        if (related)
            return PlaylistResult(recomends, false, null, total_pages: 1);

        var servers = await DetailServersAsync(uri);
        if (servers == null || servers.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        // DUOI cua route phai khop dang thuc that cua nguon: app Lampa chi bat
        // hls.js khi URL co `.m3u8` (SISI/plugins/sisi.js applyHlsType), nen
        // nguon mp4 (DD, va ~1/3 phim cua TV) phai di qua `video.mp4` — neu
        // khong app bao "no EXTM3U delimiter".
        // Do kieu cho MOI server song song, deadline 6s. Chi TV can fetch
        // (DD=mp4, JK/LU/SB=HLS biet ngay tu ten gateway nen tra ve luon).
        int total = servers.Count;
        var kinds = new string[total];
        var gateways = new string[total];
        long kindDl = Ms() + 6000;

        for (int i = 0; i < total; i++)
            gateways[i] = JavGuruTo.Relay(JavGuruTo.GatewayUrl(servers[i].PageUrl));

        async Task Probe(int i)
        {
            kinds[i] = await JavGuruTo.ServerKindAsync(gateways[i], 4, kindDl);
        }

        await Task.WhenAll(Enumerable.Range(0, total).Select(Probe));

        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < total; i++)
        {
            if (dict.ContainsKey(servers[i].Label))
                continue;

            dict[servers[i].Label] =
                $"{host}/javguru/video{(kinds[i] == JavGuruTo.KindMp4 ? ".mp4" : ".m3u8")}"
              + $"?uri={HttpUtility.UrlEncode(uri)}&srv={HttpUtility.UrlEncode(servers[i].Label)}";

            // Nho dang phat da do de `/video` fallback khong phai do lai (do
            // la ton mat 4-6s, client chi cho 30s).
            hybridCache.Set(
                ipkey($"javguru:kind:{uri}:{servers[i].Label}"),
                kinds[i] ?? "",
                cacheTime(15));
        }

        // Warm-up: resolve nen truoc server cham de khi bam an lien (app cat
        // manifest sau 10s trong khi SB resolve 6-15s). Chi warm SB/LU;
        // TV/JK/DD nhanh nen bo qua. LU la muc mac dinh nen duoc warm nhat.

        var warm = servers.Where(x =>
            x.Label.IndexOf("LU", StringComparison.OrdinalIgnoreCase) >= 0 ||
            x.Label.IndexOf("SB", StringComparison.OrdinalIgnoreCase) >= 0);

        _ = Task.Run(async () =>
        {
            // SONG SONG, khong tuan tu: mot server treo toi 25s, giu lai ton
            // 50s moi cua popup.
            try
            {
                await Task.WhenAll(warm.Select(WarmOne));
            }
            catch { }

            async Task WarmOne(JavGuruServer s)
            {
                string key = ipkey($"javguru:stream2:{uri}:{s.Label}");
                if (hybridCache.TryGetValue(key, out string _))
                    return;
                string gw = JavGuruTo.GatewayUrl(s.PageUrl);
                if (string.IsNullOrEmpty(gw))
                    return;
                var st = await JavGuruTo.Streams(JavGuruTo.Relay(JavGuruTo.GatewayUrl(s.PageUrl)),
                    "https://jav.guru/", Ms() + 25000, JavGuruTo.ServerReferer(s.Label));
                if (st.Count == 0)
                    return;
                var b = st.OrderByDescending(x => x.tag.Length).First();
                string raw = b.url + "\n" + (b.referer ?? "");
                hybridCache.Set(key, raw, cacheTime(10));
            }
        });

        return Json(new { qualitys = dict, recomends });
    }

    // Khoi "lien quan" cua trang detail -> playlist "tiep theo" trong player
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return new List<PlaylistItem>();

        string memKey = ipkey($"javguru:rec:{uri}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> cache) && cache != null)
            return cache;

        string html = await FetchHtmlAsync(JavGuruTo.NormalizePageUrl(uri), "wp-btn-iframe", 4, 4, Ms() + 20000);
        var rec = JavGuruTo.RelatedVideos("javguru/vidosik", html ?? "");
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

    // Resolve server theo `srv` roi chuyen tiep sang link phat; server do chet
    // thi TU THU cac server con lai theo `Priority` (SB -> DD -> LU -> TV ->
    // JK -> VO) — cung co che chuoi du phong nhu JavTsunami. Moi server mot
    // `sub-deadline` nen ca chuoi van duoi tran 30s cua client.
    //
    // NGOAI LE: app Lampa cho manifest ~10s (manifestLoadTimeout) trong khi SB
    // resolve 6-15s (gateway /searcho cham) nen app cat truoc khi co 302. Giai
    // phap: cache ket qua resolve 10 phut + warm-up nen sau khi mo popup
    // /vidosik: lan bam dau tien co the timeout, nhung bam lai an cache (<1s).
    [HttpGet]
    [Route("javguru/video")]
    [Route("javguru/video.mp4")]
    [Route("javguru/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string srv, string q = null)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        // Cho phep q = ten server (tu cache cu) de URL da bookmark/da mo van chay
        if (string.IsNullOrEmpty(srv))
            srv = q;

        // Log moi request /video: biet app thuc su xin server nao.
        Console.WriteLine($"JavGuru: [video] srv={srv}");

        // Cache resolve: an ngay neu da resolve trong 10 phut truoc. Giu ca
        // REFERER cung URL — DoodStream bat buoc co Referer, cache rieng URL
        // se lam lan phat thu hai trong 10 phut chet (proxy khong Referer ->
        // CDN 302 sang host chet).
        // v2: sau khi them JuicyCodes (AV/VI) — key cu co the la ket qua fallback
        // sang server khac dang (vd VI tung tra mp4 cua DD), xoa khoi dung lai.
        string streamKey = ipkey($"javguru:stream2:{uri}:{srv}");
        if (hybridCache.TryGetValue(streamKey, out string cachedRaw) && !string.IsNullOrEmpty(cachedRaw))
        {
            var c = SplitCached(cachedRaw);
            if (!string.IsNullOrEmpty(c.url))
            {
                var pick0 = (await DetailServersAsync(uri))?.FirstOrDefault(x => string.Equals(x.Label, srv, StringComparison.OrdinalIgnoreCase));
                return Redirect(HostStreamProxy(c.url, httpHeaders(init, JavGuruTo.StreamHeaders(pick0?.Label, c.referer))));
            }
        }

        var servers = await DetailServersAsync(uri);
        if (servers == null || servers.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        // `servers` da sap xep theo `Priority` (SB > DD > LU > TV > JK > VO).
        // Thu server nguoi dung BAM truoc; no chet thi tu thu phan con lai
        // theo cung thu tu — dung ma JavTsunami. Host cua tung server chet
        // ngau nhien (gateway /searcho 520, CDN StreamHG, DoodStream 302 sang
        // host chet) nen mot lan bam server chet KHONG phai loi cua nguoi dung.
        var order = new List<JavGuruServer>();
        var pick = servers.FirstOrDefault(x =>
            string.Equals(x.Label, srv, StringComparison.OrdinalIgnoreCase));
        if (pick != null)
            order.Add(pick);

        // App da chon player theo DUOI cua URL /vidosik (mp4 -> route `.mp4`,
        // hls -> `.m3u8`). Tra ve nguon KHAC dang se ton player va app bao
        // "no EXTM3U delimiter" — nen fallback chi sang server CUNG dang.
        // Server chua do duoc (TV da dang, VO) van cho phep thu het.
        string wantKind = pick == null ? "" : KindOf(uri, pick);
        foreach (var s in servers)
        {
            if (pick != null && s.Label == pick.Label)
                continue;

            string k = KindOf(uri, s);
            if (wantKind.Length == 0 || k.Length == 0 || k == wantKind)
                order.Add(s);
        }

        if (order.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        // Deadline 26s cho ca chuoi, 12s cho tung server (Lampa bo o 30s).
        long deadline = Ms() + 26000;

        foreach (var s in order)
        {
            // VO di qua Chrome (VoSourceAsync): mat 5-8s moi hydrate xong JW
            // Player, lan duoi gap deadline chung thi con 3s nen Chrome treo
            // va tra n=0 dù host VOE van song (do duoc: `voe loi Timeout
            // 3000ms exceeded` → `n=0`, nhung lan khac ra duoc
            // `cloudwindow-route.com`). Cho VO deadline rieng 20s va thu them
            // 1 lan neu lan dau that bai — VO la phao cuu sinh, so lan thu
            // it khong ton nhieu so voi 5 server kia da chet.
            bool isVo = JavGuruTo.IsVoServer(s.Label);
            long sub = isVo
                ? Ms() + 20000
                : Math.Min(deadline, Ms() + 12000);

            string gateway = JavGuruTo.Relay(JavGuruTo.GatewayUrl(s.PageUrl));
            if (string.IsNullOrEmpty(gateway))
                continue;

            long tr = Ms();
            var streams = await JavGuruTo.Streams(gateway,
                "https://jav.guru/", sub, JavGuruTo.ServerReferer(s.Label));

            if (streams.Count == 0 && isVo)
            {
                Console.WriteLine($"JavGuru: {s.Label} that bai lan 1,"
                  + $" thu lai ({Ms() - tr}ms)");
                tr = Ms();
                streams = await JavGuruTo.Streams(gateway,
                    "https://jav.guru/", Ms() + 20000,
                    JavGuruTo.ServerReferer(s.Label));
            }

            Console.WriteLine($"JavGuru: srv={s.Label} n={streams.Count}"
              + $" ({Ms() - tr}ms)");
            if (streams.Count == 0)
                continue;

            // Uu tien variant cao nhat (da duoc tach master o server).
            var best = streams.OrderByDescending(x => x.tag.Length).First();
            Console.WriteLine($"JavGuru: chon srv={s.Label} tag={best.tag}"
              + $" ref={best.referer} host={new Uri(best.url).Host}");

            // Header theo server: JK (maxstream) can Referer cua no, turbo tra
            // 429 neu thay Referer jav.guru, DD can Referer host embed cua tung
            // video.
            var headers = httpHeaders(init,
                JavGuruTo.StreamHeaders(s.Label, best.referer));

            // Luu resolve 10 phut: token SB/LU ngan han nhung du cho bam lai,
            // va lan bam sau an cache <1s (duoi manifestLoadTimeout 10s cua
            // app). Giu ca key cua server vua resolve de bam lai khong phai
            // resolve lai tu dau.
            string raw = best.url + "\n" + (best.referer ?? "");
            hybridCache.Set(
                ipkey($"javguru:stream2:{uri}:{s.Label}"), raw, cacheTime(10));
            hybridCache.Set(streamKey, raw, cacheTime(10));

            return Redirect(HostStreamProxy(best.url, headers));
        }

        return OnError("stream_links", refresh_proxy: true);
    }

    // Dang phat cua mot server: uu tien ket qua `/vidosik` da do va cache
    // lai, khong thi do lai bang ten gateway (DD=mp4, JK/LU/SB=hls,
    // TV="" vi da dang) — khong ton request.
    string KindOf(string uri, JavGuruServer s)
    {
        if (s == null)
            return "";

        string key = ipkey($"javguru:kind:{uri}:{s.Label}");
        if (hybridCache.TryGetValue(key, out string k)
            && !string.IsNullOrEmpty(k))
            return k;

        return JavGuruTo.ServerKind(JavGuruTo.GatewayUrl(s.PageUrl));
    }

    // Cache luu "url\nreferer" — URL khong bao gio chua '\n'.
    static (string url, string referer) SplitCached(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return (null, null);

        int at = raw.IndexOf('\n');
        return at < 0
            ? (raw, null)
            : (raw[..at], raw[(at + 1)..]);
    }

    #region POPUP (long-press)
    // Object custom / ValueTuple khong serialize lai duoc qua hybridCache nen
    // giu trong RAM nhu Suong3x; trang detail doi theo ngay nen 6h la du.
    static readonly ConcurrentDictionary<string, (DateTime at, List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel)> _detailCache = new();
    static readonly TimeSpan DetailTtl = TimeSpan.FromHours(6);

    // 1 fetch detail -> chips taxonomy + "Related videos" (dung chung cho
    // /genres va ?rel=, va cache nen mo popup lan hai la 0 request).
    async Task<(List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel)> DetailInfoAsync(string uri)
    {
        if (_detailCache.TryGetValue(uri, out var hit)
            && DateTime.UtcNow - hit.at < DetailTtl && hit.chips != null)
            return (hit.chips, hit.rel);

        string html = await FetchHtmlAsync(JavGuruTo.NormalizePageUrl(uri), "wp-btn-iframe", 4, 4, Ms() + 20000);

        var chips = JavGuruTo.DetailChips(html ?? "");
        var rel = JavGuruTo.RelatedVideos("javguru/vidosik", html ?? "");

        if (!string.IsNullOrEmpty(html))
            _detailCache[uri] = (DateTime.UtcNow, chips, rel);

        return (chips, rel);
    }

    [HttpGet]
    [Route("javguru/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (!JavGuruTo.IsSiteUrl(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        var (chips, rel) = await DetailInfoAsync(uri);
        if (chips == null)
            return Json(new { items = new object[0], groups = new object[0] });

        var groups = new List<object>();

        // Giu dung thu tu ChipFields: Danh muc / Hang phim / Studio / The /
        // Dien vien / Bo phim — nhom rong thi bo qua.
        foreach (var (_, kind, group) in JavGuruTo.ChipFields)
        {
            var items = chips.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/javguru?c={kind}/{HttpUtility.UrlEncode(x.slug)}"
            }).ToList();

            if (items.Count == 0)
                continue;

            groups.Add(new { title = group, items });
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
                        url = $"{host}/javguru?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        var (_, playlists) = await DetailInfoAsync(rel);

        if (playlists == null || playlists.Count == 0)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        return PlaylistResult(playlists, false,
            await MenuAsync(null, null, null), total_pages: 1);
    }
    #endregion
}
