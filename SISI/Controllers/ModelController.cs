using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Shared.Models.SISI.Base;
using System.Runtime.CompilerServices;

namespace SISI;

/// <summary>
/// Row "Model yêu thích" — cùng kho dữ liệu với /sisi/bookmarks (bảng bookmarks),
/// nhưng chỉ lấy item có model != null (các site cam: cam4, stripchat, sinparty...).
/// Module cam chỉ cần set PlaylistItem.model + PlaylistItem.bookmark; app thêm bằng
/// "В закладки" như thường, model sẽ xuất hiện ở row này.
/// </summary>
public class ModelController : BaseController
{
    static readonly Serilog.ILogger Log = Serilog.Log.ForContext<ModelController>();

    [HttpGet]
    [Route("sisi/models")]
    async public Task<ActionResult> List(string search, int pg = 1, int pageSize = 36)
    {
        string md5user = getuser();
        if (md5user == null)
            return StatusCode(403, "access denied");

        var menu = new List<MenuItem>()
        {
            new MenuItem()
            {
                title = "Поиск",
                search_on = "search_on",
                playlist_url = $"{host}/sisi/models"
            }
        };

        int total_pages = 0;
        var models = new List<PlaylistItem>(pageSize);

        await using (var sqlDb = SisiContext.Factory != null
            ? SisiContext.Factory.CreateDbContext()
            : new SisiContext())
        {
            // Chi lay item LIVE (cac module cam set time = "LIVE") -> khong lan
            // pornstar/studio cua module tube (PornHub/Xvideos... cung set model).
            var query = sqlDb.bookmarks.AsNoTracking()
                .Where(i => i.user == md5user && i.model != null && i.json.Contains("\"time\":\"LIVE\""));

            if (!string.IsNullOrEmpty(search))
                query = query.Where(i => i.model.Contains(search));

            int count = await query.CountAsync();
            total_pages = Math.Max(1, (count + pageSize - 1) / pageSize);

            var items = await query
                .OrderByDescending(i => i.created)
                .Skip((pg * pageSize) - pageSize)
                .Take(pageSize)
                .Select(i => new { i.json })
                .ToListAsync();

            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item.json))
                    continue;

                try
                {
                    var pl = JsonConvert.DeserializeObject<PlaylistItem>(item.json);
                    if (pl?.model == null || pl.bookmark == null)
                        continue;

                    models.Add(new PlaylistItem()
                    {
                        name = string.IsNullOrWhiteSpace(pl.model.name) ? pl.name : pl.model.name,
                        video = pl.video != null && pl.video.StartsWith("http")
                            ? pl.video
                            : $"{host}/{pl.video}",
                        picture = pl.bookmark.image == null
                            ? null
                            : pl.bookmark.image.StartsWith("http")
                                ? HostImgProxy(new BaseSettings() { plugin = pl.bookmark.site }, pl.bookmark.image)
                                : $"{host}/{pl.bookmark.image}",
                        time = pl.time,
                        quality = pl.quality,
                        json = pl.json,
                        model = pl.model,
                        bookmark = new Bookmark()
                        {
                            uid = pl.bookmark.uid,
                            site = pl.bookmark.site,
                            href = pl.bookmark.href,
                            image = pl.bookmark.image
                        }
                    });
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "CatchId={CatchId}", "id_mdl7kf2q");
                }
            }
        }

        return new JsonResult(new Channel()
        {
            menu = menu,
            list = models,
            total_pages = total_pages
        });
    }

    string getuser()
    {
        string user_id = requestInfo.user_uid;
        if (string.IsNullOrEmpty(user_id))
            return null;

        string profile_id = getProfileid();
        if (!string.IsNullOrEmpty(profile_id))
        {
            return CrypTo.md5Builder(writer =>
            {
                writer.Append(user_id);
                writer.Append('_');
                writer.Append(profile_id);
            });
        }

        return CrypTo.md5(user_id);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private string getProfileid()
    {
        if (HttpContext.Request.Query.TryGetValue("profile_id", out var profile_id) && !string.IsNullOrEmpty(profile_id) && profile_id != "0")
            return profile_id;

        return string.Empty;
    }
}
