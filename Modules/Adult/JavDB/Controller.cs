using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace JavDB;

public class JavdbController : BaseSisiController
{
    static readonly SemaphoreSlim menuLock = new(1, 1);
    const int MenuFetchBudget = 10000;

    public JavdbController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("javdb")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel);

        if (pg < 1) pg = 1;
        sort = JavdbTo.ClampSort(sort, search, c);

        var menuTask = MenuAsync(search, c, sort);

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"javdb:v1:{search}:{c}:{sort}:{pg}"), 10, async e =>
        {
            string url = JavdbTo.PageUrl(search, c, sort, pg);
            string html = await JavdbTo.GetHtmlAsync(url, JavdbTo.SiteHost + "/", proxy: proxy, httpversion: init.httpversion);
            if (string.IsNullOrEmpty(html))
                return e.Fail("playlists", refresh_proxy: true);

            var cards = JavdbTo.ParseCards(html);
            var playlists = JavdbTo.Playlist("javdb/vidosik", cards);
            if (playlists.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(search) || pg > 1)
                    return e.Success((new List<PlaylistItem>(), 0));
                return e.Fail("playlists", refresh_proxy: true);
            }

            int totalPages = cards.Count >= JavdbTo.PageSize - 6 ? pg + 1 : pg;
            return e.Success((playlists, totalPages));
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        if (cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return EmptyPlaylistResult(await menuTask);

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await menuTask, total_pages: cache.Value.total_pages);
    }

    static readonly System.Text.Json.JsonSerializerOptions menuJsonOptions =
        new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);

    ActionResult EmptyPlaylistResult(IReadOnlyList<MenuItem> menu, int total_pages = 1)
    {
        Response.Headers.CacheControl = "no-cache";
        string body = "{\"count\":0,\"total_pages\":" + total_pages
            + ",\"menu\":" + System.Text.Json.JsonSerializer.Serialize(menu ?? new List<MenuItem>(), menuJsonOptions)
            + ",\"list\":[]}";
        return Content(body, "application/json; charset=utf-8");
    }

    // ===== menu =====
    async Task<List<MenuItem>> MenuAsync(string search, string c, string sort)
    {
        var head = JavdbTo.MenuHead(host, search, c, sort);

        string memKey = ipkey("javdb:menu:v2");
        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit != null && hit.Count > 0)
            return head.Concat(hit).ToList();

        if (!await menuLock.WaitAsync(2000))
            return head;

        try
        {
            if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit2) && hit2 != null && hit2.Count > 0)
                return head.Concat(hit2).ToList();

            // Taxonomy tải song song: diễn viên (1 trang), series (2), hãng (2).
            List<(string name, string c)> actors = null, series = null, makers = null;
            try
            {
                var tasks = new[]
                {
                    JavdbTo.TaxonomyAsync("actors", 1, init.httpversion),
                    JavdbTo.TaxonomyAsync("series", 4, init.httpversion),
                    JavdbTo.TaxonomyAsync("makers", 4, init.httpversion)
                };
                await Task.WhenAll(tasks);
                actors = tasks[0].Result;
                series = tasks[1].Result;
                makers = tasks[2].Result;
            }
            catch { }

            var menu = JavdbTo.Menu(host, series, makers, actors);
            hybridCache.Set(memKey, menu, cacheTime(360), true);
            return head.Concat(menu).ToList();
        }
        finally { menuLock.Release(); }
    }

    // ===== detail / stream =====
    async Task<string> DetailHtmlAsync(string uri)
    {
        string pageUrl = JavdbTo.DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl)) return null;
        string memKey = ipkey($"javdb:detail:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;
        string html = await JavdbTo.GetHtmlAsync(pageUrl, init.host + "/", proxy: proxy, httpversion: init.httpversion);
        if (!string.IsNullOrEmpty(html))
            hybridCache.Set(memKey, html, cacheTime(20));
        return html;
    }

    async Task<string> StreamAsync(string uri)
    {
        string pageUrl = JavdbTo.DetailUrl(uri);
        if (!JavdbTo.IsSiteUri(pageUrl)) return null;
        string memKey = ipkey($"javdb:stream:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;
        string html = await DetailHtmlAsync(uri);
        string code = JavdbTo.MovieCode(html);

        // Uu tien magnet Sukebei (torrent khoẻ hơn nguồn JavDB), fallback JavDB.
        string mag = null;
        if (!string.IsNullOrEmpty(code))
        {
            string sk = ipkey($"javdb:sukebei:{code.ToUpperInvariant()}");
            if (!hybridCache.TryGetValue(sk, out mag) || string.IsNullOrEmpty(mag))
            {
                mag = await JavdbTo.SukebeiMagnetAsync(code, httpversion: init.httpversion);
                if (!string.IsNullOrEmpty(mag))
                    hybridCache.Set(sk, mag, cacheTime(360));
            }
        }

        if (string.IsNullOrEmpty(mag))
            mag = JavdbTo.StreamUrl(html);

        if (string.IsNullOrEmpty(mag)) return null;
        hybridCache.Set(memKey, mag, cacheTime(20));
        return mag;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javdb/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        string html = await DetailHtmlAsync(uri);
        if (string.IsNullOrEmpty(html))
            return OnError("stream_links", refresh_proxy: true);

        string code = JavdbTo.MovieCode(html);
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);

        // Chọn nguồn: mỗi torrent Sukebei là 1 nguồn (kèm seed + dung lượng).
        if (!string.IsNullOrEmpty(code))
        {
            string lk = ipkey($"javdb:sukelist:{code.ToUpperInvariant()}");
            if (!hybridCache.TryGetValue(lk, out List<JavdbTo.TorrentLink> links) || links == null)
            {
                links = await JavdbTo.SukebeiLinksAsync(code, httpversion: init.httpversion);
                if (links != null && links.Count > 0)
                    hybridCache.Set(lk, links, cacheTime(360));
                links ??= new List<JavdbTo.TorrentLink>();
            }

            var pick = links.Where(x => x.seed > 0).ToList();
            if (pick.Count == 0) pick = links.ToList();   // không ai seed -> vẫn cho chọn thử

            int n = 0;
            foreach (var l in pick.Take(10))
            {
                n++;
                var qm = System.Text.RegularExpressions.Regex.Match(l.title ?? "",
                    "\\[(?<q>4K|FHD|HD|SD|VR)\\]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                string q = qm.Success ? qm.Groups["q"].Value.ToUpperInvariant() + " · " : "";
                string label = $"{n}. {q}{l.seed} seed · {l.size}".TrimEnd(' ', '·');
                dict[label] = $"{host}/javdb/video?uri={HttpUtility.UrlEncode(uri)}&h={l.hash}";
            }
        }

        // Không có torrent Sukebei -> fallback magnet JavDB như cũ.
        if (dict.Count == 0)
        {
            string mag = JavdbTo.StreamUrl(html);
            if (string.IsNullOrEmpty(mag))
                return OnError("stream_links", refresh_proxy: true);
            dict["TorrServer"] = $"{host}/javdb/video?uri={HttpUtility.UrlEncode(uri)}";
        }

        // Ngâm trước bản seed cao nhất: khi user đang đọc danh sách nguồn,
        // TorrServer đã add vào DB và bắt đầu có peer -> bấm phát là mượt hơn.
        if (code != null && hybridCache.TryGetValue(ipkey($"javdb:sukelist:{code.ToUpperInvariant()}"),
                out List<JavdbTo.TorrentLink> warmLinks) && warmLinks != null && warmLinks.Count > 0)
        {
            _ = TorrSoakAsync(JavdbTo.MagnetFromHash(warmLinks[0].hash), JavdbTo.DetailTitle(html));
        }

        return Json(new { qualitys = dict, recomends = await RecomendsAsync(uri) });
    }

    // "Tiep theo": khoi Related tren trang detail.
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = JavdbTo.DetailUrl(uri);
        string memKey = ipkey($"javdb:rel:{pageUrl}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> cached) && cached != null)
            return cached;

        string html = await DetailHtmlAsync(uri);
        var self = (uri ?? "").Trim('/');
        if (self.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            self = new Uri(self).AbsolutePath.Trim('/');
        string selfId = self.Split('/').LastOrDefault() ?? "";

        // Uu tien series/maker cua chinh phim -> danh sach cung series.
        var chips = JavdbTo.Chips(html);
        string seed = null;
        foreach (string kind in new[] { "series", "makers", "actors" })
        {
            var c = chips.FirstOrDefault(x => x.kind == kind);
            if (c.path != null) { seed = c.path; break; }
        }

        string listHtml = html;
        if (!string.IsNullOrEmpty(seed))
        {
            string more = await JavdbTo.GetHtmlAsync(JavdbTo.SiteHost + "/" + seed,
                pageUrl, proxy: proxy, httpversion: init.httpversion);
            if (!string.IsNullOrEmpty(more) && more.Length > 500)
                listHtml = more;
        }

        var cards = JavdbTo.ParseCards(listHtml)
            .Where(x => x.id != selfId)
            .Take(12).ToList();

        // Khong co card nao -> fallback parse tu trang detail.
        if (cards.Count == 0)
            cards = JavdbTo.ParseCards(html).Where(x => x.id != selfId).Take(12).ToList();

        var list = JavdbTo.Playlist("javdb/vidosik", cards);
        if (list.Count > 0)
            hybridCache.Set(memKey, list, cacheTime(60));
        return list;
    }

    [HttpGet]
    [Route("javdb/video")]
    [Route("javdb/video.mp4")]
    async public Task<ActionResult> Video(string uri, string h)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;
        if (string.IsNullOrEmpty(uri))
            return OnError("stream_links", refresh_proxy: true);

        string mag = null;

        // Nguồn user chọn trong popup: dựng magnet từ infohash.
        if (!string.IsNullOrEmpty(h) && System.Text.RegularExpressions.Regex.IsMatch(h, "^[0-9a-fA-F]{40}$"))
            mag = JavdbTo.MagnetFromHash(h.ToLowerInvariant());

        if (string.IsNullOrEmpty(mag))
            mag = await StreamAsync(uri);

        if (string.IsNullOrEmpty(mag))
            return OnError("stream_links", refresh_proxy: true);

        // TorrServer: thêm torrent vào DB (save_to_db:true) để giữ seed + preload
        // lâu dài, không chỉ stream tạm.
        string auth = TorrAuth;
        string html = await DetailHtmlAsync(uri);
        string hash = await TorrEnsureAsync(mag, JavdbTo.DetailTitle(html));
        if (string.IsNullOrEmpty(hash))
            return OnError("torrserver_add_fail", refresh_proxy: false);

        int idx = await BestIndexAsync(auth, hash);

        // Warm-up: gọi /stream ở nền để TorrServer bắt đầu tải peer NGAY,
        // trong lúc client còn dựng player -> lần 2 mở là có buffer.
        Warmup(hash, idx);

        return Redirect($"{JavdbTo.TorrHost}/stream?link={HttpUtility.UrlEncode(hash)}&index={idx}&play");
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _warm = new();

    static string TorrAuth => string.IsNullOrEmpty(JavdbTo.TorrPass)
        ? null
        : "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"ts:{JavdbTo.TorrPass}"));

    static string MagnetHash(string magnet)
    {
        var m = System.Text.RegularExpressions.Regex.Match(magnet ?? "",
            "btih:(?<h>[0-9a-fA-F]{40})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? m.Groups["h"].Value.ToLowerInvariant() : null;
    }

    // Thêm torrent vào DB TorrServer (save_to_db:true). Giữ trong DB = TorrServer
    // tiếp tục kết nối peer/seed và cache dữ liệu, mở lại là có sẵn.
    async Task<string> TorrEnsureAsync(string magnet, string title)
    {
        string hash = MagnetHash(magnet);
        if (string.IsNullOrEmpty(hash)) return null;

        string memKey = ipkey($"javdb:tsdb:{hash}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return hash;

        string body = "{\"action\":\"add\",\"link\":\"" +
            magnet.Replace("\\", "\\\\").Replace("\"", "\\\"") +
            "\",\"title\":\"" + (title ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") +
            "\",\"poster\":\"\",\"save_to_db\":true}";

        string auth = TorrAuth;
        // Lỗi "already exists" vẫn OK: hash lấy trực tiếp từ magnet.
        await Http.Post($"{JavdbTo.TorrHost}/torrents", body, timeoutSeconds: 20,
            headers: auth == null ? HeadersModel.Init("Content-Type", "application/json")
                                  : HeadersModel.Init(("Content-Type", "application/json"), ("Authorization", auth)));

        hybridCache.Set(memKey, hash, cacheTime(360));
        return hash;
    }

    // Add + chờ metadata + kéo thử một ít: torrent bắt đầu "ngâm" peer ngay
    // khi user còn đang ở bảng chọn nguồn.
    async Task TorrSoakAsync(string magnet, string title)
    {
        try
        {
            string hash = await TorrEnsureAsync(magnet, title);
            if (string.IsNullOrEmpty(hash)) return;
            int idx = await BestIndexAsync(TorrAuth, hash);
            Warmup(hash, idx);
        }
        catch { }
    }

    // Gọi /stream và bỏ ngay một phần đầu để TorrServer bắt đầu kéo dữ liệu.
    // Không giữ kết nối lâu: chỉ cần trigger download, không chiếm slot.
    void Warmup(string hash, int idx)
    {
        string key = hash + ":" + idx;
        if (_warm.TryGetValue(key, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(10))
            return;
        _warm[key] = DateTime.UtcNow;

        string url = $"{JavdbTo.TorrHost}/stream?link={Uri.EscapeDataString(hash)}&index={idx}&play";
        _ = Task.Run(async () =>
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(25) };
                using var resp = await http.GetAsync(url,
                    System.Net.Http.HttpCompletionOption.ResponseHeadersRead, cts.Token);
                if (!resp.IsSuccessStatusCode) return;
                using var st = await resp.Content.ReadAsStreamAsync(cts.Token);
                var buf = new byte[64 * 1024];
                long total = 0;
                // Kéo ~4 MB đầu để TorrServer nạp cache trước khi player vào.
                while (total < 4 * 1024 * 1024)
                {
                    int n = await st.ReadAsync(buf.AsMemory(0, buf.Length), cts.Token);
                    if (n <= 0) break;
                    total += n;
                }
            }
            catch { }
        });
    }

    // Chon index file LON NHAT trong torrent (file .nfo/.txt thuong dung dau).
    async Task<int> BestIndexAsync(string auth, string hash)
    {
        string memKey = ipkey($"javdb:tsidx:{hash}");
        if (hybridCache.TryGetValue(memKey, out int cached))
            return cached;

        int best = 0;
        long bestLen = -1;

        // 6 lần x ~1.5s: torrent JAV thường có metadata trong vài giây.
        for (int attempt = 0; attempt < 6 && bestLen <= 0; attempt++)
        {
            if (attempt > 0) await Task.Delay(1500);
            try
            {
                string body = "{\"action\":\"get\",\"hash\":\"" + hash + "\"}";
                string resp = await Http.Post($"{JavdbTo.TorrHost}/torrents", body, timeoutSeconds: 12,
                    headers: auth == null ? HeadersModel.Init("Content-Type", "application/json")
                                          : HeadersModel.Init(("Content-Type", "application/json"), ("Authorization", auth)));
                if (!string.IsNullOrEmpty(resp))
                {
                    var re = new System.Text.RegularExpressions.Regex(
                        "\\{\\s*\"id\"\\s*:\\s*(\\d+)\\s*,\\s*\"path\"\\s*:\\s*\"[^\"]*\"\\s*,\\s*\"length\"\\s*:\\s*(\\d+)");
                    foreach (System.Text.RegularExpressions.Match m in re.Matches(resp))
                    {
                        if (long.TryParse(m.Groups[2].Value, out long len) && len > bestLen)
                        {
                            bestLen = len;
                            int.TryParse(m.Groups[1].Value, out best);
                        }
                    }
                }
            }
            catch { }
        }

        hybridCache.Set(memKey, best, cacheTime(180));
        return best;
    }

    #region popup (long-press): diễn viên / hãng / series / mã + phim liên quan
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime at, List<(string kind, string path, string name)> chips)> _popup = new();
    static readonly TimeSpan PopupTtl = TimeSpan.FromHours(6);

    static string KindLabel(string kind) => kind switch
    {
        "actors" => "Diễn viên",
        "makers" => "Hãng sản xuất",
        "series" => "Series",
        "video_codes" => "Mã phim",
        "directors" => "Đạo diễn",
        "tags" => "Thẻ",
        _ => kind
    };

    [HttpGet]
    [Route("javdb/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || !JavdbTo.IsSiteUri(JavdbTo.DetailUrl(uri)))
            return Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = JavdbTo.DetailUrl(uri);
        if (!_popup.TryGetValue(pageUrl, out var hit) || DateTime.UtcNow - hit.at >= PopupTtl || hit.chips == null)
        {
            string html = await DetailHtmlAsync(uri);
            var chips = JavdbTo.Chips(html);
            hit = (DateTime.UtcNow, chips);
            _popup[pageUrl] = hit;
        }

        var groups = new List<object>();
        foreach (string kind in new[] { "actors", "makers", "series", "video_codes", "directors", "tags" })
        {
            var items = (hit.chips ?? new List<(string kind, string path, string name)>())
                .Where(x => x.kind == kind)
                .Select(x => new
                {
                    title = x.name,
                    url = $"{host}/javdb?c={HttpUtility.UrlEncode(x.path)}"
                }).ToList();
            if (items.Count == 0) continue;
            groups.Add(new { title = KindLabel(kind), items });
        }

        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Phim liên quan",
                    plain = true,
                    url = $"{host}/javdb?rel={HttpUtility.UrlEncode(pageUrl)}"
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel)
    {
        var menuTask = MenuAsync(null, null, "relevance");
        var list = await RecomendsAsync(rel);
        if (list == null || list.Count == 0)
            return EmptyPlaylistResult(await menuTask);
        return PlaylistResult(list, false, await menuTask, total_pages: 1);
    }
    #endregion
}
