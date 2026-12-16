namespace PhimSexVi;
public class PhimSexViController : BaseSisiController
{
    public PhimSexViController() : base(ModInit.conf) { }
    [HttpGet, Staticache(manually: true)]
    [Route("phimsexvi")]
    async public Task<ActionResult> Index(
        string search, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;
        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);
        if (pg < 1)
            pg = 1;
        var cache = await InvokeCacheResult(
            ipkey($"phimsexvi:{search}:{c}:{pg}"),
            10, jsonContext.ListPlaylistItem, async e =>
        {
            string url = PhimSexViTo.Uri(init.host, search, c, pg);
            string html = await FetchHtmlAsync(url);
            var playlists = PhimSexViTo.Playlist(
                "phimsexvi/vidosik", html ?? "");
            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);
            return e.Success(playlists);
        });
        if (rch?.enable == true)
            StatiCacheDisabled = true;
        return PlaylistResult(cache, await MenuAsync(c));
    }
    #region popup (long-press)
    // chip: The loai + The (tu p.term-block cua trang detail)
    // + "Lien quan" tro ?rel=<uri>
    [HttpGet]
    [Route("phimsexvi/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        var empty = new { items = new object[0], groups = new object[0] };

        string path = PhimSexViTo.DetailPath(uri);
        if (path == null)
            return Json(empty);

        string cacheKey = ipkey($"phimsexvi:info:{path}");
        if (hybridCache.TryGetValue(cacheKey,
            out List<(string group, string name, string cpath)> chips) && chips != null)
            return InfoResult(chips, uri);

        string html = await FetchHtmlAsync(PhimSexViTo.SiteHost + path);
        chips = PhimSexViTo.Chips(html);
        if (chips.Count == 0)
            return Json(empty);
        hybridCache.Set(cacheKey, chips, cacheTime(360));

        return InfoResult(chips, uri);
    }

    ActionResult InfoResult(List<(string group, string name, string cpath)> chips, string uri)
    {
        var groups = new List<object>();

        foreach (var (grp, label) in new[] { ("category", "Thể loại"), ("tag", "Thẻ") })
        {
            var items = chips.Where(x => x.group == grp).Select(x => new
            {
                title = x.name,
                url = $"{host}/phimsexvi?c={HttpUtility.UrlEncode(x.cpath)}"
            }).ToList();

            if (items.Count == 0) continue;
            groups.Add(new { title = label, items });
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
                    url = $"{host}/phimsexvi?rel={HttpUtility.UrlEncode(uri)}"
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult(
            ipkey($"phimsexvi:rel:{rel}"),
            180, jsonContext.ListPlaylistItem, async e =>
        {
            string path = PhimSexViTo.DetailPath(rel);
            if (path == null)
                return e.Success(new List<PlaylistItem>());

            string html = await FetchHtmlAsync(PhimSexViTo.SiteHost + path);
            var playlists = PhimSexViTo.Playlist(
                "phimsexvi/vidosik", PhimSexViTo.RelatedBlock(html) ?? "");

            if (playlists == null || playlists.Count == 0)
                return e.Success(new List<PlaylistItem>());

            return e.Success(playlists);
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        // uri la / trang detail khong co block "Phim liên quan" -> rong, khong bao loi
        if (cache.Value == null || cache.Value.Count == 0)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        return PlaylistResult(cache, await MenuAsync(), total_pages: 1);
    }
    #endregion

    public sealed class NavItem
    {
        public string name { get; set; }
        public string path { get; set; }
    }

    async Task<List<MenuItem>> MenuAsync(string c = null)
    {
        string key = ipkey("phimsexvi:nav");
        if (hybridCache.TryGetValue(key,
            out List<NavItem> nav)
            && nav != null && nav.Count > 0)
            return PhimSexViTo.Menu(host, nav.Select(x => (x.name, x.path)).ToList(), c);
        string hostLocal = host;
        try
        {
            string html = await FetchHtmlAsync(PhimSexViTo.SiteHost + "/");
            var list = PhimSexViTo.NavList(html);
            if (list.Count > 0)
            {
                hybridCache.Set(key, list.Select(x => new NavItem { name = x.name, path = x.path }).ToList(), cacheTime(360), true);
                return PhimSexViTo.Menu(host, list, c);
            }
        }
        catch { }
        _ = Task.Run(async () =>
        {
            try
            {
                string html = await FetchHtmlAsync(
                    PhimSexViTo.SiteHost + "/");
                var list = PhimSexViTo.NavList(html);
                if (list.Count > 0)
                    hybridCache.Set(key, list.Select(x => new NavItem { name = x.name, path = x.path }).ToList(), cacheTime(360), true);
            }
            catch { }
        });
        return PhimSexViTo.Menu(hostLocal, new List<(string, string)>(), c);
    }
    async Task<string> FetchHtmlAsync(string url, int seconds = 12)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            double left = (deadline - DateTime.UtcNow).TotalSeconds;
            if (left < 1)
                break;
            int cap = (int)Math.Ceiling(Math.Min(4, left));
            string html = null;
            try
            {
                await httpHydra.GetSpan(url, span =>
                {
                    html = span.ToString();
                }, addheaders: HFor(url));
            }
            catch { }
            if (!string.IsNullOrEmpty(html))
                return html;
            await Task.Delay(200);
        }
        return null;
    }
    static IReadOnlyList<HeadersModel> HFor(string url)
        => HeadersModel.Init(
            ("User-Agent", PhimSexViTo.ChromeUA),
            ("Referer", PhimSexViTo.Origin(url) + "/"));
    async Task<string> ResolveAsync(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        string memKey = ipkey($"phimsexvi:stream:{uri}");
        if (hybridCache.TryGetValue(memKey, out string cached)
            && !string.IsNullOrEmpty(cached))
            return cached;
        string detailHtml = await FetchHtmlAsync(uri);
        if (string.IsNullOrEmpty(detailHtml))
            return null;
        var (embedHost, videoId) = PhimSexViTo.ExtractEmbed(detailHtml);
        if (string.IsNullOrEmpty(videoId) || string.IsNullOrEmpty(embedHost))
            return null;
        string embedUrl = $"https://{embedHost}/embed/{videoId}/p1?logo=10&autoplay=1";
        string embedHtml = await FetchHtmlAsync(embedUrl);
        if (string.IsNullOrEmpty(embedHtml))
            return null;
        string m3u8Path = PhimSexViTo.ExtractM3u8Path(embedHtml);
        if (string.IsNullOrEmpty(m3u8Path))
            return null;
        string streamUrl = $"https://{embedHost}/" + m3u8Path;
        if (!await HasSegmentsAsync(streamUrl))
            return null;
        hybridCache.Set(memKey, streamUrl, cacheTime(20));
        return streamUrl;
    }
    async Task<bool> HasSegmentsAsync(string url)
    {
        if (string.IsNullOrEmpty(url))
            return false;
        string body = await FetchHtmlAsync(url, seconds: 5);
        return !string.IsNullOrEmpty(body)
            && body.Contains("#EXTINF");
    }
    [HttpGet, Staticache(manually: true)]
    [Route("phimsexvi/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;
        var url = await ResolveAsync(uri);
        if (string.IsNullOrEmpty(url))
            return OnError("stream_links", refresh_proxy: true);

        var recomends = await RecomendsAsync(uri);
        if (related)
            return PlaylistResult(recomends, false, null, total_pages: 1);

        return Json(new
        {
            qualitys = new Dictionary<string, string>()
            {
                ["HLS"] = $"{host}/phimsexvi/video.m3u8"
                    + $"?uri={HttpUtility.UrlEncode(uri)}"
            },
            recomends
        });
    }

    // Khoi "Phim liên quan" -> playlist "tiep theo" trong player (cache 20 phut)
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string path = PhimSexViTo.DetailPath(uri);
        if (path == null)
            return new List<PlaylistItem>();

        string memKey = ipkey($"phimsexvi:rec:{path}");
        if (hybridCache.TryGetValue(memKey, out List<PlaylistItem> c) && c != null)
            return c;

        string html = await FetchHtmlAsync(PhimSexViTo.SiteHost + path);
        var rec = PhimSexViTo.Playlist("phimsexvi/vidosik", PhimSexViTo.RelatedBlock(html) ?? "");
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
    [HttpGet]
    [Route("phimsexvi/video.m3u8")]
    async public Task<ActionResult> Video(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;
        var url = await ResolveAsync(uri);
        if (string.IsNullOrEmpty(url))
            return OnError("stream_links", refresh_proxy: true);
        var headers = httpHeaders(init, HeadersModel.Init(
            ("User-Agent", PhimSexViTo.ChromeUA),
            ("Referer", PhimSexViTo.Origin(url) + "/")));
        return Redirect(HostStreamProxy(url, headers));
    }
}
