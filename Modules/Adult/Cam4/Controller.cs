using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;
using Shared;
using Shared.Services.Utilities;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using Shared.Services.HTTP;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web;

namespace Cam4;

public class Cam4Controller : BaseSisiController
{
    public Cam4Controller() : base(ModInit.conf) { }

    // GraphQL POST: urllib/.NET TLS đều qua được (đo 2026-12-03), không cần Chromium.
    async Task<string> PostJson(string url, string body)
    {
        try
        {
            return await Http.Post(
                url,
                new StringContent(body, Encoding.UTF8, "application/json"),
                timeoutSeconds: 20,
                headers: HeadersModel.Init(
                    ("User-Agent", Cam4To.ChromeUA),
                    ("Origin", init.host.TrimEnd('/')),
                    ("Referer", init.host.TrimEnd('/') + "/"),
                    ("Accept", "*/*")
                ));
        }
        catch
        {
            return null;
        }
    }

    async Task<string> GetText(string url)
    {
        try
        {
            return await Http.Get(url, timeoutSeconds: 15, headers: HeadersModel.Init(
                ("User-Agent", Cam4To.ChromeUA),
                ("Referer", init.host.TrimEnd('/') + "/"),
                ("Accept", "application/json")
            ));
        }
        catch { return null; }
    }

    [HttpGet, Staticache]
    [Route("cam4")]
    async public Task<ActionResult> Index(string search, string sort, string c, string g, int pg = 1)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (pg < 1) pg = 1;

        sort = Cam4To.ClampOrder(sort);
        g = Cam4To.ClampGender(g);
        var cf = Cam4To.FilterList(c);
        search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var menuTask = Task.FromResult(Cam4To.Menu(host, sort, Cam4To.JoinFilters(cf), g));

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            $"cam4:list:{g}:{sort}:{Cam4To.JoinFilters(cf)}:{search}:{pg}", 2, async e =>
        {
            if (!string.IsNullOrEmpty(search))
            {
                string searchJson = await PostJson(Cam4To.GraphUrl(init.host, "getLiveSearchResults"), Cam4To.SearchBody(search, g));
                var searchList = Cam4To.SearchPlaylist(host, "cam4/vidosik", searchJson);

                if (searchList == null || searchList.Count == 0)
                    return pg > 1 ? e.Success((new List<PlaylistItem>(), 1)) : e.Fail("playlists", refresh_proxy: true);

                // search không phân trang được (API không trả cursor) -> pg>1 rỗng.
                return pg > 1 ? e.Success((new List<PlaylistItem>(), 1)) : e.Success((searchList, 1));
            }

            string listJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.ListBody(g, cf, sort, pg));
            var playlists = Cam4To.Playlist(host, "cam4/vidosik", listJson, out int total);

            if (playlists == null || playlists.Count == 0)
                return pg > 1 ? e.Success((new List<PlaylistItem>(), 1)) : e.Fail("playlists", refresh_proxy: true);

