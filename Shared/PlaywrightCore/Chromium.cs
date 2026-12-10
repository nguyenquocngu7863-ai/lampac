using Microsoft.Playwright;
using Shared.Services;
using Shared.Models.Browser;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;

namespace Shared.PlaywrightCore;

public class Chromium : PlaywrightBase, IDisposable
{
    #region static
    static readonly Serilog.ILogger Log = Serilog.Log.ForContext<Chromium>();

    public static BrowserNewContextOptions baseContextOptions = new BrowserNewContextOptions
    {
        UserAgent = Http.UserAgent,
        ExtraHTTPHeaders = Http.NormalizeHeaders(new Dictionary<string, string>(Http.defaultUaHeaders)
        {
            ["accept-language"] = "ru-RU,ru;q=0.9,uk-UA;q=0.8,uk;q=0.7,en-US;q=0.6,en;q=0.5"
        })
    };

    static ConcurrentDictionary<KeepopenPage, byte> pages_keepopen = new();

    static IBrowserContext keepopen_context { get; set; }

    static DateTime create_keepopen_context { get; set; }

    public static long stats_keepopen { get; set; }

    public static long stats_newcontext { get; set; }

    // So page dang mo (keepopen=false). Ve 0 + het idle => dong han browser +
    // driver, tra lai ~700MB RAM thay vi om Chrome suot ngay.
    static int _activePages = 0;
    static long _lastActivityUtcTicks = 0;

    // Giay idle truoc khi dong browser (timer quet moi phut).
    const int IdleCloseSeconds = 25;

    public static (DateTime time, int status, string ex) stats_ping { get; set; }


    public static IPlaywright playwright { get; private set; } = null;

    static IBrowser browser = null;

    static bool shutdown = false;

    public static PlaywrightStatus Status { get; private set; } = PlaywrightStatus.disabled;

    /// <summary>
    /// Override chế độ headless cho lần launch kế tiếp (null = theo CoreInit.conf.chromium.Headless).
    /// Module cần CF/JS challenge có thể set false để chạy headed trên Xvnc :1, xong reset về null.
    /// </summary>
    public static bool? HeadlessOverride { get; set; }

    public static int ContextsCount => browser?.Contexts?.Count ?? 0;

    static readonly SemaphoreSlim _createLock = new SemaphoreSlim(1, 1);

