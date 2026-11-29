# Skeleton popup (info popup) — copy rồi thay `<Mod>`/`<mod>`

Hai file: `Controller.cs` (route + shape JSON) và `Service.cs` (parse chip + related).
Dựa trên `Modules/Adult/QmhSex/*` — bản đang chạy đúng.

## Controller

```csharp
using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Web;

namespace <Mod>;

public class <Mod>Controller : BaseSisiController
{
    public <Mod>Controller() : base(ModInit.conf) { }

    #region info (popup long-press)
    [HttpGet]
    [Route("<mod>/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        // 1. Rỗng/lạ → trả shape rỗng, KHÔNG 500
        if (string.IsNullOrWhiteSpace(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        string pageUrl = uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? uri : <Mod>To.SiteHost + "/" + uri.Trim('/');

        // 2. Chặn SSRF: chỉ fetch host của site
        if (!pageUrl.Contains("<domain>", StringComparison.OrdinalIgnoreCase))
            return Json(new { items = new object[0], groups = new object[0] });

        // 3. Cache theo uri (6h) — popup phải nhanh
        string cacheKey = ipkey($"<mod>:info:{uri}");
        if (hybridCache.TryGetValue(cacheKey,
            out (List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel) hit)
            && hit.chips != null)
        {
            return InfoResult(hit.chips, hit.rel);
        }

        string html = await GetHtmlAsync(pageUrl);
        var chips = <Mod>To.Chips(html ?? "");
        var rel = <Mod>To.PlaylistRelated("<mod>/vidosik", html ?? "");

        if (chips.Count > 0 || rel.Count > 0)
            hybridCache.Set(cacheKey, (chips, rel), cacheTime(360));

        return InfoResult(chips, rel);
    }

    ActionResult InfoResult(List<(string kind, string slug, string name)> chips, List<PlaylistItem> rel)
    {
        var groups = new List<object>();

        // 4. Nhóm cố định, bỏ hẳn nhóm rỗng, title 1 từ
        foreach (string kind in new[] { "cat", "tag" })
        {
            var items = chips?.Where(x => x.kind == kind).Select(x => new
            {
                title = x.name,
                url = $"{host}/<mod>?c={kind}/{HttpUtility.UrlEncode(x.slug)}"
            }).ToList();

            if (items == null || items.Count == 0)
                continue;

            groups.Add(new { title = kind == "cat" ? "Danh mục" : "Thẻ", items });
        }

        // 5. "Liên quan" = 1 item plain, KHÔNG nhồi list phim
        if (rel != null && rel.Count > 0)
        {
            groups.Add(new
            {
                title = "Liên quan",
                items = new[]
                {
                    new
                    {
                        title = "Video liên quan",
                        plain = true,
                        url = $"{host}/<mod>?rel={HttpUtility.UrlEncode(uri)}"
                    }
                }
            });
        }

        return Json(new { items = new object[0], groups });
    }
    #endregion
}
```

Route danh sách cho mục `rel` (bắt buộc có, vì popup trỏ tới đây):

```csharp
[HttpGet, Staticache(manually: true)]
[Route("<mod>")]
async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null)
{
    if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
        return badInitMsg;

    if (!string.IsNullOrWhiteSpace(rel))
        return await RelatedList(rel, pg);
    // ... list thường
}

async Task<ActionResult> RelatedList(string rel, int pg)
{
    if (pg > 1)
        return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

    var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
        ipkey($"<mod>:rel:{rel}"), 180, async e =>
        {
            string url = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? rel : <Mod>To.SiteHost + "/" + rel.Trim('/');

            var playlists = <Mod>To.PlaylistRelated("<mod>/vidosik", await GetHtmlAsync(url) ?? "");
            return e.Success((playlists, 1));
        });

    if (!cache.IsSuccess)
        return OnError(cache.ErrorMsg);

    return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
        await MenuAsync(null, null, null, related: true), total_pages: 1);
}
```

## Service

```csharp
// ===== CHIP: danh mục + thẻ của video =====
public static List<(string kind, string slug, string name)> Chips(string html)
{
    var list = new List<(string, string, string)>();
    if (string.IsNullOrEmpty(html)) return list;

    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // TODO: đổi selector theo site
    foreach (Match m in Regex.Matches(html, "href=\"/(?:cat|category|the-loai)/([^\"/]+)\"",
        RegexOptions.IgnoreCase))
    {
        string slug = m.Groups[1].Value.Trim();
        if (string.IsNullOrEmpty(slug) || !seen.Add("cat/" + slug)) continue;
        list.Add(("cat", slug, PrettySlug(slug)));
    }

    return list;
}

// ===== PHIM LIÊN QUAN (khối "gợi ý" ở cuối trang detail) =====
public static List<PlaylistItem> PlaylistRelated(string route, string html)
{
    if (string.IsNullOrEmpty(html))
        return new List<PlaylistItem>();

    int i = html.IndexOf("related", StringComparison.OrdinalIgnoreCase); // TODO: đổi marker
    if (i < 0)
        return new List<PlaylistItem>();

    string block = html.Substring(i, Math.Min(60000, html.Length - i));
    return ParseArticles(route, block);
}
```

## Ghi chú

- `host`, `ipkey()`, `hybridCache`, `cacheTime()`, `InvokeCacheResult`, `PlaylistResult`,
  `MenuAsync`, `IsRequestBlocked`, `OnError` đều có sẵn trong `BaseSisiController`.
- `PlaylistItem` namespace: `Shared.Models.SISI.Base`.
- `Staticache(manually: true)` chỉ dùng cho route list; route `genres` để trơn (cache tay bằng `hybridCache`).
- Nếu site cần nhiều kind (diễn viên, nhà SX, đạo diễn…): map label → kind như
  `Modules/Adult/MissAV/Service.cs` (`InfoKinds` + `InfoKind(url)`), rồi lặp `groups.Add` theo kind.
