using GstFfmpeg.Models;
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Linq;
using System.Threading.Tasks;

namespace GstFfmpeg.Services;

public static class FfProbe
{
    public readonly record struct ProbeResult(ProbeInfo probe, string error);

    public static async Task<ProbeResult> Get(string sourceUrl, int timeoutSeconds = 30)
    {
        try
        {
            var (stdout, stderr, exitCode) = await RunProbe(sourceUrl, timeoutSeconds);

            if (!string.IsNullOrWhiteSpace(stdout))
            {
                var probe = Parse(stdout);
                if (probe != null)
                    return new(probe, null);
            }

            return new(null, Failure(stderr, exitCode));
        }
        catch (Exception error)
        {
            return new(null, $"probe process: {error.GetType().Name}");
        }
    }

    static string Failure(string stderr, int exitCode)
    {
        string text = (stderr ?? string.Empty).Trim();
        if (text.Length > 300)
            text = text[..300];
        return $"ffprobe exit {exitCode}: {text}";
    }

    static async Task<(string stdout, string stderr, int exitCode)> RunProbe(string sourceUrl, int timeoutSeconds)
    {
        using var process = new Process();

        var stdout = new StringBuilder(64 * 1024);
        var stderr = new StringBuilder(8 * 1024);

        string ffprobe = string.IsNullOrWhiteSpace(ModInit.conf.ffprobe)
            ? "ffprobe"
            : ModInit.conf.ffprobe;

        process.StartInfo = new ProcessStartInfo
        {
            FileName = ffprobe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        process.StartInfo.Environment["LANG"] = "C.UTF-8";
        process.StartInfo.Environment["LC_ALL"] = "C.UTF-8";
        process.StartInfo.Environment.Remove("LD_PRELOAD");
        process.StartInfo.Environment.Remove("LD_LIBRARY_PATH");

        process.StartInfo.ArgumentList.Add("-v");
        process.StartInfo.ArgumentList.Add("quiet");
        process.StartInfo.ArgumentList.Add("-print_format");
        process.StartInfo.ArgumentList.Add("json");
        process.StartInfo.ArgumentList.Add("-show_format");
        process.StartInfo.ArgumentList.Add("-show_streams");
        process.StartInfo.ArgumentList.Add("-analyzeduration");
        process.StartInfo.ArgumentList.Add("5000000");
        process.StartInfo.ArgumentList.Add("-probesize");
        process.StartInfo.ArgumentList.Add("5000000");
        process.StartInfo.ArgumentList.Add(sourceUrl);

        process.OutputDataReceived += (_, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };

        if (!process.Start())
            return (null, null, -1);

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds + 3));
        using var registration = timeoutCts.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(true); } catch { }
        });

        await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);

        if (process.HasExited)
            return (stdout.ToString(), stderr.ToString(), process.ExitCode);

        return (stdout.ToString(), stderr.ToString(), -1);
    }

    static ProbeInfo Parse(string json)
    {
        try
        {
            var root = JObject.Parse(json);
            var format = root["format"] as JObject;
            var streams = root["streams"] as JArray;
            if (format == null || streams == null)
                return null;

            var probe = new ProbeInfo();
            double duration = 0;
            if (double.TryParse(format.Value<string>("duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d > 0)
                duration = d;
            probe.DurationNs = (long)Math.Round(duration * 1_000_000_000d);

            string formatName = (format.Value<string>("format_name") ?? string.Empty).ToLowerInvariant();
            probe.ContainerName = formatName;
            probe.ContainerCapsName = ContainerCaps(formatName);

            int videoIndex = 0;
            int audioIndex = 0;

            foreach (var stream in streams)
            {
                string codecType = (stream.Value<string>("codec_type") ?? string.Empty).ToLowerInvariant();
                if (codecType != "video" && codecType != "audio" && codecType != "subtitle")
                    continue;

                string codecName = (stream.Value<string>("codec_name") ?? string.Empty).ToLowerInvariant();
                string capsName = CapsName(codecType, codecName);

                var track = new TrackInfo
                {
                    Type = codecType,
                    CapsName = capsName,
                    Codec = codecName,
                    Language = stream["tags"]?["language"]?.ToString() ?? "und",
                    Title = stream["tags"]?["title"]?.ToString()
                };

                if (codecType == "video")
                {
                    track.Index = videoIndex;
                    track.PadName = $"video_{videoIndex}";
                    videoIndex++;

                    track.Width = stream.Value<int?>("width");
                    track.Height = stream.Value<int?>("height");

                    string fr = stream.Value<string>("r_frame_rate");
                    if (!string.IsNullOrEmpty(fr))
                    {
                        var parts = fr.Split('/');
                        if (parts.Length == 2 &&
                            int.TryParse(parts[0], out int num) &&
                            int.TryParse(parts[1], out int den) &&
                            num > 0 && den > 0)
                        {
                            track.FrameRateNum = num;
                            track.FrameRateDen = den;
                        }
                    }
                }
                else if (codecType == "audio")
                {
                    track.Index = audioIndex;
                    track.PadName = $"audio_{audioIndex}";
                    audioIndex++;

                    track.Channels = stream.Value<int?>("channels");
                    if (int.TryParse(stream.Value<string>("sample_rate"), out int rate))
                        track.Rate = rate;
                }
                else
                {
                    track.Index = probe.Tracks.Count(t => t.Type == "subtitle");
                    track.PadName = $"subtitle_{track.Index}";
                }

                probe.Tracks.Add(track);
            }

            return probe;
        }
        catch
        {
            return null;
        }
    }

    static string ContainerCaps(string formatName)
    {
        if (formatName.Contains("matroska"))
            return "video/x-matroska";
        if (formatName.Contains("webm"))
            return "video/webm";
        if (formatName.Contains("avi"))
            return "video/x-msvideo";
        if (formatName.Contains("mp4") || formatName.Contains("mov"))
            return "video/mp4";
        if (formatName.Contains("mpegts"))
            return "video/mpegts";
        if (formatName.Contains("hls"))
            return "application/x-hls";
        return "video/x-generic";
    }

    static string CapsName(string type, string codec)
    {
        if (type == "video")
        {
            return codec switch
            {
                "h264" => "video/x-h264",
                "hevc" => "video/x-h265",
                "av1" => "video/x-av1",
                "vp9" => "video/x-vp9",
                "vp8" => "video/x-vp8",
                _ => "video/x-" + codec
            };
        }

        if (type == "audio")
        {
            return codec switch
            {
                "aac" => "audio/mpeg",
                "ac3" => "audio/x-ac3",
                "eac3" => "audio/x-eac3",
                "mp3" => "audio/mpeg",
                "opus" => "audio/x-opus",
                "vorbis" => "audio/x-vorbis",
                "flac" => "audio/x-flac",
                "dts" => "audio/x-dts",
                _ => "audio/x-" + codec
            };
        }

        return codec switch
        {
            "subrip" => "subrip",
            "ass" or "ssa" => "ass",
            "webvtt" => "text",
            _ => codec
        };
    }
}
