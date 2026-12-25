using GstFfmpeg.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GstFfmpeg.Services;

public sealed class FfTask : IDisposable
{
    public ulong id { get; }
    public string user_uid { get; }
    public string sourceUrl { get; }
    public int audioIndex { get; }
    public ProbeInfo probe { get; }
    public ModuleConf conf { get; }
    public HlsVariantInfo hlsVariantInfo { get; private set; }
    public DateTime lastActive { get; private set; } = DateTime.UtcNow;
    public bool IsDead { get; private set; }
    public bool IsEos { get; private set; }

    public string Dir => Path.Combine("cache", "gstranscoding", id.ToString(CultureInfo.InvariantCulture));
    public string InitPath => Path.Combine(Dir, "init.mp4");

    readonly SemaphoreSlim sem = new(1, 1);
    readonly object stateLock = new();
    Process proc;
    bool started;
    readonly List<string> segNames = new();
    double segmentDuration = 6;

    public FfTask(ulong id, string user_uid, string sourceUrl, int audioIndex, ProbeInfo probe, ModuleConf conf)
    {
        this.id = id;
        this.user_uid = user_uid;
        this.sourceUrl = sourceUrl;
        this.audioIndex = audioIndex;
        this.probe = probe;
        this.conf = conf;

        BuildVariantInfo();

        try
        {
            if (Directory.Exists(Dir))
                Directory.Delete(Dir, true);
            Directory.CreateDirectory(Dir);
        }
        catch { }
    }

    void BuildVariantInfo()
    {
        var v = probe.Video;
        var a = probe.Tracks.FirstOrDefault(t => t.Type == "audio" && t.Index == audioIndex);

        string vcodec = v?.Codec switch
        {
            "h264" => "avc1.64001f",
            "hevc" => "hvc1.1.6.L93.B0",
            "av1" => "av01.0.08M.08",
            "vp9" => "vp09.00.10.08",
            _ => null
        };

        string acodec = a?.Codec switch
        {
            "aac" => "mp4a.40.2",
            "opus" => "opus",
            "mp3" => "mp4a.6b",
            _ => "mp4a.40.2"
        };

        string codecs = string.Join(",", new[] { vcodec, acodec }.Where(x => !string.IsNullOrEmpty(x)));

        hlsVariantInfo = new HlsVariantInfo
        {
            Codecs = codecs,
            VideoRange = "SDR",
            Width = v?.Width ?? 0,
            Height = v?.Height ?? 0,
            FrameRate = v?.FrameRate ?? 0
        };
    }

    public void UpdateLastActive() => lastActive = DateTime.UtcNow;

    public bool IsHlsReady
    {
        get
        {
            lock (stateLock)
                return File.Exists(InitPath) && File.Exists(Path.Combine(Dir, "seg-00000.m4s"));
        }
    }

    public List<string> SegmentFiles()
    {
        lock (stateLock)
            return segNames.ToList();
    }

    List<string> BuildArgs()
    {
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "error", "-nostdin",
            "-fflags", "+genpts",
            "-i", sourceUrl,
            "-map", "0:v:0",
            "-map", $"0:a:{audioIndex}?"
        };

        var v = probe.Video;
        string vcodec = v?.Codec ?? "";
        bool copyVideo = vcodec == "h264" || (vcodec == "hevc" && !conf.transcodeH265) || vcodec == "av1" && !conf.transcodeAV1 || vcodec == "vp9";

        if (copyVideo)
        {
            args.Add("-c:v");
            args.Add("copy");
        }
        else
        {
            args.Add("-c:v");
            args.Add("libx264");
            args.Add("-preset");
            args.Add(conf.x264Ultrafast ? "ultrafast" : "veryfast");
            args.Add("-tune");
            args.Add("zerolatency");
            args.Add("-profile:v");
            args.Add("main");
            args.Add("-b:v");
            args.Add((Math.Max(1, conf.video_bitrate) * 1000).ToString(CultureInfo.InvariantCulture));
            args.Add("-g");
            args.Add("40");
            args.Add("-keyint_min");
            args.Add("40");
            args.Add("-sc_threshold");
            args.Add("0");
        }

