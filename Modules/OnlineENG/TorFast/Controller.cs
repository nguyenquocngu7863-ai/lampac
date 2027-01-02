using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.Templates;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace TorFast;

public sealed class TorFastController : BaseOnlineController<ModuleConf>
{
    public TorFastController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("lite/torfast")]
    public async Task<ActionResult> Index(
        string stremio_id,
        string id,
        string imdb_id,
        long tmdb_id,
        long kinopoisk_id,
        string title,
        string original_title,
        string original_language,
        string source,
        string stream_source,
        int serial = 0,
        short s = -1,
        short e = -1,
        bool play = false,
        bool rjson = false
    )
    {
        if (await IsRequestBlocked(rch: false, rch_check: !play))
            return badInitMsg;

        if (!init.streams)
            return OnError("TorFast stream resource is disabled", 404);

        string addonId = ResolveStremioId(
            stremio_id,
            id,
            imdb_id,
            tmdb_id,
            source
        );

        if (string.IsNullOrWhiteSpace(addonId))
            return OnError("Stremio requires an IMDb or TMDB id", 400);

        bool isSeries = serial == 1;

        if (isSeries && s <= 0)
        {
            return await Seasons(
                addonId,
                title,
                original_title,
                tmdb_id
            );
        }

        if (isSeries && e <= 0)
        {
            return await Episodes(
                addonId,
                title,
                original_title,
                tmdb_id,
                s
            );
        }

        if (isSeries)
            return await EpisodeResponse(addonId, title, original_title, s, e, play, stream_source);

        string type = "movie";
        List<TorFastStreamItem> allStreams = await GetStreams(type, addonId);
        if (allStreams.Count == 0)
        {
            string imdbMovie = await PreferImdbId(addonId, tmdb_id);
            if (!string.IsNullOrWhiteSpace(imdbMovie) &&
                !imdbMovie.Equals(addonId, StringComparison.OrdinalIgnoreCase))
            {
                allStreams = await GetStreams(type, imdbMovie);
                if (allStreams.Count > 0)
                    addonId = imdbMovie;
            }
        }
        if (allStreams.Count == 0)
            return OnError("No direct HTTP streams returned by TorFast", 502);

        List<TorFastStreamItem> streams = string.IsNullOrWhiteSpace(stream_source)
            ? allStreams
            : allStreams
                .Where(i => SourceGroupName(i).Equals(stream_source, StringComparison.OrdinalIgnoreCase))
                .ToList();

        if (streams.Count == 0)
            return OnError("No streams for the selected TorFast source", 404);

        if (play)
            return RedirectToPlay(BuildVideoEndpoint(streams[0]));

        VoiceTpl sourceFilter = BuildSourceFilter(
            allStreams,
            addonId,
            title,
            original_title,
            stream_source
        );

        return ContentTpl(BuildMovieTemplate(streams, title, original_title, sourceFilter));
    }

    /// <summary>
    /// Exposes the add-on's standard subtitle resource to the generic Lampa
    /// subtitle plug-in.
    /// </summary>
    [HttpGet, Staticache(manually: true)]
    [Route("lite/torfast/subtitles")]
    public async Task<ActionResult> Subtitles(
        string stremio_id,
        string id,
        string imdb_id,
        long tmdb_id,
        string source,
        int serial = 0,
        short s = -1,
        short e = -1
    )
    {
        if (await IsRequestBlocked(rch: false, rch_check: false))
            return badInitMsg;

        if (!init.subtitles)
            return ContentTo("{\"subtitles\":[]}", "application/json; charset=utf-8");

        if (!IsManifestUrl(init.manifest))
            return OnError("TorFast manifest URL is missing or invalid", 503);

        string addonId = ResolveStremioId(
            stremio_id,
            id,
            imdb_id,
            tmdb_id,
            source
        );

        if (string.IsNullOrWhiteSpace(addonId))
            return ContentTo("{\"subtitles\":[]}", "application/json; charset=utf-8");

        string type = serial == 1 ? "series" : "movie";
        string contentId = type == "series" && s > 0 && e > 0
            ? $"{addonId}:{s}:{e}"
            : addonId;

        JObject root = await GetAddonJson("subtitles", type, contentId);
        var result = new JObject
        {
            ["subtitles"] = new JArray()
        };

        if (root?["subtitles"] is JArray subtitles)
        {
            var safe = (JArray)result["subtitles"];
            foreach (JToken token in subtitles)
            {
                if (token is not JObject subtitle)
                    continue;

                string url = subtitle.Value<string>("url");
                if (!IsHttpUrl(url))
                    continue;

                safe.Add((JObject)subtitle.DeepClone());
            }
        }

        return ContentTo(result.ToString(Formatting.None), "application/json; charset=utf-8");
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lite/torfast/video")]
    [Route("lite/torfast/file.mkv")]
    [Route("lite/torfast/file.m3u8")]
    [Route("lite/torfast/file.mp4")]
    public async Task<ActionResult> Video(string u, string h, bool play = true)
    {
        if (await IsRequestBlocked(rch: false, rch_check: false))
            return badInitMsg;

        if (string.IsNullOrWhiteSpace(u))
            return OnError("Missing TorFast stream URL", 400);

        string streamUrl;
        try
        {
            streamUrl = DecryptQuery(u);
        }
        catch
        {
            streamUrl = null;
        }

        if (!IsHttpUrl(streamUrl))
            return OnError("Invalid TorFast stream URL", 400);

        // TorFast stream URL is an encrypted redirector (https://tfast.giize.com/x/...)
        // that responds 302 to the real media CDN URL. RedirectToPlay lets the
        // client follow it directly (one hop), same as TorBox.
        return RedirectToPlay(streamUrl);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lite/torfast/episode")]
    public async Task<ActionResult> Episode(
        string stremio_id,
        string title,
        string original_title,
        short s,
        short e,
        bool play = false,
        string stream_source = null
    )
    {
        if (await IsRequestBlocked(rch: false, rch_check: !play))
            return badInitMsg;

        if (!init.streams)
            return OnError("TorFast stream resource is disabled", 404);

        if (string.IsNullOrWhiteSpace(stremio_id))
            return OnError("Missing Stremio series id", 400);

        return await EpisodeResponse(stremio_id, title, original_title, s, e, play, stream_source);
    }

    async Task<ActionResult> EpisodeResponse(
        string addonId,
        string title,
        string original_title,
        short season,
        short episode,
        bool play,
        string streamSource = null
    )
    {
        if (season <= 0 || episode <= 0)
            return OnError("Stremio episode requires season and episode", 400);

        List<TorFastStreamItem> allStreams = await GetStreams(
            "series",
            $"{addonId}:{season}:{episode}"
        );

        // Một số addon Stremio chỉ index theo IMDB (vd Reacher có theo
        // tt9288030 nhưng không có theo tmdb:476669). Đổi sang IMDB khi được.
        if (allStreams.Count == 0)
        {
            string imdbId = await PreferImdbId(addonId, 0, title, original_title);
            if (!string.IsNullOrWhiteSpace(imdbId) &&
                !imdbId.Equals(addonId, StringComparison.OrdinalIgnoreCase))
            {
                allStreams = await GetStreams("series", $"{imdbId}:{season}:{episode}");
                if (allStreams.Count > 0)
                    addonId = imdbId;
            }
        }

        if (allStreams.Count == 0)
            return OnError("No direct HTTP streams returned by TorFast", 502);

        List<TorFastStreamItem> streams = string.IsNullOrWhiteSpace(streamSource)
            ? allStreams
            : allStreams
                .Where(i => SourceGroupName(i).Equals(streamSource, StringComparison.OrdinalIgnoreCase))
                .ToList();

        if (streams.Count == 0)
            return OnError("No streams for the selected TorFast source", 404);

        if (play)
        {
            var firstPlay = BuildVideoResponse(streams, title, original_title, season, episode);
            return RedirectToPlay(firstPlay.firstLink);
        }

        var resp = BuildVideoResponse(streams, title, original_title, season, episode);
        return ContentTo(resp.json);
    }

    async Task<ActionResult> Seasons(
        string addonId,
        string title,
        string original_title,
        long tmdb_id
    )
    {
        long tvId = ResolveTmdbId(addonId, tmdb_id);
        if (tvId <= 0 && !IsImdbId(addonId))
            return OnError("Series season list requires a TMDB or IMDb id", 400);

        List<(int Number, int EpisodeCount)> seasons = await GetSeasonRows(addonId, tvId);
        if (seasons.Count == 0 && !IsImdbId(addonId))
        {
            // Không có TMDB key nên danh sách mùa trống với id tmdb:.
            // Đổi sang IMDb id qua TVmaze (miễn phí, không key) rồi thử lại.
            string imdb = await ResolveImdbByTvTitle(title, original_title);
            if (IsImdbId(imdb))
            {
                seasons = await GetSeasonRows(imdb, 0);
                if (seasons.Count > 0)
                    addonId = imdb;
            }
        }
        if (seasons.Count == 0)
            return OnError("Unable to load series seasons", 502);

        var tpl = new SeasonTpl(seasons.Count);

        foreach (var seasonInfo in seasons)
        {
            tpl.Append(
                $"Season {seasonInfo.Number}",
                BuildIndexUrl(addonId, title, original_title, serial: 1, season: seasonInfo.Number),
                seasonInfo.Number
            );
        }

        return ContentTpl(tpl);
    }

    async Task<ActionResult> Episodes(
        string addonId,
        string title,
        string original_title,
        long tmdb_id,
        short season
    )
    {
        long tvId = ResolveTmdbId(addonId, tmdb_id);
        if ((tvId <= 0 && !IsImdbId(addonId)) || season <= 0)
            return OnError("Series episode list requires a TMDB or IMDb id and season", 400);

        List<(int Number, string Name)> episodes = await GetEpisodeRows(addonId, tvId, season);
        if (episodes.Count == 0 && !IsImdbId(addonId))
        {
            string imdb = await ResolveImdbByTvTitle(title, original_title);
            if (IsImdbId(imdb))
            {
                episodes = await GetEpisodeRows(imdb, 0, season);
                if (episodes.Count > 0)
                    addonId = imdb;
            }
        }
        if (episodes.Count == 0)
            return OnError("Unable to load series episodes", 502);

        var tpl = new EpisodeTpl(episodes.Count);

        foreach (var episodeInfo in episodes)
        {
            int number = episodeInfo.Number;
            if (number <= 0 || number > short.MaxValue)
                continue;

            string episodeName = episodeInfo.Name;
            string name = string.IsNullOrWhiteSpace(episodeName)
                ? $"Episode {number}"
                : $"{number}. {episodeName}";

            string link = BuildEpisodeUrl(
                addonId,
                title,
                original_title,
                season,
                (short)number
            );

            // Lazy: thẻ tập hiện ngay; bấm tập -> server trả JSON quality ->
            // popup chọn nguồn (torfasteppick.js). Không gắn streamlink.
            tpl.Append(
                name,
                title ?? original_title,
                season,
                (short)number,
                link,
                "call"
            );
        }

        return ContentTpl(tpl);
    }

    async Task<JObject> GetTmdb(string path)
    {
        string apiKey = CoreInit.conf?.cub?.api_key;
        if (string.IsNullOrWhiteSpace(apiKey))
            return null;

        string uri = $"https://api.themoviedb.org/3/{path}?api_key={HttpUtility.UrlEncode(apiKey)}&language=en-US";
        string cacheKey = $"torfast:tmdb:{path}";

        return await InvokeCache(
            cacheKey,
            TimeSpan.FromHours(6),
            () => Http.Get<JObject>(
                uri,
                timeoutSeconds: 8,
                proxy: proxy
            )
        );
    }

    async Task<List<(int Number, int EpisodeCount)>> GetSeasonRows(string addonId, long tvId)
    {
        var result = new List<(int Number, int EpisodeCount)>();

        JObject tmdb = tvId > 0
            ? await GetTmdb($"tv/{tvId}")
            : null;
        if (tmdb?["seasons"] is JArray seasons)
        {
            foreach (JToken token in seasons)
            {
                int number = token.Value<int?>("season_number") ?? 0;
                int episodeCount = token.Value<int?>("episode_count") ?? 0;
                if (number > 0 && episodeCount > 0)
                    result.Add((number, episodeCount));
            }
        }

        if (result.Count > 0)
            return result;

        // Cinemeta is only a metadata fallback; stream URLs still come
        // exclusively from the configured Stremio add-on.
        JObject cinemeta = await GetCinemeta(addonId);
        if (cinemeta?["meta"]?["videos"] is not JArray videos)
            return result;

        var counts = new Dictionary<int, int>();
        foreach (JToken token in videos)
        {
            int number = token.Value<int?>("season") ?? 0;
            int episode = token.Value<int?>("episode") ?? 0;
            if (number <= 0 || episode <= 0)
                continue;

            counts[number] = counts.TryGetValue(number, out int count)
                ? Math.Max(count, episode)
                : episode;
        }

        return counts
            .OrderBy(i => i.Key)
            .Select(i => (i.Key, i.Value))
            .ToList();
    }

    async Task<List<(int Number, string Name)>> GetEpisodeRows(
        string addonId,
        long tvId,
        short season
    )
    {
        var result = new List<(int Number, string Name)>();

        JObject tmdb = tvId > 0
            ? await GetTmdb($"tv/{tvId}/season/{season}")
            : null;
        if (tmdb?["episodes"] is JArray episodes)
        {
            foreach (JToken token in episodes)
            {
                int number = token.Value<int?>("episode_number") ?? 0;
                if (number > 0)
                    result.Add((number, token.Value<string>("name")));
            }
        }

        if (result.Count > 0)
            return result;

        JObject cinemeta = await GetCinemeta(addonId);
        if (cinemeta?["meta"]?["videos"] is not JArray videos)
            return result;

        foreach (JToken token in videos)
        {
            int tokenSeason = token.Value<int?>("season") ?? 0;
            int number = token.Value<int?>("episode") ?? 0;
            if (tokenSeason == season && number > 0)
                result.Add((number, token.Value<string>("name") ?? token.Value<string>("title")));
        }

        return result
            .OrderBy(i => i.Number)
            .ToList();
    }

    async Task<JObject> GetCinemeta(string addonId)
    {
        if (string.IsNullOrWhiteSpace(addonId) ||
            !addonId.StartsWith("tt", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string uri = $"https://v3-cinemeta.strem.io/meta/series/{Uri.EscapeDataString(addonId)}.json";
        return await InvokeCache(
            $"torfast:cinemeta:{addonId}",
            TimeSpan.FromHours(6),
            () => Http.Get<JObject>(uri, timeoutSeconds: 8, proxy: proxy)
        );
    }

    static bool IsManifestUrl(string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri uri) &&
            uri.Scheme is "http" or "https";
    }

    async Task<JObject> GetAddonJson(string resource, string type, string addonId)
    {
        if (!IsManifestUrl(init.manifest) ||
            !Uri.TryCreate(init.manifest, UriKind.Absolute, out Uri manifestUri))
        {
            Serilog.Log.Warning("TorFast manifest URL is invalid");
            return null;
        }

        string relativePath = $"{resource}/{type}/{Uri.EscapeDataString(addonId)}.json";
        string endpoint = new Uri(manifestUri, relativePath).AbsoluteUri;
        string cacheKey = $"torfast:{resource}:{init.manifest}:{type}:{addonId}";
        int timeoutSeconds = Math.Clamp(init.timeoutSeconds, 5, 120);
        int cacheSeconds = Math.Clamp(init.cacheSeconds, 15, 900);

        return await InvokeCache(
            cacheKey,
            TimeSpan.FromSeconds(cacheSeconds),
            () => Http.Get<JObject>(
                endpoint,
                timeoutSeconds: timeoutSeconds,
                proxy: proxy
            )
        );
    }

    async Task<List<TorFastStreamItem>> GetStreams(string type, string addonId)
    {
        var result = new List<TorFastStreamItem>();
        JObject root = await GetAddonJson("stream", type, addonId);

        if (root?["streams"] is not JArray streams)
            return result;

        int maxStreams = Math.Clamp(init.maxStreams, 1, 200);

        foreach (JToken token in streams)
        {
            if (result.Count >= maxStreams || token is not JObject stream)
                break;

            TorFastStreamItem item = ReadStream(stream);
            if (item != null)
                result.Add(item);
        }

        return result;
    }

    static TorFastStreamItem ReadStream(JObject stream)
    {
        string rawUrl = stream.Value<string>("url");
        if (string.IsNullOrWhiteSpace(rawUrl))
            return null;

        var headers = ReadHeaders(stream);
        int separator = rawUrl.IndexOf('|');
        if (separator > 0)
        {
            AddPipeHeaders(rawUrl[(separator + 1)..], headers);
            rawUrl = rawUrl[..separator];
        }

        rawUrl = rawUrl.Trim();
        if (!IsHttpUrl(rawUrl))
            return null;

        string rawName = stream.Value<string>("name") ?? string.Empty;
        string name = Compact(rawName);
        string rawTitle = stream.Value<string>("title") ?? string.Empty;
        string rawDescription = stream.Value<string>("description") ?? string.Empty;
        JObject behaviorHints = stream["behaviorHints"] as JObject;
        string fileName = behaviorHints?.Value<string>("filename") ??
            behaviorHints?.Value<string>("fileName") ?? string.Empty;
        string title = Compact(
            string.IsNullOrWhiteSpace(rawTitle) ? rawDescription : rawTitle
        );
        string metadata = $"{name} {rawTitle} {rawDescription} {fileName}";
        string quality = stream.Value<string>("quality");
        if (string.IsNullOrWhiteSpace(quality))
            quality = FindQuality(metadata);
        string format = DetectFormat(rawUrl, metadata);

        bool notWebReady = behaviorHints?.Value<bool>("notWebReady") == true;
        if (format == null && notWebReady)
            format = "mkv";

        return new TorFastStreamItem(
            rawUrl,
            name,
            title,
            quality,
            format,
            headers.Count > 0 ? headers : null,
            FindReleaseName(rawTitle, rawDescription, fileName),
            FindSize(metadata),
            FindSeeders(metadata),
            FindVideoCodec(metadata),
            FindHdr(metadata),
            FindAudio(metadata)
        );
    }

    static List<HeadersModel> ReadHeaders(JObject stream)
    {
        var result = new List<HeadersModel>();
        JObject behaviorHints = stream["behaviorHints"] as JObject;
        JObject proxyHeaders = behaviorHints?["proxyHeaders"] as JObject;
        JObject requestHeaders = proxyHeaders?["request"] as JObject;

        if (requestHeaders == null)
            requestHeaders = stream["headers"] as JObject;

        if (requestHeaders == null)
            return result;

        foreach (JProperty property in requestHeaders.Properties())
        {
            if (!AllowedHeader(property.Name))
                continue;

            string value = property.Value.Type == JTokenType.String
                ? property.Value.Value<string>()
                : null;

            if (!string.IsNullOrWhiteSpace(value))
                result.Add(new HeadersModel(property.Name, value));
        }

        return result;
    }

    static void AddPipeHeaders(string value, List<HeadersModel> headers)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        var query = HttpUtility.ParseQueryString(value);
        foreach (string key in query)
        {
            if (!AllowedHeader(key))
                continue;

            string headerValue = query[key];
            if (!string.IsNullOrWhiteSpace(headerValue) &&
                headers.All(i => !i.name.Equals(key, StringComparison.OrdinalIgnoreCase)))
            {
                headers.Add(new HeadersModel(key, headerValue));
            }
        }
    }

    static bool AllowedHeader(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        string normalized = name.ToLowerInvariant();
        return normalized is not ("host" or "connection" or "content-length" or "accept-encoding" or "range");
    }

    MovieTpl BuildMovieTemplate(
        List<TorFastStreamItem> streams,
        string title,
        string original_title,
        VoiceTpl sourceFilter
    )
    {
        var tpl = new MovieTpl(title, original_title, sourceFilter, streams.Count);
        var labels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (TorFastStreamItem stream in streams)
        {
            string label = init.detailedLabels
                ? BuildLinkLabel(stream)
                : BuildShortLabel(stream);

            labels.TryGetValue(label, out int count);
            count++;
            labels[label] = count;
            if (count > 1)
                label += $" #{count}";

            tpl.Append(
                label,
                BuildVideoEndpoint(stream),
                "play",
                quality: stream.Quality,
                details: BuildCardDetails(stream)
            );
        }

        return tpl;
    }

    // One-line label: "2160p • Cole Server • 7.63 GB • H.264 • AAC5.1".
    string BuildLinkLabel(TorFastStreamItem stream)
    {
        var parts = new List<string>(6);

        if (!string.IsNullOrWhiteSpace(stream.Quality))
            parts.Add(stream.Quality);

        parts.Add(SourceGroupName(stream));

        if (!string.IsNullOrWhiteSpace(stream.Size))
            parts.Add(stream.Size);

        if (!string.IsNullOrWhiteSpace(stream.Video) && !string.IsNullOrWhiteSpace(stream.Hdr))
            parts.Add($"{stream.Video} {stream.Hdr}");
        else if (!string.IsNullOrWhiteSpace(stream.Video ?? stream.Hdr))
            parts.Add(stream.Video ?? stream.Hdr);

        if (!string.IsNullOrWhiteSpace(stream.Audio))
            parts.Add(stream.Audio);

        return string.Join(" • ", parts);
    }

    string BuildShortLabel(TorFastStreamItem stream)
    {
        string source = SourceGroupName(stream);
        return string.IsNullOrWhiteSpace(stream.Quality)
            ? source
            : $"{source} • {stream.Quality}";
    }

    string BuildCardDetails(TorFastStreamItem stream)
    {
        if (!init.detailedLabels)
            return Compact(stream.Title);

        var details = new StringBuilder(160);
        void Add(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            if (details.Length > 0)
                details.Append(" • ");
            details.Append(value);
        }

        Add(stream.ReleaseName);
        Add(stream.Size);
        Add(!string.IsNullOrWhiteSpace(stream.Video) && !string.IsNullOrWhiteSpace(stream.Hdr)
            ? $"{stream.Video} {stream.Hdr}"
            : stream.Video ?? stream.Hdr);
        Add(stream.Audio);
        Add(!string.IsNullOrWhiteSpace(stream.Seeders) ? $"👤 {stream.Seeders}" : null);

        if (details.Length > 0)
            return details.ToString();

        return Compact(stream.Title);
    }

    VoiceTpl BuildSourceFilter(
        List<TorFastStreamItem> streams,
        string addonId,
        string title,
        string original_title,
        string selectedSource
    )
    {
        var groups = new List<string>();
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (TorFastStreamItem stream in streams)
        {
            string source = SourceGroupName(stream);
            if (known.Add(source))
                groups.Add(source);
        }

        if (groups.Count == 0)
            return null;

        var filter = new VoiceTpl(groups.Count);
        for (int index = 0; index < groups.Count; index++)
        {
            string source = groups[index];
            bool active = string.IsNullOrWhiteSpace(selectedSource)
                ? index == 0
                : source.Equals(selectedSource, StringComparison.OrdinalIgnoreCase);

            filter.Append(
                source,
                active,
                BuildIndexUrl(
                    addonId,
                    title,
                    original_title,
                    serial: 0,
                    streamSource: source
                )
            );
        }

        return filter;
    }

    (string json, string firstLink) BuildVideoResponse(
        List<TorFastStreamItem> streams,
        string title,
        string original_title,
        short season,
        short episode
    )
    {
        var quality = new StreamQualityTpl();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (TorFastStreamItem stream in streams)
        {
            string key = init.detailedLabels
                ? BuildLinkLabel(stream)
                : BuildShortLabel(stream);

            string details = Compact(stream.Title) ?? Compact(stream.Name);
            if (!string.IsNullOrWhiteSpace(details))
                key += $" • {details}";

            if (!keys.Add(key))
            {
                key = $"{key} #{keys.Count + 1}";
                while (!keys.Add(key))
                    key += "#";
            }

            quality.Append(BuildVideoEndpoint(stream, selectLink: true), key);
        }

        StreamQualityDto first = quality.Firts();
        string name = title ?? original_title ?? "TorFast";
        if (season > 0 && episode > 0)
            name += $" S{season:00}E{episode:00}";

        string json = VideoTpl.ToJson(
            "play",
            first.link,
            name,
            streamquality: quality,
            hls_manifest_timeout: 120000,
            httpContext: HttpContext
        );

        return (json, first.link);
    }

    string BuildVideoEndpoint(TorFastStreamItem stream, bool selectLink = false)
    {
        string route = stream.Format switch
        {
            "mkv" => "file.mkv",
            "m3u8" => "file.m3u8",
            "mp4" => "file.mp4",
            _ => "video"
        };

        string endpoint = $"{host}/lite/torfast/{route}?u={HttpUtility.UrlEncode(EncryptQuery(stream.Url))}";

        if (stream.Headers != null && stream.Headers.Count > 0)
        {
            string json = JsonConvert.SerializeObject(stream.Headers);
            endpoint += $"&h={HttpUtility.UrlEncode(EncryptQuery(json))}";
        }

        if (selectLink)
            endpoint += "&aiostreams_select=1";

        return accsArgs(endpoint + "&play=true");
    }

    string BuildEpisodeUrl(
        string addonId,
        string title,
        string original_title,
        short season,
        short episode,
        bool play = false
    )
    {
        string query =
            $"stremio_id={HttpUtility.UrlEncode(addonId)}" +
            $"&title={HttpUtility.UrlEncode(title)}" +
            $"&original_title={HttpUtility.UrlEncode(original_title)}" +
            $"&s={season}&e={episode}";

        if (play)
            query += "&play=true";

        return accsArgs($"{host}/lite/torfast/episode?{query}");
    }

    string BuildIndexUrl(
        string addonId,
        string title,
        string original_title,
        int serial,
        int season = -1,
        int episode = -1,
        string streamSource = null,
        bool play = false
    )
    {
        string query =
            $"stremio_id={HttpUtility.UrlEncode(addonId)}" +
            $"&title={HttpUtility.UrlEncode(title)}" +
            $"&original_title={HttpUtility.UrlEncode(original_title)}" +
            $"&serial={serial}";

        if (season > 0)
            query += $"&s={season}";
        if (episode > 0)
            query += $"&e={episode}";
        if (!string.IsNullOrWhiteSpace(streamSource))
            query += $"&stream_source={HttpUtility.UrlEncode(streamSource)}";
        if (play)
            query += "&play=true";

        return accsArgs($"{host}/lite/torfast?{query}");
    }

    static string ResolveStremioId(
        string stremioId,
        string id,
        string imdbId,
        long tmdbId,
        string source
    )
    {
        foreach (string candidate in new[] { stremioId, imdbId, id })
        {
            if (string.IsNullOrWhiteSpace(candidate))
                continue;

            string value = candidate.Trim();
            if (value.StartsWith("tt", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("tmdb:", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("kitsu:", StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        if (tmdbId > 0)
            return $"tmdb:{tmdbId}";

        if (source is "tmdb" or "cub" &&
            long.TryParse(id, out long numericId) &&
            numericId > 0)
        {
            return $"tmdb:{numericId}";
        }

        return null;
    }

    static bool IsImdbId(string value)
    {
        return !string.IsNullOrWhiteSpace(value) &&
            value.StartsWith("tt", StringComparison.OrdinalIgnoreCase);
    }

    async Task<string> PreferImdbId(string addonId, long tmdbHint = 0, string title = null, string originalTitle = null)
    {
        if (IsImdbId(addonId))
            return addonId.Trim();

        long tvId = ResolveTmdbId(addonId, tmdbHint);
        if (tvId <= 0 && long.TryParse((addonId ?? string.Empty).Trim(), out long numeric) && numeric > 0)
            tvId = numeric;
        if (tvId > 0)
        {
            try
            {
                JObject tvExt = await GetTmdb($"tv/{tvId}/external_ids");
                string imdb = tvExt?.Value<string>("imdb_id");
                if (IsImdbId(imdb))
                    return imdb.Trim();

                JObject movieExt = await GetTmdb($"movie/{tvId}/external_ids");
                imdb = movieExt?.Value<string>("imdb_id");
                if (IsImdbId(imdb))
                    return imdb.Trim();
            }
            catch { }
        }

        // Không có TMDB key: đoán IMDb id từ tiêu đề qua TVmaze (miễn phí).
        try
        {
            return await ResolveImdbByTvTitle(title, originalTitle);
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Đổi tiêu đề phim Bộ sang IMDb id qua TVmaze singlesearch
    /// (miễn phí, không cần key). Chỉ nhận khi tên trả về khớp
    /// đúng tiêu đề gửi lên để tránh nhầm phim trùng tên.
    /// </summary>
    async Task<string> ResolveImdbByTvTitle(string title, string originalTitle)
    {
        foreach (string raw in new[] { originalTitle, title })
        {
            string q = (raw ?? string.Empty).Trim();
            if (q.Length < 2)
                continue;

            try
            {
                string uri = "https://api.tvmaze.com/singlesearch/shows?q=" + Uri.EscapeDataString(q);
                JObject show = await InvokeCache(
                    $"torfast:tvmaze:{q.ToLowerInvariant()}",
                    TimeSpan.FromHours(24),
                    () => Http.Get<JObject>(uri, timeoutSeconds: 8, proxy: proxy)
                );

                string name = show?["name"]?.Value<string>();
                string imdb = show?["externals"]?.Value<string>("imdb");
                if (IsImdbId(imdb) &&
                    string.Equals((name ?? string.Empty).Trim(), q, StringComparison.OrdinalIgnoreCase))
                {
                    return imdb.Trim();
                }
            }
            catch { }
        }

        return null;
    }

    static long ResolveTmdbId(string addonId, long tmdbId)
    {
        if (tmdbId > 0)
            return tmdbId;

        if (!string.IsNullOrWhiteSpace(addonId) &&
            addonId.StartsWith("tmdb:", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(addonId[5..], out long parsed))
        {
            return parsed;
        }

        return 0;
    }

    static bool IsHttpUrl(string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri uri) &&
            uri.Scheme is "http" or "https";
    }

    static string DetectFormat(string url, string metadata)
    {
        string value;
        try
        {
            value = Uri.UnescapeDataString($"{url} {metadata}");
        }
        catch
        {
            value = $"{url} {metadata}";
        }

        if (Regex.IsMatch(value, @"\.mkv(?:$|[?#&\s])|\bmatroska\b", RegexOptions.IgnoreCase))
            return "mkv";

        if (Regex.IsMatch(value, @"\.m3u8(?:$|[?#&\s])|\bm3u8\b|\bHLS(?:\s+Stream)?\b", RegexOptions.IgnoreCase))
            return "m3u8";

        if (Regex.IsMatch(value, @"\.mp4(?:$|[?#&\s])|\bmp4\b", RegexOptions.IgnoreCase))
            return "mp4";

        return null;
    }

    static string FindQuality(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        Match match = Regex.Match(
            value,
            @"(?<!\d)(2160|1440|1080|720|576|480|360|240|144)p?(?!\d)",
            RegexOptions.IgnoreCase
        );

        if (match.Success)
            return $"{match.Groups[1].Value}p";

        return Regex.IsMatch(value, @"\b(?:4k|uhd)\b", RegexOptions.IgnoreCase)
            ? "2160p"
            : null;
    }

    static string FindReleaseName(string rawTitle, string rawDescription, string fileName)
    {
        // Tor Fast puts the real file name after "📂 " in title.
        Match folder = Regex.Match(rawTitle ?? string.Empty, @"📂\s*(?<name>[^\r\n]+)");
        string folderName = folder.Success ? folder.Groups["name"].Value : null;

        foreach (string candidate in new[] { FirstLine(fileName), folderName, FirstLine(rawTitle), FirstLine(rawDescription) })
        {
            if (string.IsNullOrWhiteSpace(candidate))
                continue;

            string value = Regex.Replace(
                candidate.Trim(),
                @"\.(?:mkv|mp4|m4v|avi|ts|wmv)$",
                string.Empty,
                RegexOptions.IgnoreCase
            );

            if (FindQuality(value) == null)
                continue;

            return value.Length > 110 ? value[..110] : value;
        }

        return null;
    }

    static string FirstLine(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        int index = value.IndexOfAny(new[] { '\r', '\n' });
        return index > 0 ? value[..index] : index == 0 ? null : value;
    }

    static string FindSize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        Match match = Regex.Match(
            value,
            @"(?:📦|💾)\s*(?<size>\d+(?:[.,]\d+)?\s*(?:TB|GB|MB|KB))(?![a-zA-Z])",
            RegexOptions.IgnoreCase
        );

        if (!match.Success)
        {
            match = Regex.Match(
                value,
                @"(?<![\d.,])(?<size>\d+(?:[.,]\d+)?\s?(?:TB|GB|MB))(?![\d.,a-zA-Z])",
                RegexOptions.IgnoreCase
            );
        }

        if (!match.Success)
            return null;

        string size = Regex.Replace(match.Groups["size"].Value, @"\s+", string.Empty).Replace(',', '.');
        return Regex.Replace(size, @"(?i)(?:TB|GB|MB|KB)$", m => m.Value.ToUpperInvariant());
    }

    static string FindSeeders(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        Match match = Regex.Match(value, @"👤\s*(?<n>\d+)");
        if (!match.Success)
            match = Regex.Match(value, @"\b(?<n>\d+)\s*(?:seeders?|peers?)\b", RegexOptions.IgnoreCase);

        return match.Success ? match.Groups["n"].Value : null;
    }

    static string FindVideoCodec(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        Match match = Regex.Match(
            value,
            @"(?<![A-Za-z0-9])(?:HEVC|H[ .]?26[45]|x26[45]|AVC|AV1|VP9|MPEG-?2|XviD)(?![A-Za-z0-9])",
            RegexOptions.IgnoreCase
        );

        if (!match.Success)
            return null;

        string token = Regex.Replace(match.Value, @"[ .-]", string.Empty).ToUpperInvariant();
        return token switch
        {
            "HEVC" or "H265" or "X265" => "HEVC",
            "H264" or "X264" or "AVC" => "H.264",
            "AV1" => "AV1",
            "VP9" => "VP9",
            "MPEG2" => "MPEG-2",
            _ => token
        };
    }

    static string FindHdr(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var parts = new List<string>();

        if (Regex.IsMatch(value, @"dolby[ .-]?vision|dovi", RegexOptions.IgnoreCase) ||
            Regex.IsMatch(value, @"(?<![A-Za-z0-9])DV(?![A-Za-z0-9])"))
        {
            parts.Add("DV");
        }

        if (Regex.IsMatch(value, @"HDR10\+", RegexOptions.IgnoreCase))
            parts.Add("HDR10+");
        else if (Regex.IsMatch(value, @"\bHDR10\b", RegexOptions.IgnoreCase))
            parts.Add("HDR10");
        else if (Regex.IsMatch(value, @"\bHLG\b", RegexOptions.IgnoreCase))
            parts.Add("HLG");
        else if (Regex.IsMatch(value, @"\bHDR\b", RegexOptions.IgnoreCase))
            parts.Add("HDR");

        return parts.Count > 0 ? string.Join(" ", parts) : null;
    }

    static string FindAudio(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var parts = new List<string>();

        if (Regex.IsMatch(value, @"\bAtmos\b", RegexOptions.IgnoreCase))
            parts.Add("Atmos");
        if (Regex.IsMatch(value, @"\bTrue-?HD\b", RegexOptions.IgnoreCase))
            parts.Add("TrueHD");

        if (Regex.IsMatch(value, @"\bDTS[ .:-]?X\b", RegexOptions.IgnoreCase))
            parts.Add("DTS-X");
        else if (Regex.IsMatch(value, @"\bDTS[ .-]?HD(?:[ .-]?MA)?\b", RegexOptions.IgnoreCase))
            parts.Add("DTS-HD");
        else if (Regex.IsMatch(value, @"\bDTS\b", RegexOptions.IgnoreCase))
            parts.Add("DTS");

        if (parts.Count == 0)
        {
            if (Regex.IsMatch(value, @"\b(?:DDP|DD\+|E-?AC-?3)\b", RegexOptions.IgnoreCase))
                parts.Add("DD+");
            else if (Regex.IsMatch(value, @"\bAC-?3\b", RegexOptions.IgnoreCase))
                parts.Add("DD");
            else if (Regex.IsMatch(value, @"\bAAC\b", RegexOptions.IgnoreCase))
                parts.Add("AAC");
            else if (Regex.IsMatch(value, @"\bFLAC\b", RegexOptions.IgnoreCase))
                parts.Add("FLAC");
            else if (Regex.IsMatch(value, @"\bL?PCM\b", RegexOptions.IgnoreCase))
                parts.Add("PCM");
        }

        Match channels = Regex.Match(value, @"(?<!\d)(?:7\.1|5\.1|2\.0)(?!\d)");
        if (channels.Success)
            parts.Add(channels.Value);

        return parts.Count > 0 ? string.Join(" ", parts) : null;
    }

    static string SourceGroupName(TorFastStreamItem stream)
    {
        // Tor Fast names look like "🟢 𝕋𝕆ℝℝ -TF🚀\n[ 4K 💎 ]-[ IMAX ]".
        // The source is the TorFast server itself; use the badge name in
        // brackets (4K/IMAX/resolution) as the group label, fallback "TFAST".
        string name = stream.Name ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
            return "TFAST";

        // Remove the first line (brand "🟢 𝕋𝕆ℝℝ -TF🚀") and emoji noise.
        string rest = name;
        int nl = rest.IndexOf('\n');
        if (nl >= 0)
            rest = rest[(nl + 1)..];
        rest = Regex.Replace(rest, @"[\p{So}\p{Cs}\uFE0F\u200D]+", " ");
        rest = Regex.Replace(rest, @"\s+", " ").Trim();

        // Take first bracket token e.g. "4K 💎" -> "4K".
        Match m = Regex.Match(rest, @"\[([^\[\]]+)\]");
        if (m.Success)
        {
            string token = Regex.Replace(m.Groups[1].Value, @"[^A-Za-z0-9]+", " ").Trim();
            if (!string.IsNullOrWhiteSpace(token))
                return token.ToUpperInvariant();
        }

        // Resolution fallback.
        Match q = Regex.Match(rest, @"(?<!\d)(2160|1440|1080|720|576|480|360|240|144)p?(?!\d)", RegexOptions.IgnoreCase);
        if (q.Success)
            return q.Groups[1].Value + "p";

        return "TFAST";
    }

    static string Compact(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string result = Regex.Replace(value, @"\s+", " ").Trim();
        return result.Length > 180 ? result[..180] : result;
    }
}
