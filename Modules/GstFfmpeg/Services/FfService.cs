using GstFfmpeg.Models;
using Shared;
using Shared.Services.Utilities;
using Shared.Services;
using Shared.Services.Hybrid;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace GstFfmpeg.Services;

public static class FfService
{
    public readonly record struct TaskResult(FfTask task, string error);
    public readonly record struct ProbeResult(ProbeInfo probe, string error);

    static readonly ConcurrentDictionary<ulong, FfTask> tasks = new();
    static readonly ConcurrentDictionary<ulong, TaskCompletionSource<bool>> waiters = new();
    static readonly object taskAddLock = new();

    static int cleanupRunning;
    static readonly Timer cleanupTimer = new(static _ => CleanupInactive(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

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

        if (tasks.TryGetValue(id, out var existing) && !existing.IsDead && !existing.IsEos)
        {
            existing.UpdateLastActive();
            return new(existing, null);
        }

        var ownWaiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiter = waiters.GetOrAdd(id, ownWaiter);

        if (!ReferenceEquals(waiter, ownWaiter))
        {
            if (await waiter.Task.ConfigureAwait(false) && tasks.TryGetValue(id, out var task) && !task.IsDead)
            {
                task.UpdateLastActive();
                return new(task, null);
            }
            return new(null, "probe");
        }

        try
        {
            if (sourceUrl.IndexOf(" ", StringComparison.Ordinal) >= 0)
                return new(null, "Uri");

            if (!Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                string.IsNullOrEmpty(uri.Host))
            {
                return new(null, "Uri");
            }

            string probeKey = $"ffprobe:{uri.GetLeftPart(UriPartial.Path)}";
            var hybridCache = HybridCache.Get();
            ProbeInfo probe;

            if (!hybridCache.TryGetValue(probeKey, out probe))
            {
                var probeResult = await FfProbe.Get(sourceUrl).ConfigureAwait(false);
                if (probeResult.probe == null)
                    return new(null, probeResult.error ?? "probe");

                probe = probeResult.probe;
                hybridCache.Set(probeKey, probe, TimeSpan.FromHours(6));
            }

            if (!probe.Tracks.Exists(i => i.Type == "audio") && probe.Video == null)
                return new(null, "not media");

            var conf = ModInit.conf;
            if (conf.conf_uids != null && conf.conf_uids.TryGetValue(uid, out var uidconf))
                conf = uidconf;

            var task = new FfTask(id, uid, sourceUrl, audio, probe, conf);

            lock (taskAddLock)
            {
                int maxTasks = ModInit.conf.maxTasks;
                while (maxTasks > 0 && tasks.Count >= maxTasks)
                {
                    var oldestKey = tasks.OrderBy(x => x.Value.lastActive).Select(x => x.Key).FirstOrDefault();
                    if (oldestKey == 0)
                        break;
                    if (tasks.TryRemove(oldestKey, out var removed))
                        removed.Dispose();
                }
                tasks[id] = task;
            }

            bool ready = await task.EnsureReadyAsync(CancellationToken.None).ConfigureAwait(false);
            if (!ready)
            {
                if (tasks.TryRemove(id, out var failed))
                    failed.Dispose();
                return new(null, "ffmpeg start");
            }

            ownWaiter.TrySetResult(true);
            return new(task, null);
        }
        catch (Exception ex)
        {
            return new(null, ex.GetType().Name);
        }
        finally
        {
            waiters.TryRemove(id, out _);
        }
    }

    public static FfTask Get(ulong id)
    {
        if (tasks.TryGetValue(id, out var task) && !task.IsDead)
        {
            task.UpdateLastActive();
            return task;
        }
        return null;
    }

    public static bool TryRemove(ulong id)
    {
        if (tasks.TryRemove(id, out var task))
        {
            task.Dispose();
            return true;
        }
        return false;
    }

    public static async Task<ProbeResult> GetProbe(string sourceUrl)
    {
        if (string.IsNullOrEmpty(sourceUrl))
            return new(null, "Uri");

        if (!Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri))
            return new(null, "Uri");

        string probeKey = $"ffprobe:{uri.GetLeftPart(UriPartial.Path)}";
        var hybridCache = HybridCache.Get();
        if (hybridCache.TryGetValue(probeKey, out ProbeInfo cached))
            return new(cached, null);

        var result = await FfProbe.Get(sourceUrl).ConfigureAwait(false);
        if (result.probe == null)
            return new(null, result.error ?? "probe");

        hybridCache.Set(probeKey, result.probe, TimeSpan.FromHours(6));
        return new(result.probe, null);
    }

    static void CleanupInactive()
    {
        if (Interlocked.Exchange(ref cleanupRunning, 1) == 1)
            return;

        try
        {
            var now = DateTime.UtcNow;
            foreach (var item in tasks)
            {
                if (now > item.Value.lastActive.AddMinutes(ModInit.conf.inactiveMinutes + 5) || item.Value.IsDead)
                {
                    if (tasks.TryRemove(item.Key, out var removed))
                        removed.Dispose();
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
        {
            try { item.Value.Dispose(); } catch { }
        }
        tasks.Clear();
    }
}
