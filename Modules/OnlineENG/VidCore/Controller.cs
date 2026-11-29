using Microsoft.AspNetCore.Mvc;
using Microsoft.Playwright;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.Templates;
using Shared.PlaywrightCore;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace VidCore;

/// <summary>
/// VidCore — nguồn 4K. Từ 2026-11-29 resolver là Chrome/Playwright (mở đúng trang
/// phim và bắt request master.m3u8); chuỗi enc-dec HTTP bên dưới đã chết vì site
/// chuyển player sang Next.js + VM VFM3/VFS3.
///
/// Luồng HTTP cũ (giữ lại để tham chiếu, KHÔNG còn được gọi):
///   1. GET  {host}/movie/{tmdb}  |  {host}/tv/{tmdb}/{s}/{e}
///      → trong HTML có chuỗi mã hoá:  \"en\":\"...\"  (fallback: \"token\":\"...\")
///   2. GET  {apihost}/enc-vidcore?text=&lt;encrypted&gt;&stage=1
///      → {result: {stage1, token}}
///   3. POST {result.stage1} (kèm X-CSRF-Token) → text
///   4. GET  {apihost}/enc-vidcore?text=&lt;text&gt;&stage=2
///      → {result: {servers, stream, token}}
///   5. POST {result.servers}                     (kèm X-CSRF-Token)  → payload mã hoá
///      POST {apihost}/dec-vidcore {text:...}     → result = [{name, data}, ...]
///   6. mỗi server: POST {result.stream}/{data}   → payload mã hoá
///      POST {apihost}/dec-vidcore                → {result: {url, tracks[]}}
///
/// apihost mặc định https://enc-dec.app/api — đổi được trong init.conf nếu tự host.
/// </summary>
public class VidCoreController : BaseENGController
{
    const string DecryptRouteEnc = "/enc-vidcore";
    const string DecryptRouteDec = "/dec-vidcore";

    sealed record ResolvedStream(string Url, string Label, List<HeadersModel> Headers);

