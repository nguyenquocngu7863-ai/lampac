using GstFfmpeg.Models;
using Shared.Services.Utilities;
using GstFfmpeg.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Win32.SafeHandles;
using Shared;
using Shared.Attributes;
using Shared.Services;
using Shared.Services.Pools;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace GstFfmpeg;

public class GstFfmpegController : BaseController
{
    #region status
    [HttpGet, AllowAnonymous]
    [Route("gst/status")]
    public ActionResult Status()
    {
        return Json(new
        {
            enabled = ModInit.conf.enable,
            backend = "ffmpeg"
        });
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

        var ff = await FfService.GetOrAdd(
            link ?? CrypTo.DecodeBase64(linkencode),
            user_id,
            session: session
        );
        if (ff.task == null)
        {
            Console.WriteLine($"GstFfmpeg: add rejected source. Reason={ff.error}");
            HttpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return Content(ff.error ?? "error");
        }

        var task = ff.task;

        return Json(new
        {
            id = task.id.ToString(),
            task.user_uid,
            hls = $"{host}/gst/{task.id}/master.m3u8",
            defaultAudio = (int?)null,
            task.probe
        });
    }
    #endregion

    #region remove
    [AllowAnonymous]
    [HttpGet("/gst/remove")]
    public ActionResult Remove(ulong id)
    {
        SetHeadersNoCache();

        if (!ModInit.conf.enable)
            return StatusCode(403);

        if (FfService.Get(id) == null)
            return StatusCode(404);

        if (FfService.TryRemove(id))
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

        if (FfService.Get(id) != null)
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

        var result = await FfService.GetProbe(sourceUrl).ConfigureAwait(false);
        if (result.probe == null)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return Content(result.error ?? "error");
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

        var ff = await FfService.GetOrAdd(link ?? CrypTo.DecodeBase64(linkencode), user_id, audio);
        if (ff.task == null)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return Content(ff.error ?? "error");
        }

