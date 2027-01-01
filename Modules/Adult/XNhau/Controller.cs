using Microsoft.AspNetCore.Mvc;
using Microsoft.Playwright;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.PlaywrightCore;
using Shared.Services;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace XNhau;

public class XNhauController : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();

    /// <summary>
    /// Relay media qua Cloudflare Worker (egress CF) — bật bằng env XNHAU_RELAY=https://worker.workers.dev
    /// Trang HTML/cookie vẫn đi trực tiếp (giữ domain cho cookie + Turnstile), chỉ media đi qua relay.
    /// </summary>
    static readonly string relayBase = System.Environment.GetEnvironmentVariable("XNHAU_RELAY")?.TrimEnd('/');

    // Host của site đang dùng. Resolver tự dò khi site đổi domain (xem XNhauHostResolver).
    string SiteBase => XNhauHostResolver.ActiveHost(init.host);

    async Task EnsureHostAsync()
    {
        if (!XNhauHostResolver.NeedsResolve())
            return;

        string hostNew = await XNhauHostResolver.ResolveAsync(init.host, msg => System.Console.WriteLine(msg));
        if (!string.IsNullOrEmpty(hostNew)
            && !string.Equals(hostNew, init.host?.TrimEnd('/'), System.StringComparison.OrdinalIgnoreCase))
        {
            init.host = hostNew;
            XNhauTo.SiteHost = hostNew;
            // headers_stream / referer theo host mới
            init.headers_stream = HeadersModel.Init(("referer", hostNew + "/")).ToDictionary();
            init.headers_image = HeadersModel.Init(("referer", hostNew + "/")).ToDictionary();
        }
    }

    static string Relay(string url)
    {
        if (string.IsNullOrEmpty(relayBase) || string.IsNullOrEmpty(url) || !url.StartsWith("http"))
            return url;

        // GetLocation co the tra ve chinh URL cua relay (redirect da follow) -> khong wrap lan 2
        if (url.StartsWith(relayBase, System.StringComparison.OrdinalIgnoreCase))
            return url;

        try
        {
            var u = new System.Uri(url);
            return $"{relayBase}/{u.Host}{u.PathAndQuery}";
        }
        catch
        {
            return url;
        }
    }

    public XNhauController() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("xnhau")]
    async public Task<ActionResult> Index(string search, string sort, string c, string t, string rel, string sh, int pg = 1)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
        return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

    rhubFallback:
        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            // v2: home doi tu "/" (tron 5 row) sang "/clip-sex-moi/" + them sh.
            ipkey($"xnhau:v2:{sh}:{search}:{sort}:{c}:{t}:{pg}"), 10, async e =>
        {
            if (init.httpversion == 1)
                httpHydra.RegisterHttp(httpClient);

            List<PlaylistItem> playlists = null;
            string html = null;

            await EnsureHostAsync();
            string dbgUrl = Relay(XNhauTo.Uri(SiteBase, search, sort, c, t, pg, sh));
            await httpHydra.GetSpan(dbgUrl, span =>
            {
                html = span.ToString();

                // Row "Clip Sex Dang Duoc Xem" khong co URL rieng: cat block ra
                // khoi trang chu, khong thi Playlist() lay ca 5 row.
                if (sh == "watching")
                    playlists = XNhauTo.Playlist("xnhau/vidosik",
                        XNhauTo.Block(html, "list_videos_videos_watched_right_now_items"));
                else
                    playlists = XNhauTo.Playlist("xnhau/vidosik", span);
            }, addheaders: HeadersModel.Init(
                ("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36"),
                ("Referer", SiteBase + "/")
            ));

            // Search khong ket qua -> `success` + list rong de app hien
            // "khong co ket qua", khong phai loi.
            if (playlists == null || playlists.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(search))
                    return e.Success((new List<PlaylistItem>(), 0));

                return e.Fail("playlists", refresh_proxy: true);
            }

            // Block "dang duoc xem" khong phan trang.
            return e.Success((playlists,
                sh == "watching" ? 1 : System.Math.Max(1, XNhauTo.Pages(html))));
        });

        if (IsRhubFallback(cache))
            goto rhubFallback;

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(search, sort, c, t, sh), total_pages: cache.Value.total_pages);
    }

    // Menu = head (Tim kiem + Sắp xếp theo context) + base taxonomy cache
    // + nhom "Tai khoan" (trang thai song, khong cache).
    // Menu khong con 1 key tinh: dong 2 doi theo search/sort/c/t.
    async Task<List<MenuItem>> MenuAsync(string search, string sort, string c, string t, string sh, bool domainPage = false)
    {
        // Trang /xnhau/domain có menu RIÊNG: sisi.js chỉ hỗ trợ 1 mục search_on
        // (lấy menu.find(search_on) đầu tiên, lọc bỏ các mục search_on còn lại),
        // nên phải đặt search_on duy nhất ở đây để hiện ô nhập domain.
        if (domainPage)
            return new List<MenuItem>(3)
            {
                new MenuItem()
                {
                    title = "Đổi domain",
                    search_on = "search_on",
                    playlist_url = $"{host}/xnhau/domain"
                },
                new MenuItem("🌐 Domain hiện tại: " + DomainCurrent(), $"{host}/xnhau/domain"),
                new MenuItem("← Về XNhau", $"{host}/xnhau")
            };

        var menu = XNhauTo.MenuHead(host, search, sort, c, t, sh);
        string memKey = ipkey("xnhau:menu2");

        if (hybridCache.TryGetValue(memKey,
            out List<(string name, List<(string slug, string name)> items)> groups)
            && groups != null && groups.Count > 0)
        {
            menu.AddRange(XNhauTo.Menu(host, groups));
        }
        else
        {
            string hostLocal = host;

            try
            {
                var list = await FetchAsync(hostLocal + "/the-loai/");
                var tax = XNhauTo.Taxonomies(list);

                if (tax.Count > 0)
                {
                    menu.AddRange(XNhauTo.Menu(hostLocal, tax));
                    hybridCache.Set(memKey, tax, cacheTime(720), true);
                }
                else
                {
                    menu.AddRange(XNhauTo.Menu(hostLocal, null));
                }
            }
            catch
            {
                menu.AddRange(XNhauTo.Menu(hostLocal, null));
            }
        }

        menu.Add(await AccountMenuAsync());
        menu.Add(new MenuItem()
        {
            title = "Đổi domain",
            playlist_url = "submenu",
            submenu = new List<MenuItem>(2)
            {
                new MenuItem("🔎 Nhập domain mới", $"{host}/xnhau/domain"),
                new MenuItem("🌐 Đang dùng: " + DomainCurrent(), $"{host}/xnhau/domain")
            }
        });
        return menu;
    }

    #region Đổi domain (kích hoạt ~/lampac-native/xnhau-domain.sh)

    static readonly string DomainScript = System.Environment.GetEnvironmentVariable("XNHAU_DOMAIN_SCRIPT")
        ?? System.IO.Path.Combine(
            System.Environment.GetEnvironmentVariable("HOME") ?? "/data/data/com.termux/files/home",
            "lampac-native", "xnhau-domain.sh");

    static bool domainBusy;
    static string domainMsg = "";
    static System.DateTime domainAtUtc;

    static string DomainCurrent()
    {
        try
        {
            foreach (var line in System.IO.File.ReadLines(
                System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "Modules", "Adult", "XNhau", "Service.cs")))
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, "SiteHost\\s*=\\s*\"https://([^\"]+)\"");
                if (m.Success) return m.Groups[1].Value;
            }
        }
        catch { }
        try { return new System.Uri(XNhauTo.SiteHost).Host; } catch { return "?"; }
    }

    /// <summary>
    /// Trang nhập domain: SISI mở tìm kiếm (search_on) → gọi route này với ?search=&lt;domain&gt;
    /// → chạy script xnhau-domain.sh ở nền, trả ngay để UI không treo.
    /// </summary>
    [HttpGet]
    [Route("xnhau/domain")]
    async public Task<ActionResult> Domain(string search)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var d = (search ?? "").Trim();
        var list = new List<PlaylistItem>();

        if (!string.IsNullOrEmpty(d))
        {
            // Chỉ chấp nhận domain/host hợp lệ, chặn injection tham số vào script.
            if (!System.Text.RegularExpressions.Regex.IsMatch(d,
                @"^(?:https?://)?(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}(?:/)?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                list.Add(new PlaylistItem
                {
                    name = "❌ Domain không hợp lệ: " + d,
                    video = $"{host}/xnhau/domain",
                    quality = "Nhập lại",
                    json = true
                });
            }
            else if (domainBusy)
            {
                list.Add(new PlaylistItem
                {
                    name = "⏳ Script đổi domain đang chạy, chờ rồi mở lại",
                    video = $"{host}/xnhau/domain",
                    quality = "ĐANG CHẠY",
                    json = true
                });
            }
            else
            {
                StartDomain(d);
                list.Add(new PlaylistItem
                {
                    name = $"⏳ Đã kích hoạt đổi domain → {d} (chạy ~30–60 giây, mở lại để xem kết quả)",
                    video = $"{host}/xnhau/domain",
                    quality = "ĐANG CHẠY",
                    json = true
                });
            }
        }
        else
        {
            list.Add(new PlaylistItem
            {
                name = "🔎 Nhập domain mới (vd xnhauvn.net) vào ô tìm kiếm để chạy script đổi domain",
                video = $"{host}/xnhau/domain",
                quality = "HƯỚNG DẪN",
                json = true
            });
            list.Add(new PlaylistItem
            {
                name = "🌐 Domain hiện tại: " + DomainCurrent(),
                video = $"{host}/xnhau/domain",
                quality = "Hiện tại",
                json = true
            });
        }

        if (!string.IsNullOrEmpty(domainMsg))
        {
            list.Add(new PlaylistItem
            {
                name = "Lần chạy trước (" + domainAtUtc.ToLocalTime().ToString("dd/MM HH:mm") + "): " + domainMsg,
                video = $"{host}/xnhau/domain",
                json = true
            });
        }

        return PlaylistResult(list, false, await MenuAsync(null, null, null, null, null, domainPage: true), total_pages: 1);
    }

    /// <summary>Chạy xnhau-domain.sh ở nền (trang trả ngay, không treo UI).</summary>
    void StartDomain(string domain)
    {
        domainBusy = true;
        _ = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("/data/data/com.termux/files/usr/bin/bash",
                    $"{System.Text.RegularExpressions.Regex.Escape(DomainScript)} {domain}")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                psi.EnvironmentVariables["HOME"] = System.Environment.GetEnvironmentVariable("HOME")
                    ?? "/data/data/com.termux/files/home";
                using var p = System.Diagnostics.Process.Start(psi);
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                string tail = (stdout + "\n" + stderr).Trim().Split('\n').TakeLast(3)
                    .Aggregate("", (a, b) => a + (a.Length > 0 ? " | " : "") + b.Trim());
                domainMsg = (p.ExitCode == 0 ? "OK — " : "Lỗi " + p.ExitCode + " — ")
                    + (tail.Length > 180 ? tail.Substring(0, 180) : tail);
            }
            catch (System.Exception ex)
            {
                domainMsg = "Lỗi — " + ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                domainAtUtc = System.DateTime.UtcNow;
                domainBusy = false;
            }
        });
    }

    #endregion

    #region Login (Playwright/Chrome) — video members-only
    static readonly SemaphoreSlim loginLock = new SemaphoreSlim(1, 1);

    /// Cookie lấy được từ phiên login do module tự mở (ưu tiên hơn init.cookie)
    static string cookieCache;

    /// <summary>
    /// File cookie do script login ghi ra (mặc định: ~/lampac-run/xnhau.cookie).
    /// Module đọc lại khi mtime đổi ⇒ refresh cookie KHÔNG cần restart app.
    /// </summary>
    static readonly string CookieFile = System.IO.Path.Combine(System.AppContext.BaseDirectory, "xnhau.cookie");
    static System.DateTime cookieFileStamp;
    static string cookieFileValue;

    /// <summary>Chống gọi login liên tục khi cookie chết (tối đa 1 lần / 5 phút)</summary>
    static System.DateTime lastLoginAttemptUtc;

    /// <summary>Script login headful (Chrome trên Xvnc) — xem termux-native/xnhau-login.sh</summary>
    static readonly string LoginScript = System.Environment.GetEnvironmentVariable("XNHAU_LOGIN_SCRIPT")
        ?? System.IO.Path.Combine(
            System.Environment.GetEnvironmentVariable("HOME") ?? "/data/data/com.termux/files/home",
            "lampac-native", "xnhau-login.sh");

    bool CanLogin => !string.IsNullOrWhiteSpace(init.login) && !string.IsNullOrWhiteSpace(init.passwd);

    /// <summary>
    /// Cookie đang dùng, thứ tự ưu tiên: file xnhau.cookie (mới nhất) → cookieCache → init.cookie.
    /// </summary>
    string Cookie
    {
        get
        {
            try
            {
                var fi = new System.IO.FileInfo(CookieFile);
                if (fi.Exists && fi.LastWriteTimeUtc != cookieFileStamp)
                {
                    string text = System.IO.File.ReadAllText(CookieFile).Trim();
                    if (!string.IsNullOrEmpty(text))
                    {
                        cookieFileValue = text;
                        cookieCache = text;
                        init.cookie = text;
                        cookieFileStamp = fi.LastWriteTimeUtc;
                    }
                }
            }
            catch { }

            return !string.IsNullOrEmpty(cookieFileValue) ? cookieFileValue
                 : !string.IsNullOrEmpty(cookieCache) ? cookieCache
                 : init.cookie;
        }
    }

    /// Token Turnstile (compat=recaptcha → 2 input ẩn). Rỗng = chưa giải xong.
    static async Task<string> GetTurnstileTokenAsync(IPage page)
    {
        try
        {
            return await page.EvaluateAsync<string>(
                "() => { var a = document.querySelector('[name=\"cf-turnstile-response\"]'); " +
                "if (a && a.value) return a.value; " +
                "var b = document.querySelector('[name=\"g-recaptcha-response\"]'); " +
                "if (b && b.value) return b.value; return ''; }");
        }
        catch { return null; }
    }

    /// <summary>
    /// Làm mới cookie đăng nhập, ưu tiên script headful `~/lampac-native/xnhau-login.sh`
    /// (Chrome headful trên X server ảo Xvnc) vì Turnstile chỉ giải được ở chế độ đó.
    /// Fallback: Playwright trong app (chỉ thành công nếu có display / site tắt captcha).
    /// </summary>
    async Task<(bool ok, string msg)> LoginAsync(bool force)
    {
        if (!force && !string.IsNullOrEmpty(Cookie))
            return (true, "đã có cookie từ phiên login trước");

        if (!CanLogin)
            return (false, "init.conf thiếu login/passwd cho XNhau");

        if (!await loginLock.WaitAsync(System.TimeSpan.FromSeconds(90)))
            return (false, "đang có phiên login khác chạy");

        try
        {
            lastLoginAttemptUtc = System.DateTime.UtcNow;

            if (System.IO.File.Exists(LoginScript))
                return await LoginViaScriptAsync();

            if (Chromium.Status == PlaywrightStatus.disabled)
                return (false, $"Chromium disabled và không thấy script login ({LoginScript})");

            return await LoginViaPlaywrightAsync();
        }
        finally
        {
            loginLock.Release();
        }
    }

    /// <summary>
    /// Chạy script login headful (Chrome + Xvnc) rồi đọc lại file cookie.
    /// Script tự bật Xvnc :1, tự đăng nhập, tự ghi ~/lampac-run/xnhau.cookie.
    /// </summary>
    async Task<(bool ok, string msg)> LoginViaScriptAsync()
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "bash",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            psi.ArgumentList.Add(LoginScript);

            // App chạy bằng dotnet-host glibc: LD_LIBRARY_PATH/LD_PRELOAD của cha làm
            // bash Termux không link được (libdl.so) ⇒ phải xoá, trả PATH về Termux.
            string prefix = System.Environment.GetEnvironmentVariable("PREFIX")
                ?? "/data/data/com.termux/files/usr";
            psi.Environment.Remove("LD_LIBRARY_PATH");
            psi.Environment.Remove("LD_PRELOAD");
            psi.Environment["PREFIX"] = prefix;
            psi.Environment["PATH"] = $"{prefix}/bin:/system/bin:/system/xbin";

            // truyền qua env, không qua argv (tránh lộ mật khẩu trong `ps`)
            psi.Environment["XNHAU_USER"] = init.login ?? "";
            psi.Environment["XNHAU_PASS"] = init.passwd ?? "";
            psi.Environment["XNHAU_COOKIE"] = CookieFile;

            using var p = System.Diagnostics.Process.Start(psi);
            if (p == null)
                return (false, "không chạy được script login");

            var stdoutTask = p.StandardOutput.ReadToEndAsync();
            var stderrTask = p.StandardError.ReadToEndAsync();

            using var cts = new System.Threading.CancellationTokenSource(System.TimeSpan.FromMinutes(4));
            try
            {
                await p.WaitForExitAsync(cts.Token);
            }
            catch (System.OperationCanceledException)
            {
                try { p.Kill(true); } catch { }
                return (false, "script login quá 4 phút");
            }

            string stdout = (await stdoutTask).Trim();
            string stderr = (await stderrTask).Trim();
            System.Console.WriteLine($"XNhau login script rc={p.ExitCode} out={Trunc(stdout)} err={Trunc(stderr.Replace('\n', ' '))}");

            cookieFileStamp = default;              // buộc đọc lại file
            string cookie = Cookie;

            bool scriptOk = stdout.Contains("\"ok\":true");
            if (!scriptOk)
                return (false, $"script login lỗi (rc={p.ExitCode}): {Trunc(stdout.Length > 0 ? stdout : stderr)}");

            if (string.IsNullOrEmpty(cookie))
                return (false, "script login không ghi cookie");

            string html = await FetchAsync(SiteBase + "/");
            if (html == null || !(html.Contains("data-member=\"2\"") || html.Contains("Đăng xuất")))
                return (false, "script chạy xong nhưng site báo chưa phải thành viên");

            return (true, "ok (headful script)");
        }
        catch (System.Exception ex)
        {
            return (false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    static string Trunc(string s)
        => string.IsNullOrEmpty(s) ? "" : (s.Length > 200 ? s[..200] : s);

    /// <summary>
    /// Tự đăng nhập xnhau.pink bằng Chrome thật (Playwright) để lấy PHPSESSID.
    ///
    /// ĐO TRÊN MÁY NÀY (2026-10-28): Cloudflare Turnstile KHÔNG giải được khi
    /// Chrome chạy headless — widget vẽ ra checkbox nhưng không bao giờ trả token
    /// (đã thử click chuột theo toạ độ, Enter/Space, turnstile.execute(), spoof
    /// navigator.webdriver/plugins/languages, WebGL swiftshader → token vẫn rỗng).
    /// Headful (Xvnc) + UA thật + --disable-blink-features=AutomationControlled
    /// thì widget TỰ GIẢI, token ~730 ký tự ⇒ đường chuẩn là LoginViaScriptAsync().
    ///
    /// Chỉ trang detail cần cookie; file mp4 đã có v-acctoken ký sẵn trong URL.
    /// </summary>
    async Task<(bool ok, string msg)> LoginViaPlaywrightAsync()
    {
        if (Chromium.Status == PlaywrightStatus.disabled)
            return (false, "Chromium disabled (init.conf: chromium.enable / executablePath)");

        try
        {
            using var browser = new PlaywrightBrowser();
            var page = await browser.NewPageAsync("XNhau", new Dictionary<string, string>
            {
                ["Referer"] = SiteBase + "/"
            }, keepopen: true, imitationHuman: true);

            if (page == null)
                return (false, "Playwright trả page = null (Chromium chưa launch)");

            await page.GotoAsync(SiteBase + "/", new PageGotoOptions
            {
                Timeout = 45_000,
                WaitUntil = WaitUntilState.DOMContentLoaded
            });

            // mở popup đăng nhập như người dùng thật
            try
            {
                var open = page.Locator("a[data-fancybox][data-href*='login'], a[data-fancybox][href*='login'], a[data-href*='/login']");
                if (await open.CountAsync() > 0)
                {
                    await open.First.ClickAsync(new LocatorClickOptions { Timeout = 10_000 });
                    await page.WaitForTimeoutAsync(2500);
                }
            }
            catch { }

            try
            {
                await page.WaitForSelectorAsync("#login_username",
                    new PageWaitForSelectorOptions { Timeout = 15_000, State = WaitForSelectorState.Visible });
            }
            catch
            {
                return (false, "không mở được form đăng nhập");
            }

            await page.FillAsync("#login_username", init.login);
            await page.FillAsync("#login_pass", init.passwd);

            // Cloudflare Turnstile: bấm checkbox rồi chờ token tối đa ~20 s
            string token = null;
            for (int i = 0; i < 10; i++)
            {
                token = await GetTurnstileTokenAsync(page);
                if (!string.IsNullOrEmpty(token))
                    break;

                if (i == 0)
                {
                    try
                    {
                        var box = await page.Locator("div[data-recaptcha-key]").First.BoundingBoxAsync();
                        if (box != null)
                        {
                            await page.Mouse.MoveAsync(box.X + 24, box.Y + box.Height / 2);
                            await page.WaitForTimeoutAsync(300);
                            await page.Mouse.ClickAsync(box.X + 24, box.Y + box.Height / 2);
                        }
                    }
                    catch { }
                }

                await page.WaitForTimeoutAsync(2000);
            }

            System.Console.WriteLine($"XNhau login: turnstile token len={(token == null ? -1 : token.Length)}");

            await page.ClickAsync("form[data-form='ajax'] input[type='submit'], input.submit");

            string html = null;
            for (int i = 0; i < 6; i++)
            {
                await page.WaitForTimeoutAsync(2500);
                try { html = await page.ContentAsync(); } catch { html = null; }
                if (html != null && html.Contains("Đăng xuất"))
                    break;
            }

            if (html == null || !html.Contains("Đăng xuất"))
            {
                return (false, string.IsNullOrEmpty(token)
                    ? "Turnstile không trả token (Cloudflare chặn headless Chrome) — cần dán cookie thủ công vào init.conf"
                    : "đã có token nhưng vẫn chưa đăng nhập (sai mật khẩu?)");
            }

            var cookies = await page.Context.CookiesAsync();
            var sess = cookies.FirstOrDefault(c => c.Name == "PHPSESSID" && !string.IsNullOrWhiteSpace(c.Value));
            if (sess == null)
                return (false, "không thấy cookie PHPSESSID sau khi đăng nhập");

            // kt_member=1 (HttpOnly) mới là cookie quyết định "thành viên xem được video"
            var km = cookies.FirstOrDefault(c => c.Name == "kt_member" && !string.IsNullOrWhiteSpace(c.Value));
            cookieCache = $"PHPSESSID={sess.Value}; kt_member={(km == null ? "1" : km.Value)}; kt_tcookie=1";
            init.cookie = cookieCache;
            return (true, "ok");
        }
        catch (System.Exception ex)
        {
            return (false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }
    #endregion

    async Task<string> FetchAsync(string url)
    {
        await EnsureHostAsync();

        if (init.httpversion == 1)
            httpHydra.RegisterHttp(httpClient);

        string html = null;
        await httpHydra.GetSpan(Relay(url), span =>
        {
            html = span.ToString();
        }, addheaders: HeadersModel.Init(
            ("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36"),
            ("Referer", SiteBase + "/"),
            ("Cookie", Cookie)));

        return html;
    }

    async Task<(Dictionary<string, string> links, bool userch)> ResolveLinksAsync(string uri)
    {
        SemaphorManager semaphore = null;
        string semaphoreKey = $"xnhau:view:{uri}";

        if (rch?.enable != true)
        {
            semaphore ??= new SemaphorManager(semaphoreKey, System.TimeSpan.FromSeconds(30));
            bool _acquired = await semaphore.WaitAsync();
            if (!_acquired)
                return (null, false);
        }

        try
        {
            string memKey = ipkey(semaphoreKey);
            if (!hybridCache.TryGetValue(memKey, out (Dictionary<string, string> links, bool userch) cache))
            {
                if (init.httpversion == 1)
                    httpHydra.RegisterHttp(httpClient);

                string url = XNhauTo.StreamLinksUri(uri);

                // Bookmark/history chi luu id so: mo trang video truc tiep theo id
                // Nếu bookmark lưu số thuần (vd: "540932") hoặc URL đầy đủ chứa ?uri=
                if (!string.IsNullOrEmpty(url)) {
                    if (System.Text.RegularExpressions.Regex.IsMatch(url, @"^[0-9]+$"))
                        url = $"{SiteBase}/video/{url}/";
                    else if (url.Contains("?uri=")) {
                        // Bookmark lưu URL như: https://xnhau.nz/video/540932/?uri=https://xnhau.nz/video/540932/
                        // Giữ nguyên URL (đã có host và video path)
                        url = url.Split("?uri=")[0]; // Lấy phần trước ?uri= để đảm bảo URL sạch
                        if (url.EndsWith("/")) url = url.TrimEnd('/');
                    } else if (url.StartsWith("/")) {
                        url = $"{SiteBase}{url}";
                    }
                }

                if (url == null)
                    return (null, false);

                // XNHAU_RELAY: TLS từ IP máy hay bị reset (SSL EOF) → lấy trang qua Worker
                string fetchUrl = Relay(url);

                await httpHydra.GetSpan(fetchUrl, span =>
                {
                    cache.links = XNhauTo.StreamLinks(span);
                }, addheaders: HeadersModel.Init(
                    ("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36"),
                    ("Referer", SiteBase + "/"),
                    ("Cookie", Cookie)));

                // Video "chỉ thành viên mới xem": cookie chết/hết hạn → tự login lại bằng Chrome rồi thử lại
                if ((cache.links == null || cache.links.Count == 0) && CanLogin
                    && (System.DateTime.UtcNow - lastLoginAttemptUtc).TotalMinutes > 5)
                {
                    var (ok, _) = await LoginAsync(force: false);

                    if (ok)
                    {
                        await httpHydra.GetSpan(fetchUrl, span =>
                        {
                            cache.links = XNhauTo.StreamLinks(span);
                        }, addheaders: HeadersModel.Init(
                            ("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36"),
                            ("Referer", SiteBase + "/"),
                            ("Cookie", Cookie)));
                    }
                }

                if (cache.links == null || cache.links.Count == 0)
                    return (null, false);

                proxyManager?.Success();

                cache.userch = rch?.enable == true;
                hybridCache.Set(memKey, cache, cacheTime(20));
            }

            return (cache.links, cache.userch);
        }
        finally
        {
            semaphore?.Release();
        }
    }

    /// <summary>Kiểm tra cookie đăng nhập còn sống không. Mở /xnhau/check.</summary>
    [HttpGet, Staticache(manually: true)]
    [Route("xnhau/check")]
    async public Task<ActionResult> Check()
    {
        string html = await FetchAsync(SiteBase + "/");
        bool member = html != null && (html.Contains("data-member=\"2\"") || html.Contains("Đăng xuất"));

        System.DateTime cookieFileAt;
        try { cookieFileAt = System.IO.File.Exists(CookieFile) ? System.IO.File.GetLastWriteTimeUtc(CookieFile) : default; }
        catch { cookieFileAt = default; }

        return Json(new
        {
            cookie = string.IsNullOrEmpty(Cookie) ? "missing" : (member ? "alive" : "dead"),
            member,
            login = CanLogin ? "da-cau-hinh" : "chua-cau-hinh",
            script = System.IO.File.Exists(LoginScript) ? "co" : "khong",
            cookieFile = cookieFileAt == default ? null : cookieFileAt.ToString("yyyy-MM-dd HH:mm:ss") + " UTC",
            chromium = Chromium.Status.ToString()
        });
    }

    // ===== Popup tai khoan (menu SISI): trang thai + chay script login =====
    static volatile bool loginBusy;
    static string lastLoginMsg;
    static System.DateTime lastLoginAtUtc = System.DateTime.MinValue;

    /// <summary>Trang thai tai khoan (probe + ket qua login gan nhat).</summary>
    sealed class AccountState
    {
        public bool member;
        public System.DateTime cookieAt;
    }

    /// <summary>
    /// Probe trang chu (cookie con song khong), cache RAM 20s.
    /// `busy` KHONG cache — doc truc tiep `loginBusy` de menu doi ngay.
    /// </summary>
    async Task<AccountState> AccountStateAsync()
    {
        const string key = "xnhau:acct";
        if (hybridCache.TryGetValue(key, out AccountState cached) && cached != null)
            return cached;

        var st = new AccountState();

        try
        {
            string html = await FetchAsync(SiteBase + "/");
            st.member = html != null && (html.Contains("data-member=\"2\"") || html.Contains("Đăng xuất"));
        }
        catch { }

        try { st.cookieAt = System.IO.File.Exists(CookieFile) ? System.IO.File.GetLastWriteTimeUtc(CookieFile) : default; }
        catch { }

        hybridCache.Set(key, st, System.TimeSpan.FromSeconds(20), true);
        return st;
    }

    /// <summary>Nhom "Tai khoan" cua menu: tieu de con = trang thai that.</summary>
    async Task<MenuItem> AccountMenuAsync()
    {
        var st = await AccountStateAsync();

        var sub = new List<MenuItem>(3);

        if (loginBusy)
            sub.Add(new MenuItem("⏳ Đang chạy script…", $"{host}/xnhau/account"));
        else
            sub.Add(new MenuItem(st.member ? "✅ Đã đăng nhập" : "❌ Chưa đăng nhập", $"{host}/xnhau/account"));

        sub.Add(new MenuItem("▶ Đăng nhập bằng script", $"{host}/xnhau/account?act=login"));

        if (!string.IsNullOrEmpty(lastLoginMsg))
        {
            string last = (lastLoginMsg.StartsWith("OK") ? "OK" : "Lỗi")
                + " " + lastLoginAtUtc.ToLocalTime().ToString("dd/MM HH:mm");
            sub.Add(new MenuItem("Lần cuối: " + last, $"{host}/xnhau/account"));
        }

        return new MenuItem()
        {
            title = "Tài khoản",
            playlist_url = "submenu",
            submenu = sub
        };
    }

    /// <summary>
    /// Trang "Tai khoan": cookie con song khong + nut chay script login headful.
    /// `?act=login` = chay script (nen, ~25-60s) roi tu bao ket qua.
    /// </summary>
    [HttpGet]
    [Route("xnhau/account")]
    async public Task<ActionResult> Account(string act)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        if (act == "login")
            StartLogin();

        var st = await AccountStateAsync();

        var list = new List<PlaylistItem>();

        if (loginBusy)
        {
            list.Add(new PlaylistItem
            {
                name = "⏳ Đang chạy script đăng nhập (chờ ~30 giây rồi mở lại)",
                video = $"{host}/xnhau/account",
                quality = "ĐANG CHẠY",
                json = true
            });
        }
        else
        {
            list.Add(new PlaylistItem
            {
                name = st.member ? "✅ Đã đăng nhập (thành viên)" : "❌ Chưa đăng nhập / cookie đã chết",
                video = $"{host}/xnhau/account",
                time = st.cookieAt == default ? null : st.cookieAt.ToLocalTime().ToString("dd/MM HH:mm"),
                quality = "Cookie",
                json = true
            });

            list.Add(new PlaylistItem
            {
                name = "▶ Chạy script đăng nhập (Chrome + Turnstile)",
                video = $"{host}/xnhau/account?act=login",
                quality = "Script",
                json = true
            });
        }

        if (!string.IsNullOrEmpty(lastLoginMsg))
        {
            list.Add(new PlaylistItem
            {
                name = "Lần chạy trước (" + lastLoginAtUtc.ToLocalTime().ToString("dd/MM HH:mm") + "): " + lastLoginMsg,
                video = $"{host}/xnhau/account",
                json = true
            });
        }

        return PlaylistResult(list, false, await MenuAsync(null, null, null, null, null), total_pages: 1);
    }

    /// <summary>Chay script login o background (trang tra ve ngay, khong treo UI).</summary>
    void StartLogin()
    {
        if (loginBusy)
            return;

        loginBusy = true;

        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                var (ok, msg) = await LoginAsync(force: true);
                lastLoginMsg = (ok ? "OK — " : "Lỗi — ") + msg;
            }
            catch (System.Exception ex)
            {
                lastLoginMsg = "Lỗi — " + ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                lastLoginAtUtc = System.DateTime.UtcNow;
                loginBusy = false;
            }
        });
    }

    /// <summary>
    /// Refresh cookie: chạy script headful (Chrome + Xvnc) rồi xác minh với site.
    /// Mở /xnhau/login để gọi thủ công; module cũng tự gọi khi gặp video members-only.
    /// </summary>
    [HttpGet, Staticache(manually: true)]
    [Route("xnhau/login")]
    async public Task<ActionResult> Login()
    {
        var (ok, msg) = await LoginAsync(force: true);
        return Json(new { ok, msg, cookie = ok ? "PHPSESSID=***" : null });
    }

    [HttpGet, Staticache(manually: true)]
    [Route("xnhau/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

    reset:
        var (links, userch) = await ResolveLinksAsync(uri);

        if (links == null || links.Count == 0)
        {
            if (IsRhubFallback())
                goto reset;

            return OnError("stream_links", refresh_proxy: true);
        }

        if (userch)
            return OnResult(links);

        var qualitys = links.ToDictionary(k => k.Key, v =>
            $"{host}/xnhau/strem?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(v.Key)}");

        return Json(new { qualitys, recomends = await RecomendsAsync(uri) });
    }

    // "Tiep theo" trong player: cung khoi related cua popup (?rel=).
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = DetailUrl(uri);
        if (string.IsNullOrEmpty(pageUrl) || !IsSiteUrl(pageUrl))
            return new List<PlaylistItem>();

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"xnhau:rel:{pageUrl}"), 180, async e =>
            {
                string html = await FetchAsync(pageUrl);
                var playlists = XNhauTo.Playlist("xnhau/vidosik", html);
                return e.Success((playlists ?? new List<PlaylistItem>(), 1));
            });

        return cache.IsSuccess
            ? (cache.Value.playlists ?? new List<PlaylistItem>())
            : new List<PlaylistItem>();
    }


    // ===== "nhan giu" / menu ngu canh cua SISI =====
    // Tra { items, groups } giong 123av: nhom "Nguoi dang" (web thanh vien tu
    // dang bai) + "The loai" + "Lien quan". Moi item bam vao la ra list tuong ung.
    [HttpGet]
    [Route("xnhau/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return Json(new { items = new object[0], groups = new object[0] });

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var info = await LoadInfoAsync(uri);
        if (info == null)
            return Json(new { items = new object[0], groups = new object[0] });

        var groups = new List<object>();

        // 1) Nguoi dang — lay ten tren trang video, bam vao la list video cua ho.
        if (!string.IsNullOrEmpty(info.uploader) && !string.IsNullOrEmpty(info.uploaderPath))
        {
            string memberUrl = XNhauTo.MemberUrl(host, info.uploaderPath);
            if (!string.IsNullOrEmpty(memberUrl))
            {
                groups.Add(new
                {
                    title = "Người đăng",
                    items = new[] { new { title = info.uploader, url = memberUrl } }
                });
            }
        }

        // 2) The loai cua video
        var cats = info.categories
            .Select(x => new { title = x.name, url = XNhauTo.CategoryUrl(host, x.slug) })
            .ToList();

        if (cats.Count > 0)
            groups.Add(new { title = "Thể loại", items = cats });

        // 3) Het tag cua video (quy uoc: lay du the loai + tag)
        var tags = (info.tags ?? new())
            .Select(x => new { title = x.name, url = XNhauTo.TagUrl(host, x.slug) })
            .ToList();

        if (tags.Count > 0)
            groups.Add(new { title = "Tag", items = tags });

        // 4) Lien quan
        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Video liên quan",
                    plain = true,
                    url = $"{host}/xnhau?rel={HttpUtility.UrlEncode(uri)}"
                }
            }
        });

        // `items` de RONG: client chi ve menu tu `groups` (giong JAVSnap/JavHDToday).
        // Truoc day nhet the-loai vao `items` (kieu Av123) => menu bi lap/theo y client.
        return Json(new { items = new object[0], groups });
    }

    /// <summary>Trang detail day du cua video (uri co the la id, path hoac URL).</summary>
    string DetailUrl(string uri)
    {
        string url = XNhauTo.StreamLinksUri(uri);
        if (string.IsNullOrEmpty(url))
            return null;

        if (System.Text.RegularExpressions.Regex.IsMatch(url, @"^[0-9]+$"))
            return $"{SiteBase}/video/{url}/";

        if (url.Contains("?uri="))
            url = url.Split("?uri=")[0];

        if (url.StartsWith("http", System.StringComparison.OrdinalIgnoreCase))
            return url;

        return $"{SiteBase}/{url.TrimStart('/')}";
    }

    async Task<XNhauTo.InfoBox> LoadInfoAsync(string uri)
    {
        string url = DetailUrl(uri);
        if (string.IsNullOrEmpty(url) || !IsSiteUrl(url))
            return null;

        string memKey = ipkey($"xnhau:info2:{url}");
        if (hybridCache.TryGetValue(memKey, out XNhauTo.InfoBox cached) && cached != null)
            return cached;

        string html = await FetchAsync(url);
        var info = XNhauTo.Info(html);
        if (info != null)
            hybridCache.Set(memKey, info, cacheTime(360));

        return info;
    }

    // "Video lien quan" cua trang detail (block list_videos_related_videos).
    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return EmptyPage();

        string pageUrl = DetailUrl(rel);
        if (string.IsNullOrEmpty(pageUrl) || !IsSiteUrl(pageUrl))
            return EmptyPage();

        var cache = await InvokeCacheResult<(List<PlaylistItem> playlists, int total_pages)>(
            ipkey($"xnhau:rel:{pageUrl}"), 180, async e =>
            {
                string html = await FetchAsync(pageUrl);
                var playlists = XNhauTo.Playlist("xnhau/vidosik", html);

                // Detail khong co block lien quan / fetch loi -> list rong,
                // KHONG OnError (PlaylistResult coi list rong la loi).
                if (playlists == null || playlists.Count == 0)
                    return e.Success((new List<PlaylistItem>(), 0));

                return e.Success((playlists, 1));
            });

        if (!cache.IsSuccess || cache.Value.playlists == null || cache.Value.playlists.Count == 0)
            return EmptyPage();

        return PlaylistResult(cache.Value.playlists, cache.ISingleCache,
            await MenuAsync(null, null, null, null, null), total_pages: 1);
    }

    /// <summary>URL co thuoc host cua site khong (chong SSRF qua `uri`/`rel`).</summary>
    bool IsSiteUrl(string url)
    {
        if (!System.Uri.TryCreate(url, System.UriKind.Absolute, out var u))
            return false;

        if (u.Scheme != "http" && u.Scheme != "https")
            return false;

        return string.Equals(u.Host,
            new System.Uri(SiteBase).Host, System.StringComparison.OrdinalIgnoreCase);
    }

    ActionResult EmptyPage() => Json(new { total_pages = 1, list = new List<PlaylistItem>() });

    /// <summary>Giu route cu cho client dang goi /xnhau/uploader.</summary>
    [HttpGet]
    [Route("xnhau/uploader")]
    async public Task<ActionResult> Uploader(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return Json(new { name = "", member = "" });

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var info = await LoadInfoAsync(uri);
        if (info == null || string.IsNullOrEmpty(info.uploader))
            return OnError("uploader");

        string member = string.IsNullOrEmpty(info.uploaderPath)
            ? ""
            : SiteBase.TrimEnd('/') + info.uploaderPath;

        return Json(new { name = info.uploader, member });
    }

    [HttpGet]
    [Route("xnhau/strem")]
    async public Task<ActionResult> Strem(string link, string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        if (rch?.enable == true && 484 > rch.InfoConnected()?.apkVersion)
        {
            rch.Disabled();
            if (!init.rhub_fallback)
                return OnError("apkVersion", false);
        }

        if (!string.IsNullOrEmpty(uri) && !string.IsNullOrEmpty(q))
        {
            var (links, _) = await ResolveLinksAsync(uri);
            if (links == null || !links.TryGetValue(q, out link) || string.IsNullOrEmpty(link))
                return OnError("stream_links", refresh_proxy: true);
        }

        if (string.IsNullOrEmpty(link))
            return OnError("link");

        SemaphorManager semaphore = null;
        string semaphoreKey = $"xnhau:strem:{link}";

        if (rch?.enable != true)
        {
            semaphore ??= new SemaphorManager(semaphoreKey, System.TimeSpan.FromSeconds(30));
            bool _acquired = await semaphore.WaitAsync();
            if (!_acquired)
                return OnError();
        }

        try
        {
            string memKey = ipkey(semaphoreKey);
            if (!hybridCache.TryGetValue(memKey, out string location))
            {
                var headers = httpHeaders(init, HeadersModel.Init(
                    ("sec-fetch-dest", "document"),
                    ("sec-fetch-mode", "navigate"),
                    ("sec-fetch-site", "none"),
                    ("referer", SiteBase + "/")
                ));

                if (rch?.enable == true)
                {
                    var res = await rch.Headers(init.cors(link, headers, requestInfo), null, headers);
                    location = res.currentUrl;
                }
                else
                {
                    location = await Http.GetLocation(init.cors(Relay(link), headers, requestInfo), timeoutSeconds: init.httptimeout, httpversion: init.httpversion, proxy: proxy, headers: headers);
                }

                if (string.IsNullOrEmpty(location) || link == location)
                {
                    proxyManager?.Success();
                    var direct = httpHeaders(init, HeadersModel.Init(
                        ("referer", SiteBase + "/")
                    ));
                    hybridCache.Set(memKey, link, cacheTime(40));
                    return Redirect(HostStreamProxy(Relay(link), direct));
                }

                proxyManager?.Success();
                hybridCache.Set(memKey, location, cacheTime(40));
            }

            return Redirect(HostStreamProxy(Relay(location)));
        }
        finally
        {
            semaphore?.Release();
        }
    }
}