            int total_pages = Math.Max(1, (int)Math.Ceiling(total / 60.0));
            return e.Success((playlists, total_pages));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache, await menuTask, total_pages: cache.Value.total_pages);
    }

    [HttpGet]
    [Route("cam4/menu")]
    public ActionResult Menu(string sort, string c, string g)
        => Json(Cam4To.Menu(host, sort, c, g));

    [HttpGet, Staticache(manually: true)]
    [Route("cam4/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        string username = Cam4To.SafeUser(uri);
        if (username == null)
            return Json(new { items = new object[0], groups = new object[0] });

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult<Cam4To.PopupResult>($"cam4:info2:{username}", 300, async e =>
        {
            string detailJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.DetailBody(username));
            var detail = Cam4To.Detail(detailJson);
            if (detail == null)
                return e.Fail("popup", refresh_proxy: true);

            // attribute that cua phong (age/ethnicity/body/toc...) tu profile info
            string infoJson = await GetText(init.host.TrimEnd('/') + "/rest/v1.0/profile/" + Uri.EscapeDataString(username) + "/info");
            var profile = Cam4To.ProfileGroups(infoJson);

            var popup = Cam4To.Popup(host, username, detail, profile);
            if (popup == null || popup.groups == null || popup.groups.Count == 0)
                return e.Fail("popup", refresh_proxy: true);

            return e.Success(popup);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;
        if (cache.IsSuccess && cache.Value != null)
            return Json(cache.Value);
        return Json(new { items = new object[0], groups = new object[0] });
    }

    // "Them vao model yêu thích": ghi thang vao bang bookmarks cua SISI
    // (cung co che /sisi/bookmarks; row /sisi/models chi loc item time=LIVE).
    [HttpGet]
    [Route("cam4/fav")]
    async public Task<ActionResult> Fav(string uri)
    {
        string username = Cam4To.SafeUser(uri);
        if (username == null)
            return Redirect(host.TrimEnd('/') + "/cam4");

        string user_id = requestInfo.user_uid;
        if (string.IsNullOrEmpty(user_id))
            return StatusCode(403, "access denied");

        string profile_id = HttpContext.Request.Query.TryGetValue("profile_id", out var pid) && !string.IsNullOrEmpty(pid) && pid != "0"
            ? pid.ToString() : null;

        string md5user = profile_id != null ? CrypTo.md5(user_id + "_" + profile_id) : CrypTo.md5(user_id);

        string image = null;
        try
        {
            string detailJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.DetailBody(username));
            image = Cam4To.Detail(detailJson)?.image;
        }
        catch { }

        string page = "https://vi.cam4.eu/" + username;

        var pl = new PlaylistItem()
        {
            name = username,
            video = "cam4/vidosik?uri=" + HttpUtility.UrlEncode(username),
            picture = image,
            time = "LIVE",
            json = true,
            model = new ModelItem(username, page),
            bookmark = new Bookmark() { site = "cam4", href = page, image = image }
        };

        try
        {
            using var conn = new SqliteConnection("Data Source=database/Sisi.sql;Cache=Shared;Default Timeout=10;Pooling=True");
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT OR IGNORE INTO bookmarks (user, uid, created, json, name, model) VALUES ($u, $id, $c, $j, $n, $m)";
            cmd.Parameters.AddWithValue("$u", md5user);
            cmd.Parameters.AddWithValue("$id", CrypTo.md5("cam4:" + page));
            cmd.Parameters.AddWithValue("$c", DateTime.UtcNow);
            cmd.Parameters.AddWithValue("$j", JsonConvert.SerializeObject(pl));
            cmd.Parameters.AddWithValue("$n", username);
            cmd.Parameters.AddWithValue("$m", username);
            cmd.ExecuteNonQuery();
        }
        catch { }

        return Redirect(host.TrimEnd('/') + "/cam4");
    }

    [HttpGet, Staticache(manually: true)]
    [Route("cam4/vidosik")]
    async public Task<ActionResult> Vidosik(string uri, bool related)
    {
        string username = Cam4To.SafeUser(uri);
        if (username == null)
            return OnError("stream_links", refresh_proxy: true);

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

    rhubFallback:
        var cache = await InvokeCacheResult($"cam4:stream:{username}", 0, jsonContext.DictionaryStringString, async e =>
        {
            string detailJson = await PostJson(Cam4To.GraphUrl(init.host, "broadcasts"), Cam4To.DetailBody(username));
            var detail = Cam4To.Detail(detailJson);
            if (detail == null)
                return e.Fail("stream_links", refresh_proxy: true);

            var links = Cam4To.StreamLinks(detail.master);
            if (links == null || links.Count == 0)
                return e.Fail("stream_links", refresh_proxy: true);

            return e.Success(links);
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        return OnResult(cache);
    }

    ActionResult EmptyRel()
        => Json(new { count = 0, total_pages = 1, menu = new object[0], list = new List<PlaylistItem>() });
}
