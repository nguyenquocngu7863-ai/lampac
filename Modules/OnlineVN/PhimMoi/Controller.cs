using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models;
using Shared.Models.Base;
using Shared.Models.Templates;
using Shared.Services;
using Shared.Services.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace PhimMoi;

/// <summary>
/// PhimMoi adapter (phimmoichill.team).
///
/// Site dựng bằng Next.js nhưng dữ liệu vẫn nằm trong HTML server-side:
///   - tìm kiếm: `/tim-kiem?q=` có JSON-LD ItemList (name/alternateName/image/datePublished)
///   - chi tiết: `/phim/{slug}` có JSON-LD TVSeries + danh sách `/xem-phim/{slug}/{tap-N}/{lang}?server=`
///   - xem: `/xem-phim/...` có URL .m3u8 trực tiếp trong trang
///
/// Đo 2026-12-01 (plain HttpClient, không cần Chrome/relay):
///   search 21 item 185 KB · detail 16 tập · master m3u8 99 B → variant `3500kb/hls/index.m3u8` 29 KB.
/// </summary>
public class PhimMoiController : BaseOnlineController
{
    public PhimMoiController() : base(ModInit.conf) { }

    const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

    static readonly Regex ReLdJson = new Regex(@"<script[^>]+type=""application/ld\+json""[^>]*>(?<j>.*?)</script>", RegexOptions.Singleline | RegexOptions.Compiled);
    static readonly Regex ReWatch = new Regex(@"/xem-phim/(?<slug>[^/""?#]+)/(?<ep>[^/""?#]+)/(?<lang>[a-z-]+)\?server=(?<srv>[a-z0-9_-]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [HttpGet, Staticache(manually: true)]
    [Route("lite/phimmoi")]
    public async Task<ActionResult> Index(
        string title,
        string original_title,
        short year,
        string slug = null,
        int t = -1,
        short s = -1,
        bool rjson = false,
        bool similar = false)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        if (string.IsNullOrWhiteSpace(slug))
        {
            string query = string.IsNullOrWhiteSpace(title) ? original_title : title;
            if (string.IsNullOrWhiteSpace(query))
                return OnError();

            var search = await Search(query);

            if ((!search.IsSuccess || search.Value.Count == 0) &&
                !string.IsNullOrWhiteSpace(original_title) &&
                !string.Equals(query, original_title, StringComparison.OrdinalIgnoreCase))
            {
                search = await Search(original_title);
            }

            if (!search.IsSuccess)
                return ContentTpl(search, () => new SimilarTpl());

            if (!similar)
            {
                PmSearchItem exact = FindExact(search.Value, title, original_title, year);
                if (exact != null)
                    return LocalRedirect(DetailLink(exact.slug, title, original_title, year, rjson));

                if (search.Value.Count == 1)
                    return LocalRedirect(DetailLink(search.Value[0].slug, title, original_title, year, rjson));
            }

            return ContentTpl(search, () => SearchTemplate(search.Value, title, original_title, year, rjson));
        }

        var detail = await Detail(slug);
        if (!detail.IsSuccess)
            return ContentTpl(detail, () => new MovieTpl(title, original_title));

        return ContentTpl(detail, () => RenderDetail(detail.Value, slug, title, original_title, t, rjson));
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lite/phimmoi-search")]
    public async Task<ActionResult> SpiderSearch(string title, bool rjson = false)
    {
        if (string.IsNullOrWhiteSpace(title))
            return OnError();

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var search = await Search(title);
        return ContentTpl(search, () => SearchTemplate(search.Value, title, null, 0, rjson));
    }

    #region Video

    [HttpGet, Staticache(manually: true)]
    [Route("lite/phimmoi/video")]
    [Route("lite/phimmoi/video.m3u8")]
    public async Task<ActionResult> Video(string uri, string title, bool play = false)
    {
        string watch = DecryptQuery(uri);
        if (!IsHttpUrl(watch))
            return OnError("uri");

        if (await IsRequestBlocked(rch: true, rch_check: !play))
            return badInitMsg;

        string html = await Page(watch);
        string source = StreamUrl(html);

        // Trang tập có thể không có player (vd phim lẻ: `tap-1` rỗng, nguồn nằm ở
        // `tap-full`) → thử các tập khác của cùng phim, tối đa 4 trang.
        if (string.IsNullOrWhiteSpace(source))
        {
            foreach (string alt in await FallbackEpisodes(watch))
            {
                if (alt == watch)
                    continue;

                string altHtml = await Page(alt);
                source = StreamUrl(altHtml);
                if (!string.IsNullOrWhiteSpace(source))
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(source))
            return OnError("stream_links", refresh_proxy: true);

        var headers = httpHeaders(init.host, init.headers_stream);
        string stream = HostStreamProxy(source, headers: headers);
        if (string.IsNullOrWhiteSpace(stream))
            return OnError("stream", refresh_proxy: true);

        if (play)
            return RedirectToPlay(stream);

        return ContentTo(VideoTpl.ToJson(
            "play",
            stream,
            title ?? "auto",
            vast: init.vast,
            headers: headers,
            httpContext: HttpContext
        ));
    }

    #endregion

    #region API

    async Task<CacheResult<List<PmSearchItem>>> Search(string query)
    {
        string cacheKey = $"phimmoi:search:{query}";

        return await InvokeCacheResult<List<PmSearchItem>>(cacheKey, TimeSpan.FromHours(2), onget: async e =>
        {
            string html = await Page($"{SiteBase}/tim-kiem?q={HttpUtility.UrlEncode(query)}");
            var items = ParseSearch(html);

            if (items.Count == 0)
                return e.Fail("results", refresh_proxy: true);

            return e.Success(items);
        });
    }

    async Task<CacheResult<PmDetail>> Detail(string slug)
    {
        string cacheKey = $"phimmoi:detail:{slug}";

        return await InvokeCacheResult<PmDetail>(cacheKey, TimeSpan.FromHours(2), onget: async e =>
        {
            string html = await Page($"{SiteBase}/phim/{HttpUtility.UrlEncode(slug)}");
            var detail = ParseDetail(html, slug);

            if (detail == null || detail.servers.Count == 0)
                return e.Fail("detail", refresh_proxy: true);

            return e.Success(detail);
        });
    }

    string SiteBase
        => (init?.host ?? "https://www.phimmoichill.team").TrimEnd('/');

    async Task<string> Page(string url)
    {
        var headers = HeadersModel.Init(
            ("User-Agent", ChromeUA),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
            ("Accept-Language", "vi-VN,vi;q=0.9,en;q=0.8"),
            ("Referer", SiteBase + "/"));

        string html = await Http.Get(url, timeoutSeconds: 15, headers: headers);
        return html ?? string.Empty;
    }

    static List<PmSearchItem> ParseSearch(string html)
    {
        var list = new List<PmSearchItem>();
        if (string.IsNullOrEmpty(html))
            return list;

        foreach (Match m in ReLdJson.Matches(html))
        {
            try
            {
                using var doc = JsonDocument.Parse(m.Groups["j"].Value);
                CollectListItems(doc.RootElement, list);
            }
            catch { }

            if (list.Count > 0)
                break;
        }

        return list;
    }

    static void CollectListItems(JsonElement root, List<PmSearchItem> list)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return;

        if (root.TryGetProperty("itemListElement", out var elements) && elements.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in elements.EnumerateArray())
            {
                if (!element.TryGetProperty("item", out var item) || item.ValueKind != JsonValueKind.Object)
                    continue;

                string name = Str(item, "name");
                string url = Str(item, "url") ?? Str(element, "url");
                if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(name))
                    continue;

                string slug = SlugFromUrl(url);
                if (string.IsNullOrWhiteSpace(slug))
                    continue;

                list.Add(new PmSearchItem
                {
                    name = name,
                    original_name = Str(item, "alternateName"),
                    slug = slug,
                    poster = Str(item, "thumbnailUrl") ?? ImageUrl(item),
                    year = Year(Str(item, "datePublished"))
                });
            }

            return;
        }

