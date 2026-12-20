using GStreamer.Models;
using GStreamer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Win32.SafeHandles;
using Shared;
using Shared.Attributes;
using Shared.Services;
using Shared.Services.Pools;
using Shared.Services.Utilities;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace GStreamer;

public class GStreamerController : BaseController
{
    #region gst.js
    [AllowAnonymous]
    [Staticache(10, always: true, setHeadersNoCache: true)]
    [HttpGet("/gst.js")]
    [HttpGet("/gst/js/{token}")]
    public ActionResult GstJs(string token)
    {
        // Transcoding tat -> tra file rong de client nha hook hoan toan,
        // khoi ke't o popup "cho transcode".
        if (!ModInit.conf.enable)
            return ContentTo("// gst disabled", "application/javascript; charset=utf-8");

        var plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/gst.js", "gst.js")
            .Replace("{localhost}", CoreInit.Host(HttpContext))
            .Replace("{token}", HttpUtility.UrlEncode(token));

        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }
    #endregion

    #region status
    [HttpGet, AllowAnonymous]
    [Route("gst/status")]
    public ActionResult Status()
    {
        return Json(new
        {
            enabled = ModInit.conf.enable,
            hdr_to_sdr = ModInit.conf.hdr_to_sdr,
            hdr_backend_available = HdrToneMappingBackend.IsAvailable,
            runtime = HdrToneMappingBackend.RuntimeId
        });
    }
    #endregion

    #region tracks.js
    [HttpGet, AllowAnonymous]
    [Staticache(10, always: true, setHeadersNoCache: true)]
    [Route("gst/tracks.js")]
    [Route("gst/tracks/js/{token}")]
    public ActionResult Tracks(string token)
    {
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/tracks.js", "gstracks.js")
            .Replace("{localhost}", host)
            .Replace("{token}", HttpUtility.UrlEncode(token));

        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }
    #endregion


    #region add
    [HttpGet("/gst/add")]
    public async Task<ActionResult> Add(string link, string linkencode, string uid, string token, string session, string lang = null, string original_language = null, string tmdb_id = null, string imdb_id = null, int serial = 0)
    {
        SetHeadersNoCache();

        if (!ModInit.conf.enable)
            return StatusCode(403);

        string user_id = uid ?? token;
        if (ModInit.conf.allowed_uids != null && !ModInit.conf.allowed_uids.Contains(user_id))
            return StatusCode(401);

        var gstask = await GService.GetOrAdd(
            link ?? CrypTo.DecodeBase64(linkencode),
            user_id,
            session: session
        );
        if (gstask.task == null)
        {
            Console.WriteLine($"GStreamer: add rejected source. Reason={gstask.error}");
            Serilog.Log.Warning("GStreamer add rejected source. Reason={Reason}", gstask.error);
            HttpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return Content(gstask.error);
        }

        var task = gstask.task;

        string wantedLang = !string.IsNullOrWhiteSpace(lang) ? lang : original_language;
        if (string.IsNullOrWhiteSpace(wantedLang))
            wantedLang = await ResolveOriginalLanguageAsync(tmdb_id, imdb_id, serial, HttpContext.RequestAborted);

        int? defaultAudio = PickDefaultAudio(task.probe, wantedLang);

        return Json(new
        {
            id = task.id.ToString(),
            task.user_uid,
            hls = $"{host}/gst/{task.id}/master.m3u8",
            defaultAudio,
            task.probe
        });
    }
    #endregion

    #region audio pick
    // Pick the audio track closest to the title's original language.
    // Commentary / audio-description tracks are skipped.
    static int? PickDefaultAudio(ProbeInfo probe, string originalLanguage)
    {
        if (probe?.Tracks == null)
            return null;

        string wanted = (originalLanguage ?? string.Empty).Trim().ToLowerInvariant();
        if (wanted.Length < 2)
            return null;

        wanted = wanted[..2];

        foreach (var track in probe.Tracks)
        {
            if (track == null || track.Type != "audio")
                continue;

            if (IsCommentaryTrack(track))
                continue;

            string language = (track.Language ?? string.Empty).Trim().ToLowerInvariant();
            if (language == wanted)
                return track.Index;
        }

        return null;
    }

