using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AdultMix;

public class AdultMixController : BaseSisiController
{
    static readonly HttpClient http = new HttpClient() { Timeout = TimeSpan.FromSeconds(20) };

    public AdultMixController() : base(ModInit.conf) { }

    [HttpGet, Staticache]
    [Route("mix")]
    async public Task<ActionResult> Index(string c, int pg = 1, string rnd = null)
    {
        if (pg < 1) pg = 1;

        if (string.IsNullOrWhiteSpace(c) || !AdultMixTo.Sources.ContainsKey(c))
            c = "all";

        var cache = await InvokeCacheResult($"mix:{c}:{pg}:{rnd}", 1, jsonContext.ListPlaylistItem, async e =>
        {
            string[] sources = AdultMixTo.PickSources(c, pg);
            var all = new List<PlaylistItem>(sources.Length * 6);
            var sem = new SemaphoreSlim(4, 4);

            // Trần 4s + tối đa 4 request song song: module nặng (Playwright/JAV)
            // không làm phình RAM/CPU và bị Android kill.
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));

            var tasks = sources.Select(async a =>
            {
                try
                {
                    await sem.WaitAsync(cts.Token);
                    try
                    {
                        string json = await http.GetStringAsync($"{host}/{a}?pg=1", cts.Token);
                        lock (all)
                            AdultMixTo.Collect(json, host, 6, all);
                    }
                    finally { sem.Release(); }
                }
                catch { }
            });

            await Task.WhenAll(tasks);

            List<PlaylistItem> snapshot;
            lock (all)
                snapshot = all.ToList();

            var list = snapshot
                .Where(x => x != null && !string.IsNullOrEmpty(x.video))
                .GroupBy(x => x.video)
                .Select(g => g.First())
                .OrderBy(_ => Random.Shared.Next())
                .Take(60)
                .ToList();

            if (list.Count == 0)
                return e.Fail("playlists", refresh_proxy: true);

            return e.Success(list);
        });

        return PlaylistResult(cache, Menu(host, c, pg));
    }

    static List<MenuItem> Menu(string host, string c, int pg)
    {
        var submenu = new List<MenuItem>(AdultMixTo.Groups.Length);
        foreach (var (key, label) in AdultMixTo.Groups)
            submenu.Add(new MenuItem(label, key == "all" ? $"{host}/mix" : $"{host}/mix?c={key}"));

        return new List<MenuItem>(2)
        {
            new MenuItem()
            {
                title = $"Nguồn: {AdultMixTo.GroupLabel(c)}",
                playlist_url = "submenu",
                submenu = submenu
            },
            new MenuItem()
            {
                title = "Đổi nội dung",
                playlist_url = $"{host}/mix?c={c}&pg={pg}&rnd={Guid.NewGuid():N}"
            }
        };
    }
}
