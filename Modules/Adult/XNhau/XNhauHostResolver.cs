using Shared.Models.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace XNhau;

/// <summary>
/// Tự dò host XNhau khi site đổi domain.
///
/// Học từ Lift (ResolveApiHost) nhưng nguồn là search engine + soi class HTML:
///   1. Kiểm tra host hiện tại (đang cấu hình) — đúng thì khỏi dò.
///   2. Không đúng → gom host mới từ kết quả tìm kiếm (Google → Brave → DDG lite)
///      + redirect 301/302 của host cũ + danh sách env XNHAU_HOSTS + conf.host.
///   3. Soi từng host: HTTP 200 + đúng class HTML của XNhau (parser hiện tại phải
///      parse ra card video) → chốt. Clone khác (xnhausg.com, xnhauz.com...) bị loại.
///   4. Cache host sống 30 phút (1 lock chống dò trùng).
/// </summary>
public static class XNhauHostResolver
{
    public const string FallbackHost = "https://xnhauvn.net";

    static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);
    static readonly TimeSpan SearchTtl = TimeSpan.FromMinutes(10);

    // Khong chip nham ten file/cookie (xnhau.cookie, xnhau.js...)
    static readonly Regex HostRe = new Regex(
        @"^xnhau[a-z0-9-]*\.(?:tax|uno|nz|pink|plus|band|pub|meme|free|limo|cab|la|sh|sale|ski|xyz|ws|tv|top|site|online|info|club|me|com|org|net|dev|link|vn)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static readonly Regex UrlHostRe = new Regex(
        @"https?://(xnhau[a-z0-9-]*\.[a-z]{2,10})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static readonly Regex VideoLinkRe = new Regex(
        @"/video/\d+/", RegexOptions.CultureInvariant);

    static readonly Regex CardRe = new Regex(
        @"<div\s+class=""item", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static readonly object sync = new object();

    static string cachedHost;
    static DateTime cachedAt = DateTime.MinValue;
    static bool failedOnce;

    static List<string> searchCache;
    static DateTime searchCacheAt = DateTime.MinValue;

    static readonly string[] SearchEngines =
    {
        "https://www.google.com/search?q=xnhau&hl=vi&gl=vn&num=10",
        "https://search.brave.com/search?q=xnhau",
        "https://lite.duckduckgo.com/lite/?q=xnhau"
    };

    static readonly HeadersModel[] BrowserHeaders =
    {
        new("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36"),
        new("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
        new("Accept-Language", "vi-VN,vi;q=0.9,en;q=0.8")
    };

    /// <summary>Host đang dùng (đã cache 30') — luôn gọi được.</summary>
    public static string ActiveHost(string configured)
    {
        var c = Normalize(configured);
        lock (sync)
        {
            if (!string.IsNullOrEmpty(cachedHost) && DateTime.UtcNow - cachedAt < CacheTtl)
                return cachedHost;
        }
        return c ?? FallbackHost;
    }

    /// <summary>
    /// Gọi đầu mỗi request (rẻ: chỉ đọc cache). Host cache đã hết hạn → trả
    /// cần dò (hết hạn cache) → controller gọi ResolveAsync.
    /// </summary>
    public static bool NeedsResolve()
    {
        lock (sync)
            return cachedHost == null || DateTime.UtcNow - cachedAt >= CacheTtl;
    }

    /// <summary>Host có phải cỡ XNhau không (chống lọt domain rác từ search).</summary>
    public static bool IsValidHost(string host)
    {
        var n = Normalize(host);
        if (n == null)
            return false;
        var u = new Uri(n);
        return HostRe.IsMatch(u.Host);
    }

    /// <summary>
    /// Dò host sống: kiểm tra host hiện tại trước, sai thì tìm từ search.
    /// Trả về host "https://..." (không có / cuối) hoặc host cũ nếu thất bại.
    /// </summary>
    public static async Task<string> ResolveAsync(string configured, Action<string> log = null)
    {
        var cur = Normalize(configured) ?? FallbackHost;

        lock (sync)
        {
            if (!string.IsNullOrEmpty(cachedHost) && DateTime.UtcNow - cachedAt < CacheTtl)
                return cachedHost;
        }

        // 1) Host hiện tại còn sống + đúng class XNhau?
        var ok = await ProbeAsync(cur, log);
        if (ok)
        {
            SetCache(cur);
            return cur;
        }

        // 2) Redirect 301/302 của host cũ → host mới
        var candidates = new List<string>();
        var redirect = await RedirectHostAsync(cur, log);
        if (!string.IsNullOrEmpty(redirect))
            candidates.Add(redirect);

        // 3) Kết quả search (Google → Brave → DDG lite)
        candidates.AddRange(await SearchCandidatesAsync(log));

        // 4) XNHAU_HOSTS + host hiện tại
        candidates.Add(cur);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var c in candidates)
        {
            if (!seen.Add(c))
                continue;
            if (!IsValidHost(c))
                continue;

            if (await ProbeAsync(c, log))
            {
                SetCache(c);
                log?.Invoke($"[xnhau-host] chốt {c}");
                return c;
            }
        }

        // Không tìm được: trả host cũ để module fail bình thường, retry lần sau
        lock (sync)
            failedOnce = true;
        log?.Invoke("[xnhau-host] không tìm được host sống — giữ " + cur);
        return cur;
    }

    static void SetCache(string host)
    {
        lock (sync)
        {
            cachedHost = host;
            cachedAt = DateTime.UtcNow;
            failedOnce = false;
        }
    }

    /// <summary>Chuẩn hoá "xnhau.nz" → "https://xnhau.nz".</summary>
    static string Normalize(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return null;
        host = host.Trim().TrimEnd('/');
        if (host.StartsWith("//"))
            host = "https:" + host;
        if (!host.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            host = "https://" + host;
        if (!Uri.TryCreate(host, UriKind.Absolute, out var u))
            return null;
        return "https://" + u.Host.ToLowerInvariant();
    }

    // ===== Kiểm tra một host =====

    /// <summary>
    /// Host sống + đúng class XNhau: HTTP 200, HTML có <c>&lt;div class="item"</c>,
    /// regex parser <c>/video/\d+/</c> chạy được (≥5 card), và <c>list_videos</c>
    /// (hoặc data-xnpj-total) — clone kiểu Next.js (xnhausg) không có.
    /// </summary>
    static async Task<bool> ProbeAsync(string host, Action<string> log)
    {
        try
        {
            string html = await Http.Get(host + "/", timeoutSeconds: 10, headers: BrowserHeaders,
                useDefaultHeaders: false, httpversion: 2, weblog: false);

            if (string.IsNullOrWhiteSpace(html))
                return false;

            bool hasCard = CardRe.IsMatch(html);
            bool hasKvs = html.Contains("list_videos", StringComparison.Ordinal)
                || html.Contains("data-xnpj-total", StringComparison.Ordinal);

            int videos = hasCard ? VideoLinkRe.Matches(html).Count : 0;

            if (log != null)
                log.Invoke($"[xnhau-host] probe {host}: len={html.Length} card={hasCard} kvs={hasKvs} video={videos}");

            return hasCard && hasKvs && videos >= 5;
        }
        catch (Exception ex)
        {
            log?.Invoke($"[xnhau-host] probe {host} lỗi: {ex.Message}");
            return false;
        }
    }

    // ===== Nguồn ứng viên =====

    /// <summary>Host mới nếu host cũ trả 301/302.</summary>
    static async Task<string> RedirectHostAsync(string host, Action<string> log)
    {
        try
        {
            string loc = await Http.GetLocation(host + "/", timeoutSeconds: 8,
                headers: BrowserHeaders, httpversion: 2);
            if (string.IsNullOrWhiteSpace(loc))
                return null;
            if (!Uri.TryCreate(loc, UriKind.Absolute, out var u))
                return null;

            var target = "https://" + u.Host.ToLowerInvariant();
            if (!string.Equals(target, host, StringComparison.OrdinalIgnoreCase))
            {
                log?.Invoke($"[xnhau-host] redirect {host} → {target}");
                return target;
            }
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Gom host "xnhau.*" từ kết quả tìm kiếm. Thứ tự: Google (kết quả đầu tiên
    /// 80% là host đúng) → Brave → DDG lite. Kết quả có cache 10'.
    /// </summary>
    static async Task<List<string>> SearchCandidatesAsync(Action<string> log)
    {
        lock (sync)
        {
            if (searchCache != null && DateTime.UtcNow - searchCacheAt < SearchTtl)
                return searchCache;
        }

        var hosts = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var engine in SearchEngines)
        {
            string html = null;
            try
            {
                html = await Http.Get(engine, timeoutSeconds: 12, headers: BrowserHeaders,
                    useDefaultHeaders: false, httpversion: 2, weblog: false);
            }
            catch (Exception ex)
            {
                log?.Invoke($"[xnhau-host] search lỗi {engine}: {ex.Message}");
            }

            if (string.IsNullOrWhiteSpace(html))
                continue;

            foreach (Match m in UrlHostRe.Matches(html))
            {
                var url = "https://" + m.Groups[1].Value.ToLowerInvariant();
                if (seen.Add(url))
                    hosts.Add(url);
            }

            // Bragg/DDG: link có thể bị bọc (%2F..) — giải mã thêm
            foreach (Match m in Regex.Matches(html, @"https?%3A%2F%2F(xnhau[a-z0-9.-]*\.[a-z]{2,10})", RegexOptions.IgnoreCase))
            {
                var url = "https://" + m.Groups[1].Value.ToLowerInvariant();
                if (seen.Add(url))
                    hosts.Add(url);
            }

            log?.Invoke($"[xnhau-host] search {new Uri(engine).Host}: thấy {hosts.Count} host");
        }

        if (hosts.Count == 0)
            log?.Invoke("[xnhau-host] search không ra host xnhau.* nào");

        // env XNHAU_HOSTS="xnhau.nz,xnhau.xxx" (cách nhau dấu phẩy)
        var env = Environment.GetEnvironmentVariable("XNHAU_HOSTS");
        if (!string.IsNullOrWhiteSpace(env))
        {
            foreach (var part in env.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var n = Normalize(part);
                if (n != null && seen.Add(n))
                    hosts.Add(n);
            }
        }

        lock (sync)
        {
            searchCache = hosts;
            searchCacheAt = DateTime.UtcNow;
        }

        return hosts;
    }
}