        return LocalRedirect($"/gst/{ff.task.id}/master.m3u8?audio={audio}");
    }
    #endregion

    #region master.m3u8
    [AllowAnonymous]
    [HttpGet("/gst/{id}/master.m3u8")]
    public ActionResult MasterPlaylist(ulong id, int audio)
    {
        SetHeadersNoCache();

        var task = FfService.Get(id);
        if (task == null)
            return NotFound();

        var variant = task.hlsVariantInfo;
        var probe = task.probe;
        var sb = StringBuilderPool.Rent();

        try
        {
            sb.AppendLine("#EXTM3U");
            sb.AppendLine("#EXT-X-VERSION:7");
            sb.AppendLine();

            long bandwidth = task.GetHlsBandwidth(out long? averageBandwidth);
            sb.Append("#EXT-X-STREAM-INF:BANDWIDTH=").Append(bandwidth);
            if (averageBandwidth.HasValue)
                sb.Append(",AVERAGE-BANDWIDTH=").Append(averageBandwidth.Value);

            int width = variant?.Width > 0 ? variant.Width : probe?.Video?.Width ?? 0;
            int height = variant?.Height > 0 ? variant.Height : probe?.Video?.Height ?? 0;
            if (width > 0 && height > 0)
                sb.Append($",RESOLUTION={width}x{height}");
            if (!string.IsNullOrEmpty(variant?.Codecs))
                sb.Append($",CODECS=\"{variant.Codecs}\"");

            sb.AppendLine();
            sb.AppendLine($"/gst/{id}/video.m3u8?audio={audio}");

            return ContentTo(sb, "application/vnd.apple.mpegurl; charset=utf-8");
        }
        finally
        {
            StringBuilderPool.Return(sb);
        }
    }
    #endregion

    #region video.m3u8
    [AllowAnonymous]
    [HttpGet("/gst/{id}/video.m3u8")]
    public ActionResult VideoPlaylist(ulong id, int audio)
    {
        SetHeadersNoCache();

        var task = FfService.Get(id);
        if (task == null)
            return NotFound();

        var sb = StringBuilderPool.Rent();

        try
        {
            int segmentSeconds = Math.Max(1, task.conf.segment_seconds);

            // ffmpeg ghi file ro le; HLS van dang chay -> playlist kieu EVENT,
            // liet ke so segment seam co + ENDLIST khi da xong.
            int available = task.SegmentCount;
            int count = available;
            if (count <= 0)
                count = 1;

            bool finished = task.IsEos || task.IsDead;
            

            sb.AppendLine("#EXTM3U");
            sb.AppendLine(finished ? "#EXT-X-PLAYLIST-TYPE:VOD" : "#EXT-X-PLAYLIST-TYPE:EVENT");
            sb.AppendLine("#EXT-X-VERSION:7");
            sb.Append("#EXT-X-TARGETDURATION:").Append(segmentSeconds).Append('\n');
            sb.AppendLine("#EXT-X-MEDIA-SEQUENCE:0");
            sb.Append("#EXT-X-MAP:URI=\"init.mp4?audio=").Append(audio).AppendLine("\"");

            for (int i = 0; i < count; i++)
            {
                sb.Append("#EXTINF:").Append(segmentSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)).AppendLine(",");
                sb.Append("seg/").Append(i).AppendLine(".m4s");
            }

            if (finished)
                sb.AppendLine("#EXT-X-ENDLIST");

            return ContentTo(sb, "application/vnd.apple.mpegurl; charset=utf-8");
        }
        finally
        {
            StringBuilderPool.Return(sb);
        }
    }
    #endregion

    #region init.mp4
    [AllowAnonymous]
    [HttpGet("/gst/{id}/init.mp4")]
    public async Task VideoInit(ulong id, int audio)
    {
        SetHeadersNoCache();

        var task = FfService.Get(id);
        if (task == null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!task.TryOpenInitFile(out var initFile))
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

        var task = FfService.Get(id);
        if (task == null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!task.TryOpenSegmentFile(index, out var segmentFile))
        {
            Response.StatusCode = StatusCodes.Status502BadGateway;
            return;
        }

        await SendMp4File(segmentFile, HttpContext.RequestAborted);
    }
    #endregion

    #region gst.js + tracks.js
    [AllowAnonymous]
    [Staticache(10, always: true, setHeadersNoCache: true)]
    [HttpGet("/gst.js")]
    [HttpGet("/gst/js/{token}")]
    public ActionResult GstJs(string token)
    {
        if (!ModInit.conf.enable)
            return ContentTo("// gst disabled", "application/javascript; charset=utf-8");

        string pluginDir = FindPluginDir();
        if (pluginDir == null)
            return ContentTo("// gst plugin not found", "application/javascript; charset=utf-8");

        var plugin = FileCache.ReadAllText(Path.Combine(pluginDir, "gst.js"), "gst.js")
            .Replace("{localhost}", CoreInit.Host(HttpContext))
            .Replace("{token}", System.Web.HttpUtility.UrlEncode(token));

        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Staticache(10, always: true, setHeadersNoCache: true)]
    [Route("gst/tracks.js")]
    [Route("gst/tracks/js/{token}")]
    public ActionResult Tracks(string token)
    {
        string pluginDir = FindPluginDir();
        if (pluginDir == null)
            return NotFound();

        string plugin = FileCache.ReadAllText(Path.Combine(pluginDir, "tracks.js"), "gstracks.js")
            .Replace("{localhost}", host)
            .Replace("{token}", System.Web.HttpUtility.UrlEncode(token));

        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    static string FindPluginDir()
    {
        string p = Path.Combine(ModInit.modpath, "plugins");
        if (System.IO.File.Exists(Path.Combine(p, "gst.js")))
            return p;

        string gstDir = Path.Combine(ModInit.modpath, "GStreamer", "plugins");
        if (System.IO.File.Exists(Path.Combine(gstDir, "gst.js")))
            return gstDir;

        return null;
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

                        await CopyFileRange(file.Handle, Response.Body, start, Response.ContentLength.Value, cancellationToken);
                    }
                }
                else
                {
                    Response.StatusCode = StatusCodes.Status200OK;
                    Response.ContentLength = totalLength;

                    await CopyFileRange(file.Handle, Response.Body, 0, totalLength, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    static async Task CopyFileRange(SafeFileHandle handle, Stream body, long offset, long count, CancellationToken cancellationToken)
    {
        using var buffer = new BufferPool();

        while (count > 0)
        {
            int length = (int)Math.Min(buffer.Memory.Length, count);
            int read = await RandomAccess.ReadAsync(handle, buffer.Memory.Slice(0, length), offset, cancellationToken);
            if (read <= 0)
                break;

            await body.WriteAsync(buffer.Memory.Slice(0, read), cancellationToken);
            offset += read;
            count -= read;
        }
    }
    #endregion
}
