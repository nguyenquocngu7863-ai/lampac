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
    readonly object initLock = new();
    Process initProc;

    // idempotent in-flight segment tasks so overlapping client requests wait on the same ffmpeg
    readonly ConcurrentDictionary<int, Task<bool>> inflight = new();

    public int SegmentSeconds => Math.Max(1, conf.segment_seconds);

    // Total segments derived from probe duration -> full VOD playlist from the start.
    public int SegmentCount
    {
        get
        {
            long durationNs = probe.DurationNs;
            if (durationNs <= 0)
                return 1;
            double segments = durationNs / 1_000_000_000d / SegmentSeconds;
            return Math.Max(1, (int)Math.Ceiling(segments));
        }
    }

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

    bool CopyVideo()
    {
        string vcodec = probe.Video?.Codec ?? "";
        return vcodec == "h264"
            || (vcodec == "hevc" && !conf.transcodeH265)
            || (vcodec == "av1" && !conf.transcodeAV1)
            || vcodec == "vp9";
    }

    string Ffmpeg => string.IsNullOrWhiteSpace(conf.ffmpeg) ? "ffmpeg" : conf.ffmpeg;

    void AddVideoArgs(List<string> args)
    {
        if (CopyVideo())
        {
            args.Add("-c:v");
            args.Add("copy");
            return;
        }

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

    void AddAudioArgs(List<string> args)
    {
        args.Add("-c:a");
        args.Add("aac");
        args.Add("-b:a");
        args.Add($"{Math.Max(1, conf.aac_bitrate)}k");
        int channels = conf.aac_channels > 0 ? conf.aac_channels : 2;
        args.Add("-ac");
        args.Add(channels.ToString(CultureInfo.InvariantCulture));
    }

    // mp4 + fMP4 init: ffmpeg builds fMP4 from the first keyframe; no HLS muxer
    // here because the HLS muxer reacts badly to -copyts/-t on remote inputs.
    List<string> BuildInitArgs()
    {
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "error", "-nostdin",
            "-fflags", "+genpts",
            "-i", sourceUrl,
            "-map", "0:v:0",
            "-map", $"0:a:{audioIndex}?"
        };

        AddVideoArgs(args);
        AddAudioArgs(args);

        // -t 0.2 + frag_keyframe: ffmpeg writes the fMP4 boxes (ftyp/moov) right
        // away and stops before burning CPU on the rest of the segment.
        args.Add("-t");
        args.Add("0.2");
        args.Add("-f");
        args.Add("mp4");
        args.Add("-movflags");
        args.Add("+frag_keyframe+empty_moov+default_base_moof");
        args.Add(Path.Combine(Dir, "init.tmp.mp4"));
        return args;
    }

    // On-demand segment: seek to the segment boundary and let ffmpeg cut exactly
    // one HLS segment. -copyts + -start_at_zero keeps the output timestamps normalized
    // (starts at 0) while -t limits to one segment duration.
    List<string> BuildSegmentArgs(int index, string outDir)
    {
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "error", "-nostdin",
            "-fflags", "+genpts",
            "-ss", (index * SegmentSeconds).ToString(CultureInfo.InvariantCulture),
            "-i", sourceUrl,
            "-map", "0:v:0",
            "-map", $"0:a:{audioIndex}?"
        };

        AddVideoArgs(args);
        AddAudioArgs(args);

        args.Add("-t");
        args.Add((SegmentSeconds + 0.5).ToString(CultureInfo.InvariantCulture));

        args.Add("-f");
        args.Add("hls");
        args.Add("-hls_segment_type");
        args.Add("fmp4");
        args.Add("-hls_time");
        args.Add(SegmentSeconds.ToString(CultureInfo.InvariantCulture));
        args.Add("-hls_playlist_type");
        args.Add("vod");
        args.Add("-hls_segment_filename");
        args.Add(Path.Combine(outDir, "s-%05d.m4s"));
        args.Add("-hls_flags");
        args.Add("independent_segments+temp_file");
        args.Add(Path.Combine(outDir, "list.m3u8"));
        return args;
    }

    Process StartFfmpeg(List<string> args, Action<Process> track = null)
    {
        var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = Ffmpeg,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            }
        };

        foreach (var a in args)
            proc.StartInfo.ArgumentList.Add(a);

        proc.StartInfo.Environment["LANG"] = "C.UTF-8";
        proc.StartInfo.Environment["LC_ALL"] = "C.UTF-8";
        proc.StartInfo.Environment.Remove("LD_PRELOAD");
        proc.StartInfo.Environment.Remove("LD_LIBRARY_PATH");

        proc.ErrorDataReceived += (_, e) => { if (e.Data != null) Console.WriteLine("FfFmpeg: " + e.Data); };
        proc.OutputDataReceived += (_, e) => { };

        if (!proc.Start())
        {
            proc.Dispose();
            return null;
        }

        track?.Invoke(proc);
        proc.BeginErrorReadLine();
        proc.BeginOutputReadLine();
        return proc;
    }

    bool InitReady()
    {
        lock (stateLock)
            return File.Exists(InitPath);
    }

    public bool IsHlsReady => InitReady();

    // Bootstrap init.mp4 once. Caller gets true only when init is on disk.
    public async Task<bool> EnsureReadyAsync(CancellationToken ct)
    {
        if (IsDead)
            return false;

        if (InitReady())
            return true;

        await sem.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (InitReady())
                return true;

            var proc = StartFfmpeg(BuildInitArgs());
            if (proc == null)
                return false;

            lock (initLock) { initProc = proc; }

            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < TimeSpan.FromSeconds(45) && !ct.IsCancellationRequested)
            {
                if (InitReady())
                    break;
                if (proc.HasExited)
                    break;
                await Task.Delay(150, ct).ConfigureAwait(false);
            }

            try { if (!proc.HasExited) proc.Kill(true); } catch { }

            string tmp = Path.Combine(Dir, "init.tmp.mp4");
            if (InitReady())
                return true;

            // mp4 muxer may have written the file already: check before giving up
            if (File.Exists(tmp) && new FileInfo(tmp).Length > 0)
            {
                lock (stateLock)
                {
                    if (!File.Exists(InitPath))
                        File.Move(tmp, InitPath);
                }
            }

            return InitReady();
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

    public bool IsSegmentReady(int index)
    {
        string path = Path.Combine(Dir, $"seg-{index:00000}.m4s");
        lock (stateLock)
            return File.Exists(path);
    }

    // On-demand: produce segment `index` if missing. Serialized per task so ffmpeg
    // instances cannot race on the same output file; callers that arrive while
    // the same segment is already being produced await the same task.
    public async Task<bool> EnsureSegmentAsync(int index, CancellationToken ct)
    {
        if (index < 0 || IsDead)
            return false;

        if (IsSegmentReady(index))
        {
            UpdateLastActive();
            return true;
        }

        var inflightTask = inflight.GetOrAdd(index, _ => ProduceSegmentAsync(index, CancellationToken.None));
        bool ok;
        try
        {
            ok = await inflightTask.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            if (inflightTask.IsCompleted)
                inflight.TryRemove(index, out _);
        }

        if (ok)
            UpdateLastActive();
        return ok;
    }

    async Task<bool> ProduceSegmentAsync(int index, CancellationToken ct)
    {
        await sem.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (IsSegmentReady(index))
                return true;

            if (!InitReady())
                return false;

            string target = Path.Combine(Dir, $"seg-{index:00000}.m4s");
            string tmpDir = Path.Combine(Dir, $"tmp-{index}-{Environment.CurrentManagedThreadId}");
            try
            {
                if (Directory.Exists(tmpDir))
                    Directory.Delete(tmpDir, true);
                Directory.CreateDirectory(tmpDir);
            }
            catch { }

            var proc = StartFfmpeg(BuildSegmentArgs(index, tmpDir));
            if (proc == null)
                return false;

            using (ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } }))
            {
                try { await proc.WaitForExitAsync(ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return false; }
            }

            string produced = Path.Combine(tmpDir, "s-00000.m4s");
            bool ok = File.Exists(produced) && new FileInfo(produced).Length > 0;
            if (ok)
            {
                lock (stateLock)
                {
                    if (!File.Exists(target))
                        File.Move(produced, target);
                }
            }

            try { Directory.Delete(tmpDir, true); } catch { }
            return ok;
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

    public List<string> SegmentFiles()
    {
        try
        {
            lock (stateLock)
                return Directory.GetFiles(Dir, "seg-*.m4s").Select(Path.GetFileName).ToList();
        }
        catch { return new List<string>(); }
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
            lock (initLock)
            {
                if (initProc != null && !initProc.HasExited)
                    initProc.Kill(true);
            }
        }
        catch { }

        try { initProc?.Dispose(); } catch { }
        try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch { }
    }
}