        if (root.TryGetProperty("@graph", out var graph) && graph.ValueKind == JsonValueKind.Array)
        {
            foreach (var node in graph.EnumerateArray())
                CollectListItems(node, list);
        }
    }

    static PmDetail ParseDetail(string html, string slug)
    {
        var movie = new PmDetail { slug = slug, servers = new List<PmServer>() };
        if (string.IsNullOrEmpty(html))
            return movie;

        foreach (Match m in ReLdJson.Matches(html))
        {
            try
            {
                using var doc = JsonDocument.Parse(m.Groups["j"].Value);
                FillMovie(doc.RootElement, movie);
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(movie.name))
                break;
        }

        movie.servers = ParseServers(html);
        return movie;
    }

    static void FillMovie(JsonElement root, PmDetail movie)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return;

        if (root.TryGetProperty("@type", out var type) &&
            type.ValueKind == JsonValueKind.String &&
            (type.GetString() == "TVSeries" || type.GetString() == "Movie"))
        {
            movie.name = Str(root, "name");
            movie.original_name = Str(root, "alternateName");
            movie.poster = Str(root, "thumbnailUrl") ?? ImageUrl(root);
            movie.year = Year(Str(root, "datePublished"));
            movie.description = Str(root, "description");
            return;
        }

        if (root.TryGetProperty("@graph", out var graph) && graph.ValueKind == JsonValueKind.Array)
        {
            foreach (var node in graph.EnumerateArray())
                FillMovie(node, movie);
        }
    }

    static List<PmServer> ParseServers(string html)
    {
        // key = "lang|server" -> episodes
        var map = new Dictionary<string, PmServer>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in ReWatch.Matches(html))
        {
            string ep = m.Groups["ep"].Value;
            string lang = m.Groups["lang"].Value;
            string srv = m.Groups["srv"].Value;

            int number = EpisodeNumber(ep);
            if (number <= 0)
                continue;

            string key = lang + "|" + srv;
            if (!map.TryGetValue(key, out var server))
            {
                server = new PmServer
                {
                    lang = lang,
                    name = ServerName(lang, srv),
                    episodes = new List<PmEpisode>()
                };
                map[key] = server;
            }

            bool isFull = ep.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0;
            var existing = server.episodes.FirstOrDefault(i => i.number == number);
            if (existing != null)
            {
                // Trang phim lẻ có cả `tap-1` (không có player) và `tap-full` (có
                // nguồn) → ưu tiên `tap-full`.
                if (isFull && existing.url.IndexOf("full", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    existing.url = m.Value;
                    existing.name = "Full";
                }
                continue;
            }

            server.episodes.Add(new PmEpisode
            {
                number = number,
                name = isFull ? "Full" : $"Tập {number}",
                url = m.Value
            });
        }

        return map.Values
            .Where(i => i.episodes.Count > 0)
            .OrderBy(i => i.name)
            .ToList();
    }

    static int EpisodeNumber(string ep)
    {
        if (ep.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0)
            return 1;

        Match m = Regex.Match(ep, @"(\d+)");
        return m.Success && int.TryParse(m.Groups[1].Value, out int value) ? value : 0;
    }

    static string ServerName(string lang, string srv)
    {
        string language = lang.ToLowerInvariant() switch
        {
            "vietsub" => "Vietsub",
            "thuyet-minh" => "Thuyết minh",
            "long-tien" => "Lồng tiếng",
            _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(lang.Replace('-', ' '))
        };

        return string.IsNullOrWhiteSpace(srv) || srv == "kk" ? language : $"{language} · {srv.ToUpperInvariant()}";
    }

    static string Str(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v))
            return null;

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.ToString(),
            _ => null
        };
    }

    static string ImageUrl(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
            return null;

        if (e.TryGetProperty("image", out var img))
        {
            if (img.ValueKind == JsonValueKind.String)
                return img.GetString();
            if (img.ValueKind == JsonValueKind.Object)
                return Str(img, "url");
        }

        return null;
    }

    static int Year(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return 0;

        Match m = Regex.Match(value, @"(19|20)\d{2}");
        return m.Success && int.TryParse(m.Value, out int year) ? year : 0;
    }

    static string SlugFromUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        Match m = Regex.Match(url, @"/phim/(?<s>[^/?#]+)");
        return m.Success ? m.Groups["s"].Value : null;
    }

    /// <summary>Các trang xem khác của cùng phim (ưu tiên `tap-full` rồi tập kế).</summary>
    async Task<List<string>> FallbackEpisodes(string watch)
    {
        var result = new List<string>();

        Match slugMatch = Regex.Match(watch, @"/xem-phim/(?<s>[^/?#]+)/");
        if (!slugMatch.Success)
            return result;

        string slug = slugMatch.Groups["s"].Value;
        string html = await Page($"{SiteBase}/phim/{HttpUtility.UrlEncode(slug)}");

        var urls = ReWatch.Matches(html)
            .Select(m => SiteBase + m.Value)
            .Distinct()
            .OrderByDescending(u => u.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0)
            .Take(4)
            .ToList();

        result.AddRange(urls);
        return result;
    }

    static string StreamUrl(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return null;

        Match m = Regex.Match(html, @"https?://[^""'\s\\]+\.m3u8[^""'\s\\]*");
        return m.Success ? m.Value : null;
    }

    static bool IsHttpUrl(string value)
        => !string.IsNullOrWhiteSpace(value)
           && Uri.TryCreate(value, UriKind.Absolute, out Uri uri)
           && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
           && !string.IsNullOrWhiteSpace(uri.Host);

    #endregion

    #region Templates

    SimilarTpl SearchTemplate(
        IEnumerable<PmSearchItem> movies,
        string title,
        string originalTitle,
        short year,
        bool rjson)
    {
        var list = movies?.Where(i => i != null && !string.IsNullOrWhiteSpace(i.slug)).ToList()
            ?? new List<PmSearchItem>();
        var tpl = new SimilarTpl(list.Count);
        string encodedTitle = HttpUtility.UrlEncode(title);
        string encodedOriginal = HttpUtility.UrlEncode(originalTitle);

        foreach (var movie in list)
        {
            string displayName = movie.name;
            if (!string.IsNullOrWhiteSpace(movie.original_name) &&
                !string.Equals(movie.name, movie.original_name, StringComparison.OrdinalIgnoreCase))
                displayName += " / " + movie.original_name;

            string link = $"{host}/lite/phimmoi?slug={HttpUtility.UrlEncode(movie.slug)}" +
                          $"&title={encodedTitle}&original_title={encodedOriginal}&year={year}&rjson={rjson}";

            tpl.Append(
                displayName,
                movie.year > 0 ? movie.year.ToString() : string.Empty,
                "Vietsub",
                link,
                PosterApi.Size(movie.poster)
            );
        }

        return tpl;
    }

    ITplResult RenderDetail(
        PmDetail detail,
        string slug,
        string title,
        string originalTitle,
        int translation,
        bool rjson)
    {
        if (detail?.servers == null || detail.servers.Count == 0)
            return default;

        string displayTitle = title ?? detail.name ?? originalTitle;
        var candidates = detail.servers.Where(i => i.episodes.Count > 0).ToList();

        bool isSingleEpisode = candidates.Count == 1 && candidates[0].episodes.Count == 1;
        if (isSingleEpisode)
        {
            var only = candidates[0];
            var mtpl = new MovieTpl(displayTitle, originalTitle, candidates.Count);
            foreach (var server in candidates)
                mtpl.Append(server.name, VideoLink(server.episodes[0].url, displayTitle, slug), "call", vast: init.vast);

            return mtpl;
        }

        var selected = candidates.FirstOrDefault(i => i == (translation >= 0 && translation < candidates.Count ? candidates[translation] : null))
                       ?? candidates[0];

        var vtpl = new VoiceTpl(candidates.Count);
        string encodedTitle = HttpUtility.UrlEncode(title);
        string encodedOriginal = HttpUtility.UrlEncode(originalTitle);

        foreach (var server in candidates)
        {
            vtpl.Append(
                server.name,
                server == selected,
                $"{host}/lite/phimmoi?slug={HttpUtility.UrlEncode(slug)}&title={encodedTitle}" +
                $"&original_title={encodedOriginal}&t={candidates.IndexOf(server)}&rjson={rjson}"
            );
        }

        var etpl = new EpisodeTpl(vtpl, selected.episodes.Count);
        foreach (var episode in selected.episodes.OrderBy(i => i.number))
        {
            string link = VideoLink(episode.url, displayTitle, slug);
            etpl.Append(
                episode.name,
                displayTitle,
                1,
                (short)Math.Min(episode.number, short.MaxValue),
                link,
                "call",
                streamlink: link + "&play=true",
                vast: init.vast
            );
        }

        return etpl;
    }

    string VideoLink(string path, string title, string slug)
    {
        string absolute = path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : SiteBase + path;
        return accsArgs(
            $"{host}/lite/phimmoi/video?uri={EncryptQuery(absolute)}" +
            $"&title={HttpUtility.UrlEncode(title)}&slug={HttpUtility.UrlEncode(slug)}"
        );
    }

    static PmSearchItem FindExact(IEnumerable<PmSearchItem> items, string title, string originalTitle, short year)
    {
        string normalizedTitle = SearchNameTo.Convert(title, string.Empty);
        string normalizedOriginal = SearchNameTo.Convert(originalTitle, string.Empty);

        foreach (var item in items ?? Enumerable.Empty<PmSearchItem>())
        {
            if (item == null || string.IsNullOrWhiteSpace(item.slug))
                continue;

            bool yearMatches = year == 0 || item.year == 0 || Math.Abs(item.year - year) <= 1;
            if (!yearMatches)
                continue;

            if ((!string.IsNullOrEmpty(normalizedTitle) && SearchNameTo.Equals(item.name, normalizedTitle)) ||
                (!string.IsNullOrEmpty(normalizedTitle) && SearchNameTo.Equals(item.original_name, normalizedTitle)) ||
                (!string.IsNullOrEmpty(normalizedOriginal) && SearchNameTo.Equals(item.name, normalizedOriginal)) ||
                (!string.IsNullOrEmpty(normalizedOriginal) && SearchNameTo.Equals(item.original_name, normalizedOriginal)))
                return item;
        }

        return null;
    }

    string DetailLink(string slug, string title, string originalTitle, short year, bool rjson)
    {
        return accsArgs(
            $"/lite/phimmoi?slug={HttpUtility.UrlEncode(slug)}&title={HttpUtility.UrlEncode(title)}" +
            $"&original_title={HttpUtility.UrlEncode(originalTitle)}&year={year}&rjson={rjson}"
        );
    }

    #endregion
}