    static async Task<string> ResolveOriginalLanguageAsync(string tmdbId, string imdbId, int serial, CancellationToken ct)
    {
        string apiKey = CoreInit.conf?.cub?.api_key;
        if (string.IsNullOrWhiteSpace(apiKey))
            return null;

        try
        {
            string kind = serial == 1 ? "tv" : "movie";
            string url = null;

            if (!string.IsNullOrWhiteSpace(tmdbId) && long.TryParse(tmdbId, out long id) && id > 0)
                url = $"https://api.themoviedb.org/3/{kind}/{id}?api_key={Uri.EscapeDataString(apiKey)}&language=en-US";
            else if (!string.IsNullOrWhiteSpace(imdbId) && imdbId.StartsWith("tt", StringComparison.OrdinalIgnoreCase))
                url = $"https://api.themoviedb.org/3/find/{Uri.EscapeDataString(imdbId)}?api_key={Uri.EscapeDataString(apiKey)}&external_source=imdb_id";

            if (url == null)
                return null;

            var (body, _) = await Http.BaseGet(url, timeoutSeconds: 8);
            if (string.IsNullOrWhiteSpace(body))
                return null;

            Match m = Regex.Match(body, @"""original_language""\s*:\s*""([a-zA-Z]{2,3})""");
            if (m.Success)
                return m.Groups[1].Value;
        }
        catch { }

        return null;
    }

    static bool IsCommentaryTrack(TrackInfo track)
    {
        string title = (track.Title ?? string.Empty).ToLowerInvariant();
        if (title.Length == 0)
            return false;

        return title.Contains("commentary") ||
            title.Contains("commentaire") ||
            title.Contains("audio description") ||
            title.Contains("descriptive") ||
            title.Contains("description audio") ||
            title.Contains("director's commentary") ||
            title.Contains("director commentary") ||
            title.Contains("commentary track") ||
            title.Contains("dao dien") ||
            title.Contains("đạo diễn") ||
            title.Contains("narration") ||
            title.Contains("narrator");
    }
    #endregion

    #region remove
    [AllowAnonymous]
    [HttpGet("/gst/remove")]
    public async Task<ActionResult> Remove(ulong id)
    {
        SetHeadersNoCache();

        if (!ModInit.conf.enable)
            return StatusCode(403);

        var gstask = GService.Get(id);
        if (gstask == null)
            return StatusCode(404);

        gstask.CancelSegmentPrefetch();

        if (GService.TryRemove(id))
            return Json(new { success = true });

        return StatusCode(503);
    }
    #endregion

    #region heartbeat
    [AllowAnonymous]
    [HttpGet("/gst/{id}/heartbeat")]
    public ActionResult Heartbeat(ulong id)
    {
        SetHeadersNoCache();

        if (!ModInit.conf.enable)
            return StatusCode(403);

        if (GService.Get(id) != null)
            return Ok();

        return StatusCode(404);
    }
    #endregion

    #region probe
    [HttpGet("/gst/probe")]
    public async Task<ActionResult> Probe(string link, string linkencode, string uid, string token)
    {
        SetHeadersNoCache();

        if (!ModInit.conf.enable)
            return StatusCode(403);

        string user_id = uid ?? token;
        if (ModInit.conf.allowed_uids != null && !ModInit.conf.allowed_uids.Contains(user_id))
            return StatusCode(401);

        string sourceUrl = link;
        if (string.IsNullOrEmpty(sourceUrl) && !string.IsNullOrEmpty(linkencode))
            sourceUrl = CrypTo.DecodeBase64(linkencode);

        var result = await GService.GetProbe(sourceUrl).ConfigureAwait(false);
        if (result.probe == null)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return Content(result.error);
        }

