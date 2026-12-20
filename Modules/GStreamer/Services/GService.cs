using GStreamer.Models;
using Shared.Services;
using Shared.Services.Hybrid;
using Shared.Services.Utilities;
using System;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace GStreamer.Services;

public static class GService
{
    public readonly record struct TaskResult(GStask task, string error);

    public readonly record struct ProbeResult(ProbeInfo probe, string error);

    static ConcurrentDictionary<ulong, GStask> tasks = new();
    static readonly ConcurrentDictionary<ulong, TaskCompletionSource<bool>> waiters = new();
    static readonly ConcurrentDictionary<string, Lazy<Task<ProbeResult>>> probeWaiters = new(StringComparer.Ordinal);

    // Query dinh danh file tren cac source stream (torrserver /stream?link=&index=,
    // pidtor tsid=...). Cac query con lai (auth uid/token, flag play/preload/...)
    // khong doi theo file nen cat bo de cache hit.
    static readonly FrozenSet<string> ProbeFileQueryKeys = new HashSet<string>(
        new[] { "link", "index", "tsid", "id", "hash", "file", "path" },
        StringComparer.OrdinalIgnoreCase
    ).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    static readonly object taskAddLock = new();

    static int cleanupRunning;
    static readonly Timer cleanupTimer = new(
        static _ => CleanupInactive(),
        null,
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(1)
    );

