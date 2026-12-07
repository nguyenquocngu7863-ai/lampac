using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CamSoda;

public class CamSodaController : BaseSisiController
{
    static readonly HttpClient http2Client = FriendlyHttp.CreateHttp2Client();

    public CamSodaController() : base(ModInit.conf)
    {
        requestInitialization += () =>
        {
            if (init.httpversion == 2)
                httpHydra.RegisterHttp(http2Client);
        };
    }

    [HttpGet, Staticache]
    [Route("camsoda")]
    async public Task<ActionResult> Index(string sort, string c, string sort2, string path, string rel, int pg = 1)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        string gender = CamSodaTo.ClampGender(sort);
        string cat = CamSodaTo.ClampCat(c);
        string srt = CamSodaTo.ClampSort(sort2);
        string safePath = CamSodaTo.SafePath(path);

        if (pg < 1) pg = 1;

        // rel=<user>: phong cung the dau tien (1 trang)
        if (!string.IsNullOrWhiteSpace(rel))
        {
            string ru = CamSodaTo.SafeUser(rel);
            if (ru == null || pg > 1)
                return Json(new { count = 0, total_pages = 1, menu = new List<MenuItem>(), list = new List<PlaylistItem>() });

            return await RelatedList(ru, gender, cat, srt);
        }