        args.Add("-c:a");
        args.Add("aac");
        args.Add("-b:a");
        args.Add($"{Math.Max(1, conf.aac_bitrate)}k");
        int channels = conf.aac_channels > 0 ? conf.aac_channels : 2;
        args.Add("-ac");
        args.Add(channels.ToString(CultureInfo.InvariantCulture));

        args.Add("-f");
        args.Add("hls");
        args.Add("-hls_segment_type");
        args.Add("fmp4");
        args.Add("-hls_time");
        args.Add(Math.Max(1, conf.segment_seconds).ToString(CultureInfo.InvariantCulture));
        args.Add("-hls_playlist_type");
        args.Add("vod");
        args.Add("-hls_segment_filename");
        args.Add(Path.Combine(Dir, "seg-%05d.m4s"));
        args.Add("-hls_flags");
        args.Add("independent_segments+temp_file");
        args.Add(Path.Combine(Dir, "master.m3u8"));

        return args;
    }

    public async Task<bool> EnsureReadyAsync(CancellationToken ct)
    {
        if (IsEos || IsDead)
            return IsHlsReady;

        await sem.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (started && proc != null && !proc.HasExited)
                return true;

            if (IsHlsReady)
                return true;

            string ffmpeg = string.IsNullOrWhiteSpace(conf.ffmpeg) ? "ffmpeg" : conf.ffmpeg;

            proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ffmpeg,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8
                }
            };

            foreach (var a in BuildArgs())
                proc.StartInfo.ArgumentList.Add(a);

            proc.StartInfo.Environment["LANG"] = "C.UTF-8";
            proc.StartInfo.Environment["LC_ALL"] = "C.UTF-8";
            proc.StartInfo.Environment.Remove("LD_PRELOAD");
            proc.StartInfo.Environment.Remove("LD_LIBRARY_PATH");

            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) Console.WriteLine("FfFmpeg: " + e.Data); };
            proc.OutputDataReceived += (_, e) => { };
            proc.EnableRaisingEvents = true;
            proc.Exited += (_, _) => { IsEos = true; };

            if (!proc.Start())
                return false;

            started = true;
            proc.BeginErrorReadLine();
            proc.BeginOutputReadLine();

            // chờ init + segment đầu
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < TimeSpan.FromSeconds(30) && !ct.IsCancellationRequested)
            {
                if (IsHlsReady || IsEos || proc.HasExited)
                    break;
                await Task.Delay(200, ct).ConfigureAwait(false);
            }

            return IsHlsReady;
        }
        catch
        {
            return false;
        }
        finally
        {
            sem.Release();
        }
    }

    public bool TryOpenInitFile(out CachedSegmentFile file)
    {
        file = default;
        try
        {
            if (!File.Exists(InitPath))
                return false;
            var handle = File.OpenHandle(InitPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = RandomAccess.GetLength(handle);
            file = new CachedSegmentFile(length, handle);
            return file.IsValid;
        }
        catch
        {
            return false;
        }
    }

    public bool TryOpenSegmentFile(int index, out CachedSegmentFile file)
    {
        file = default;
        try
        {
            string path = Path.Combine(Dir, $"seg-{index:00000}.m4s");
            if (!File.Exists(path))
                return false;
            var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = RandomAccess.GetLength(handle);
            file = new CachedSegmentFile(length, handle);
            return file.IsValid;
        }
        catch
        {
            return false;
        }
    }

    public int SegmentCount
    {
        get
        {
            try
            {
                var files = Directory.GetFiles(Dir, "seg-*.m4s");
                return files.Length;
            }
            catch { return 0; }
        }
    }

    public string ReadMasterPlaylist()
    {
        try
        {
            string p = Path.Combine(Dir, "master.m3u8");
            if (File.Exists(p))
                return File.ReadAllText(p);
        }
        catch { }
        return null;
    }

    public long GetHlsBandwidth(out long? averageBandwidth)
    {
        averageBandwidth = Math.Max(1, conf.video_bitrate) * 1000L + Math.Max(1, conf.aac_bitrate) * 1000L;
        return averageBandwidth.Value * 150 / 100;
    }

    public void Dispose()
    {
        if (IsDead)
            return;

        IsDead = true;
        try
        {
            if (proc != null && !proc.HasExited)
                proc.Kill(true);
        }
        catch { }

        try { proc?.Dispose(); } catch { }
        try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch { }
    }


}
