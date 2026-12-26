using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LampaWeb;

/// <summary>
/// Bridge phụ đề cho player ngoài (VLC / MX Player): gom các nguồn lampac
/// đã tìm được (AIOStreams, SubDL, SubSource) và trả file .srt/.vtt gắn kèm
/// link video để player native tự nạp — không phụ thuộc GStreamer/WebView.
///
///   GET /subs/list?tmdb_id=|imdb_id=|stremio_id=&serial=0&s=&e=&lang=vi,en
///       -> { subs: [ { id, lang, label, index, srt, vtt } ] }
///   GET /subs/file?u=<url>&fmt=srt|vtt
///       -> file phụ đề đã chuẩn hoá
///   GET /subs/<tmdb_id|imdb_id>.vtt?lang=vi&index=0&serial=&s=&e=
///       -> sub đầu tiên khớp ngôn ngữ (VLC nhận bằng URL trực tiếp)
/// </summary>
public class SubsBridgeController : BaseController
{
    static readonly System.Net.Http.HttpClient Http = CreateHttp();
    static readonly Regex TimeRx = new(@"(\d{1,2}):(\d{2}):(\d{2}),(\d{3})", RegexOptions.Compiled);

    static System.Net.Http.HttpClient CreateHttp()
    {
        var c = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) SubsBridge/1.0");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        return c;
    }

    #region list
    [HttpGet, AllowAnonymous]
    [Route("/subs/list")]
    [Route("/subs/list.json")]
    public async Task<ActionResult> List(
        string imdb_id,
        long tmdb_id = 0,
        string stremio_id = null,
        string id = null,
        string source = null,
        int serial = 0,
        short s = -1,
        short e = -1,
        string lang = null,
        string q = null,
        int limit = 12)
    {
        SetHeadersNoCache();

        var subs = await SearchAll(imdb_id, tmdb_id, stremio_id, id, source, serial, s, e, lang, q, limit).ConfigureAwait(false);
        return Json(new { subtitles = subs });
    }

    /// <summary>List gọn cho player ngoài: mỗi sub có url .vtt tuyệt đối.</summary>
    [HttpGet, AllowAnonymous]
    [Route("/subs.json")]
    public async Task<ActionResult> ShortList(
        string imdb_id,
        long tmdb_id = 0,
        string stremio_id = null,
        string id = null,
        string source = null,
        int serial = 0,
        short s = -1,
        short e = -1,
        string lang = null,
        string q = null,
        int limit = 12)
    {
        SetHeadersNoCache();

        var subs = await SearchAll(imdb_id, tmdb_id, stremio_id, id, source, serial, s, e, lang, q, limit).ConfigureAwait(false);
        string host = Host();
        var result = new List<object>(subs.Count);
        int idx = 0;
        foreach (var sub in subs)
        {
            result.Add(new
            {
                index = idx + 1,
                lang = sub.lang,
                label = sub.label,
                url = $"{host}/subs/file?u={Uri.EscapeDataString(sub.url)}&lang={Uri.EscapeDataString(sub.lang ?? "und")}&fmt=vtt"
            });
            idx++;
        }
        return Json(new { subtitles = result });
    }

    string Host()
    {
        try
        {
            var req = Request;
            if (req != null)
            {
                string sch = req.Scheme;
                string h = req.Host.HasValue ? req.Host.Value : null;
                if (!string.IsNullOrEmpty(h))
                    return $"{sch}://{h}";
            }
        }
        catch { }
        return "";
    }
    #endregion

    #region direct vtt (cho VLC gắn sub bằng URL)
    [HttpGet, AllowAnonymous]
    [Route("/subs/{key}.vtt")]
    [Route("/subs/{key}.srt")]
    public async Task<ActionResult> Direct(
        string key,
        string lang = null,
        int index = 0,
        string source = null,
        int serial = 0,
        short s = -1,
        short e = -1,
        string q = null)
    {
        SetHeadersNoCache();

        string imdb = null;
        long tmdb = 0;
        if (key.StartsWith("tt", StringComparison.OrdinalIgnoreCase))
            imdb = key;
        else if (long.TryParse(key, out long n))
            tmdb = n;

        bool wantSrt = Request.Path.HasValue && Request.Path.Value.EndsWith(".srt", StringComparison.OrdinalIgnoreCase);
        var subs = await SearchAll(imdb, tmdb, null, key, source, serial, s, e, lang, q, 12).ConfigureAwait(false);

        SubItem picked = Pick(subs, index);
        if (picked == null)
        {
            Response.StatusCode = 404;
            return Content("subtitle not found", "text/plain; charset=utf-8");
        }

        string url = picked.url;
        string direct = null;
        try
        {
            direct = await FetchText(url).ConfigureAwait(false);
            if (direct == null || !LooksLikeSub(direct))
                direct = null;
        }
        catch { }

        if (direct == null)
        {
            try
            {
                using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, $"{Host()}/subfinder/file?url={Uri.EscapeDataString(url)}");
                using var resp = await Http.SendAsync(req, System.Net.Http.HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                    direct = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            catch { }
        }

        if (direct == null || !LooksLikeSub(direct))
        {
            Response.StatusCode = 502;
            return Content("subtitle download failed", "text/plain; charset=utf-8");
        }

        string vtt = ToVtt(direct);
        string outText = wantSrt ? VttToSrt(vtt) : vtt;
        Response.Headers.ContentDisposition = $"inline; filename=\"subs-{key}-{picked.lang}.{(wantSrt ? "srt" : "vtt")}\"";
        return Content(outText, wantSrt ? "application/x-subrip; charset=utf-8" : "text/vtt; charset=utf-8");
    }
    #endregion

    #region upload (StremioSub blob → server file so bridge APK can download by http)
    static readonly string UploadDir = Path.Combine("cache", "subsbridge");

    [HttpPost, AllowAnonymous]
    [Route("/subs/upload")]
    public async Task<ActionResult> Upload()
    {
        SetHeadersNoCache();

        string body;
        using (var sr = new StreamReader(Request.Body, System.Text.Encoding.UTF8))
            body = await sr.ReadToEndAsync().ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(body))
            return BadRequest("empty");

        JObject root;
        try { root = JObject.Parse(body); }
        catch { return BadRequest("bad json"); }

        string text = root.Value<string>("text") ?? "";
        string lang = root.Value<string>("lang") ?? "und";
        string label = root.Value<string>("label") ?? "";
        if (string.IsNullOrWhiteSpace(text) || !LooksLikeSub(text))
            return BadRequest("not subtitle");

        string vtt = ToVtt(text);
        if (vtt.Length < 20)
            return BadRequest("empty vtt");

        string key = Fnv(vtt + "/" + lang + "/" + label).ToString("x16");
        try
        {
            Directory.CreateDirectory(UploadDir);
            string file = Path.Combine(UploadDir, key + ".vtt");
            await System.IO.File.WriteAllTextAsync(file, vtt, System.Text.Encoding.UTF8).ConfigureAwait(false);

            // dọn file cũ > 2 h
            try
            {
                foreach (var f in Directory.GetFiles(UploadDir, "*.vtt"))
                    if (DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(f) > TimeSpan.FromHours(2))
                        System.IO.File.Delete(f);
            }
            catch { }
        }
        catch { return StatusCode(500); }

        string url = $"{Host()}/subs/u/{key}.vtt?lang={Uri.EscapeDataString(lang)}&label={Uri.EscapeDataString(label)}";
        return Json(new { url, key });
    }

    [HttpGet, AllowAnonymous]
    [Route("/subs/u/{key}.vtt")]
    [Route("/subs/u/{key}.srt")]
    public ActionResult Uploaded(string key)
    {
        SetHeadersNoCache();
        if (string.IsNullOrWhiteSpace(key) || !Regex.IsMatch(key, "^[a-f0-9]{8,32}$", RegexOptions.IgnoreCase))
            return NotFound();
        string file = Path.Combine(UploadDir, key + ".vtt");
        if (!System.IO.File.Exists(file))
            return NotFound();
        string vtt = System.IO.File.ReadAllText(file);
        bool wantSrt = Request.Path.HasValue && Request.Path.Value.EndsWith(".srt", StringComparison.OrdinalIgnoreCase);
        string body = wantSrt ? VttToSrt(vtt) : vtt;
        Response.Headers.ContentDisposition = $"inline; filename=\"{key}.{(wantSrt ? "srt" : "vtt")}\"";
        return Content(body, wantSrt ? "application/x-subrip; charset=utf-8" : "text/vtt; charset=utf-8");
    }
    #endregion

    #region play session (torr-shelf style: token → bridge tự fetch stream+subs)
    sealed class PlaySession
    {
        public string streamUrl;
        public string title;
        public List<SubItem> subs;
        public DateTime expires;
    }

    static readonly Dictionary<string, PlaySession> Sessions = new();
    static readonly object SessionsLock = new();

    [HttpPost, AllowAnonymous]
    [Route("/subs/session")]
    public async Task<ActionResult> CreateSession()
    {
        SetHeadersNoCache();
        string body;
        using (var sr = new StreamReader(Request.Body, System.Text.Encoding.UTF8))
            body = await sr.ReadToEndAsync().ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(body)) return BadRequest("empty");

        JObject root;
        try { root = JObject.Parse(body); } catch { return BadRequest("bad json"); }

        string streamUrl = root.Value<string>("streamUrl") ?? root.Value<string>("url") ?? "";
        if (!Regex.IsMatch(streamUrl, "^https?://", RegexOptions.IgnoreCase))
            return BadRequest("streamUrl");

        string imdb = root.Value<string>("imdb_id") ?? root.Value<string>("imdb") ?? "";
        long tmdb = root.Value<long>("tmdb_id");
        string stremio = root.Value<string>("stremio_id") ?? "", id = root.Value<string>("id") ?? "";
        int serial = root.Value<int>("serial");
        short s = (short)root.Value<int>("s"), e = (short)root.Value<int>("e");
        string q = root.Value<string>("q");
        int limit = root.Value<int>("limit"); if (limit <= 0) limit = 30;

        var rawSubs = await SearchAll(imdb, tmdb, stremio, id, null, serial, s, e, "vi,en", q, limit).ConfigureAwait(false);
        Console.WriteLine($"[SubsBridge] session create imdb={imdb} tmdb={tmdb} stremio={stremio} serial={serial} s={s} e={e} q={q} subs={rawSubs.Count}");

        // Bridge (HttpURLConnection, không có Referer/UA của browser) không tải được URL gốc
        // (subdl/subsource/opensubtitles trả 403 nếu thiếu headers) → đổi sang /subs/file trên lampac.
        string ep = Host();
        var subs = rawSubs.Select(x => new SubItem
        {
            id = x.id,
            lang = x.lang,
            label = x.label,
            url = $"{ep}/subs/file?u={Uri.EscapeDataString(x.url)}&lang={Uri.EscapeDataString(x.lang ?? "und")}&fmt=vtt"
        }).ToList();

        string token = Guid.NewGuid().ToString("N");
        var session = new PlaySession
        {
            streamUrl = streamUrl,
            title = root.Value<string>("title") ?? "",
            subs = subs,
            expires = DateTime.UtcNow.AddMinutes(15)
        };
        lock (SessionsLock)
        {
            foreach (var k in Sessions.Where(kv => kv.Value.expires < DateTime.UtcNow).Select(kv => kv.Key).ToList())
                Sessions.Remove(k);
            while (Sessions.Count >= 50) Sessions.Remove(Sessions.OrderBy(kv => kv.Value.expires).First().Key);
            Sessions[token] = session;
        }

        string endpoint = Host();
        return Json(new
        {
            ok = true,
            token,
            endpoint,
            subtitleCount = subs.Count,
            subs = subs.Select(x => new { url = x.url, lang = x.lang, label = x.label }).ToList()
        });
    }

    [HttpGet, AllowAnonymous]
    [Route("/subs/session/{token}")]
    public ActionResult GetSession(string token)
    {
        SetHeadersNoCache();
        PlaySession found = null;
        lock (SessionsLock)
        {
            if (!string.IsNullOrWhiteSpace(token) && Sessions.TryGetValue(token, out var s) && s.expires >= DateTime.UtcNow)
                found = s;
        }
        if (found == null) return NotFound();
        Console.WriteLine($"[SubsBridge] session get token={token.Substring(0, Math.Min(8, token.Length))} subs={found.subs.Count}");
        return Json(new
        {
            ok = true,
            streamUrl = found.streamUrl,
            title = found.title,
            subs = found.subs.Select(x => new { url = x.url, lang = x.lang, label = x.label }).ToList()
        });
    }
    #endregion

    #region file
    [HttpGet, AllowAnonymous]
    [Route("/subs/file")]
    [Route("/subs/download")]
    public async Task<ActionResult> File(string u, string fmt = "vtt", string lang = "und", string name = null)
    {
        SetHeadersNoCache();

        if (string.IsNullOrWhiteSpace(u) || !Regex.IsMatch(u, "^https?://", RegexOptions.IgnoreCase))
            return BadRequest("invalid url");

        string text = null;
        try
        {
            text = await Http.GetStringAsync(u).ConfigureAwait(false);
        }
        catch
        {
            try
            {
                // SubDL dl.subdl.com không CORS / chặn UA → thử proxy lampac
                using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, u);
                req.Headers.TryAddWithoutValidation("Referer", "https://subdl.com/");
                using var resp = await Http.SendAsync(req).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                    text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            catch { }
        }

        if (string.IsNullOrWhiteSpace(text) || !LooksLikeSub(text))
        {
            Response.StatusCode = 502;
            return Content("subtitle download failed", "text/plain; charset=utf-8");
        }

        bool srt = string.Equals(fmt, "srt", StringComparison.OrdinalIgnoreCase);
        string vtt = ToVtt(text);
        string body = srt ? VttToSrt(vtt) : vtt;
        string ext = srt ? "srt" : "vtt";
        string fileName = name ?? $"subs-{lang ?? "und"}-{Fnv(u):x8}.{ext}";

        Response.Headers.ContentDisposition = $"inline; filename=\"{fileName}\"";
        return Content(body, srt ? "application/x-subrip; charset=utf-8" : "text/vtt; charset=utf-8");
    }
    #endregion

    #region search orchestration
    sealed class SubItem
    {
        public string id { get; set; }
        public string lang { get; set; }
        public string label { get; set; }
        public string url { get; set; }
    }

    static readonly string[] SUBSOURCE_BASES =
    {
        "https://subsource.strem.top/c2tfMjNkNDNkOTUxN2RiY2IwM2IzNDNiNzRjNWU4MzgwYjczMmFlMDBlM2U4MDJhYzlkMWY5NjRlMTE5ZDdhNGVkYS92aWV0bmFtZXNlL2hpSW5jbHVkZS90eXBlOjAv",
        "https://subdl.strem.top/OUFldGw4WXpzOTBydHVNSGFIWkJTQ0JXNndPZkVYZ0ovVkkvaGlJbmNsdWRlLw"
    };

    async Task<List<SubItem>> SearchAll(string imdb, long tmdb, string stremioId, string id, string source, int serial, int s, int e, string langFilter, string q, int limit)
    {
        var result = new List<SubItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string sid = ResolveStremioId(stremioId ?? imdb, id, imdb, tmdb, source);
        string type = serial == 1 ? "series" : "movie";
        string contentId = type == "series" && s > 0 && e > 0 ? $"{sid}:{s}:{e}" : sid;
        string langs = string.IsNullOrWhiteSpace(langFilter) ? null : langFilter;

        var tasks = new List<Task>();

        // 1) AIOStreams (nguồn chính hiện tại của app)
        if (!string.IsNullOrWhiteSpace(sid))
        {
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    var list = await AioSubtitles(sid, type, contentId, serial, s, e).ConfigureAwait(false);
                    lock (result) Merge(result, seen, list);
                }
                catch { }
            }));
        }

        // 2) SubDL addon trực tiếp
        tasks.Add(Task.Run(async () =>
        {
            try
            {
                var list = await LegacyAddon(SUBSOURCE_BASES[1], type, contentId).ConfigureAwait(false);
                lock (result) Merge(result, seen, list);
            }
            catch { }
        }));

        // 3) SubSource addon trực tiếp
        tasks.Add(Task.Run(async () =>
        {
            try
            {
                var list = await LegacyAddon(SUBSOURCE_BASES[0], type, contentId).ConfigureAwait(false);
                lock (result) Merge(result, seen, list);
            }
            catch { }
        }));

        // 4) OpenSubtitles v3 Stremio addon (torr-shelf dùng mặc định)
        if (!string.IsNullOrWhiteSpace(sid))
        {
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    var list = await OpenSubtitlesAddon(type, contentId).ConfigureAwait(false);
                    lock (result) Merge(result, seen, list);
                }
                catch { }
            }));
        }

        // 5) SubDL API (nếu có key + query tên phim)
        if (!string.IsNullOrWhiteSpace(q))
        {
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    var list = await SubDlApi(q, imdb, type, s, e, langs).ConfigureAwait(false);
                    lock (result) Merge(result, seen, list);
                }
                catch { }
            }));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);

        IEnumerable<SubItem> ordered = result;
        if (!string.IsNullOrWhiteSpace(langFilter))
        {
            var wanted = langFilter.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToLowerInvariant()).ToList();
            ordered = ordered.OrderByDescending(x => wanted.Any(w => (x.lang ?? "").ToLowerInvariant().Contains(w)));
        }

        return ordered.Take(Math.Max(1, limit)).ToList();
    }

    static void Merge(List<SubItem> target, HashSet<string> seen, List<SubItem> incoming)
    {
        if (incoming == null) return;
        foreach (var item in incoming)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.url)) continue;
            string key = item.url + "|" + (item.id ?? "");
            if (!seen.Add(key)) continue;
            target.Add(item);
        }
    }

    static SubItem Pick(List<SubItem> subs, int index)
    {
        if (subs == null || subs.Count == 0) return null;
        if (index < 0) index = 0;
        if (index >= subs.Count) index = subs.Count - 1;
        return subs[index];
    }

    async Task<List<SubItem>> AioSubtitles(string sid, string type, string contentId, int serial, int s, int e)
    {
        var list = new List<SubItem>();
        string url = $"{Host()}/lite/aiostreams/subtitles?stremio_id={Uri.EscapeDataString(sid ?? "")}&serial={(serial == 1 ? 1 : 0)}";
        if (s > 0) url += $"&s={s}";
        if (e > 0) url += $"&e={e}";

        string text = null;
        try { text = await Http.GetStringAsync(url).ConfigureAwait(false); }
        catch { return list; }

        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith("{")) return list;
        var root = JObject.Parse(text);
        if (root["subtitles"] is not JArray arr) return list;

        foreach (var token in arr)
        {
            if (token is not JObject sub) continue;
            string subUrl = sub.Value<string>("url");
            if (string.IsNullOrWhiteSpace(subUrl)) continue;
            list.Add(new SubItem
            {
                id = sub.Value<string>("id") ?? "",
                lang = sub.Value<string>("lang") ?? sub.Value<string>("language") ?? "und",
                label = sub.Value<string>("label") ?? sub.Value<string>("filename") ?? sub.Value<string>("id") ?? "",
                url = subUrl
            });
        }
        return list;
    }

    async Task<List<SubItem>> LegacyAddon(string baseUrl, string type, string contentId)
    {
        var list = new List<SubItem>();
        string url = baseUrl + "/subtitles/" + type + "/" + Uri.EscapeDataString(contentId) + ".json";

        string text = null;
        try { text = await Http.GetStringAsync(url).ConfigureAwait(false); }
        catch { return list; }
        if (string.IsNullOrWhiteSpace(text)) return list;

        JToken root;
        try { root = JToken.Parse(text); } catch { return list; }
        var arr = root is JArray ja ? ja : root["subtitles"] as JArray;
        if (arr == null) return list;

        foreach (var token in arr)
        {
            if (token is not JObject sub) continue;
            string subUrl = sub.Value<string>("url") ?? sub.Value<string>("file") ?? sub.Value<string>("link");
            if (string.IsNullOrWhiteSpace(subUrl)) continue;
            list.Add(new SubItem
            {
                id = sub.Value<string>("id") ?? "",
                lang = sub.Value<string>("lang") ?? sub.Value<string>("language") ?? "und",
                label = sub.Value<string>("fileName") ?? sub.Value<string>("filename") ?? sub.Value<string>("label") ?? "",
                url = subUrl
            });
        }
        return list;
    }

    async Task<List<SubItem>> OpenSubtitlesAddon(string type, string contentId)
    {
        var list = new List<SubItem>();
        string url = "https://opensubtitles-v3.strem.io/subtitles/" + type + "/" + Uri.EscapeDataString(contentId) + ".json";
        string text = null;
        try { text = await Http.GetStringAsync(url).ConfigureAwait(false); }
        catch { return list; }
        if (string.IsNullOrWhiteSpace(text)) return list;
        JToken root;
        try { root = JToken.Parse(text); } catch { return list; }
        var arr = root is JArray ja ? ja : root["subtitles"] as JArray;
        if (arr == null) return list;
        foreach (var token in arr)
        {
            if (token is not JObject sub) continue;
            string subUrl = sub.Value<string>("url");
            if (string.IsNullOrWhiteSpace(subUrl)) continue;
            var parsed = Uri.TryCreate(subUrl, UriKind.Absolute, out var pu) ? pu : null;
            if (parsed == null || (parsed.Scheme != "http" && parsed.Scheme != "https")) continue;
            list.Add(new SubItem
            {
                id = sub.Value<string>("id") ?? "",
                lang = sub.Value<string>("lang") ?? sub.Value<string>("language") ?? "und",
                label = sub.Value<string>("fileName") ?? sub.Value<string>("filename") ?? sub.Value<string>("label") ?? "",
                url = subUrl
            });
        }
        return list;
    }

    static string SubDlKey()
    {
        try
        {
            var root = JObject.Parse(System.IO.File.ReadAllText("init.conf", Encoding.UTF8));
            return root["SubFinder"]?["subdl_api_key"]?.ToString() ?? "";
        }
        catch { return ""; }
    }

    async Task<List<SubItem>> SubDlApi(string query, string imdb, string type, int s, int e, string languages)
    {
        var list = new List<SubItem>();
        string key = SubDlKey();
        if (string.IsNullOrWhiteSpace(key)) return list;

        try
        {
            string searchUrl = $"https://api.subdl.com/api/v2/movies/search?q={Uri.EscapeDataString(query)}&type={type}&limit=1";
            using var sreq = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, searchUrl);
            sreq.Headers.TryAddWithoutValidation("Authorization", $"Bearer {key}");
            using var sresp = await Http.SendAsync(sreq).ConfigureAwait(false);
            string sbody = await sresp.Content.ReadAsStringAsync().ConfigureAwait(false);
            var sroot = JObject.Parse(sbody);
            string sdId = (sroot["results"] as JArray)?.FirstOrDefault()?["sd_id"]?.ToString();
            if (string.IsNullOrWhiteSpace(sdId)) return list;

            string url = $"https://api.subdl.com/api/v2/subtitles/search?sd_id={sdId}&unpack=1&languages={Uri.EscapeDataString(languages ?? "vi")}";
            if (s > 0) url += $"&season={s}";
            if (e > 0) url += $"&episode={e}";

            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {key}");
            using var resp = await Http.SendAsync(req).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return list;

            var root = JObject.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            if (root["subtitles"] is not JArray arr) return list;

            foreach (JObject sub in arr)
            {
                string release = sub.Value<string>("release_name") ?? sub.Value<string>("filename") ?? "";
                string lang = sub.Value<string>("lang") ?? sub.Value<string>("language") ?? "und";
                if (sub["unpack_files"] is JArray ufs && ufs.Count > 0)
                {
                    foreach (JObject uf in ufs)
                    {
                        string u = uf.Value<string>("url") ?? "";
                        if (u.StartsWith("/")) u = "https://dl.subdl.com" + u;
                        if (string.IsNullOrWhiteSpace(u)) continue;
                        list.Add(new SubItem { id = release, lang = lang, label = release, url = u });
                    }
                }
                else
                {
                    string u = sub.Value<string>("url") ?? sub.Value<string>("download_link") ?? "";
                    if (u.StartsWith("/")) u = "https://dl.subdl.com" + u;
                    if (string.IsNullOrWhiteSpace(u)) continue;
                    list.Add(new SubItem { id = release, lang = lang, label = release, url = u });
                }
            }
        }
        catch { }
        return list;
    }

    static string ResolveStremioId(string stremioId, string id, string imdbId, long tmdbId, string source)
    {
        foreach (string candidate in new[] { stremioId, imdbId, id })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            string value = candidate.Trim();
            if (value.StartsWith("tt", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("tmdb:", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("kitsu:", StringComparison.OrdinalIgnoreCase))
                return value;
        }

        if (tmdbId > 0) return $"tmdb:{tmdbId}";

        if (source is "tmdb" or "cub" && long.TryParse(id, out long numeric) && numeric > 0)
            return $"tmdb:{numeric}";

        return null;
    }
    #endregion

    #region subtitle text helpers
    static bool LooksLikeSub(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length < 10) return false;
        if (Regex.IsMatch(text, "^\\s*WEBVTT\\b", RegexOptions.IgnoreCase)) return true;
        return text.Contains("-->");
    }

    static async Task<string> FetchText(string url)
    {
        using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
        using var resp = await Http.SendAsync(req).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
    }

    static string ToVtt(string text)
    {
        string clean = (text ?? "").Replace("\uFEFF", "").Replace("\r\n", "\n").Replace("\r", "\n");
        if (Regex.IsMatch(clean, "^\\s*WEBVTT\\b", RegexOptions.IgnoreCase))
            return clean.TrimStart();

        var sb = new StringBuilder(clean.Length + 32);
        sb.Append("WEBVTT\n\n");

        var lines = clean.Split('\n');
        var cue = new StringBuilder();
        bool hasTime = false;

        foreach (var raw in lines)
        {
            string line = raw.TrimEnd();
            if (line.Trim().Length == 0)
            {
                if (hasTime)
                {
                    sb.Append(cue);
                    sb.Append('\n');
                    cue.Clear();
                    hasTime = false;
                }
                continue;
            }

            if (TimeRx.IsMatch(line))
            {
                if (hasTime)
                {
                    sb.Append(cue);
                    sb.Append('\n');
                    cue.Clear();
                }
                hasTime = true;
                cue.Append(TimeRx.Replace(line, m => $"{m.Groups[1].Value.PadLeft(2, '0')}:{m.Groups[2].Value}:{m.Groups[3].Value}.{m.Groups[4].Value}"));
                cue.Append('\n');
                continue;
            }

            if (!hasTime)
            {
                // dòng số thứ tự cue của SRT → bỏ
                if (Regex.IsMatch(line.Trim(), "^\\d+$")) continue;
                continue;
            }

            // ASS/SSA tags → bỏ nội dung tag
            cue.Append(Regex.Replace(line, "\\{[^}]*\\}", ""));
            cue.Append('\n');
        }

        if (hasTime && cue.Length > 0)
        {
            sb.Append(cue);
            sb.Append('\n');
        }

        return sb.Length <= 8 ? "WEBVTT\n\n" : sb.ToString();
    }

    static string VttToSrt(string vtt)
    {
        string clean = (vtt ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
        clean = Regex.Replace(clean, "^\\s*WEBVTT[^\\n]*\\n+", "");
        var lines = clean.Split('\n');
        var sb = new StringBuilder();
        int n = 0;
        bool inCue = false;

        foreach (var raw in lines)
        {
            string line = raw.TrimEnd();
            if (line.Trim().Length == 0)
            {
                if (inCue) { sb.Append('\n'); inCue = false; }
                continue;
            }

            if (Regex.IsMatch(line, "^\\d+$") && !inCue) continue;

            if (TimeRx.IsMatch(line) || Regex.IsMatch(line, @"\d{2}:\d{2}:\d{2}\.\d{3}\s+-->"))
            {
                n++;
                sb.Append(n).Append('\n');
                sb.Append(line.Replace('.', ',')).Append('\n');
                inCue = true;
                continue;
            }

            sb.Append(line).Append('\n');
        }

        return sb.ToString();
    }

    static ulong Fnv(string text)
    {
        ulong h = 14695981039346656037UL;
        foreach (char c in text ?? "")
        {
            h ^= (byte)c;
            h *= 1099511628211UL;
        }
        return h;
    }
    #endregion
}