    public VidCoreController() : base(ModInit.conf)
    {
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lite/vidcore")]
    public async Task<ActionResult> Index(bool checksearch, long id, long tmdb_id, string imdb_id, string title, string original_title, byte serial, short s = -1, bool rjson = false)
    {
        var res = await ViewTmdb(checksearch, id, tmdb_id, imdb_id, title, original_title, serial, s, rjson, method: "call");

        // Stage thu thập (collection) trước đây hoàn toàn mù: ViewTmdbAsync trả về
        // badInitMsg/RedirectResult mà không in gì, nên "nguồn hiện mà không có kết quả"
        // không phân biệt được là bị chặn, redirect, hay thiếu id.
        if (res is null or RedirectResult || (res as ContentResult)?.StatusCode > 200)
            Console.WriteLine($"VidCore: index không có dữ liệu (type={res?.GetType().Name ?? "null"}, status={(res as ContentResult)?.StatusCode?.ToString() ?? "-"}, id={id}, tmdb_id={tmdb_id}, serial={serial})");

        return res;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("lite/vidcore/video")]
    [Route("lite/vidcore/video.m3u8")]
    public async Task<ActionResult> Video(long id, short s = -1, short e = -1, bool play = false)
    {
        StatiCacheDisabled = true;
        SetHeadersNoCache();

        if (await IsRequestBlocked(rch: false, rch_check: !play))
        {
            // Đường này trước đây im lặng 100%: 403 mà không có dòng log nào, nên
            // "nguồn hiện mà bấm không ra gì" không thể chẩn đoán được.
            Console.WriteLine($"VidCore: blocked (enable={init.enable}, rip={init.rip})");
            return badInitMsg ?? OnError("disable", gbcache: false, statusCode: 403);
        }

        if (id <= 0)
        {
            // Lampa không truyền lên tmdb id -> không có gì để resolve. Cũng im lặng.
            Console.WriteLine("VidCore: id<=0 (không có TMDB id trong request)");
            return OnError();
        }

        List<ResolvedStream> resolved;
        try
        {
            resolved = await Resolve(id, s, e);
        }
        catch (Exception ex)
        {
            // Không được để nổ: Lampac sẽ trả 500 rỗng và không lại dấu vết gì ở stdout.
            Console.WriteLine($"VidCore: ex {ex.GetType().Name} {ex.Message}");
            return OnError("resolve", 502);
        }

        if (resolved == null || resolved.Count == 0)
            return OnError("stream", 502);

        var qualities = new StreamQualityTpl(resolved.Count);
        foreach (ResolvedStream item in resolved)
            qualities.Append(HostStreamProxy(item.Url, headers: item.Headers), item.Label);

        if (qualities.IsEmpty)
            return OnError("stream", 502);

        var first = qualities.Firts();
        Console.WriteLine($"VidCore: play {first.link}");

        if (play)
            return RedirectToPlay(first.link);

        return ContentTo(VideoTpl.ToJson(
            "play",
            first.link,
            "English",
            streamquality: qualities,
            vast: init.vast,
            hls_manifest_timeout: 120000,
            httpContext: HttpContext
        ));
    }

    #region resolve
    async Task<List<ResolvedStream>> Resolve(long tmdbId, short season, short episode)
    {
        string mediaType = season > 0 ? "tv" : "movie";
        string memKey = $"vidcore:{mediaType}:{tmdbId}:{season}:{episode}";

        if (hybridCache.TryGetValue(memKey, out List<ResolvedStream> cached) && cached?.Count > 0)
            return cached;

        List<ResolvedStream> resolved = await ResolveBrowser(tmdbId, season, episode, mediaType);

        if (resolved == null || resolved.Count == 0)
        {
            proxyManager?.Refresh();
            return null;
        }

        proxyManager?.Success();
        hybridCache.Set(memKey, resolved, cacheTime(15));
        return resolved;
    }

    /// <summary>
    /// Chuỗi HTTP cũ, KHÔNG còn được gọi: vidcore.io đã bỏ các route API mà enc-dec
    /// dựa vào (404 "Route POST:/APA91... not found") nên chỉ ResolveBrowser còn chạy.
    /// </summary>
    async Task<List<ResolvedStream>> ResolveHttp(long tmdbId, short season, short episode, string mediaType)
    {
        string host = init.host.TrimEnd('/');
        string api = (string.IsNullOrWhiteSpace(init.apihost) ? "https://enc-dec.app/api" : init.apihost).TrimEnd('/');
        // GET trang player PHẢI là request kiểu trình duyệt. Nếu gửi kèm
        // `X-Requested-With: XMLHttpRequest` / `Accept: application/json` (headers của
        // bước enc-dec) thì vidcore.io không trả HTML chứa \"en\" nữa -> module báo
        // "token not found" dù mở link bằng browser vẫn thấy đúng tập. CSX cũng
        // app.get(baseUrl) trần, chỉ các POST enc-dec mới mang header XHR.
        var pageGet = HeadersModel.Init(
            ("User-Agent", Http.UserAgent),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
            ("Accept-Language", "en-US,en;q=0.9")
        );

        string watchUrl = season > 0
            ? $"{host}/tv/{tmdbId}/{season}/{Math.Max(episode, (short)1)}"
            : $"{host}/movie/{tmdbId}";

        string html = await httpHydra.Get(watchUrl, addheaders: pageGet, statusCodeOK: false);
        if (string.IsNullOrWhiteSpace(html))
        {
            Console.WriteLine($"VidCore: watch page empty ({mediaType}:{tmdbId}) {watchUrl}");
            return null;
        }

        string encrypted = ExtractEncrypted(html);
        if (string.IsNullOrWhiteSpace(encrypted))
        {
            Console.WriteLine($"VidCore: token not found in {watchUrl} | {HtmlDiag(html)}");

            // Nếu token không nằm trong trang này mà ở một document khác, thử 1 hop nữa.
            foreach (string embed in EmbedCandidates(html))
            {
                string inner = await httpHydra.Get(embed, addheaders: pageGet, statusCodeOK: false);
                encrypted = ExtractEncrypted(inner);
                if (!string.IsNullOrWhiteSpace(encrypted))
                {
                    Console.WriteLine($"VidCore: token lấy từ embed {embed}");
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(encrypted))
                return null;
        }

        // enc-dec doi API (2026-10): enc-vidcore bat buoc `&stage=1|2`
        // (thieu thi 400 "Expected query: text, stage"). stage=1 bien
        // en_token -> URL tam + csrf1; POST URL tam lay text; stage=2
        // bien text -> {servers, stream, token} that nhu cu.
        // Tu day ve sau la cac request toi enc-dec (XHR + CSRF).
        var headers = PageHeaders(null);

        string s1Raw = await httpHydra.Get(
            $"{api}{DecryptRouteEnc}?text={Uri.EscapeDataString(encrypted)}&stage=1",
            addheaders: headers,
            statusCodeOK: false);

        JToken s1Parsed = ParseJson(s1Raw);
        JToken s1 = Unwrap(Child(s1Parsed, "result") ?? s1Parsed);
        string stage1Url = Text(s1, "stage1");
        string csrf1 = Text(s1, "token");

        if (string.IsNullOrWhiteSpace(stage1Url))
        {
            Console.WriteLine($"VidCore: enc-vidcore stage=1 fail ({mediaType}:{tmdbId}) resp={Preview(s1Raw)}");
            return null;
        }

        string stage1Text = await PostCipher(stage1Url, PageHeaders(csrf1));
        if (string.IsNullOrWhiteSpace(stage1Text))
        {
            Console.WriteLine($"VidCore: stage1 POST empty ({mediaType}:{tmdbId})");
            return null;
        }

        string encRaw = await httpHydra.Get(
            $"{api}{DecryptRouteEnc}?text={Uri.EscapeDataString(stage1Text)}&stage=2",
            addheaders: headers,
            statusCodeOK: false);

        JToken encParsed = ParseJson(encRaw);
        JToken encResult = Unwrap(Child(encParsed, "result") ?? encParsed);
        string serversUrl = Text(encResult, "servers");
        string streamBase = Text(encResult, "stream");
        string csrf = Text(encResult, "token");

        if (string.IsNullOrWhiteSpace(serversUrl) || string.IsNullOrWhiteSpace(streamBase))
        {
            Console.WriteLine($"VidCore: enc-vidcore incomplete ({mediaType}:{tmdbId}) resp={Preview(encRaw)}");
            return null;
        }

        headers = PageHeaders(csrf);   // từ đây mọi request mang luôn CSRF token vừa lấy được

        // Danh sách server bị mã hoá: POST lấy ciphertext rồi đưa sang dec-vidcore.
        string serversCipher = await PostCipher(serversUrl, headers);
        if (string.IsNullOrWhiteSpace(serversCipher))
        {
            Console.WriteLine($"VidCore: servers POST empty ({mediaType}:{tmdbId}) — thử đổi headers/apihost");
            return null;
        }

        // Ciphertext phải là chuỗi/JSON; nếu đây là HTML thì dec-vidcore sẽ trả rỗng
        // và ta chỉ còn "no servers" vô nghĩa — nên nói rõ ngay ở đây.
        string probe = serversCipher.TrimStart();
        if (probe.StartsWith('<') || probe.Contains("<html", StringComparison.OrdinalIgnoreCase))
            Console.WriteLine($"VidCore: servers POST trả HTML, không phải ciphertext ({mediaType}:{tmdbId}) resp={Preview(serversCipher)}");

        List<JToken> servers = await DecryptList(serversCipher, api, headers, "servers");
        if (servers.Count == 0)
        {
            Console.WriteLine($"VidCore: no servers ({mediaType}:{tmdbId}) cipher={Preview(serversCipher)}");
            return null;
        }

        Console.WriteLine($"VidCore: {servers.Count} servers ({mediaType}:{tmdbId})");

        // Mỗi server một luồng — fan-out song song, con chết không kéo cả dãy.
        async Task<ResolvedStream> FetchServer(JToken server)
        {
            string name = Text(server, "name");

            try
            {
                // LooseDecrypt có thể đã quét ra URL sẵn -> khỏi cần POST + dec nữa.
                string direct = Text(server, "url", "stream_url", "file", "src");
                if (IsHttpUrl(direct))
                {
                    Console.WriteLine($"VidCore: {Show(name)} ok (url trực tiếp)");
                    return new ResolvedStream(direct, $"VidCore · {Show(name)}", headers);
                }

                string data = Text(server, "data", "id", "cid");
                if (string.IsNullOrWhiteSpace(data))
                {
                    string keys = server is JObject so ? string.Join(",", so.Properties().Select(pr => pr.Name)) : server?.Type.ToString();
                    Console.WriteLine($"VidCore: {Show(name)} no data field, server={keys}");
                    return null;
                }

                // payload rỗng KHÔNG cố định theo server (Orbit chết ở TV nhưng sống ở movie,
                // Prime ngược lại) -> host/enc-dec trả rỗng khi bị 5 request cùng lúc.
                // Thử lại có backoff, rẻ hơn nhiều so với mất cả server 4K.
                string streamCipher = null;
                for (int attempt = 1; attempt <= 3; attempt++)
                {
                    streamCipher = await PostCipher($"{streamBase}/{data}", headers);
                    if (!string.IsNullOrWhiteSpace(streamCipher))
                        break;

                    if (attempt < 3)
                        await Task.Delay(500 * attempt);
                }

                if (string.IsNullOrWhiteSpace(streamCipher))
                {
                    // `Premiere 4K` và `Horizon` chết giống nhau ở cả movie lẫn TV trong khi
                    // Orbit/Prime chỉ hỏng một lượt -> không phải server chết, mà là cách gọi.
                    // Thêm một đường GET: vài server chỉ nhận GET, có server trả thẳng URL.
                    streamCipher = await httpHydra.Get($"{streamBase}/{data}", addheaders: headers, statusCodeOK: false);

                    string direct2 = streamCipher?.Trim();
                    if (IsHttpUrl(direct2))
                    {
                        Console.WriteLine($"VidCore: {Show(name)} ok (GET trả URL thẳng)");
                        return new ResolvedStream(direct2, $"VidCore · {Show(name)}", headers);
                    }
                }

                if (string.IsNullOrWhiteSpace(streamCipher))
                {
                    Console.WriteLine($"VidCore: {Show(name)} stream payload empty (3 lần POST + 1 GET)");
                    return null;
                }

                string decRaw = await DecJson($"{api}{DecryptRouteDec}", streamCipher, headers);

                string m3u8 = Pick(ParseJson(decRaw), "url", "stream_url", "file", "src");
                if (string.IsNullOrWhiteSpace(m3u8) || !IsHttpUrl(m3u8))
                {
                    Console.WriteLine($"VidCore: {Show(name)} no url, dec={Preview(decRaw)}");
                    return null;
                }

                Console.WriteLine($"VidCore: {Show(name)} ok");
                return new ResolvedStream(m3u8, $"VidCore · {Show(name)}", headers);
            }
            catch (Exception ex)
            {
                // Một server hỏng không được kéo cả Task.WhenAll.
                Console.WriteLine($"VidCore: {Show(name)} ex {ex.GetType().Name}");
                return null;
            }
        }

        using System.Threading.SemaphoreSlim gate = new(2);

        async Task<ResolvedStream> Guarded(JToken server)
        {
            await gate.WaitAsync();
            try
            {
                return await FetchServer(server);
            }
            finally
            {
                gate.Release();
            }
        }

        var answered = await Task.WhenAll(servers.Select(server => Guarded(server)));

        var resolved = new List<ResolvedStream>(servers.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ResolvedStream item in answered)
        {
            if (item == null || !seen.Add(item.Url))
                continue;
            resolved.Add(item);
        }

        Console.WriteLine($"VidCore: {resolved.Count}/{servers.Count} streams ({mediaType}:{tmdbId})");
        return resolved;
    }

    /// <summary>
    /// 2026-11-29: chuỗi enc-dec cũ đã chết — vidcore.io trả 404 "Route POST:/APA91... not found"
    /// cho cả stage1 lẫn servers, nên dec-vidcore chỉ còn trả 500 "unable to authenticate".
    /// Player giờ là Next.js + bảo vệ VFM3/VFS3 (vm-key-v2), không còn endpoint HTTP gọi thẳng.
    /// Dùng Chrome (Playwright) mở đúng trang và bắt request master.m3u8 như chính trình duyệt.
    /// </summary>
    async Task<List<ResolvedStream>> ResolveBrowser(long tmdbId, short season, short episode, string mediaType)
    {
        string host = init.host.TrimEnd('/');
        string watchUrl = season > 0
            ? $"{host}/tv/{tmdbId}/{season}/{Math.Max(episode, (short)1)}"
            : $"{host}/movie/{tmdbId}";

        try
        {
            using var browser = new PlaywrightBrowser();
            var page = await browser.NewPageAsync(init.plugin, new Dictionary<string, string>
            {
                ["User-Agent"] = Http.UserAgent,
                ["Referer"] = $"{host}/"
            }, proxy: proxy_data, keepopen: false, imitationHuman: init.imitationHuman);
            if (page == null)
            {
                Console.WriteLine($"VidCore: Playwright không mở được page ({mediaType}:{tmdbId})");
                return null;
            }

            string found = null;
            page.Request += (_, req) =>
            {
                try
                {
                    string u = req.Url;
                    if (found == null && u.Contains(".m3u8") && !u.Contains("vidcore.io/_protection"))
                        found = u;
                }
                catch { }
            };

            await page.GotoAsync(watchUrl, new PageGotoOptions
            {
                Timeout = 30000,
                WaitUntil = WaitUntilState.DOMContentLoaded
            });

            // Một số bản player không tự play khi headless → bấm play từ JS cho chắc.
            for (int i = 0; i < 40 && found == null; i++)
            {
                try
                {
                    await page.EvaluateAsync(@"() => {
                        document.querySelectorAll('video').forEach(v => { try { v.muted = true; v.play(); } catch (e) {} });
                    }");
                }
                catch { }
                await Task.Delay(500);
            }

            if (string.IsNullOrWhiteSpace(found))
            {
                Console.WriteLine($"VidCore: Playwright không bắt được master.m3u8 ({mediaType}:{tmdbId}) {watchUrl}");
                return null;
            }

            Console.WriteLine($"VidCore: play {found}");
            var headers = HeadersModel.Init(
                ("User-Agent", Http.UserAgent),
                ("Referer", $"{host}/"),
                ("Accept", "*/*")
            );

            // Trang chỉ có MỘT nguồn thật (3 mục Supreme/Prime/Super đều trả cùng
            // /vd/<token>, đã đo 2026-11-29). Cái khác nhau là 4 mức chất lượng trong
            // master playlist, nên tách thành 4 quality để người dùng chọn tay.
            var streams = await SplitVariants(found, headers);
            if (streams.Count == 0)
                streams.Add(new(found, "VidCore · 4K", headers));

            return streams;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"VidCore: Playwright ex {ex.GetType().Name} {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Đọc master playlist rồi trả mỗi #EXT-X-STREAM-INF thành một quality
    /// ("VidCore · 4K/1080p/720p/480p"). Lỗi/mạng hỏng thì trả rỗng để nơi gọi
    /// quay về đúng 1 link master (không làm hỏng đường đang chạy được).
    /// </summary>
    async Task<List<ResolvedStream>> SplitVariants(string masterUrl, List<HeadersModel> headers)
    {
        var list = new List<ResolvedStream>();

        try
        {
            string text = await httpHydra.Get(masterUrl, addheaders: headers, statusCodeOK: false);
            if (string.IsNullOrWhiteSpace(text) || !text.Contains("#EXT-X-STREAM-INF"))
                return list;

            string pending = null;
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0)
                    continue;

                if (line.StartsWith("#EXT-X-STREAM-INF"))
                {
                    Match res = Regex.Match(line, @"RESOLUTION=(\d+)x(\d+)");
                    pending = res.Success ? res.Groups[2].Value : "auto";
                    continue;
                }

                if (pending == null || line.StartsWith("#"))
                    continue;

                string url = line.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? line
                    : new Uri(new Uri(masterUrl), line).ToString();

                string label = pending == "auto" ? "Auto" : (int.TryParse(pending, out int h) && h >= 1400 ? "4K" : $"{pending}p");

                if (!list.Any(x => x.Url == url))
                    list.Add(new(url, $"VidCore · {label}", headers));

                pending = null;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"VidCore: split variants ex {ex.GetType().Name}");
        }

        return list;
    }
    #endregion

    #region helpers
    List<HeadersModel> PageHeaders(string csrf)
    {
        var headers = HeadersModel.Init(
            ("User-Agent", Http.UserAgent),
            ("Referer", $"{init.host.TrimEnd('/')}/"),
            ("Origin", init.host.TrimEnd('/')),
            ("X-Requested-With", "XMLHttpRequest"),
            ("Accept", "application/json, text/plain, */*")

            // KHÔNG đặt Content-Type ở đây: HttpPost của Lampac tự bọc body, và
            // content-type của StringContent mới là thứ server đọc (xem DecJson).
        );

        if (!string.IsNullOrWhiteSpace(csrf))
            headers.Add(new HeadersModel("X-CSRF-Token", csrf));

        return headers;
    }

    /// <summary>
    /// CSX gọi các endpoint này bằng `app.post(url, headers=…)` — tức POST không body.
    /// Đo thực tế trên thiết bị (2026-08-31): body rỗng không trả gì, phải gửi `{}`
    /// mới nhận 1916 ký tự ciphertext. Nên thử `{}` trước
    /// để đỡ mất một round-trip cho từng server; giữ body rỗng làm fallback cho build cũ.
    /// </summary>
    async Task<string> PostCipher(string url, List<HeadersModel> headers)
    {
        string body = await httpHydra.Post(url, "{}", addheaders: headers, statusCodeOK: false);
        if (!string.IsNullOrWhiteSpace(body))
            return body;

        return await httpHydra.Post(url, "", addheaders: headers, statusCodeOK: false);
    }

    static readonly string[] EncryptedKeys = ["en", "token", "enc", "text", "cipher", "data"];

    /// <summary>
    /// VidCore nhét token vào trong một chuỗi JS đã escape, nên phải chấp nhận
    /// \\"en\\":\\"...\\" lẫn bản thường "en":"...". Quét trên cả bản gốc lẫn bản đã gỡ
    /// backslash, cho phép 0..n backslash quanh dấu nháy, và bắt giá trị >= 20 ký tự
    /// để không ăn nhầm mấy key ngôn ngữ kiểu "en":"English".
    /// </summary>
    static string ExtractEncrypted(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return null;

        string keys = string.Join("|", EncryptedKeys);
        string pattern = $@"\\*""(?:{keys})\\*""\s*:\s*\\*""([^""\r\n]{{20,}})";

        foreach (string hay in new[] { html, html.Replace("\\", "") })
            foreach (Match m in Regex.Matches(hay, pattern))
            {
                string value = m.Groups[1].Value.Trim();

                // ciphertext không chứa tag HTML; đó là dấu hiệu regex ăn xuyên markup
                if (value.Length < 20 || value.Contains('<') || value.Contains("</"))
                    continue;

                return value.TrimEnd('\\');
            }

        return null;
    }

    /// <summary>Mô tả ngắn thứ vừa nhận được, để lần sau khỏi phải đoán.</summary>
    static string HtmlDiag(string html)
    {
        string kind = html.Contains("Just a moment", StringComparison.OrdinalIgnoreCase) ||
                      html.Contains("cf-chl", StringComparison.OrdinalIgnoreCase) ? "anti-bot" :
                      html.Contains("<html", StringComparison.OrdinalIgnoreCase) ? "html" : "not-html";

        return $"len={html.Length}, {kind}, head={Preview(html)}";
    }

    /// <summary>Nguồn iframe/embed, dùng khi token không nằm ngay trong trang.</summary>
    static IEnumerable<string> EmbedCandidates(string html)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(html, @"(?i)<(?:iframe|embed)[^>]+src\s*=\s*[""'](?<u>[^""']+)[""']"))
        {
            string url = m.Groups["u"].Value;
            if (url.StartsWith("//"))
                url = "https:" + url;

            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || !seen.Add(url))
                continue;

            yield return url;

            if (seen.Count >= 2)
                yield break;
        }
    }

    /// <summary>
    /// enc-dec trả `result` khi là JSON object/array thật, khi là một CHUỖI JSON đã
    /// escape (tuỳ build endpoint). Đọc Value&lt;T&gt;(key) trên JValue sẽ nổ, và chuỗi
    /// không parse thì bị đếm thành "no servers" giả — nên chuẩn hoá ở đây một lần.
    /// </summary>
    static JToken Unwrap(JToken token)
    {
        if (token is JValue value && value.Value is string text && !string.IsNullOrWhiteSpace(text))
        {
            char first = '\0';
            foreach (char c in text)
                if (!char.IsWhiteSpace(c))
                {
                    first = c;
                    break;
                }

            if (first is '[' or '{')
            {
                try
                {
                    return JToken.Parse(text);
                }
                catch (JsonReaderException)
                {
                }
            }
        }

        return token;
    }

    async Task<List<JToken>> DecryptList(string cipher, string api, List<HeadersModel> headers, string what)
    {
        if (string.IsNullOrWhiteSpace(cipher))
            return [];

        string decRaw = await DecJson($"{api}{DecryptRouteDec}", cipher, headers);

        List<JToken> list = ExtractList(ParseJson(decRaw));

        // dec-vidcore hay trả chuỗi bị escape/url-encode, hoặc HTML chứa thẳng URL m3u8.
        if (list.Count == 0)
            list = LooseDecrypt(decRaw);

        if (list.Count == 0)
            Console.WriteLine($"VidCore: {what} dec rỗng, resp={Preview(decRaw)}");

        return list;
    }

    /// <summary>
    /// dec-vidcore YÊU CẦU JSON body. Http.Post(url, string) của Lampac luôn bọc body bằng
    /// StringContent(..., "application/x-www-form-urlencoded"), nên gửi `{"text":…}` qua nó
    /// thì enc-dec trả `400 {"error":"Expected body: text"}` — header Content-Type thêm vào
    /// sau không ghi đè được vì content-type đã bị content đặt trước. Cách đúng (giống
    /// IptvOnline/GetsTV): tự tạo StringContent với media type application/json.
    /// Vẫn giữ một lần thử lại bằng form-urlencoded cho build enc-dec chấp nhận cả hai.
    /// </summary>
    async Task<string> DecJson(string url, string cipher, List<HeadersModel> headers)
    {
        string body = JsonConvert.SerializeObject(new { text = cipher });
        string raw = null;

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            using (var content = new System.Net.Http.StringContent(body, System.Text.Encoding.UTF8, "application/json"))
            {
                raw = await Http.Post(
                    url,
                    content,
                    encoding: System.Text.Encoding.UTF8,
                    timeoutSeconds: init.httptimeout,
                    headers: headers,
                    proxy: proxy,
                    httpversion: init.httpversion,
                    statusCodeOK: false,
                    useDefaultHeaders: false);
            }

            if (string.IsNullOrWhiteSpace(raw))
            {
                // rỗng = rớt kết nối / 500 phía enc-dec, KHÔNG phải "mày gửi sai content-type".
                // Bản trước chỗ này nhảy sang form-urlencoded nên mới sinh ra 400 giả.
                if (attempt < 3)
                {
                    await Task.Delay(400 * attempt);
                    continue;
                }

                break;
            }

            if (!raw.Contains("Expected body", StringComparison.OrdinalIgnoreCase))
                return raw;

            // enc-dec nói thẳng là không nhận JSON body -> form-urlencoded mới là đường đúng.
            Console.WriteLine("VidCore: dec từ chối JSON body, chuyển sang form-urlencoded");
            return await httpHydra.Post(url, "text=" + Uri.EscapeDataString(cipher), addheaders: headers, statusCodeOK: false);
        }

        Console.WriteLine($"VidCore: dec không trả gì sau 3 lần thử, thử form-urlencoded | {Preview(raw)}");
        return await httpHydra.Post(url, "text=" + Uri.EscapeDataString(cipher), addheaders: headers, statusCodeOK: false);
    }

    /// <summary>
    /// Bước cuối khi dec-vidcore không trả JSON sạch. Ba đường, theo thứ tự đáng tin:
    /// unescape rồi parse -> moi khối JSON/array đầu tiên trong text -> nếu chỉ còn
    /// HTML/JS thì quét thẳng URL .m3u8/.mp4 thành pseudo-server để người dùng vẫn có link.
    /// </summary>
    static List<JToken> LooseDecrypt(string raw)
    {
        var list = new List<JToken>();
        if (string.IsNullOrWhiteSpace(raw))
            return list;

        foreach (string candidate in new[]
        {
            raw,
            Uri.UnescapeDataString(raw),
            System.Net.WebUtility.HtmlDecode(raw)
        })
        {
            list = ExtractList(ParseJson(candidate));
            if (list.Count > 0)
                return list;

            int start = -1;
            for (int i = 0; i < candidate.Length; i++)
                if (candidate[i] is '[' or '{')
                {
                    start = i;
                    break;
                }

            if (start < 0)
                continue;

            // khối JSON thường bị bọc trong text -> cắt từ ký tự mở đầu tiên tới ký tự
            // đóng cuối, cả hai cách đều thử.
            foreach (string cut in new[] { candidate[start..], candidate[start..Math.Min(candidate.Length, Math.Max(candidate.LastIndexOf(']'), candidate.LastIndexOf('}')) + 1)] })
            {
                foreach (string hay in new[] { cut, JsLiteralToJson(cut) })
                {
                    list = ExtractList(ParseJson(hay));
                    if (list.Count > 0)
                        return list;
                }
            }
        }

        var urls = Regex.Matches(raw, @"https?://[^""'\s<>]+?\.(?:m3u8|mp4)(?:\?[^""'\s<>]*)?")
                        .Select(m => m.Value)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Take(8);

        foreach (string url in urls)
            list.Add(JObject.FromObject(new { name = "stream", data = "", url }));

        if (list.Count > 0)
            Console.WriteLine($"VidCore: dec không phải JSON, tự quét được {list.Count} URL stream");

        return list;
    }

    /// <summary>
    /// dec-vidcore đổi shape giữa các build: `{"result":[...]}`, `[...]` ở gốc,
    /// `{"result":"<json dạng chuỗi>"}`, `{"result":{"servers":[...]}}`, và có khi
    /// `{"result":{"0":{...},"1":{...}}}`. Đổ hết về một List ở đây, thay vì chỉ nhận
    /// đúng một hình rồi báo "no servers" giả như trước.
    /// </summary>

    /// <summary>
    /// dec-vidcore từng trả về JS object literal chứ không phải JSON: key dùng nháy đơn,
    /// có dấu phẩy thừa trước } ]. JToken.Parse fail loại này im lặng, nhìn y hệt
    /// "endpoint trả rỗng" — nên về đây rồi mới kết luận.
    /// </summary>
    static string JsLiteralToJson(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || !text.Contains('\''))
            return text;

        // 'name': -> "name":   |   : 'abc' -> : "abc"   |   {a:1,} -> {a:1}
        string t = Regex.Replace(text, "([{,]\\s*)([A-Za-z_$][A-Za-z0-9_$]*)\\s*:", "$1\"$2\":");
        t = Regex.Replace(t, "'([^'\\r\\n]*)'(\\s*:)", "\"$1\"$2");
        t = Regex.Replace(t, "(:\\s*)'([^'\\r\\n]*)'", "$1\"$2\"");
        t = Regex.Replace(t, ",(\\s*[}\\]])", "$1");

        return t;
    }

    static List<JToken> ExtractList(JToken root, int depth = 0)
    {
        var list = new List<JToken>();
        if (root == null || depth > 3)
            return list;

        root = Unwrap(root);

        if (root is JArray arr)
        {
            foreach (JToken item in arr)
                list.Add(Unwrap(item) ?? item);

            return list;
        }

        if (root is JObject obj)
        {
            // object rỗng hoặc lỗi -> không có gì
            if (!obj.HasValues)
                return list;

            if (obj["result"] is JToken inner && inner.Type != JTokenType.Null)
                return ExtractList(inner, depth + 1);

            // dec-vidcore đổi tên key giữa các build -> thử hết các tên quen.
            foreach (string key in new[] { "servers", "data", "streams", "list", "items", "results" })
                if (obj[key] is JToken node && node.Type is JTokenType.Array or JTokenType.Object or JTokenType.String)
                    return ExtractList(node, depth + 1);

            // { "0": {...}, "1": {...} }
            var children = obj.Properties()
                .Where(p => p.Value is JObject || p.Value is JArray)
                .Select(p => p.Value)
                .ToList();

            if (children.Count > 1 && obj["url"] == null && obj["name"] == null)
            {
                foreach (JToken child in children)
                    list.AddRange(ExtractList(child, depth + 1));

                return list;
            }

            // `{"error":"..."}` / token hết hạn: coi như không có gì để log line
            // "dec rỗng, resp=…" in ra nguyên văn, thay vì trả một object rác.
            if (obj["error"] != null)
                return list;

            list.Add(obj);
            return list;
        }

        return list;
    }

    #region json-safe helpers
    /// <summary>
    /// Lampac parse JSON hộ bằng Newtonsoft theo kiểu mạnh (Get&lt;JObject&gt;), nên chỉ cần
    /// enc-dec trả về mảng/chuỗi thay vì object là request nổ 500 rỗng, không để lại
    /// dấu vết. Vì vậy module đọc text thô rồi tự parse ở đây, mọi bước đều trả null an toàn.
    /// </summary>
    static JToken ParseJson(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        try
        {
            return JToken.Parse(raw);
        }
        catch (JsonReaderException)
        {
            return null;
        }
    }

    /// <summary>Lấy token con mà không nổ khi token đang là mảng/chuỗi.</summary>
    static JToken Child(JToken token, string name)
        => token is JObject obj ? obj[name] : null;

    /// <summary>Chuỗi ở key đầu tiên có thật; bỏ qua object/array để tránh InvalidCastException.</summary>
    static string Text(JToken token, params string[] keys)
    {
        if (token is not JObject obj)
            return null;

        foreach (string key in keys)
            if (obj[key] is JValue value && value.Value is string str && !string.IsNullOrWhiteSpace(str))
                return str;

        return null;
    }

    /// <summary>
    /// URL stream có thể nằm ở result.url / result.stream_url / hoặc result là chính chuỗi URL.
    /// Quét thêm một lớp mảng để không mất cả dãy chỉ vì khác shape.
    /// </summary>
    static string Pick(JToken decrypted, params string[] keys)
    {
        JToken node = Unwrap(Child(decrypted, "result") ?? decrypted);
        if (node == null)
            return null;

        string url = Text(node, keys);
        if (!string.IsNullOrWhiteSpace(url))
            return url;

        if (node is JValue value && value.Value is string text)
            return text.Trim().Trim('"');

        if (node is JArray arr)
        {
            foreach (JToken item in arr)
            {
                url = Text(item, keys);
                if (!string.IsNullOrWhiteSpace(url))
                    return url;
            }
        }

        return null;
    }

    static string Preview(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "<empty>";

        raw = raw.Replace('\r', ' ').Replace('\n', ' ');
        return raw.Length <= 300 ? raw : raw[..300] + "...";
    }

    static string Show(string name)
        => string.IsNullOrWhiteSpace(name) ? "server" : name;
    #endregion

    static bool IsHttpUrl(string uri) =>
        !string.IsNullOrWhiteSpace(uri) && Uri.TryCreate(uri, UriKind.Absolute, out Uri u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
    #endregion
}