    #region GetOrAdd
    public static async Task<TaskResult> GetOrAdd(string sourceUrl, string uid, int audio = 0, string session = null)
    {
        if (string.IsNullOrEmpty(sourceUrl) || string.IsNullOrEmpty(uid))
            return new(null, "uid");

        var hash = Fnv1a.Hash(sourceUrl);
        Fnv1a.Append(ref hash, uid);
        Fnv1a.Append(ref hash, audio);
        if (!string.IsNullOrWhiteSpace(session))
            Fnv1a.Append(ref hash, session);

        ulong id = hash.H1;

        if (TryGetReusableTask(id, out var task))
            return new(task, null);

        var ownWaiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiter = waiters.GetOrAdd(id, ownWaiter);

        if (!ReferenceEquals(waiter, ownWaiter))
        {
            if (await waiter.Task.ConfigureAwait(false) &&
                tasks.TryGetValue(id, out task) &&
                !task.IsDead)
            {
                task.UpdateLastActive();
                return new(task, null);
            }

            return new(null, "probe");
        }
        else
        {
            try
            {
                if (TryGetReusableTask(id, out task))
                    return new(task, null);

                sourceUrl = Regex.Replace(sourceUrl, "/stream/[^\\?]+", "/stream");

                if (!Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                    string.IsNullOrEmpty(uri.Host))
                {
                    return new(null, "Uri");
                }

                var httpHeaders = await Http.ResponseHeaders(sourceUrl, timeoutSeconds: 45);
                if (httpHeaders == null)
                    return new(null, "ResponseHeaders");

                #region sourceUrl
                Uri requestUri = httpHeaders.RequestMessage?.RequestUri;
                if (requestUri == null)
                    return new(null, "RequestUri");

                bool redirect =
                    (int)httpHeaders.StatusCode == 301 ||
                    (int)httpHeaders.StatusCode == 302 ||
                    (int)httpHeaders.StatusCode == 307 ||
                    (int)httpHeaders.StatusCode == 308;

                if (redirect && httpHeaders.Headers.Location != null)
                    sourceUrl = new Uri(requestUri, httpHeaders.Headers.Location).AbsoluteUri;
                else
                    sourceUrl = requestUri.AbsoluteUri;

                if (!SafeHttpUrl.IsSafe(sourceUrl))
                    return new(null, "sourceUrl");
                #endregion

                // Cache theo host+path cua URL DA resolve (sau redirect),
                // bo query (token/expiry): path dinh danh file.
                // KHONG dung URL truoc redirect — vd mọi file AIO đều
                // chung path /lite/aiostreams/file.mkv, cache sai file
                // (mo file A thay track file B).
                // Rieng cac source stream gop chung mot path cho moi file
                // (torrserver /stream?link=&index=, pidtor tsid=...),
                // giu lai query dinh danh file (ProbeKeyFor), cat cac
                // query con lai.
                string probeKey;
                {
                    if (!Uri.TryCreate(sourceUrl, UriKind.Absolute, out var finalUri) ||
                        (finalUri.Scheme != Uri.UriSchemeHttp && finalUri.Scheme != Uri.UriSchemeHttps) ||
                        string.IsNullOrEmpty(finalUri.Host))
                    {
                        return new(null, "Uri");
                    }

                    probeKey = ProbeKeyFor(finalUri);
                }

                var probeResult = await GetProbeInfo(probeKey, sourceUrl).ConfigureAwait(false);
                if (probeResult.probe == null)
                    return new(null, probeResult.error);

                var probe = probeResult.probe;

                if (!probe.Tracks.Exists(i => i.Type == "audio"))
                    return new(null, "audio track not found");

                var conf = ModInit.conf;
                if (ModInit.conf.conf_uids != null && ModInit.conf.conf_uids.TryGetValue(uid, out var uidconf))
                    conf = uidconf;

                if (conf.hdr_to_sdr && probe.Video?.IsHdr == true)
                {
                    if (probe.Video.VideoTransfer != VideoTransfer.Pq &&
                        probe.Video.VideoTransfer != VideoTransfer.Hlg)
                    {
                        return new(null, "HDR tone mapping requires a PQ or HLG base layer");
                    }

                    if (!HdrToneMappingBackend.IsAvailable)
                        return new(null, HdrToneMappingBackend.UnavailableError);
                }

                bool transcodeAVI = probe.IsAVI && conf.transcodeAVI;

                if (!probe.IsMatroskaOrWebM && !transcodeAVI)
                {
                    // Input MP4/TS/HLS chua codec can transcode (vd AV1 trong link
                    // m3u8 cua trio Nga) thi nhan de transcode, chi khong co
                    // seek-cue nhu Matroska.
                    bool needTranscode =
                        probe.IsAV1 && conf.transcodeAV1 ||
                        probe.IsH265 && conf.transcodeH265 ||
                        probe.IsVP9 && conf.transcodeVP9 ||
                        probe.IsVP8 && conf.transcodeVP8 ||
                        probe.IsH264 && conf.transcodeH264 ||
                        probe.Video?.IsHdr == true && conf.hdr_to_sdr;

                    if (!needTranscode || probe.Video == null)
                        return new(null, $"not matroska/webm: {probe.ContainerCapsName ?? probe.ContainerName ?? "unknown"}");
                }

                bool supportedVideo =
                    probe.IsH264 ||
                    probe.IsH265 ||
                    probe.IsAV1 ||
                    probe.IsVP9 ||
                    probe.IsVP8 && conf.transcodeVP8 ||
                    transcodeAVI && probe.Video != null;

                if (!supportedVideo)
                    return new(null, "not mp4");

                // ResponseHeaders tra ve response DA dispose (using ben trong):
                // doc ContentLength khi upstream khong gui header nay
                // (chunked) se nem ObjectDisposed -> 500. Boc try/catch.
                long? contentLength = null;
                try { contentLength = httpHeaders.Content.Headers.ContentLength; } catch { }
                bool videoTranscoded =
                    conf.hdr_to_sdr && probe.Video?.IsHdr == true ||
                    probe.IsH264 && conf.transcodeH264 ||
                    probe.IsH265 && conf.transcodeH265 ||
                    probe.IsAV1 && conf.transcodeAV1 ||
                    probe.IsVP9 && conf.transcodeVP9 ||
                    probe.IsVP8 && conf.transcodeVP8 ||
                    probe.IsAVI && conf.transcodeAVI;

                CueTimeline cueTimeline = null;

                if (probe.IsMatroskaOrWebM && !videoTranscoded)
                {
                    cueTimeline = await MatroskaCueReader.Read(
                        sourceUrl,
                        contentLength,
                        probe.DurationNs
                    ).ConfigureAwait(false);
                }

                task = new GStask(
                    probe,
                    conf,
                    sourceUrl,
                    id,
                    uid,
                    audio,
                    contentLength,
                    cueTimeline
                );

                var removedTasks = new List<GStask>();

                lock (taskAddLock)
                {
                    foreach (var tk in tasks)
                    {
                        if (tk.Value.user_uid == uid && tk.Key != id)
                        {
                            if (tasks.TryRemove(tk.Key, out var removed))
                                removedTasks.Add(removed);
                        }
                    }

                    int maxTasks = ModInit.conf.maxTasks;

                    while (maxTasks > 0 && tasks.Count >= maxTasks)
                    {
                        ulong oldestId = 0;
                        GStask oldestTask = null;
                        DateTime oldestLastActive = DateTime.MaxValue;

                        foreach (var item in tasks)
                        {
                            DateTime lastActive = item.Value.lastActive;
                            if (oldestTask == null || lastActive < oldestLastActive)
                            {
                                oldestId = item.Key;
                                oldestTask = item.Value;
                                oldestLastActive = lastActive;
                            }
                        }

                        if (oldestTask == null)
                            break;

                        if (tasks.TryRemove(oldestId, out var removed))
                            removedTasks.Add(removed);
                    }

                    tasks[id] = task;
                }

                foreach (var removed in removedTasks)
                    removed.Dispose();

                return new(task, null);
            }
            finally
            {
                bool success = tasks.TryGetValue(id, out var completed) && !completed.IsDead;

                ownWaiter.TrySetResult(success);
                waiters.TryRemove(id, out _);
            }
        }
    }
    #endregion