    async public static Task CreateAsync()
    {
        // Nhieu module goi CreateAsync() truc tiep (khong qua TryRelaunchAsync).
        // Khong co lock => 2 thread cung thay browser==null roi cung launch,
        // 1 driver + 1 browser bi ghi de => driver mo coi moi lan dua.
        await _createLock.WaitAsync().ConfigureAwait(false);

        try
        {
            var init = CoreInit.conf.chromium;
            if (!init.enable || shutdown)
                return;

            bool? ovr = HeadlessOverride;
            bool wantHeadless = ovr ?? init.Headless;

            if (browser != null)
            {
                // không override -> giữ nguyên hành vi cũ (dùng browser đang có)
                if (ovr == null || (Status == PlaywrightStatus.headless) == wantHeadless)
                    return;

                // đổi chế độ -> đóng browser cũ rồi launch lại
                try
                {
                    await browser.CloseAsync().ConfigureAwait(false);
                    await browser.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "CatchId={CatchId}", "id_hf0rm0de");
                }

                browser = null;
                keepopen_context = null;
                pages_keepopen.Clear();
                Status = PlaywrightStatus.disabled;

                // Driver node (cli.js run-driver) chi chet khi IPlaywright duoc Dispose.
                // Truoc day khoi swap chi CloseAsync browser roi ghi de `playwright` o duoi
                // => moi lan doi headless<->headful ro ri 1 driver ~100MB (mo coi).
                try { playwright?.Dispose(); } catch (Exception ex) { Log.Error(ex, "CatchId={CatchId}", "id_pw_swap_01"); }
                playwright = null;
            }

            string executablePath = init.executablePath;

            if (string.IsNullOrEmpty(executablePath))
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    switch (RuntimeInformation.ProcessArchitecture)
                    {
                        case Architecture.X86:
                        case Architecture.X64:
                        case Architecture.Arm64:
                            {
                                if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
                                    executablePath = ".playwright\\chrome-win32\\chrome.exe";
                                else
                                    executablePath = ".playwright\\chrome-win\\chrome.exe";
                                break;
                            }
                        default:
                            Console.WriteLine("Chromium: Architecture unknown");
                            return;
                    }
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    switch (RuntimeInformation.ProcessArchitecture)
                    {
                        case Architecture.X64:
                        case Architecture.Arm64:
                            {
                                executablePath = ".playwright/chrome-mac/Chromium.app/Contents/MacOS/Chromium";
                                break;
                            }
                        default:
                            Console.WriteLine("Chromium: Architecture unknown");
                            return;
                    }
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    switch (RuntimeInformation.ProcessArchitecture)
                    {
                        case Architecture.X86:
                        case Architecture.X64:
                            {
                                executablePath = File.Exists(".playwright/chrome-linux/chrome")
                                    ? ".playwright/chrome-linux/chrome"
                                    : File.Exists("/usr/bin/google-chrome-stable")
                                        ? "/usr/bin/google-chrome-stable"
                                        : "/usr/bin/chromium";
                                break;
                            }
                        case Architecture.Arm64:
                            {
                                // Playwright does not bundle the regular Linux Chromium
                                // binary for every ARM64 release. Prefer an ARM64 browser
                                // supplied by the host OS instead of rejecting the platform.
                                executablePath = File.Exists(".playwright/chrome-linux-arm64/chrome")
                                    ? ".playwright/chrome-linux-arm64/chrome"
                                    : File.Exists("/usr/bin/google-chrome-stable")
                                        ? "/usr/bin/google-chrome-stable"
                                        : File.Exists("/usr/bin/chromium")
                                            ? "/usr/bin/chromium"
                                            : "/usr/bin/chromium-browser";
                                break;
                            }
                        default:
                            Console.WriteLine("Chromium: Architecture unknown");
                            return;
                    }
                }
                else
                {
                    Console.WriteLine("Chromium: IsOSPlatform unknown");
                    return;
                }
            }

            if (string.IsNullOrEmpty(executablePath) || !File.Exists(executablePath))
            {
                Console.WriteLine("Chromium: chromium is not installed, please specify full path in executablePath");
                return;
            }

            Console.WriteLine("Chromium: Initialization");

            if (!string.IsNullOrEmpty(init.NODE_OPTIONS))
                Environment.SetEnvironmentVariable("NODE_OPTIONS", init.NODE_OPTIONS);

            playwright = await Playwright.CreateAsync();

            Console.WriteLine("Chromium: CreateAsync");

            browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = wantHeadless,
                ExecutablePath = executablePath,
                Args = init.Args,
                //Devtools = init.Devtools
            });

            Console.WriteLine("Chromium: LaunchAsync");

            Status = wantHeadless ? PlaywrightStatus.headless : PlaywrightStatus.NoHeadless;
            Interlocked.Exchange(ref _lastActivityUtcTicks, DateTime.UtcNow.Ticks);
            Console.WriteLine($"Chromium: v{browser.Version} / {Status.ToString()} / {browser.IsConnected}");

            if (CoreInit.conf.chromium.context.keepopen)
            {
                create_keepopen_context = DateTime.Now;
                var kpc = await browser.NewContextAsync(baseContextOptions);
                await kpc.NewPageAsync();
                keepopen_context = kpc;
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "CatchId={CatchId}", "id_63f456ad");
            Status = PlaywrightStatus.disabled;
            Console.WriteLine($"Chromium: {ex.Message}");

            // Launch loi sau khi driver da chay => phai Dispose. Neu khong,
            // driver node song tiep va lan CreateAsync sau lai tao driver moi.
            if (browser != null)
            {
                try { await browser.DisposeAsync().ConfigureAwait(false); } catch { }
            }
            browser = null;

            try { playwright?.Dispose(); } catch { }
            playwright = null;
        }
        finally
        {
            _createLock.Release();
        }
    }
    #endregion

    #region CronStart
    public static void CronStart()
    {
        _closeLifetimeTimer = new Timer(CronCloseLifetimeContext, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        _browserDisconnectedTimer = new Timer(CronBrowserDisconnected, null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
    }

    static Timer _closeLifetimeTimer, _browserDisconnectedTimer;

    static int _cronCloseLifetimeWork = 0, _cronBrowserDisconnectedWork = 0;
    #endregion

    #region CronCloseLifetimeContext
    async static void CronCloseLifetimeContext(object state)
    {
        if (!CoreInit.conf.chromium.enable || Status == PlaywrightStatus.disabled)
            return;

        if (Interlocked.Exchange(ref _cronCloseLifetimeWork, 1) == 1)
            return;

        try
        {
            var init = CoreInit.conf.chromium;
            if (!init.context.keepopen || 0 >= init.context.keepalive)
            {
                // keepopen=false: khong om browser. Het viec (khong con page nao
                // mo) qua IdleCloseSeconds thi Dispose ca browser + driver.
                if (Volatile.Read(ref _activePages) == 0 && IsBrowserAlive())
                {
                    long lastTicks = Interlocked.Read(ref _lastActivityUtcTicks);
                    if (lastTicks > 0 &&
                        (DateTime.UtcNow - new DateTime(lastTicks, DateTimeKind.Utc)).TotalSeconds >= IdleCloseSeconds)
                    {
                        Console.WriteLine("Chromium: idle close browser");
                        TryDisposeStale();
                    }
                }

                return;
            }

            if (DateTime.Now.AddMinutes(-init.context.keepalive) > create_keepopen_context)
            {
                create_keepopen_context = DateTime.Now;
                var kpc = await browser.NewContextAsync(baseContextOptions);
                await kpc.NewPageAsync();

                var old = keepopen_context;
                keepopen_context = kpc;
                _ = Task.Delay(TimeSpan.FromSeconds(20))
                    .ContinueWith(t => old?.CloseAsync())
                    .ConfigureAwait(false);
            }

            if (pages_keepopen.Count > 0 && pages_keepopen.Count > init.context.min)
            {
                foreach (var k in pages_keepopen.Keys)
                {
                    if (init.context.min >= pages_keepopen.Count)
                        break;

                    if (DateTime.Now.AddMinutes(-init.context.keepalive) > k.create)
                    {
                        try
                        {
                            if (pages_keepopen.TryRemove(k, out _))
                            {
                                _ = Task.Delay(TimeSpan.FromSeconds(20))
                                    .ContinueWith(t => k.context.CloseAsync())
                                    .ConfigureAwait(false);
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Error(ex, "CatchId={CatchId}", "id_r70jpgk4");
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_e93m79g5");
        }
        finally
        {
            Volatile.Write(ref _cronCloseLifetimeWork, 0);
        }
    }
    #endregion

    #region CronBrowserDisconnected
    async static void CronBrowserDisconnected(object state)
    {
        if (!CoreInit.conf.chromium.enable)
            return;

        if (Interlocked.Exchange(ref _cronBrowserDisconnectedWork, 1) == 1)
            return;

        try
        {
            stats_ping = (DateTime.Now, 1, null);
            if (shutdown)
                return;

            stats_ping = (DateTime.Now, 2, null);

            if (CoreInit.conf.chromium.Headless && Status != PlaywrightStatus.disabled)
            {
                try
                {
                    stats_ping = (DateTime.Now, 4, null);
                    if (browser == null && keepopen_context == null)
                        return;

                    bool isOk = false;

                    try
                    {
                        stats_ping = (DateTime.Now, 5, null);
                        IPage p = keepopen_context != null ? await keepopen_context.NewPageAsync() : await browser.NewPageAsync();
                        if (p != null)
                        {
                            try
                            {
                                var options = new PageGotoOptions
                                {
                                    Timeout = 5000, // 5 секунд
                                    WaitUntil = WaitUntilState.DOMContentLoaded
                                };

                                var r = await p.GotoAsync($"http://{CoreInit.conf.listen.localhost}:{CoreInit.conf.listen.port}/api/chromium/ping", options);
                                if (r != null)
                                {
                                    stats_ping = (DateTime.Now, r.Status, null);
                                    if (r.Status == 200)
                                        isOk = true;
                                }
                            }
                            finally
                            {
                                await p.CloseAsync();
                            }
                        }
                    }
                    catch
                    {
                        stats_ping = (DateTime.Now, 500, null);
                    }

                    if (!isOk)
                    {
                        Console.WriteLine("\nChromium: Browser_Disconnected");

                        Status = PlaywrightStatus.disabled;

                        keepopen_context = null;

                        if (pages_keepopen != null)
                            pages_keepopen.Clear();

                        try
                        {
                            if (browser != null)
                            {
                                await browser.CloseAsync();
                                await browser.DisposeAsync();
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Error(ex, "CatchId={CatchId}", "id_phji1t90");
                        }

                        try
                        {
                            playwright.Dispose();
                        }
                        catch (Exception ex)
                        {
                            Log.Error(ex, "CatchId={CatchId}", "id_7ea64mz2");
                        }

                        browser = null;
                        playwright = null;

                        await CreateAsync();
                    }
                }
                catch (Exception ex)
                {
                    Serilog.Log.Error(ex, "CatchId={CatchId}", "id_009010ae");
                    stats_ping = (DateTime.Now, -1, ex.Message);
                    Console.WriteLine(ex.Message);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_gf96yzkh");
        }
        finally
        {
            Volatile.Write(ref _cronBrowserDisconnectedWork, 0);
        }
    }
    #endregion


    public bool IsCompleted { get; set; }

    bool imitationHuman { get; set; }

    bool deferredDispose { get; set; }

    int _countedPage = 0;

    // Dem page cua instance nay 1 lan; Dispose se tra lai counter.
    void TrackPage()
    {
        if (Interlocked.Exchange(ref _countedPage, 1) == 0)
            Interlocked.Increment(ref _activePages);
    }

    #region TryDisposeStale
    // Bo handle Playwright cu da chet. Khong await vi browser da chet thi
    // CloseAsync/DisposeAsync deu treo hoac nem, ma ta dang o duong mo
    // trang thai chet nen bo qua ket qua cung duoc. Chi can drop tham chieu
    // de GC dong socket va giai phong RAM.
    static void TryDisposeStale()
    {
        try
        {
            keepopen_context = null;

            if (pages_keepopen != null)
                pages_keepopen.Clear();

            var b = browser;
            browser = null;
            try { b?.DisposeAsync(); } catch { }

            var p = playwright;
            playwright = null;
            try { p?.Dispose(); } catch { }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_stale_01");
        }
    }
    #endregion


    #region IsBrowserAlive
    // Process Chrome co the bi OOM killer giet trong khi bien C# `browser` van
    // con tro toi object Playwright da chet. Luc do `browser == null` ra false,
    // nen code cu bo qua qua trang thai chet va moi request lai nhan loi
    // "Target page, context or browser has been closed". Phai them `IsConnected`.
    static bool IsBrowserAlive()
    {
        if (browser == null)
            return false;

        try
        {
            return browser.IsConnected;
        }
        catch
        {
            return false;
        }
    }
    #endregion


    #region TryRelaunchAsync
    // Han giua 2 lan launch. Khi RAM khan, launch lap lai lien khong chi
    // ton them RAM ma moi lan cung that bai.
    const int RelaunchCooldownSec = 8;

    // Thoi diem lan relaunch gan nhat (Utc ticks). 0 = chua relaunch bao gio.
    static long _lastRelaunchUtcTicks = 0;

    static async Task<bool> TryRelaunchAsync()
    {
        if (!CoreInit.conf.chromium.enable)
            return false;

        bool gotLock = false;
        for (int i = 0; i < 30 && !gotLock; i++)
        {
            if (Interlocked.Exchange(ref _cronBrowserDisconnectedWork, 1) == 0)
            {
                gotLock = true;
            }
            else
            {
                if (IsBrowserAlive())
                    return true;

                await Task.Delay(500);
            }
        }

        if (!gotLock)
            return IsBrowserAlive();

        try
        {
            long lastTicks = Interlocked.Read(ref _lastRelaunchUtcTicks);
            if (lastTicks > 0)
            {
                long passed = (long)(DateTime.UtcNow - new DateTime(lastTicks, DateTimeKind.Utc)).TotalMilliseconds;
                long waitMs = RelaunchCooldownSec * 1000L - passed;

                if (waitMs > 0)
                    await Task.Delay((int)Math.Min(waitMs, 10000L));
            }

            if (IsBrowserAlive())
                return true;

            Interlocked.Exchange(ref _lastRelaunchUtcTicks, DateTime.UtcNow.Ticks);

            Console.WriteLine("Chromium: TryRelaunchAsync");

            TryDisposeStale();

            await CreateAsync();

            bool ok = IsBrowserAlive();
            Console.WriteLine("Chromium: TryRelaunchAsync -> " + ok);
            return ok;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_relaunch_01");
            return IsBrowserAlive();
        }
        finally
        {
            Volatile.Write(ref _cronBrowserDisconnectedWork, 0);
        }
    }
    #endregion


    public string failedUrl { get; set; }

    IPage page { get; set; }

    IBrowserContext context { get; set; }

    KeepopenPage keepopen_page { get; set; }


    async public Task<IPage> NewPageAsync(string plugin, IReadOnlyDictionary<string, string> headers = null, (string ip, string username, string password) proxy = default, bool keepopen = true, bool imitationHuman = false, bool deferredDispose = false)
    {
        try
        {
            if (!IsBrowserAlive())
            {
                // KHONG chi check `browser == null`: khi process Chrome bi OOM
                // killer giet, bien `browser` trong C# van con tro toi object
                // Playwright da chet, nen `== null` ra false va code bo qua.
                // Moi loi chi la "Target page, context or browser has been closed".
                // Phai kiem `IsConnected` roi thu launch lai 1 lan o duoi.
                if (!await TryRelaunchAsync())
                    return null;
            }

            this.imitationHuman = imitationHuman;
            this.deferredDispose = deferredDispose;

            if (proxy != default)
            {
                #region NewPageAsync
                if (keepopen)
                {
                    foreach (var pg in pages_keepopen.Keys)
                    {
                        if (pg.plugin == plugin)
                        {
                            if (pg.proxy.ip != proxy.ip || pg.proxy.username != proxy.username || pg.proxy.password != proxy.password)
                            {
                                _ = pg.context.CloseAsync().ConfigureAwait(false);
                                pages_keepopen.TryRemove(pg, out _);
                                continue;
                            }
                        }

                        if (pg.proxy.ip == proxy.ip && pg.proxy.username == proxy.username && pg.proxy.password == proxy.password)
                        {
                            stats_keepopen++;
                            keepopen_page = pg;
                            await ClearCookie(pg.context).ConfigureAwait(false);
                            page = await pg.context.NewPageAsync().ConfigureAwait(false);
                            break;
                        }
                    }
                }

                if (page == default)
                {
                    var contextOptions = new BrowserNewContextOptions
                    {
                        Proxy = new Proxy
                        {
                            Server = proxy.ip,
                            Bypass = "127.0.0.1",
                            Username = proxy.username,
                            Password = proxy.password
                        },
                        UserAgent = baseContextOptions.UserAgent,
                        ExtraHTTPHeaders = baseContextOptions.ExtraHTTPHeaders
                    };

                    stats_newcontext++;
                    context = await browser.NewContextAsync(contextOptions).ConfigureAwait(false);
                    page = await context.NewPageAsync().ConfigureAwait(false);
                }
                #endregion

                if (headers != null && headers.Count > 0)
                    await page.SetExtraHTTPHeadersAsync(Http.NormalizeHeaders(headers)).ConfigureAwait(false);

                page.Popup += Page_Popup;
                page.Download += Page_Download;
                page.RequestFailed += Page_RequestFailed;

                if (CoreInit.conf.chromium.Devtools)
                    await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false); // что бы devtools успел открыться

                if (!keepopen || keepopen_page != null || !CoreInit.conf.chromium.context.keepopen || pages_keepopen.Count >= CoreInit.conf.chromium.context.max)
                {
                    TrackPage();
                    return page;
                }

                await context.NewPageAsync().ConfigureAwait(false); // что-бы context не закрывался с последней закрытой вкладкой
                if (pages_keepopen.Count >= CoreInit.conf.chromium.context.max)
                {
                    TrackPage();
                    return page;
                }

                // один из контекстов уже использует этот прокси
                if (proxy != default && pages_keepopen.Keys.FirstOrDefault(i => i.proxy.ip == proxy.ip && i.proxy.username == proxy.username && i.proxy.password == proxy.password)?.proxy != default)
                {
                    TrackPage();
                    return page;
                }

                keepopen_page = new KeepopenPage() { context = context, plugin = plugin, proxy = proxy };
                pages_keepopen.TryAdd(keepopen_page, 0);
                TrackPage();
                return page;
            }
            else
            {
                #region NewPageAsync
                if (keepopen && keepopen_context != default)
                {
                    stats_keepopen++;
                    await ClearCookie(keepopen_context).ConfigureAwait(false);
                    page = await keepopen_context.NewPageAsync().ConfigureAwait(false);
                }
                else
                {
                    stats_newcontext++;
                    var kpc = await browser.NewContextAsync(baseContextOptions).ConfigureAwait(false);
                    // Giu reference de Dispose() dong context. Truoc day context tao o
                    // day khong duoc luu => chi page bi dong, context + renderer song
                    // mai trong browser (~vai chuc MB moi request khi keepopen=false).
                    context = kpc;
                    page = await kpc.NewPageAsync().ConfigureAwait(false);
                }
                #endregion

                if (headers != null && headers.Count > 0)
                    await page.SetExtraHTTPHeadersAsync(Http.NormalizeHeaders(headers)).ConfigureAwait(false);

                page.Popup += Page_Popup;
                page.Download += Page_Download;
                page.RequestFailed += Page_RequestFailed;

                if (CoreInit.conf.chromium.Devtools)
                    await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false); // что бы devtools успел открыться

                TrackPage();
                return page;
            }
        }
        catch { return null; }
    }


    static bool workClearCookie = false;

    async Task ClearCookie(IBrowserContext context)
    {
        if (workClearCookie)
            return;

        try
        {
            workClearCookie = true;
            var cookies = await context.CookiesAsync();

            foreach (var cookie in cookies.Where(c => c.Name == "cf_clearance"))
            {
                await context.ClearCookiesAsync(new BrowserContextClearCookiesOptions
                {
                    Name = cookie.Name,
                    Domain = cookie.Domain,
                    Path = cookie.Path
                });
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_lwqh27k2");
        }

        workClearCookie = false;
    }


    void Page_RequestFailed(object sender, IRequest e)
    {
        try
        {
            if (failedUrl != null && e.Url == failedUrl)
                completionSource.SetResult(null);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_jqozdabw");
        }
    }

    void Page_Download(object sender, IDownload e)
    {
        try
        {
            e.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_1t0vc1ab");
        }
    }

    void Page_Popup(object sender, IPage e)
    {
        try
        {
            e.CloseAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_zd3oph6k");
        }
    }


    public void Dispose()
    {
        // Tra counter truoc moi duong return: page da scrape xong, hen gio dong
        // ca browser neu khong con request nao khac.
        if (Interlocked.Exchange(ref _countedPage, 0) == 1)
        {
            Interlocked.Decrement(ref _activePages);
            Interlocked.Exchange(ref _lastActivityUtcTicks, DateTime.UtcNow.Ticks);
        }

        if (browser == null || (page == null && context == null) || CoreInit.conf.chromium.DEV)
            return;

        try
        {
            if (page != null)
            {
                page.RequestFailed -= Page_RequestFailed;
                page.Popup -= Page_Popup;
                page.Download -= Page_Download;
            }

            void close()
            {
                if (keepopen_page != null)
                {
                    page?.CloseAsync().ConfigureAwait(false);
                }
                else if (context != null)
                {
                    // context rieng cua request nay => phai dong ca context, khong
                    // chi page, neu khong renderer song mai trong browser.
                    context.CloseAsync().ConfigureAwait(false);
                }
                else
                {
                    page?.CloseAsync().ConfigureAwait(false);
                }
            }

            if (imitationHuman || deferredDispose)
            {
                Task.Delay(deferredDispose ? 2_000 : 10_000)
                    .ContinueWith(t => close());
            }
            else
            {
                close();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_k0df4qmv");
        }
    }

    public static void FullDispose()
    {
        shutdown = true;
        if (browser == null)
            return;

        try
        {
            browser.CloseAsync().ContinueWith(t => browser.DisposeAsync());
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CatchId={CatchId}", "id_13g0vhhh");
        }
    }
}