        return Json(result.probe);
    }
    #endregion


    #region start.m3u8
    [HttpGet("/gst/start.m3u8")]
    public async Task<ActionResult> Start(string link, string linkencode, string uid, string token, int audio)
    {
        if (!ModInit.conf.enable)
            return StatusCode(403);

        string user_id = uid ?? token;
        if (ModInit.conf.allowed_uids != null && !ModInit.conf.allowed_uids.Contains(user_id))
            return StatusCode(401);

        var gstask = await GService.GetOrAdd(link ?? CrypTo.DecodeBase64(linkencode), user_id, audio);
        if (gstask.task == null)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return Content(gstask.error);
        }

        return LocalRedirect($"/gst/{gstask.task.id}/master.m3u8?audio={audio}");
    }
    #endregion

    #region master.m3u8
    [AllowAnonymous]
    [HttpGet("/gst/{id}/master.m3u8")]
    public async Task<ActionResult> MasterPlaylist(ulong id, int audio)
    {
        SetHeadersNoCache();

        var gstask = GService.Get(id);
        if (gstask == null)
            return NotFound();

        if (!await gstask.EnsureInitAsync(audio, HttpContext.RequestAborted).ConfigureAwait(false))
            return StatusCode(StatusCodes.Status502BadGateway);

        var probe = gstask.probe;
        HlsVariantInfo variant = gstask.hlsVariantInfo;
        var playlist = StringBuilderPool.Rent();

        try
        {
            playlist.AppendLine("#EXTM3U");
            playlist.AppendLine("#EXT-X-VERSION:7");
            playlist.AppendLine();

            bool hasSubs = false;

            if (probe != null && gstask.conf.subtitles)
            {
                foreach (var track in probe.Tracks)
                {
                    if (track.Type != "subtitle")
                        continue;

                    switch (track.Codec)
                    {
                        case "text":
                        case "subrip":
                        case "utf8":
                        case "ass":
                        case "ssa":
                            break;

                        default:
                            continue;
                    }

                    hasSubs = true;

                    string lang = string.IsNullOrWhiteSpace(track.Language)
                        ? "und"
                        : HlsQuoted(track.Language);

                    string name = string.IsNullOrWhiteSpace(track.Title)
                        ? $"Subtitle {track.Index}"
                        : HlsQuoted(track.Title);

                    playlist.AppendLine($"#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"subs\",NAME=\"{name}\",LANGUAGE=\"{lang}\",DEFAULT=NO,AUTOSELECT=YES,FORCED=NO,URI=\"/gst/{id}/subs/{track.Index}.m3u8\"");
                }

                if (hasSubs)
                    playlist.AppendLine();
            }

            long bandwidth = gstask.GetHlsBandwidth(
                out long? averageBandwidth
            );

            playlist
                .Append("#EXT-X-STREAM-INF:BANDWIDTH=")
                .Append(bandwidth);

            if (averageBandwidth.HasValue)
            {
                playlist
                    .Append(",AVERAGE-BANDWIDTH=")
                    .Append(averageBandwidth.Value);
            }

            int width = variant?.Width > 0 ? variant.Width : probe?.Video?.Width ?? 0;
            int height = variant?.Height > 0 ? variant.Height : probe?.Video?.Height ?? 0;
            if (width > 0 && height > 0)
                playlist.Append($",RESOLUTION={width}x{height}");
            if (variant?.FrameRate > 0)
                playlist.Append(",FRAME-RATE=").Append(variant.FrameRate.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(variant?.Codecs))
                playlist.Append($",CODECS=\"{variant.Codecs}\"");
            if (variant?.VideoRange == "SDR" || variant?.VideoRange == "PQ" || variant?.VideoRange == "HLG")
                playlist.Append($",VIDEO-RANGE={variant.VideoRange}");

            if (hasSubs)
                playlist.Append(",SUBTITLES=\"subs\"");

            playlist.AppendLine();
            playlist.AppendLine($"/gst/{id}/video.m3u8?audio={audio}");

            return ContentTo(
                playlist,
                "application/vnd.apple.mpegurl; charset=utf-8"
            );
        }
        finally
        {
            StringBuilderPool.Return(playlist);
        }
    }
    #endregion


    #region video.m3u8
    [AllowAnonymous]
    [HttpGet("/gst/{id}/video.m3u8")]
    public ActionResult VideoPlaylist(ulong id, int audio)
    {
        SetHeadersNoCache();

        var gstask = GService.Get(id);
        if (gstask == null)
            return NotFound();

        const ulong secondNs = 1_000_000_000UL;

        CueTimeline cueTimeline = gstask.cueTimeline;
        ulong durationNs = gstask.probe.DurationNs > 0
            ? checked((ulong)gstask.probe.DurationNs)
            : 200UL * 60UL * secondNs; // 200 min

        int segmentSeconds = Math.Max(1, gstask.conf.segment_seconds);
        ulong segmentNs = checked((ulong)segmentSeconds * secondNs);
        int count;
        ulong targetDuration;

        if (cueTimeline != null)
        {
            count = cueTimeline.Count;
            targetDuration = checked(
                (cueTimeline.MaxDurationNs + secondNs - 1) / secondNs
            );
        }
        else
        {
            ulong count64 = durationNs / segmentNs;

            if (durationNs % segmentNs != 0)
                count64++;

            count = checked((int)count64);
            targetDuration = (ulong)segmentSeconds;
        }

        var playlist = StringBuilderPool.Rent();

        try
        {
            playlist.AppendLine("#EXTM3U");
            playlist.AppendLine("#EXT-X-PLAYLIST-TYPE:VOD");
            playlist.AppendLine("#EXT-X-VERSION:7");
            playlist.Append("#EXT-X-TARGETDURATION:")
                    .Append(targetDuration)
                    .Append('\n');
            playlist.AppendLine("#EXT-X-MEDIA-SEQUENCE:0");
            playlist.Append("#EXT-X-MAP:URI=\"init.mp4?audio=")
                    .Append(audio)
                    .AppendLine("\"");

            for (int i = 0; i < count; i++)
            {
                ulong itemDurationNs = cueTimeline != null
                    ? cueTimeline.Segments[i].DurationNs
                    : i + 1 == count
                        ? durationNs - (ulong)i * segmentNs
                        : segmentNs;

                playlist
                    .Append("#EXTINF:")
                    .Append(
                        ((double)itemDurationNs / secondNs).ToString(
                            cueTimeline != null ? "0.######" : "0.###",
                            System.Globalization.CultureInfo.InvariantCulture
                        )
                    )
                    .AppendLine(",");

                playlist
                    .Append("seg/")
                    .Append(i)
                    .AppendLine(".m4s");
            }

            playlist.AppendLine("#EXT-X-ENDLIST");

            return ContentTo(
                playlist,
                "application/vnd.apple.mpegurl; charset=utf-8"
            );
        }
        finally
        {
            StringBuilderPool.Return(playlist);
        }
    }
    #endregion

    #region init.mp4
    [AllowAnonymous]
    [HttpGet("/gst/{id}/init.mp4")]
    public async Task VideoInit(ulong id, int audio)
    {
        SetHeadersNoCache();

        var gstask = GService.Get(id);
        if (gstask == null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!await gstask.EnsureInitAsync(audio, HttpContext.RequestAborted).ConfigureAwait(false))
        {
            Response.StatusCode = StatusCodes.Status502BadGateway;
            return;
        }

        if (!gstask.TryOpenInitFile(out var initFile))
        {
            Response.StatusCode = StatusCodes.Status502BadGateway;
            return;
        }

        await SendMp4File(initFile, HttpContext.RequestAborted);
    }
    #endregion

    #region seg.m4s
    [AllowAnonymous]
    [HttpGet("/gst/{id}/seg/{index:int}.m4s")]
    public async Task VideoSeg(ulong id, int index)
    {
        SetHeadersNoCache();

        var gstask = GService.Get(id);
        if (gstask == null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        gstask.PinSegmentFile(index);

        var segSw = System.Diagnostics.Stopwatch.StartNew();
        bool cacheHit = false;
        long ensureMs = -1;

        try
        {
            if (gstask.IsFrozen)
            {
                try
                {
                    await gstask.semaphore.WaitAsync().ConfigureAwait(false);
                    gstask.Defrost();
                }
                finally
                {
                    gstask.semaphore.Release();
                }
            }

            if (gstask.TryOpenSegmentFile(index, out var cachedSegment))
            {
                cacheHit = true;
                gstask.SetClientSegmentIndex(index, cacheHit: true);
                gstask.QueueSegmentPrefetch(index);

                await SendMp4File(
                    cachedSegment,
                    HttpContext.RequestAborted
                );

                try
                {
                    System.IO.File.AppendAllText(
                        "/root/lampac/data/gst_seg.log",
                        $"{DateTime.UtcNow:HH:mm:ss} id={id} seg={index} hit=True ensureMs=-1 totalMs={segSw.ElapsedMilliseconds} bytes={cachedSegment.Length}\n"
                    );
                }
                catch { }
            }
            else
            {
                gstask.SetClientSegmentIndex(index, cacheHit: false);
                gstask.CancelSegmentPrefetch();

                try
                {
                    await gstask.semaphore.WaitAsync(HttpContext.RequestAborted).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    Response.StatusCode = StatusCodes.Status410Gone;
                    return;
                }

                CachedSegmentFile segmentFile = default;

                try
                {
                    if (!gstask.TryOpenSegmentFile(index, out segmentFile))
                    {
                        var ensureSw = System.Diagnostics.Stopwatch.StartNew();
                        bool ensured = gstask.EnsureClientSegment(index, HttpContext.RequestAborted);
                        ensureMs = ensureSw.ElapsedMilliseconds;
                        if (!ensured)
                        {
                            if (HttpContext.RequestAborted.IsCancellationRequested)
                                return;

                            Response.StatusCode = StatusCodes.Status502BadGateway;
                            return;
                        }

                        if (!gstask.TryOpenSegmentFile(index, out segmentFile))
                        {
                            if (HttpContext.RequestAborted.IsCancellationRequested)
                                return;

                            Response.StatusCode = StatusCodes.Status502BadGateway;
                            return;
                        }
                    }
                }
                finally
                {
                    gstask.semaphore.Release();
                }

                gstask.QueueSegmentPrefetch(index);

                await SendMp4File(
                    segmentFile,
                    HttpContext.RequestAborted
                );

                try
                {
                    System.IO.File.AppendAllText(
                        "/root/lampac/data/gst_seg.log",
                        $"{DateTime.UtcNow:HH:mm:ss} id={id} seg={index} hit={cacheHit} ensureMs={ensureMs} totalMs={segSw.ElapsedMilliseconds} bytes={segmentFile.Length}\n"
                    );
                }
                catch { }
            }
        }
        finally
        {
            gstask.UnpinSegmentFile(index);
        }
    }
    #endregion


    #region subs.m3u8
    [AllowAnonymous]
    [HttpGet("/gst/{id}/subs/{index}.m3u8")]
    public ActionResult SubsPlaylist(ulong id, int index)
    {
        SetHeadersNoCache();

        var gstask = GService.Get(id);
        if (gstask == null)
            return NotFound();

        const ulong secondNs = 1_000_000_000UL;

        CueTimeline cueTimeline = gstask.cueTimeline;
        ulong durationNs = gstask.probe.DurationNs > 0
            ? checked((ulong)gstask.probe.DurationNs)
            : 200UL * 60UL * secondNs; // 200 min

        int segmentSeconds = Math.Max(1, gstask.conf.segment_seconds);
        ulong segmentNs = checked((ulong)segmentSeconds * secondNs);
        int count;
        ulong targetDuration;

        if (cueTimeline != null)
        {
            count = cueTimeline.Count;
            targetDuration = checked(
                (cueTimeline.MaxDurationNs + secondNs - 1) / secondNs
            );
        }
        else
        {
            ulong count64 = durationNs / segmentNs;

            if (durationNs % segmentNs != 0)
                count64++;

            count = checked((int)count64);
            targetDuration = (ulong)segmentSeconds;
        }

        var playlist = StringBuilderPool.Rent();

        try
        {
            playlist.AppendLine("#EXTM3U");
            playlist.AppendLine("#EXT-X-PLAYLIST-TYPE:VOD");
            playlist.AppendLine("#EXT-X-VERSION:3");
            playlist.Append("#EXT-X-TARGETDURATION:")
                    .Append(targetDuration)
                    .Append('\n');
            playlist.AppendLine("#EXT-X-MEDIA-SEQUENCE:0");

            for (int i = 0; i < count; i++)
            {
                ulong itemDurationNs = cueTimeline != null
                    ? cueTimeline.Segments[i].DurationNs
                    : i + 1 == count
                        ? durationNs - (ulong)i * segmentNs
                        : segmentNs;

                playlist
                    .Append("#EXTINF:")
                    .Append(
                        ((double)itemDurationNs / secondNs).ToString(
                            cueTimeline != null ? "0.######" : "0.###",
                            System.Globalization.CultureInfo.InvariantCulture
                        )
                    )
                    .AppendLine(",");

                playlist
                    .Append(index)
                    .Append('/')
                    .Append(i)
                    .AppendLine(".vtt");
            }

            playlist.AppendLine("#EXT-X-ENDLIST");

            return ContentTo(
                playlist,
                "application/vnd.apple.mpegurl; charset=utf-8"
            );
        }
        finally
        {
            StringBuilderPool.Return(playlist);
        }
    }
    #endregion

    #region sub.vtt
    [AllowAnonymous]
    [HttpGet("/gst/{id}/subs/{index}/{seg}.vtt")]
    public async Task<ActionResult> SubVtt(ulong id, int index, int seg)
    {
        SetHeadersNoCache();

        var gstask = GService.Get(id);
        if (gstask == null)
            return NotFound();

        if (!gstask.conf.subtitles)
            return Ok();

        var sb = StringBuilderPool.Rent();

        try
        {
            if (!gstask.GetSubtitleVtt(sb, index, seg))
            {
                await Task.Delay(TimeSpan.FromSeconds(1));

                sb.Clear();
                gstask.GetSubtitleVtt(sb, index, seg);
            }

            return ContentTo(
                sb,
                "text/vtt; charset=utf-8"
            );
        }
        finally
        {
            StringBuilderPool.Return(sb);
        }
    }
    #endregion

    #region Helpers
    async Task SendMp4File(CachedSegmentFile file, CancellationToken cancellationToken)
    {
        try
        {
            using (file)
            {
                if (!file.IsValid)
                {
                    Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

                Response.ContentType = "video/mp4";
                Response.Headers.AcceptRanges = "bytes";

                long totalLength = file.Length;

                var range = Request.GetTypedHeaders()?.Range;

                if (range != null &&
                    range.Ranges.Count == 1 &&
                    string.Equals(range.Unit.Value, "bytes", StringComparison.OrdinalIgnoreCase))
                {
                    var item = range.Ranges.First();

                    long start;
                    long end;

                    if (item.From.HasValue)
                    {
                        start = item.From.Value;
                        end = item.To ?? totalLength - 1;
                    }
                    else
                    {
                        long suffixLength = item.To ?? 0;

                        if (suffixLength <= 0)
                        {
                            Response.StatusCode = StatusCodes.Status416RangeNotSatisfiable;
                            Response.Headers.ContentRange = $"bytes */{totalLength}";
                            return;
                        }

                        suffixLength = Math.Min(suffixLength, totalLength);

                        start = totalLength - suffixLength;
                        end = totalLength - 1;
                    }

                    if (start >= totalLength || end < start)
                    {
                        Response.StatusCode = StatusCodes.Status416RangeNotSatisfiable;
                        Response.Headers.ContentRange = $"bytes */{totalLength}";
                    }
                    else
                    {
                        end = Math.Min(end, totalLength - 1);

                        Response.StatusCode = StatusCodes.Status206PartialContent;
                        Response.Headers.ContentRange = $"bytes {start}-{end}/{totalLength}";
                        Response.ContentLength = end - start + 1;

                        await CopyFileRange(
                            file.Handle,
                            Response.Body,
                            start,
                            Response.ContentLength.Value,
                            cancellationToken
                        );
                    }
                }
                else
                {
                    Response.StatusCode = StatusCodes.Status200OK;
                    Response.ContentLength = totalLength;

                    await CopyFileRange(
                        file.Handle,
                        Response.Body,
                        0,
                        totalLength,
                        cancellationToken
                    );
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    static async Task CopyFileRange(
        SafeFileHandle handle,
        Stream body,
        long offset,
        long count,
        CancellationToken cancellationToken
    )
    {
        using var buffer = new BufferPool();

        while (count > 0)
        {
            int length = (int)Math.Min(buffer.Memory.Length, count);

            int read = await RandomAccess.ReadAsync(
                handle,
                buffer.Memory.Slice(0, length),
                offset,
                cancellationToken
            );

            if (read <= 0)
                break;

            await body.WriteAsync(
                buffer.Memory.Slice(0, read),
                cancellationToken
            );

            offset += read;
            count -= read;
        }
    }

    static string HlsQuoted(string value)
    {
        return value
            .Replace('"', '\'')
            .Replace('\r', ' ')
            .Replace('\n', ' ');
    }
    #endregion
}