        // trang tag cua camsoda khong nhan ?p (do: 404) -> chi trang 1
        if (safePath != null && pg > 1)
            return Json(new { count = 0, total_pages = 1, menu = Menu(gender, cat, srt), list = new List<PlaylistItem>() });

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            $"camsoda:list:{gender}:{cat}:{srt}:{safePath}:{pg}", 5, async e =>
        {
            List<PlaylistItem> playlists = null;
            int total = 0;

            string url = safePath != null ? init.host + safePath : CamSodaTo.ListUrl(init.host, gender, cat, srt, pg);

            // trang tag cua camsoda khong nhan ?p (do: 404) -> chi trang 1
            if (safePath != null && pg > 1)
                return e.Success((new List<PlaylistItem>(), 1));

            string html = null;
            await httpHydra.GetSpan(url, span => html = span.ToString());

            if (html != null)
            {
                if (safePath == null)
                    hybridCache.Set("camsoda:filters", CamSodaTo.Filters(html), cacheTime(180));

                playlists = CamSodaTo.Playlist("camsoda/vidosik", html, host, out total);
            }

            if (playlists == null || playlists.Count == 0)
                return pg > 1 ? e.Success((new List<PlaylistItem>(), 1)) : e.Fail("playlists", refresh_proxy: true);

            int total_pages = safePath != null ? 1 : (total > 0 ? Math.Max(1, (int)Math.Ceiling(total / 98.0)) : pg);
            return e.Success((playlists, total_pages));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, Menu(gender, cat, srt), total_pages: cache.Value.total_pages);
    }

    List<MenuItem> Menu(string gender, string cat, string sort)
    {
        var menu = new List<MenuItem>();

        var genderMenu = new List<MenuItem>();
        foreach (var g in CamSodaTo.Genders)
            genderMenu.Add(new MenuItem(g.label, $"{host}/camsoda?sort={g.slug}"));
        menu.Add(new MenuItem("Giới tính: " + CamSodaTo.Genders.First(x => x.slug == gender).label, "submenu") { submenu = genderMenu });

        var sortMenu = new List<MenuItem>();
        foreach (var s in CamSodaTo.Sorts)
            sortMenu.Add(new MenuItem(s.label, $"{host}/camsoda?sort={gender}{(cat == null ? "" : "&c=" + cat)}{(string.IsNullOrEmpty(s.slug) ? "" : "&sort2=" + s.slug)}"));
        menu.Add(new MenuItem("Sắp xếp: " + CamSodaTo.Sorts.First(x => x.slug == sort).label, "submenu") { submenu = sortMenu });

        var catMenu = new List<MenuItem>() { new MenuItem("Tất cả", $"{host}/camsoda?sort={gender}") };
        foreach (var x in CamSodaTo.Cats)
            catMenu.Add(new MenuItem(x.label, $"{host}/camsoda?sort={gender}&c={x.slug}"));
        menu.Add(new MenuItem(cat == null ? "Danh mục" : "Danh mục: " + CamSodaTo.Cats.First(x => x.slug == cat).label, "submenu") { submenu = catMenu });

        List<(string title, List<(string label, string href)> items)> filters = null;
        if (!hybridCache.TryGetValue("camsoda:filters", out filters) || filters == null || filters.Count == 0)
        {
            if (hybridCache.TryGetValue("camsoda:filters", out List<(string, List<(string, string)>)> hit) && hit != null)
                filters = hit;
        }

        if (filters != null)
        {
            foreach (var f in filters)
            {
                var sub = new List<MenuItem>(f.items.Count);
                foreach (var it in f.items)
                    sub.Add(new MenuItem(it.label, $"{host}/camsoda?path={Uri.EscapeDataString(it.href)}"));

                menu.Add(new MenuItem(f.title, "submenu") { submenu = sub });
            }
        }

        return menu;
    }

    [HttpGet]
    [Route("camsoda/menu")]
    public ActionResult MenuApi(string sort, string c)
        => Json(Menu(CamSodaTo.ClampGender(sort), CamSodaTo.ClampCat(c), ""));

    async Task<ActionResult> RelatedList(string user, string gender, string cat, string srt)
    {
        var empty = Json(new { count = 0, total_pages = 1, menu = new List<MenuItem>(), list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<(CamSodaTo.RoomInfo room, string html)>($"camsoda:roomraw:{user}", 180, async e =>
        {
            string html = await GetRoom(user);
            var room = CamSodaTo.Room(html);
            return room == null ? e.Fail("room") : e.Success((room, html));
        });

        if (IsRhubFallback(cache) || cache.Value.room == null || cache.Value.room.tags.Count == 0)
            return empty;

        string slug = cache.Value.room.tags[0].slug;

        var listCache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>($"camsoda:list:{gender}:{slug}:{srt}::1", 5, async e =>
        {
            List<PlaylistItem> playlists = null;
            int total = 0;
            await httpHydra.GetSpan(CamSodaTo.ListUrl(init.host, gender, slug, srt, 1), span =>
            {
                playlists = CamSodaTo.Playlist("camsoda/vidosik", span.ToString(), host, out total);
            });

            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists");

            playlists.RemoveAll(x => x.model != null && x.model.uri != null && x.model.uri.EndsWith("/" + user, StringComparison.OrdinalIgnoreCase));

            return e.Success((playlists, 1));
        });

        if (IsRhubFallback(listCache) || listCache.Value.playlists == null)
            return empty;

        return PlaylistResult(listCache.Value.playlists, listCache.ISingleCache, Menu(gender, cat, srt), total_pages: 1);
    }

    async Task<string> GetRoom(string user)
    {
        string res = null;
        await httpHydra.GetSpan($"{init.host}/{user}", span => res = span.ToString());
        return res;
    }

    // Popup: Gioi tinh + tag that cua phong (tagListNew) + phong cung tag
    [HttpGet]
    [Route("camsoda/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var groups = new List<object>
        {
            new
            {
                title = "Giới tính",
                items = CamSodaTo.Genders.Select(g => (object)new { title = g.label, url = $"{host}/camsoda?sort={g.slug}" }).ToArray()
            }
        };

        string user = CamSodaTo.SafeUser(uri);

        if (!string.IsNullOrWhiteSpace(uri) && user == null)
            return Json(new { items = new object[0], groups = new object[0] });

        if (user != null)
        {
            var cache = await InvokeCacheResult<CamSodaTo.RoomInfo>($"camsoda:room:{user}", 180, async e =>
            {
                var room = CamSodaTo.Room(await GetRoom(user));
                return room == null ? e.Fail("room") : e.Success(room);
            });

            if (!IsRhubFallback(cache) && cache.Value != null && cache.Value.tags.Count > 0)
            {
                groups.Add(new
                {
                    title = "Thẻ",
                    items = cache.Value.tags.Select(t => (object)new { title = t.name, url = $"{host}/camsoda?c={t.slug}" }).ToArray()
                });

                groups.Add(new
                {
                    title = "Liên quan",
                    items = new object[]
                    {
                        new { title = "Phòng cùng thẻ", url = $"{host}/camsoda?rel={user}", plain = true }
                    }
                });
            }
        }

        return Json(new { items = new object[0], groups });
    }

    [HttpGet, Staticache(manually: true)]
    [Route("camsoda/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<Dictionary<string, string>>($"camsoda:stream:{uri}", 3, async e =>
        {
            string user = CamSodaTo.SafeUser(uri);
            if (user == null)
                return e.Fail("uri");

            var room = CamSodaTo.Room(await GetRoom(user));
            if (room == null)
                return e.Fail("room", refresh_proxy: true);

            var (edge, sname) = CamSodaTo.CachedStream(user);

            if (edge == null || sname == null)
            {
                edge = "edge1-cod.livemediahost.com";
                sname = room.streamName;
            }

            string master = CamSodaTo.Edge(edge, sname) + Uri.EscapeDataString(room.token ?? "");

            var qualitys = new Dictionary<string, string>() { ["auto"] = master };

            string pl = null;
            await httpHydra.GetSpan(master, span => pl = span.ToString());

            if (!string.IsNullOrEmpty(pl))
            {
                var lines = pl.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (!lines[i].Contains("RESOLUTION=", StringComparison.Ordinal))
                        continue;

                    var rm = Regex.Match(lines[i], "RESOLUTION=(\\d+)x(\\d+)");
                    if (!rm.Success || i + 1 >= lines.Length)
                        continue;

                    string label = rm.Groups[2].Value + "p";
                    string rel = lines[i + 1].Trim();
                    if (rel.Length == 0)
                        continue;

                    string abs = master.Substring(0, master.IndexOf("index.ll.m3u8")) + rel;
                    qualitys[label] = abs;
                }
            }

            return e.Success(qualitys);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return OnResult(cache);
    }
}
