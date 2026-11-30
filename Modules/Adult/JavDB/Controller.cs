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
        sort = JavdbTo.ClampSort(sort);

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

        string memKey = ipkey("javdb:menu:v1");
        if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit) && hit != null && hit.Count > 0)
            return head.Concat(hit).ToList();

        if (!await menuLock.WaitAsync(2000))
            return head;
        try
        {
            if (hybridCache.TryGetValue(memKey, out List<MenuItem> hit2) && hit2 != null && hit2.Count > 0)
                return head.Concat(hit2).ToList();

            var menu = JavdbTo.Menu(host);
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
        string mag = JavdbTo.StreamUrl(html);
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

        string mag = await StreamAsync(uri);
        if (string.IsNullOrEmpty(mag))
            return OnError("stream_links", refresh_proxy: true);

        // TorrServer: /ts/stream?link=<magnet>&index=0&play
        var dict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["TorrServer"] = $"{host}/javdb/video?uri={HttpUtility.UrlEncode(uri)}"
        };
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
    async public Task<ActionResult> Video(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;
        if (string.IsNullOrEmpty(uri))
            return OnError("stream_links", refresh_proxy: true);

        string mag = await StreamAsync(uri);
        if (string.IsNullOrEmpty(mag))
            return OnError("stream_links", refresh_proxy: true);

        // Phai add torrent vao TorrServer truoc de lay hash, roi moi stream.
        // TorrServer chay voi --httpauth; pass nam trong data/ts/accs.db.
        string pass = TorrPass();
        if (string.IsNullOrEmpty(pass))
            return OnError("torrserver_off", refresh_proxy: false);

        string memKey = ipkey($"javdb:tshash:{mag}");
        if (!hybridCache.TryGetValue(memKey, out string hash) || string.IsNullOrEmpty(hash))
        {
            string body = "{\"action\":\"add\",\"link\":\"" +
                mag.Replace("\\", "\\\\").Replace("\"", "\\\"") +
                "\",\"title\":\"\",\"poster\":\"\",\"save_to_db\":false}";
            string resp = await Http.Post($"{TorrBase()}/torrents", body, timeoutSeconds: 15,
                headers: HeadersModel.Init(
                    ("Content-Type", "application/json"),
                    ("Authorization", $"Basic {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"ts:{pass}"))}")
                ));
            if (!string.IsNullOrEmpty(resp))
            {
                var m = System.Text.RegularExpressions.Regex.Match(resp, "\"hash\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) hash = m.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(hash))
                return OnError("torrserver_add_fail", refresh_proxy: false);
            hybridCache.Set(memKey, hash, cacheTime(10));
        }

        return Redirect($"{host}/ts/stream?link={HttpUtility.UrlEncode(hash)}&index={await BestIndexAsync(pass, hash)}&play");
    }

    string TorrBase()
    {
        int port = 9085;
        try
        {
            string cf = "current.conf";
            if (System.IO.File.Exists(cf))
            {
                var mm = System.Text.RegularExpressions.Regex.Match(
                    System.IO.File.ReadAllText(cf),
                    "\"TorrServer\"\\s*:\\s*\\{[^}]*\"tsport\"\\s*:\\s*(\\d+)");
                if (mm.Success && int.TryParse(mm.Groups[1].Value, out int v) && v > 0) port = v;
            }
        }
        catch { }
        return $"http://127.0.0.1:{port}";
    }

    // Chon index file LON NHAT trong torrent (file .nfo/.txt thuong dung dau).
    async Task<int> BestIndexAsync(string pass, string hash)
    {
        string memKey = ipkey($"javdb:tsidx:{hash}");
        if (hybridCache.TryGetValue(memKey, out int cached))
            return cached;
        int best = 0; long bestLen = -1; long bestBytes = -1;
        try
        {
            string body = "{\"action\":\"get\",\"hash\":\"" + hash + "\"}";
            string resp = await Http.Post($"{TorrBase()}/torrents", body, timeoutSeconds: 10,
                headers: HeadersModel.Init(
                    ("Content-Type", "application/json"),
                    ("Authorization", $"Basic {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"ts:{pass}"))}")
                ));
            if (!string.IsNullOrEmpty(resp))
            {
                // file_stats: [{"id":N,"path":"...","length":N}, ...]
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
        catch (Exception) { }

        // Neu chua co file_stats (torrent chua load metadata) -> cho metadata roi
        // doc lai; chi khi van khong co moi do index 0..4.
        if (bestLen <= 0)
        {
            for (int wait = 0; wait < 3 && bestLen <= 0; wait++)
            {
                await Task.Delay(2500);
                try
                {
                    string body2 = "{\"action\":\"get\",\"hash\":\"" + hash + "\"}";
                    string resp2 = await Http.Post($"{TorrBase()}/torrents", body2, timeoutSeconds: 10,
                        headers: HeadersModel.Init(
                            ("Content-Type", "application/json"),
                            ("Authorization", $"Basic {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"ts:{pass}"))}")
                        ));
                    if (!string.IsNullOrEmpty(resp2))
                    {
                        var re2 = new System.Text.RegularExpressions.Regex(
                            "\\{\\s*\"id\"\\s*:\\s*(\\d+)\\s*,\\s*\"path\"\\s*:\\s*\"[^\"]*\"\\s*,\\s*\"length\"\\s*:\\s*(\\d+)");
                        foreach (System.Text.RegularExpressions.Match m in re2.Matches(resp2))
                        {
                            if (long.TryParse(m.Groups[2].Value, out long len2) && len2 > bestLen)
                            {
                                bestLen = len2;
                                int.TryParse(m.Groups[1].Value, out best);
                            }
                        }
                    }
                }
                catch { }
            }
        }
        hybridCache.Set(memKey, best, cacheTime(120));
        return best;
    }

    static string torrPassCache;
    static DateTime torrPassAt;

    string TorrPass()
    {
        if (!string.IsNullOrEmpty(torrPassCache) && DateTime.UtcNow - torrPassAt < TimeSpan.FromMinutes(5))
            return torrPassCache;
        try
        {
            string p = "data/ts/accs.db";
            if (!System.IO.File.Exists(p)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(
                System.IO.File.ReadAllText(p), "\"ts\"\\s*:\\s*\"([^\"]+)\"");
            if (!m.Success) return null;
            torrPassCache = m.Groups[1].Value;
            torrPassAt = DateTime.UtcNow;
            return torrPassCache;
        }
        catch { return null; }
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