    static string ProbeKeyFor(Uri uri)
    {
        string fileQuery = string.Empty;

        if (!string.IsNullOrEmpty(uri.Query) && uri.Query.Length > 1)
        {
            var kept = new List<string>();
            foreach (string pair in uri.Query.Substring(1).Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                string name = eq >= 0 ? pair.Substring(0, eq) : pair;
                if (!ProbeFileQueryKeys.Contains(name))
                    continue;

                kept.Add(eq >= 0 ? $"{name}={pair.Substring(eq + 1)}" : name);
            }

            if (kept.Count > 0)
            {
                kept.Sort(StringComparer.Ordinal);
                fileQuery = "?" + string.Join("&", kept);
            }
        }

        return $"ProbeInfo:{uri.GetLeftPart(UriPartial.Path)}{fileQuery}";
    }

    static bool TryGetReusableTask(ulong id, out GStask task)
    {
        task = null;

        if (!tasks.TryGetValue(id, out var existing))
            return false;

        // An EOS task has already consumed the source. Reusing its HLS cache
        // for a second playback starts the client at a dead pipeline instead
        // of decoding the file again. Treat it exactly like a dead task and
        // create a fresh GStreamer task on the next /gst/add.
        if (!existing.IsDead && !existing.IsEos)
        {
            existing.UpdateLastActive();
            task = existing;
            return true;
        }

        lock (taskAddLock)
        {
            if (tasks.TryGetValue(id, out var current) &&
                ReferenceEquals(current, existing) &&
                tasks.TryRemove(id, out var stale))
            {
                Serilog.Log.Information(
                    "Removing stale GStreamer task before replay. TaskId={TaskId}, IsDead={IsDead}, IsEos={IsEos}",
                    id,
                    stale.IsDead,
                    stale.IsEos
                );
                stale.Dispose();
            }
        }

        return false;
    }

    #region Get
    public static GStask Get(ulong id)
    {
        if (tasks.TryGetValue(id, out var task) && !task.IsDead)
        {
            task.UpdateLastActive();
            return task;
        }

        return null;
    }
    #endregion

    #region TryRemove
    public static bool TryRemove(ulong id)
    {
        if (tasks.TryRemove(id, out var task))
        {
            task.Dispose();
            return true;
        }

        return false;
    }
    #endregion


    #region GetProbe
    public static async Task<ProbeResult> GetProbe(string sourceUrl)
    {
        if (string.IsNullOrEmpty(sourceUrl))
            return new(null, "Uri");

        sourceUrl = Regex.Replace(sourceUrl, "/stream/[^\\?]+", "/stream");

        if (!SafeHttpUrl.IsSafe(sourceUrl) || !Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri))
        {
            return new(null, "Uri");
        }

        sourceUrl = uri.AbsoluteUri;
        string probeKey = ProbeKeyFor(uri);

        return await GetProbeInfo(probeKey, sourceUrl).ConfigureAwait(false);
    }

    static async Task<ProbeResult> GetProbeCore(string sourceUrl, string probeKey)
    {
        var hybridCache = HybridCache.Get();
        if (hybridCache.TryGetValue(probeKey, out ProbeInfo cachedProbe))
            return new(cachedProbe, null);

        var probeResult = await GSProbe.Get(sourceUrl);
        if (probeResult.probe == null)
            return new(null, probeResult.error ?? "probe");

        var probe = probeResult.probe;
        hybridCache.Set(probeKey, probe, TimeSpan.FromDays(1));

        return new(probe, null);
    }
    #endregion

    #region GetProbeInfo
    static async Task<ProbeResult> GetProbeInfo(string probeKey, string sourceUrl)
    {
        var hybridCache = HybridCache.Get();
        if (hybridCache.TryGetValue(probeKey, out ProbeInfo cachedProbe))
            return new(cachedProbe, null);

        var ownWaiter = new Lazy<Task<ProbeResult>>(
            () => GetProbeCore(sourceUrl, probeKey),
            LazyThreadSafetyMode.ExecutionAndPublication
        );

        var waiter = probeWaiters.GetOrAdd(probeKey, ownWaiter);

        try
        {
            return await waiter.Value.ConfigureAwait(false);
        }
        finally
        {
            if (ReferenceEquals(waiter, ownWaiter))
                probeWaiters.TryRemove(probeKey, out _);
        }
    }
    #endregion


    #region Cleanup/Dispose
    static void CleanupInactive()
    {
        if (Interlocked.Exchange(ref cleanupRunning, 1) == 1)
            return;

        try
        {
            var now = DateTime.UtcNow;

            foreach (var item in tasks)
            {
                var id = item.Key;
                var task = item.Value;
                var lastActive = task.lastActive;

                // Drop dead/unused tasks sooner on phones: 15 min hard cap
                // (was 60) after last activity; Frozen (pipeline + segment
                // cache released) after inactiveMinutes.
                if (now > lastActive.AddMinutes(15) || item.Value.IsDead)
                {
                    if (tasks.TryRemove(id, out var removed))
                        removed.Dispose();
                }
                else if (!item.Value.IsFrozen && now > lastActive.AddMinutes(ModInit.conf.inactiveMinutes))
                {
                    item.Value.Frozen();
                }
            }
        }
        catch { }
        finally
        {
            Volatile.Write(ref cleanupRunning, 0);
        }
    }

    public static void Dispose()
    {
        foreach (var item in tasks)
            item.Value.Dispose();
    }
    #endregion
}
