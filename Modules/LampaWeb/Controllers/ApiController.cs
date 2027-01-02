using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shared;
using Shared.Attributes;
using Shared.Models.Events;
using Shared.Services;
using Shared.Services.Pools;
using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;
using IO = System.IO;

namespace LampaWeb;

public class ApiController : BaseController
{
    [HttpGet, AllowAnonymous]
    [Route("/personal.lampa")]
    [Route("/lampa-main/personal.lampa")]
    [Route("/{myfolder}/personal.lampa")]
    public ActionResult PersonalLampa(string myfolder)
        => StatusCode(200);


    [HttpGet, AllowAnonymous]
    [Route("/reqinfo")]
    public ActionResult Reqinfo() => Content(JsonConvert.SerializeObject(requestInfo, new JsonSerializerSettings()
    {
        NullValueHandling = NullValueHandling.Ignore,
        DefaultValueHandling = DefaultValueHandling.Ignore
    }), "application/json; charset=utf-8");

    #region ClientLog
    // Nhan log request tu plugin logmirror.js tren app Lampa
    // (man log cua ban mod khong copy duoc). Doc bang:
    // tail -n 30 /root/lampac/data/clientlog.txt
    [HttpGet, AllowAnonymous]
    [Route("/clientlog")]
    public ActionResult ClientLog(string msg)
    {
        try
        {
            if (string.IsNullOrEmpty(msg))
                return Content("ok", "text/plain; charset=utf-8");

            if (!System.IO.Directory.Exists("data"))
                System.IO.Directory.CreateDirectory("data");

            string log = System.IO.Path.Combine("data", "clientlog.txt");

            try
            {
                if (System.IO.File.Exists(log) && new System.IO.FileInfo(log).Length > 500 * 1024)
                    System.IO.File.Delete(log);
            }
            catch { }

            string line = msg.Length > 2000 ? msg.Substring(0, 2000) : msg;
            System.IO.File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss} {line}\n");
        }
        catch { }

        return Content("ok", "text/plain; charset=utf-8");
    }
    #endregion

    #region CbProxy
    // Bat/tat proxy + doi list proxy cho Chaturbate (ghi init.conf, restart de an).
    //   GET /cbproxy                      -> xem trang thai
    //   GET /cbproxy?mode=off             -> tat proxy (di thang)
    //   GET /cbproxy?mode=free            -> bat, dung list free mac dinh
    //   GET /cbproxy?mode=custom&url=<link http(s) raw .txt> -> bat, dung list rieng
    const string CbProxyFreeList = "https://raw.githubusercontent.com/iplocate/free-proxy-list/main/protocols/http.txt";

    [HttpGet, AllowAnonymous]
    [Route("/cbproxy")]
    public ActionResult CbProxy(string mode, string url, string go)
    {
        try
        {
            string initPath = System.IO.Path.Combine(System.AppContext.BaseDirectory, "init.conf");
            if (!System.IO.File.Exists(initPath))
                return Content("{\"error\":true,\"msg\":\"no init.conf\"}", "application/json; charset=utf-8");

            var root = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(initPath));
            var cb = root["Chaturbate"] as Newtonsoft.Json.Linq.JObject;

            if (string.IsNullOrEmpty(mode))
            {
                var st = new Newtonsoft.Json.Linq.JObject
                {
                    ["useproxy"] = cb?["useproxy"],
                    ["url"] = cb?["proxy"]?["url"],
                    ["need_restart"] = true
                };
                return Content(st.ToString(Newtonsoft.Json.Formatting.None), "application/json; charset=utf-8");
            }

            mode = mode.Trim().ToLowerInvariant();

            if (cb == null)
            {
                cb = new Newtonsoft.Json.Linq.JObject();
                root["Chaturbate"] = cb;
            }

            if (mode == "off")
            {
                cb["useproxy"] = false;
            }
            else if (mode == "free")
            {
                cb["useproxy"] = true;
                cb["proxy"] = new Newtonsoft.Json.Linq.JObject { ["url"] = CbProxyFreeList };
            }
            else if (mode == "custom")
            {
                if (string.IsNullOrWhiteSpace(url) ||
                    (!url.StartsWith("http://") && !url.StartsWith("https://")))
                    return Content("{\"error\":true,\"msg\":\"url phai la link http(s)\"}", "application/json; charset=utf-8");

                url = url.Trim();
                cb["useproxy"] = true;

                // List JSON (vd proxifly data.json): doi sang file ip:port
                // vi ProxyManager chi doc duoc text thuong.
                if (url.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase))
                {
                    string js = null;
                    try { js = Shared.Services.Http.Get(url, timeoutSeconds: 15).GetAwaiter().GetResult(); } catch { }

                    if (string.IsNullOrWhiteSpace(js))
                        return Content("{\"error\":true,\"msg\":\"khong tai duoc list\"}", "application/json; charset=utf-8");

                    var arr = Newtonsoft.Json.Linq.JArray.Parse(js);
                    var https = new System.Collections.Generic.List<string>();
                    var other = new System.Collections.Generic.List<string>();

                    foreach (var it in arr)
                    {
                        string ip = it["ip"]?.ToString();
                        string port = it["port"]?.ToString();
                        if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(port))
                            continue;

                        string line = $"{ip}:{port}";
                        bool okHttps = string.Equals(it["https"]?.ToString(), "True", System.StringComparison.OrdinalIgnoreCase);
                        if (okHttps)
                            https.Add(line);
                        else
                            other.Add(line);

                        if (https.Count + other.Count >= 600)
                            break;
                    }

                    var all = new System.Collections.Generic.List<string>(https.Count + other.Count);
                    all.AddRange(https);
                    all.AddRange(other);

                    if (all.Count == 0)
                        return Content("{\"error\":true,\"msg\":\"list rong\"}", "application/json; charset=utf-8");

                    if (!System.IO.Directory.Exists("data"))
                        System.IO.Directory.CreateDirectory("data");

                    System.IO.File.WriteAllLines(System.IO.Path.Combine("data", "cbproxy.txt"), all);
                    cb["proxy"] = new Newtonsoft.Json.Linq.JObject { ["file"] = "data/cbproxy.txt" };
                }
                else
                {
                    cb["proxy"] = new Newtonsoft.Json.Linq.JObject { ["url"] = url };
                }
            }
            else
            {
                return Content("{\"error\":true,\"msg\":\"mode=off|free|custom\"}", "application/json; charset=utf-8");
            }

            System.IO.File.Copy(initPath, initPath + ".bak-cbproxy", true);
            System.IO.File.WriteAllText(initPath, root.ToString(Newtonsoft.Json.Formatting.Indented));

            bool willRestart = string.Equals(go, "restart", System.StringComparison.OrdinalIgnoreCase);

            var done = new Newtonsoft.Json.Linq.JObject
            {
                ["ok"] = true,
                ["mode"] = mode,
                ["useproxy"] = cb["useproxy"],
                ["url"] = cb["proxy"]?["url"],
                ["restarting"] = willRestart
            };
            string body = done.ToString(Newtonsoft.Json.Formatting.None);

            // Vong giam sat lampac-run.sh se tu chay lai dotnet trong vai giay
            if (willRestart)
            {
                _ = System.Threading.Tasks.Task.Run(async () =>
                {
                    try
                    {
                        await System.Threading.Tasks.Task.Delay(1500);
                        System.Environment.Exit(0);
                    }
                    catch { }
                });
            }

            return Content(body, "application/json; charset=utf-8");
        }
        catch (System.Exception ex)
        {
            return Content("{\"error\":true,\"msg\":\"" + ex.Message.Replace("\"", "'") + "\"}", "application/json; charset=utf-8");
        }
    }
    #endregion


    #region Index
    [HttpGet, AllowAnonymous]
    [Staticache(5, always: true)]
    [Route("/")]
    public ActionResult Index()
    {
        if (string.IsNullOrEmpty(ModInit.conf.index))
            return Content("api work", "text/plain; charset=utf-8");

        if (ModInit.conf.basetag && Regex.IsMatch(ModInit.conf.index, "/[^\\./]+\\.html$"))
        {
            string html = IO.File.ReadAllText($"wwwroot/{ModInit.conf.index}");
            html = html.Replace("<head>", $"<head><base href=\"/{Regex.Match(ModInit.conf.index, "^([^/]+)/").Groups[1].Value}/\" />");

            return ContentTo(html, "text/html; charset=utf-8");
        }

        return LocalRedirect($"/{ModInit.conf.index}");
    }
    #endregion

    #region Extensions
    [HttpGet, AllowAnonymous]
    [Staticache(5, always: true, setHeadersNoCache: true)]
    [Route("/extensions")]
    public ActionResult Extensions()
    {
        string extensions = FileCache.ReadAllText($"{ModInit.modpath}/plugins/extensions.json", "extensions.json", saveCache: false)
            .Replace("{localhost}", host)
            .Replace("\n", "")
            .Replace("\r", "");

        return ContentTo(extensions);
    }
    #endregion

    #region testaccsdb
    [HttpGet, HttpPost]
    [Route("/testaccsdb")]
    public ActionResult TestAccsdb(string account_email, string uid)
    {
        // uid совпадает с shared_passwd, возвращаем команду изменить uid
        if (!string.IsNullOrEmpty(CoreInit.conf.accsdb.shared_passwd) && uid == CoreInit.conf.accsdb.shared_passwd)
            return Content("{\"accsdb\": true, \"newuid\": true}", "application/json; charset=utf-8");

        #region shared_passwd
        if (!string.IsNullOrEmpty(uid) && !string.IsNullOrEmpty(account_email) && account_email == CoreInit.conf.accsdb.shared_passwd)
        {
            try
            {
                string file = "users.json";

                JArray arr = new JArray();

                if (IO.File.Exists(file))
                {
                    var txt = IO.File.ReadAllText(file);
                    if (!string.IsNullOrWhiteSpace(txt))
                        try { arr = JArray.Parse(txt); } catch { arr = new JArray(); }
                }

                bool exists = arr.Children<JObject>().Any(o =>
                    (o.Value<string>("id") != null && o.Value<string>("id").Equals(uid, StringComparison.OrdinalIgnoreCase)) ||
                    (o["ids"] != null && o["ids"].Any(t => t.ToString().Equals(uid, StringComparison.OrdinalIgnoreCase)))
                );

                if (exists)
                    return Content("{\"accsdb\": false}", "application/json; charset=utf-8");

                var obj = new JObject();
                obj["id"] = uid;
                obj["expires"] = DateTime.Now.AddDays(Math.Max(1, CoreInit.conf.accsdb.shared_daytime));

                arr.Add(obj);

                IO.File.WriteAllText(file, arr.ToString(Formatting.Indented));

                return Content("{\"accsdb\": false, \"success\": true, \"uid\": \"" + uid + "\"}", "application/json; charset=utf-8");
            }
            catch
            {
                return Content("{\"accsdb\": true}", "application/json; charset=utf-8");
            }
        }
        #endregion

        return Content("{\"accsdb\": false, \"success\": true}", "application/json; charset=utf-8");
    }
    #endregion


    #region app.min.js
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true)]
    [Route("/app.min.js")]
    [Route("{type}/app.min.js")]
    public ActionResult LampaApp(string type)
    {
        if (string.IsNullOrEmpty(type))
        {
            if (ModInit.conf.path != null)
            {
                type = ModInit.conf.path;
            }
            else
            {
                if (ModInit.conf.index == null || !ModInit.conf.index.Contains("/"))
                    return Content(string.Empty, "application/javascript; charset=utf-8");

                type = ModInit.conf.index.Split("/")[0];
            }
        }
        else
        {
            type = Regex.Replace(type, "[^a-z0-9\\-]", "");
        }

        string file = IO.File.ReadAllText($"wwwroot/{type}/app.min.js");
        file = LampaVietnamese.EnsureLanguageRegistry(file);

        #region appReplace
        if (ModInit.conf.appReplace != null)
        {
            string _host = Regex.Replace(host, "^https?://", "");

            foreach (var r in ModInit.conf.appReplace)
            {
                string val = r.Value;
                if (val.StartsWith("file:"))
                    val = IO.File.ReadAllText(val.Substring(5));

                val = val.Replace("{localhost}", host).Replace("{host}", _host);
                file = Regex.Replace(file, r.Key, val, RegexOptions.IgnoreCase);
            }
        }
        #endregion

        var bulder = new StringBuilder();
        bulder = bulder.Append(file);

        // Prowlarr magnet-only results may omit downloadUrl.
        bulder = bulder.Replace("MagnetUri: e.downloadUrl,",
            "MagnetUri: e.downloadUrl || (typeof e.guid === 'string' && e.guid.indexOf('magnet:?') === 0 ? e.guid : e.magnetUrl),");

        if (ModInit.conf.initPlugins.cubProxy)
        {
            bulder = bulder.Replace("protocol + mirror + '/api/checker'", $"'{host}/cub/api/checker'");

            string utlprotocol = file.Contains("Utils$1.protocol()") ?
                "Utils$1.protocol()" :
                "Utils$2.protocol()";

            bulder = bulder.Replace($"{utlprotocol} + 'tmdb.' + object$2.cub_domain + '/' + u,", $"'{host}/cub/tmdb./' + u,");
            bulder = bulder.Replace($"{utlprotocol} + object$2.cub_domain", $"'{host}/cub/red'");
            bulder = bulder.Replace("object$2.cub_domain", $"'{CoreInit.conf.cub.mirror}'");
        }

        bulder = bulder.Replace("http://lite.lampa.mx", $"{host}/{type}");
        bulder = bulder.Replace("https://yumata.github.io/lampa-lite", $"{host}/{type}");

        bulder = bulder.Replace("http://lampa.mx", $"{host}/{type}");
        bulder = bulder.Replace("https://yumata.github.io/lampa", $"{host}/{type}");

        bulder = bulder.Replace("window.lampa_settings.dcma = dcma;", "window.lampa_settings.fixdcma = true;");
        bulder = bulder.Replace("Storage.get('vpn_checked_ready', 'false')", "true");

        bulder = bulder.Replace("status$1 = false;", "status$1 = true;"); // local apk to personal.lampa
        bulder = bulder.Replace("return status$1;", "return true;"); // отключение рекламы
        bulder = bulder.Replace("if (!Storage.get('metric_uid', ''))", "return;"); // metric
        bulder = bulder.Replace("function log(data) {", "function log(data) { return;");
        bulder = bulder.Replace("function stat$1(method, name) {", "function stat$1(method, name) { return;");
        bulder = bulder.Replace("if (domain) {", "if (false) {");

        bulder = bulder.Replace("{localhost}", host);

        if (EventListener.AppReplace != null)
        {
            foreach (Func<string, EventAppReplace, StringBuilder> handler in EventListener.AppReplace.GetInvocationList())
                bulder = handler.Invoke("appjs", new EventAppReplace(bulder, null, type, host, requestInfo, HttpContext.Request));
        }

        return ContentTo(bulder, "application/javascript; charset=utf-8");
    }
    #endregion

    #region app.css
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true)]
    [Route("/css/app.css")]
    [Route("{type}/css/app.css")]
    public ActionResult LampaAppCss(string type)
    {
        if (string.IsNullOrEmpty(type))
        {
            if (ModInit.conf.path != null)
            {
                type = ModInit.conf.path;
            }
            else
            {
                if (ModInit.conf.index == null || !ModInit.conf.index.Contains("/"))
                    return Content(string.Empty, "text/css; charset=utf-8");

                type = ModInit.conf.index.Split("/")[0];
            }
        }
        else
        {
            type = Regex.Replace(type, "[^a-z0-9\\-]", "");
        }

        if (ModInit.conf.cssReplace == null && EventListener.AppReplace == null)
        {
            return File($"/{type}/css/app.css", "text/css; charset=utf-8");
        }
        else
        {
            string css = IO.File.ReadAllText($"wwwroot/{type}/css/app.css");

            if (ModInit.conf.cssReplace != null)
            {
                string _host = Regex.Replace(host, "^https?://", "");
                foreach (var r in ModInit.conf.cssReplace)
                {
                    string val = r.Value;
                    if (val.StartsWith("file:"))
                        val = IO.File.ReadAllText(val.Substring(5));

                    val = val.Replace("{localhost}", host).Replace("{host}", _host);
                    css = Regex.Replace(css, r.Key, val, RegexOptions.IgnoreCase);
                }
            }

            if (EventListener.AppReplace == null)
                return ContentTo(css, "text/css; charset=utf-8");

            var bulder = new StringBuilder();
            bulder = bulder.Append(css);

            if (EventListener.AppReplace != null)
            {
                foreach (Func<string, EventAppReplace, StringBuilder> handler in EventListener.AppReplace.GetInvocationList())
                    bulder = handler.Invoke("appcss", new EventAppReplace(bulder, null, type, host, requestInfo, HttpContext.Request));
            }

            return ContentTo(bulder, "text/css; charset=utf-8");
        }
    }
    #endregion


    #region MSX
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true, setHeadersNoCache: true)]
    [Route("msx/start.json")]
    public ActionResult MSX()
    {
        string msx = FileCache.ReadAllText($"{ModInit.modpath}/msx.json", "msx.json", saveCache: false)
            .Replace("{localhost}", host);

        return ContentTo(msx);
    }
    #endregion

    #region Widgets
    [HttpGet, AllowAnonymous]
    [Route("samsung.wgt")]
    public ActionResult SamsWgt(string overwritehost)
    {
        if (!ModInit.conf.widgets.samsung)
            return NotFound();

        string cache = $"cache/widgets/samsung/{Shared.Services.Utilities.CrypTo.md5(overwritehost ?? host + "v4")}";
        string wgt = $"{cache}.wgt";

        if (IO.File.Exists(wgt))
            return File(IO.File.OpenRead(wgt), "application/octet-stream");

        var widgetDirectory = $"{ModInit.modpath}/widgets/samsung";
        var publishDirectory = $"{cache}/publish";

        IO.Directory.CreateDirectory(publishDirectory);

        foreach (string inFilePath in IO.Directory.GetFiles(widgetDirectory, "*", IO.SearchOption.AllDirectories))
        {
            string outFile = inFilePath.Replace(widgetDirectory, publishDirectory);
            IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(outFile));
            IO.File.Copy(inFilePath, outFile, true);
        }

        string index = IO.File.ReadAllText($"{publishDirectory}/index.html");
        IO.File.WriteAllText($"{publishDirectory}/index.html", index.Replace("{localhost}", overwritehost ?? host));

        string loader = IO.File.ReadAllText($"{publishDirectory}/loader.js");
        IO.File.WriteAllText($"{publishDirectory}/loader.js", loader.Replace("{localhost}", overwritehost ?? host));

        string app = IO.File.ReadAllText($"{publishDirectory}/app.js");
        IO.File.WriteAllText($"{publishDirectory}/app.js", app.Replace("{localhost}", overwritehost ?? host));

        string gethash(string file)
        {
            using (var sha = System.Security.Cryptography.SHA512.Create())
            {
                return Convert.ToBase64String(sha.ComputeHash(IO.File.ReadAllBytes(file)));
            }
        }

        string indexhashsha512 = gethash($"{publishDirectory}/index.html");
        string loaderhashsha512 = gethash($"{publishDirectory}/loader.js");
        string apphashsha512 = gethash($"{publishDirectory}/app.js");
        string confighashsha512 = gethash($"{publishDirectory}/config.xml");
        string iconhashsha512 = gethash($"{publishDirectory}/icon.png");
        string logohashsha512 = gethash($"{publishDirectory}/logo_appname_fg.png");

        string author_sigxml = IO.File.ReadAllText($"{widgetDirectory}/author-signature.xml");
        author_sigxml = author_sigxml
            .Replace("loaderhashsha512", loaderhashsha512)
            .Replace("apphashsha512", apphashsha512)
            .Replace("iconhashsha512", iconhashsha512)
            .Replace("logohashsha512", logohashsha512)
            .Replace("confighashsha512", confighashsha512)
            .Replace("indexhashsha512", indexhashsha512);

        IO.File.WriteAllText($"{publishDirectory}/author-signature.xml", author_sigxml);

        string authorsignaturehashsha512 = gethash($"{publishDirectory}/author-signature.xml");
        string sigxml1 = IO.File.ReadAllText($"{publishDirectory}/signature1.xml");
        sigxml1 = sigxml1
            .Replace("loaderhashsha512", loaderhashsha512)
            .Replace("apphashsha512", apphashsha512)
            .Replace("confighashsha512", confighashsha512)
            .Replace("authorsignaturehashsha512", authorsignaturehashsha512)
            .Replace("iconhashsha512", iconhashsha512)
            .Replace("logohashsha512", logohashsha512)
            .Replace("indexhashsha512", indexhashsha512);

        IO.File.WriteAllText($"{publishDirectory}/signature1.xml", sigxml1);
        IO.Compression.ZipFile.CreateFromDirectory(publishDirectory, wgt);

        IO.Directory.Delete(cache, true);

        return File(IO.File.OpenRead(wgt), "application/octet-stream");
    }

    [HttpGet]
    [AllowAnonymous]
    [Route("lg.ipk")]
    public ActionResult LgIpk(string overwritehost)
    {
        if (!ModInit.conf.widgets.lg)
            return NotFound();

        string cache = $"cache/widgets/lg/{Shared.Services.Utilities.CrypTo.md5(overwritehost ?? host + "v01")}";
        string ipk = $"{cache}.ipk";

        if (IO.File.Exists(ipk))
            return File(IO.File.OpenRead(ipk), "application/octet-stream");

        var widgetDirectory = $"{ModInit.modpath}/widgets/lg";
        if (!IO.Directory.Exists(widgetDirectory))
            return NotFound();

        if (!IO.Directory.Exists($"{widgetDirectory}/app") ||
            !IO.File.Exists($"{widgetDirectory}/service.tar.gz") ||
            !IO.File.Exists($"{widgetDirectory}/control/control"))
            return NotFound();

        const string appId = "com.lampac.tv";
        const string serviceId = appId + ".worker";

        string appSource = $"{widgetDirectory}/app";
        string serviceArchive = $"{widgetDirectory}/service.tar.gz";
        string controlSource = $"{widgetDirectory}/control";
        string replaceHost = overwritehost ?? host;

        #region packageinfo.json (mandatory for webOS)
        string appVersion = "1.0.0";
        try
        {
            var appInfo = JObject.Parse(IO.File.ReadAllText($"{appSource}/appinfo.json"));
            appVersion = appInfo.Value<string>("version") ?? appVersion;
        }
        catch { }

        byte[] packageInfoData = Encoding.UTF8.GetBytes(new JObject
        {
            ["id"] = appId,
            ["version"] = appVersion,
            ["app"] = appId,
            ["services"] = new JArray(serviceId)
        }.ToString(Formatting.Indented));
        #endregion

        // app files patched with the host (root level only, like the legacy build)
        var hostPatchedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "index.html", "loader.js", "app.js" };

        long installedSize = 0;

        // data.tar.gz — packed straight from the source folders, no intermediate copy
        byte[] dataTarGz = BuildTarGz(tar =>
        {
            void AddTree(string source, string prefix, bool patch)
            {
                foreach (string file in IO.Directory.GetFiles(source, "*", IO.SearchOption.AllDirectories))
                {
                    string rel = IO.Path.GetRelativePath(source, file).Replace('\\', '/');
                    string entryName = $"{prefix}/{rel}";

                    if (patch && !rel.Contains('/') && hostPatchedFiles.Contains(rel))
                    {
                        byte[] data = Encoding.UTF8.GetBytes(IO.File.ReadAllText(file).Replace("{localhost}", replaceHost));
                        WriteTarBytes(tar, entryName, data);
                        installedSize += data.Length;
                    }
                    else
                    {
                        tar.WriteEntry(file, entryName);
                        installedSize += new IO.FileInfo(file).Length;
                    }
                }
            }

            // The worker service ships as a single archive (1 file instead of ~1900 loose
            // files) — this keeps build-copy and antivirus on-access scanning cheap.
            void AddArchive(string archive, string prefix)
            {
                using var fs = IO.File.OpenRead(archive);
                using var gzip = new GZipStream(fs, CompressionMode.Decompress);
                using var reader = new TarReader(gzip);

                while (reader.GetNextEntry() is TarEntry entry)
                {
                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                        continue;

                    var data = new IO.MemoryStream();
                    entry.DataStream?.CopyTo(data); // null for empty files (e.g. 0-byte .gitmodules)
                    data.Position = 0;

                    WriteTarStream(tar, $"{prefix}/{entry.Name}", data);
                    installedSize += data.Length;
                }
            }

            AddTree(appSource, $"usr/palm/applications/{appId}", patch: true);
            AddArchive(serviceArchive, $"usr/palm/services/{serviceId}");

            WriteTarBytes(tar, $"usr/palm/packages/{appId}/packageinfo.json", packageInfoData);
            installedSize += packageInfoData.Length;
        });

        // control.tar.gz — Installed-Size patched in memory
        byte[] controlTarGz = BuildTarGz(tar =>
        {
            foreach (string file in IO.Directory.GetFiles(controlSource, "*", IO.SearchOption.AllDirectories))
            {
                string rel = IO.Path.GetRelativePath(controlSource, file).Replace('\\', '/');

                if (rel.Equals("control", StringComparison.OrdinalIgnoreCase))
                {
                    string text = Regex.Replace(IO.File.ReadAllText(file), "(?m)^Installed-Size:.*$", $"Installed-Size: {installedSize}");
                    WriteTarBytes(tar, rel, Encoding.UTF8.GetBytes(text));
                }
                else
                {
                    tar.WriteEntry(file, rel);
                }
            }
        });

        // debian-binary must be exactly "2.0\n" (LF) — normalize in case the on-disk file has CRLF
        byte[] debianBinary = IO.File.Exists($"{widgetDirectory}/debian-binary")
            ? Encoding.ASCII.GetBytes(IO.File.ReadAllText($"{widgetDirectory}/debian-binary").Replace("\r\n", "\n").Replace("\r", "\n"))
            : Encoding.ASCII.GetBytes("2.0\n");

        IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(ipk));

        using (var stream = IO.File.Create(ipk))
        using (var writer = new IO.BinaryWriter(stream, Encoding.ASCII, leaveOpen: false))
        {
            writer.Write(Encoding.ASCII.GetBytes("!<arch>\n"));
            WriteArFile(writer, "debian-binary", debianBinary);
            WriteArFile(writer, "control.tar.gz", controlTarGz);
            WriteArFile(writer, "data.tar.gz", dataTarGz);
        }

        return File(IO.File.OpenRead(ipk), "application/octet-stream");

        static byte[] BuildTarGz(Action<TarWriter> write)
        {
            using var ms = new IO.MemoryStream();
            using (var gzip = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            using (var tar = new TarWriter(gzip, TarEntryFormat.Ustar, leaveOpen: true))
            {
                write(tar);
            }

            return ms.ToArray();
        }

        static void WriteTarBytes(TarWriter tar, string entryName, byte[] data)
            => WriteTarStream(tar, entryName, new IO.MemoryStream(data));

        static void WriteTarStream(TarWriter tar, string entryName, IO.Stream data)
        {
            var entry = new UstarTarEntry(TarEntryType.RegularFile, entryName)
            {
                Mode = IO.UnixFileMode.UserRead | IO.UnixFileMode.UserWrite |
                       IO.UnixFileMode.GroupRead | IO.UnixFileMode.OtherRead,
                DataStream = data
            };

            tar.WriteEntry(entry);
        }

        static void WriteArFile(IO.BinaryWriter writer, string name, byte[] data)
        {
            string fileName = name.EndsWith("/") ? name : $"{name}/";

            string header =
                PadRight(fileName, 16) +
                PadRight("0", 12) +
                PadRight("0", 6) +
                PadRight("0", 6) +
                PadRight("100644", 8) +
                PadRight(data.Length.ToString(), 10) +
                "`\n";

            writer.Write(Encoding.ASCII.GetBytes(header));
            writer.Write(data);

            if (data.Length % 2 != 0)
                writer.Write((byte)'\n');

            static string PadRight(string value, int len)
            {
                if (value.Length > len)
                    return value.Substring(0, len);

                return value.PadRight(len, ' ');
            }
        }
    }

    #endregion

    #region SubSense Auto plugin
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true, setHeadersNoCache: true)]
    [Route("subsense-auto.js")]
    public ActionResult SubSenseAuto()
    {
        string script = FileCache.ReadAllText($"{ModInit.modpath}/plugins/subsense-auto.js", "subsense-auto.js", saveCache: false);
        return ContentTo(script, "application/javascript; charset=utf-8");
    }
    #endregion

    #region FastHide plugin (an control player nhanh)
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true, setHeadersNoCache: true)]
    [Route("fasthide.js")]
    public ActionResult FastHide()
    {
        string script = FileCache.ReadAllText($"{ModInit.modpath}/plugins/fasthide.js", "fasthide.js", saveCache: false);
        return ContentTo(script, "application/javascript; charset=utf-8");
    }
    #endregion

    #region SubsBridge plugin (nut "Phat bang player ngoai")
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true, setHeadersNoCache: true)]
    [Route("subsbridge.js")]
    public ActionResult SubsBridge()
    {
        string script = FileCache.ReadAllText($"{ModInit.modpath}/plugins/subsbridge.js", "subsbridge.js", saveCache: false);
        return ContentTo(script, "application/javascript; charset=utf-8");
    }
    #endregion

    #region PlayerChoice plugin (chon player cho Online / SISI)
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true, setHeadersNoCache: true)]
    [Route("playerchoice.js")]
    public ActionResult PlayerChoice()
    {
        string script = FileCache.ReadAllText($"{ModInit.modpath}/plugins/playerchoice.js", "playerchoice.js", saveCache: false);
        return ContentTo(script, "application/javascript; charset=utf-8");
    }
    #endregion

    #region lampainit.js
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true, setHeadersNoCache: true)]
    [Route("lampainit.js")]
    public ActionResult LamInit()
    {
        var sb = StringBuilderPool.Rent();

        try
        {
            // The generated script embeds the request host in every built-in
            // plugin URL. Never serve a cached localhost/127.0.0.1 response to
            // a TV or another LAN device.
            StatiCacheDisabled = true;

            string lampainitjs = FileCache.ReadAllText($"{ModInit.modpath}/plugins/lampainit.js", "lampainit.js");
            if (lampainitjs.Contains("{country}"))
                StatiCacheDisabled = true;

            sb = sb.Append(lampainitjs);

            #region plugins
            List<LampaPlugin> plugins = new(20);

            if (ModInit.conf.initPlugins.dlna)
                plugins.Add(new("{localhost}/dlna.js", 1, "DLNA", "lampac"));

            if (ModInit.conf.initPlugins.tracks)
                plugins.Add(new("{localhost}/tracks.js", 1, "Tracks.js", "lampac"));

            if (ModInit.conf.initPlugins.transcoding)
                plugins.Add(new("{localhost}/transcoding.js", 1, "Transcoding video", "lampac"));

            if (ModInit.conf.initPlugins.tmdbProxy)
                plugins.Add(new("{localhost}/tmdbproxy.js", 1, "TMDB Proxy", "lampac"));

            if (ModInit.conf.initPlugins.cubProxy)
                plugins.Add(new("{localhost}/cubproxy.js", 1, "CUB Proxy", "lampac"));

            if (ModInit.conf.initPlugins.online)
                plugins.Add(new("{localhost}/online.js", 1, "Online", "lampac"));

            if (ModInit.conf.initPlugins.onlineCompact)
                plugins.Add(new("{localhost}/online-compact.js", 1, "Online Compact", "lampac"));

            if (ModInit.conf.initPlugins.autoLandscape)
                plugins.Add(new("{localhost}/auto-landscape.js", 1, "Auto Landscape", "lampac"));

            if (ModInit.conf.initPlugins.watch_together)
                plugins.Add(new("{localhost}/watchtogether.js", 1, "Watch Together", "lampac"));

            if (ModInit.conf.initPlugins.catalog)
                plugins.Add(new("{localhost}/catalog.js", 1, "Альтернативные источники каталога", "lampac"));

            if (ModInit.conf.initPlugins.dorama)
                plugins.Add(new("{localhost}/dorama.js", 1, "Дорамы", "lampac"));

            // Subtitle providers all wrap Lampa.Player.play. Load exactly one
            // provider so one playback cannot trigger several subtitle requests
            // or several calls to Lampa.Player.subtitles(). The explicit
            // subsenseAuto option wins when the root auto plugin is requested.
            if (ModInit.conf.initPlugins.subsenseAuto)
                plugins.Add(new("{localhost}/subsense-auto.js", 1, "SubSense Auto — phụ đề tự động", "lampac"));
            else if (ModInit.conf.initPlugins.subsense)
                plugins.Add(new("{localhost}/subsense.js", 1, "SubSense — phụ đề tự động", "lampac"));
            else if (ModInit.conf.initPlugins.subfinder)
                plugins.Add(new("{localhost}/subfinder.js", 1, "SubFinder — SubDL + SubSource", "lampac"));
            else if (ModInit.conf.initPlugins.stremiosub)
                plugins.Add(new("{localhost}/stremiosub.js", 1, "StremioSub — SubDL + SubSource", "lampac"));

            if (ModInit.conf.initPlugins.autotracks)
                plugins.Add(new("{localhost}/autotracks.js", 1, "Auto Tracks — audio/sub tự chọn", "lampac"));

            if (ModInit.conf.initPlugins.adminpanel)
                plugins.Add(new("{localhost}/adminpanel.js", 1, "Admin Panel", "lampac"));

            if (ModInit.conf.initPlugins.aioeppick)
                plugins.Add(new("{localhost}/aioeppick.js", 1, "AIOEpPick — chọn nguồn AIOStreams", "lampac"));

            if (ModInit.conf.initPlugins.aioeppick2)
                plugins.Add(new("{localhost}/aioeppick2.js", 1, "AIOEpPick2 — chọn nguồn AIOStreams 2", "lampac"));

            if (ModInit.conf.initPlugins.torboxeppick)
                plugins.Add(new("{localhost}/torboxeppick.js", 1, "TorBoxEpPick — chọn nguồn TorBox", "lampac"));

            if (ModInit.conf.initPlugins.colehubeppick)
                plugins.Add(new("{localhost}/colehubeppick.js", 1, "ColeHubEpPick — chọn nguồn Cole Hub", "lampac"));

            if (ModInit.conf.initPlugins.torfasteppick)
                plugins.Add(new("{localhost}/torfasteppick.js", 1, "TorFastEpPick — chọn nguồn Tor Fast", "lampac"));

            if (ModInit.conf.initPlugins.javdbeppick)
                plugins.Add(new("{localhost}/javdbeppick.js", 1, "JavdbEpPick — chọn nguồn torrent JavDB", "lampac"));

            if (ModInit.conf.initPlugins.fasthide)
                plugins.Add(new("{localhost}/fasthide.js", 1, "FastHide — ẩn control nhanh", "lampac"));

            if (ModInit.conf.initPlugins.subsbridge)
                plugins.Add(new("{localhost}/subsbridge.js", 1, "SubsBridge — phát bằng player ngoài", "lampac"));

            if (ModInit.conf.initPlugins.playerChoice)
                plugins.Add(new("{localhost}/playerchoice.js", 1, "PlayerChoice — chọn player Online/SISI", "lampac"));

            if (ModInit.conf.initPlugins.jackett)
                plugins.Add(new("{localhost}/jackett.js", 1, "Jackett local", "lampac"));

            if (ModInit.conf.initPlugins.gst)
                plugins.Add(new("{localhost}/gst.js", 1, "GStreamer", "lampac"));

            if (ModInit.conf.initPlugins.sisi)
            {
                plugins.Add(new("{localhost}/sisi.js", 1, "Клубничка", "lampac"));
                plugins.Add(new("{localhost}/startpage.js", 1, "Стартовая страница", "lampac"));
            }

            // Independent of initPlugins.sisi: the restyle plugin is inert
            // outside sisi_* activities, and SISI itself is often loaded from
            // a manual/external URL rather than the sisi flag above.
            if (ModInit.conf.initPlugins.sisiRestyle)
                plugins.Add(new("{localhost}/sisi-restyle.js", 1, "SISI Restyle", "lampac"));

            if (ModInit.conf.initPlugins.sync)
            {
                plugins.Add(new("{localhost}/sync-settings.js", 1, "Sync Settings", "lampac"));
                plugins.Add(new("{localhost}/sync.js", 1, "Синхронизация", "lampac"));
            }

            if (ModInit.conf.initPlugins.timecode)
                plugins.Add(new("{localhost}/timecode.js", 1, "Синхронизация тайм-кодов", "lampac"));

            if (ModInit.conf.initPlugins.bookmark)
                plugins.Add(new("{localhost}/bookmark.js", 1, "Синхронизация закладок", "lampac"));

            if (ModInit.conf.initPlugins.torrserver)
                plugins.Add(new("{localhost}/ts.js", 1, "TorrServer", "lampac"));

            if (ModInit.conf.initPlugins.backup)
                plugins.Add(new("{localhost}/backup.js", 1, "Backup", "lampac"));

            if (ModInit.conf.customPlugins != null)
            {
                foreach (var p in ModInit.conf.customPlugins)
                {
                    if (p.status == 1)
                        plugins.Add(p);
                }
            }

            // Load localization last so it can overlay built-in and third-party addons.
            if (ModInit.conf.initPlugins.vietnamese)
                plugins.Add(new("{localhost}/vietnamese.js", 1, "Tiếng Việt cho Lampac", "lampac"));

            sb = sb.Replace("{initiale}", JsonConvert.SerializeObject(plugins));
            #endregion

            if (ModInit.conf.initPlugins.pirate_store)
            {
                string storejs = FileCache.ReadAllText($"{ModInit.modpath}/plugins/pirate_store.js", "pirate_store.js");
                if (storejs.Contains("{country}"))
                    StatiCacheDisabled = true;

                sb = sb.Replace("{pirate_store}", storejs);
            }

            if (CoreInit.conf.accsdb.enable)
            {
                string denyjs = FileCache.ReadAllText($"{ModInit.modpath}/plugins/deny.js", "deny.js");
                if (denyjs.Contains("{country}"))
                    StatiCacheDisabled = true;

                if (denyjs.Contains("{cubMesage}"))
                    denyjs = denyjs.Replace("{cubMesage}", CoreInit.conf.accsdb.authMesage);

                sb = sb.Replace("{deny}", denyjs);
            }

            string initinvcjs = FileCache.ReadAllText($"{ModInit.modpath}/plugins/lampainit-invc.js", "lampainit-invc.js");
            if (initinvcjs.Contains("{country}"))
                StatiCacheDisabled = true;

            sb = sb.Replace("{lampainit-invc}", initinvcjs);
            sb = sb.Replace("{country}", requestInfo.Country ?? string.Empty);
            sb = sb.Replace("{localhost}", host);
            sb = sb.Replace("{deny}", string.Empty);
            sb = sb.Replace("{pirate_store}", string.Empty);

            sb = sb.Replace("{ major: 0, minor: 0 }", $"{{major: 2, minor: 1}}");

            if (ModInit.conf.initPlugins.jacred)
                sb = sb.Replace("{jachost}", Regex.Replace(host, "^https?://", ""));
            else
                sb = sb.Replace("{jachost}", "jac.red");

            #region full_btn_priority_hash
            var onlineModule = CoreInit.modules?.FirstOrDefault(m => m != null && string.Equals(m.name, "Online", StringComparison.OrdinalIgnoreCase));
            string online_plugin_path = string.IsNullOrWhiteSpace(onlineModule?.path)
                ? null
                : IO.Path.Combine(onlineModule.path, "plugin.js");

            string online_version = string.IsNullOrEmpty(online_plugin_path)
                ? string.Empty
                : Regex.Match(FileCache.ReadAllText(online_plugin_path, "online.js"), "version: '([^']+)'").Groups[1].Value;

            string LampaUtilshash(string input)
            {
                if (!CoreInit.conf.online.version)
                    input = input.Replace($"v{online_version}", "");

                string str = input ?? string.Empty;
                int hash = 0;

                if (str.Length == 0)
                    return hash.ToString();

                for (int i = 0; i < str.Length; i++)
                {
                    int _char = str[i];

                    hash = (hash << 5) - hash + _char;
                    hash = hash & hash; // Преобразование в 32-битное целое число
                }

                return Math.Abs(hash).ToString();
            }

            string full_btn_priority_hash = LampaUtilshash($"<div class=\"full-start__button selector view--online lampac--button\" data-subtitle=\"{CoreInit.conf.online.name} v{online_version}\">\n        <svg xmlns=\"http://www.w3.org/2000/svg\" version=\"1.1\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" viewBox=\"0 0 392.697 392.697\" xml:space=\"preserve\">\n            <path d=\"M21.837,83.419l36.496,16.678L227.72,19.886c1.229-0.592,2.002-1.846,1.98-3.209c-0.021-1.365-0.834-2.592-2.082-3.145\n                L197.766,0.3c-0.903-0.4-1.933-0.4-2.837,0L21.873,77.036c-1.259,0.559-2.073,1.803-2.081,3.18\n                C19.784,81.593,20.584,82.847,21.837,83.419z\" fill=\"currentColor\"></path>\n            <path d=\"M185.689,177.261l-64.988-30.01v91.617c0,0.856-0.44,1.655-1.167,2.114c-0.406,0.257-0.869,0.386-1.333,0.386\n                c-0.368,0-0.736-0.082-1.079-0.244l-68.874-32.625c-0.869-0.416-1.421-1.293-1.421-2.256v-92.229L6.804,95.5\n                c-1.083-0.496-2.344-0.406-3.347,0.238c-1.002,0.645-1.608,1.754-1.608,2.944v208.744c0,1.371,0.799,2.615,2.045,3.185\n                l178.886,81.768c0.464,0.211,0.96,0.315,1.455,0.315c0.661,0,1.318-0.188,1.892-0.555c1.002-0.645,1.608-1.754,1.608-2.945\n                V180.445C187.735,179.076,186.936,177.831,185.689,177.261z\" fill=\"currentColor\"></path>\n            <path d=\"M389.24,95.74c-1.002-0.644-2.264-0.732-3.347-0.238l-178.876,81.76c-1.246,0.57-2.045,1.814-2.045,3.185v208.751\n                c0,1.191,0.606,2.302,1.608,2.945c0.572,0.367,1.23,0.555,1.892,0.555c0.495,0,0.991-0.104,1.455-0.315l178.876-81.768\n                c1.246-0.568,2.045-1.813,2.045-3.185V98.685C390.849,97.494,390.242,96.384,389.24,95.74z\" fill=\"currentColor\"></path>\n            <path d=\"M372.915,80.216c-0.009-1.377-0.823-2.621-2.082-3.18l-60.182-26.681c-0.938-0.418-2.013-0.399-2.938,0.045\n                l-173.755,82.992l60.933,29.117c0.462,0.211,0.958,0.316,1.455,0.316s0.993-0.105,1.455-0.316l173.066-79.092\n                C372.122,82.847,372.923,81.593,372.915,80.216z\" fill=\"currentColor\"></path>\n        </svg>\n\n        <span>Онлайн</span>\n    </div>");

            sb = sb.Replace("{full_btn_priority_hash}", full_btn_priority_hash)
                   .Replace("{btn_priority_forced}", CoreInit.conf.online.btn_priority_forced ? "true" : "false");
            #endregion

            #region domain token
            if (!string.IsNullOrEmpty(CoreInit.conf.accsdb.domainId_pattern))
            {
                string token = Regex.Match(HttpContext.Request.Host.Host, CoreInit.conf.accsdb.domainId_pattern).Groups[1].Value;
                sb = sb.Replace("{token}", token);
            }
            else
            {
                sb = sb.Replace("{token}", string.Empty);
            }
            #endregion

            return ContentTo(sb, "application/javascript; charset=utf-8");
        }
        finally
        {
            StringBuilderPool.Return(sb);
        }
    }
    #endregion

    #region on.js
    [HttpGet, AllowAnonymous]
    [Staticache(20, always: true, setHeadersNoCache: true)]
    [Route("on.js")]
    [Route("on/js/{token}")]
    [Route("on/h/{token}")]
    [Route("on/{token}")]
    public ActionResult LamOnInit(string token, bool adult = true)
    {
        var sb = StringBuilderPool.Rent();

        try
        {
            // /on.js also embeds {localhost}; cache must not cross LAN hosts.
            StatiCacheDisabled = true;

            #region plugins
            if (adult && HttpContext.Request.Path.Value.StartsWith("/on/h/"))
                adult = false;

            var plugins = new List<string>(15);

            void send(string name, bool worktoken)
            {
                if (worktoken && !string.IsNullOrEmpty(token))
                {
                    plugins.Add($"\"{{localhost}}/{name}/js/{HttpUtility.UrlEncode(token)}\"");
                }
                else
                {
                    plugins.Add($"\"{{localhost}}/{name}.js\"");
                }
            }

            if (ModInit.conf.initPlugins.dlna)
                send("dlna", true);

            if (ModInit.conf.initPlugins.tracks)
                send("tracks", true);

            if (ModInit.conf.initPlugins.transcoding)
                send("transcoding", true);

            if (ModInit.conf.initPlugins.tmdbProxy)
                send("tmdbproxy", true);

            if (ModInit.conf.initPlugins.cubProxy)
                send("cubproxy", true);

            if (ModInit.conf.initPlugins.dorama)
                send("dorama", true);

            // Keep subtitle providers mutually exclusive; each one hooks the
            // same Lampa.Player.play method.
            if (ModInit.conf.initPlugins.subsenseAuto)
                send("subsense-auto", false);
            else if (ModInit.conf.initPlugins.subsense)
                send("subsense", false);
            else if (ModInit.conf.initPlugins.subfinder)
                send("subfinder", false);
            else if (ModInit.conf.initPlugins.stremiosub)
                send("stremiosub", false);

            if (ModInit.conf.initPlugins.adminpanel)
                send("adminpanel", false);

            if (ModInit.conf.initPlugins.autotracks)
                send("autotracks", false);

            if (ModInit.conf.initPlugins.jackett)
                send("jackett", false);

            if (ModInit.conf.initPlugins.gst)
                send("gst", true);

            if (ModInit.conf.initPlugins.subsbridge)
                send("subsbridge", true);

            if (ModInit.conf.initPlugins.playerChoice)
                send("playerchoice", false);

            if (ModInit.conf.initPlugins.online)
                send("online", true);

            if (ModInit.conf.initPlugins.onlineCompact)
                send("online-compact", false);

            if (ModInit.conf.initPlugins.autoLandscape)
                send("auto-landscape", false);

            if (ModInit.conf.initPlugins.watch_together)
                send("watchtogether", false);

            if (adult && ModInit.conf.initPlugins.sisi)
            {
                send("sisi", true);
                send("startpage", false);
            }

            if (adult && ModInit.conf.initPlugins.sisiRestyle)
                send("sisi-restyle", false);

            if (ModInit.conf.initPlugins.sync)
            {
                send("sync-settings", false);
                send("sync", true);
            }

            if (ModInit.conf.initPlugins.timecode)
                send("timecode", true);

            if (ModInit.conf.initPlugins.bookmark)
                send("bookmark", true);

            if (ModInit.conf.initPlugins.torrserver)
                send("ts", true);

            if (ModInit.conf.initPlugins.backup)
                send("backup", true);

            if (ModInit.conf.customPlugins != null)
            {
                foreach (var p in ModInit.conf.customPlugins)
                {
                    if (p.status == 1)
                        plugins.Add($"\"{p.url}\"");
                }
            }

            if (ModInit.conf.initPlugins.vietnamese)
                send("vietnamese", false);
            #endregion

            string onjs = FileCache.ReadAllText($"{ModInit.modpath}/plugins/on.js", "on.js");
            if (string.IsNullOrEmpty(onjs))
                return BadRequest();

            if (onjs.Contains("{country}"))
                StatiCacheDisabled = true;

            sb = sb.Append(onjs)
                .Replace("{plugins}", plugins.Count == 0 ? string.Empty : string.Join(",", plugins))
                .Replace("{country}", requestInfo.Country ?? string.Empty)
                .Replace("{localhost}", host);

            return ContentTo(sb, "application/javascript; charset=utf-8");
        }
        finally
        {
            StringBuilderPool.Return(sb);
        }
    }
    #endregion

    #region privateinit.js
    [HttpGet]
    [Route("privateinit.js")]
    public ActionResult PrivateInit()
    {
        SetHeadersNoCache();

        var user = requestInfo.user;
        if (user == null || user.ban || DateTime.UtcNow > user.expires)
            return Content(string.Empty, "application/javascript; charset=utf-8");

        var sb = StringBuilderPool.Rent();

        try
        {
            string privateinit = FileCache.ReadAllText($"{ModInit.modpath}/plugins/privateinit.js", "privateinit.js");

            sb.Append(privateinit)
              .Replace("{country}", requestInfo.Country ?? string.Empty)
              .Replace("{localhost}", host)
              .Replace("{jachost}", ModInit.conf.initPlugins.jacred ? Regex.Replace(host, "^https?://", "") : "jac.red");

            return ContentTo(sb, "application/javascript; charset=utf-8");
        }
        finally
        {
            StringBuilderPool.Return(sb);
        }
    }
    #endregion

    #region telegram_auth_gate.js
    [HttpGet, AllowAnonymous, Staticache(manually: true)]
    [Route("telegram_auth_gate.js")]
    public ActionResult TelegramAuthGate()
    {
        SetHeadersNoCache();

        string gate = FileCache.ReadAllText($"{ModInit.modpath}/plugins/telegram_auth_gate.js", "telegram_auth_gate.js")
            .Replace("{country}", requestInfo.Country)
            .Replace("{localhost}", host);

        return ContentTo(gate, "application/javascript; charset=utf-8");
    }
    #endregion

    #region subfinder.js
    [HttpGet, AllowAnonymous, Staticache(manually: true)]
    [Route("subfinder.js")]
    public ActionResult SubFinderJs()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/subfinder.js", "subfinder.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }
    #endregion

    #region subsense.js
    [HttpGet, AllowAnonymous, Staticache(manually: true)]
    [Route("subsense.js")]
    public ActionResult SubSense()
    {
        SetHeadersNoCache();

        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/subsense.js", "subsense.js")
            .Replace("{localhost}", host);

        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("subtest.js")]
    public ActionResult SubTest()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/subtest.js", "subtest.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("adminpanel.js")]
    public ActionResult AdminPanelJs()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/adminpanel.js", "adminpanel.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("online-compact.js")]
    public ActionResult OnlineCompactJs()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/online-compact.js", "online-compact.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("sync-settings.js")]
    public ActionResult SyncSettingsJs()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/sync-settings.js", "sync-settings.js", saveCache: false);
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("auto-landscape.js")]
    public ActionResult AutoLandscapeJs()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/auto-landscape.js", "auto-landscape.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("autotracks.js")]
    public ActionResult AutoTracksJs()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/autotracks.js", "autotracks.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("vietnamese.js")]
    public ActionResult VietnameseJs()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/vietnamese.js", "vietnamese.js")
            .Replace("{localhost}", host);
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("lang/vi.js")]
    [Route("lampa-main/lang/vi.js")]
    public ActionResult VietnameseLang()
    {
        SetHeadersNoCache();
        string lang = FileCache.ReadAllText($"{ModInit.modpath}/lang/vi.js", "lang-vi.js");
        bool iife = string.Equals(HttpContext.Request.Query["iife"].ToString(), "1", StringComparison.OrdinalIgnoreCase);
        if (iife)
        {
            lang = Regex.Replace(lang, @"^\s*export\s+default\s*", "", RegexOptions.Multiline);
            lang = "window.LampaLangVi = " + lang.Trim().TrimEnd(';') + ";\n";
        }
        return ContentTo(lang, "application/javascript; charset=utf-8");
    }

    // Shared cookie jar so that Jackett session cookies (Set-Cookie on a /dl
    // redirect) survive the manual redirect chain below — trackers like nnmclub,
    // toloka and torrentgalaxy clones bounce through Jackett URLs that require the
    // session to be present, otherwise the final response is an HTML error page
    // instead of the .torrent and no magnet hash can be derived.
    private static readonly System.Net.CookieContainer JackettCookies = new();

    private static readonly System.Net.Http.HttpClient LocalJackettHttpClient = new(
        new System.Net.Http.SocketsHttpHandler
        {
            // Jackett intentionally redirects some /dl/ results to magnet:.
            // HttpClient cannot follow non-HTTP schemes, so inspect Location ourselves.
            AllowAutoRedirect = false,
            CookieContainer = JackettCookies,
            UseCookies = true,
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate,
            SslOptions = { RemoteCertificateValidationCallback = (sender, cert, chain, sslPolicyErrors) => true },
            MaxConnectionsPerServer = 32
        })
    {
        Timeout = TimeSpan.FromSeconds(45)
    };

    private (bool enabled, string apiKey, int port, bool proxyDownloads, string publicUrl) GetJackettConfig()
    {
        var root = JObject.Parse(ReadInitConfRaw());
        var section = root["Jackett"] as JObject;
        int port = section?.Value<int?>("port") ?? 9117;
        if (port < 1 || port > 65535)
            port = 9117;

        return (
            section?.Value<bool?>("enable") ?? false,
            section?.Value<string>("api_key")?.Trim() ?? string.Empty,
            port,
            section?.Value<bool?>("proxy_downloads") ?? true,
            section?.Value<string>("url")?.Trim() ?? string.Empty
        );
    }

    private static string EncodeJackettPath(string value)
        => Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static string DecodeJackettPath(string value)
    {
        string base64 = (value ?? string.Empty).Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - base64.Length % 4) % 4), '=');
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
    }

    private static readonly System.Threading.SemaphoreSlim JackettResolveSlots = new(6, 6);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> JackettMagnetCache = new();

    private async Task<(byte[] Torrent, string MagnetLocation, string Error)> FetchJackettTorrent(Uri link, string apiKey, int port)
    {
        var query = HttpUtility.ParseQueryString(link.Query);
        query.Remove("apikey");
        query["jackett_apikey"] = apiKey;
        string target = $"http://127.0.0.1:{port}{link.AbsolutePath}?{query}";

        // Many trackers (nnmclub, toloka, torrentgalaxy clone, …) make Jackett's
        // /dl/ answer with a 302 to the tracker's own http download URL (not a
        // magnet). Follow the redirect chain ourselves: a magnet: location wins,
        // an http(s) location is fetched (re-attaching the apikey while it still
        // points at local Jackett) until we land on the .torrent bytes.
        byte[] torrent = null;
        string current = target;

        for (int hop = 0; hop < 6; hop++)
        {
            using var response = await LocalJackettHttpClient.GetAsync(current, HttpContext.RequestAborted);

            if (response.Headers.Location is Uri location)
            {
                if (location.IsAbsoluteUri &&
                    location.Scheme.Equals("magnet", StringComparison.OrdinalIgnoreCase))
                {
                    return (null, location.OriginalString, null);
                }

                // Resolve relative redirects against the request that produced them.
                if (!location.IsAbsoluteUri)
                    location = new Uri(new Uri(current), location);

                if (location.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
                    location.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                {
                    string next = location.OriginalString;

                    // Keep the private apikey while bouncing inside local Jackett.
                    var redirHost = location.Host;
                    if (redirHost is "127.0.0.1" or "localhost")
                    {
                        var rq = HttpUtility.ParseQueryString(location.Query);
                        if (string.IsNullOrEmpty(rq["jackett_apikey"]) && string.IsNullOrEmpty(rq["apikey"]))
                        {
                            rq.Remove("apikey");
                            rq["jackett_apikey"] = apiKey;
                            next = $"{location.Scheme}://{location.Authority}{location.AbsolutePath}?{rq}";
                        }
                    }

                    current = next;
                    continue;
                }

                return (null, null, $"redirect to unsupported scheme {location.Scheme}");
            }

            if (!response.IsSuccessStatusCode)
                return (null, null, $"tracker HTTP {(int)response.StatusCode} at hop {hop}");

            torrent = await response.Content.ReadAsByteArrayAsync(HttpContext.RequestAborted);
            return (torrent, null, null);
        }

        return (null, null, "too many redirects (6 hops) without a .torrent response");
    }

    private async Task<(string Magnet, string Error)> ResolveJackettMagnet(Uri link, string apiKey, int port)
    {
        string cacheKey = link.PathAndQuery;
        if (JackettMagnetCache.TryGetValue(cacheKey, out string cached))
            return (cached, null);

        await JackettResolveSlots.WaitAsync(HttpContext.RequestAborted);
        try
        {
            var fetched = await FetchJackettTorrent(link, apiKey, port);

            if (!string.IsNullOrEmpty(fetched.MagnetLocation))
            {
                JackettMagnetCache.TryAdd(cacheKey, fetched.MagnetLocation);
                return (fetched.MagnetLocation, null);
            }

            byte[] torrent = fetched.Torrent;
            if (torrent == null)
                return (null, fetched.Error);

            // Older/custom Jackett builds can return the magnet as a plain body
            // instead of a redirect.
            if (torrent.AsSpan().StartsWith("magnet:"u8))
            {
                string bodyMagnet = Encoding.UTF8.GetString(torrent).Trim();
                JackettMagnetCache.TryAdd(cacheKey, bodyMagnet);
                return (bodyMagnet, null);
            }

            string magnet = TorrentToMagnet(torrent);
            if (!string.IsNullOrEmpty(magnet))
            {
                JackettMagnetCache.TryAdd(cacheKey, magnet);
                return (magnet, null);
            }

            // Not a valid bencode torrent: usually an HTML error/login page from
            // the tracker (session expired, tracker login not configured in Jackett).
            string snippet = Encoding.UTF8.GetString(torrent, 0, Math.Min(torrent.Length, 200))
                .Replace('\r', ' ').Replace('\n', ' ').Trim();
            return (null, $"tracker did not return a .torrent (got {torrent.Length} bytes: {snippet})");
        }
        catch (System.Exception ex)
        {
            return (null, "exception: " + ex.Message.Replace('\n', ' ').Replace('\r', ' '));
        }
        finally
        {
            JackettResolveSlots.Release();
        }
    }

    private static string TorrentToMagnet(byte[] torrent)
    {
        if (torrent == null || torrent.Length < 16 || torrent[0] != (byte)'d')
            return null;

        int position = 1;
        int infoStart = -1;
        int infoEnd = -1;
        var trackers = new HashSet<string>(StringComparer.Ordinal);

        while (position < torrent.Length && torrent[position] != (byte)'e')
        {
            if (!TryReadBencodeString(torrent, ref position, out int keyStart, out int keyLength))
                return null;

            string key = Encoding.UTF8.GetString(torrent, keyStart, keyLength);
            int valueStart = position;

            if (key == "announce")
            {
                if (!TryReadBencodeString(torrent, ref position, out int trackerStart, out int trackerLength))
                    return null;

                string tracker = Encoding.UTF8.GetString(torrent, trackerStart, trackerLength);
                if (Uri.TryCreate(tracker, UriKind.Absolute, out _))
                    trackers.Add(tracker);
            }
            else if (key == "announce-list")
            {
                if (!CollectBencodeStrings(torrent, ref position, trackers, 0))
                    return null;
            }
            else
            {
                if (!SkipBencodeValue(torrent, ref position, 0))
                    return null;

                if (key == "info")
                {
                    infoStart = valueStart;
                    infoEnd = position;
                }
            }
        }

        if (infoStart < 0 || infoEnd <= infoStart)
            return null;

        byte[] hash = System.Security.Cryptography.SHA1.HashData(torrent.AsSpan(infoStart, infoEnd - infoStart));
        var magnet = new StringBuilder("magnet:?xt=urn:btih:").Append(Convert.ToHexString(hash).ToLowerInvariant());
        foreach (string tracker in trackers)
            magnet.Append("&tr=").Append(HttpUtility.UrlEncode(tracker));

        return magnet.ToString();
    }

    private static bool TryReadBencodeString(byte[] data, ref int position, out int start, out int length)
    {
        start = 0;
        length = 0;
        if (position >= data.Length || data[position] < (byte)'0' || data[position] > (byte)'9')
            return false;

        long value = 0;
        while (position < data.Length && data[position] >= (byte)'0' && data[position] <= (byte)'9')
        {
            value = value * 10 + data[position++] - (byte)'0';
            if (value > int.MaxValue)
                return false;
        }

        if (position >= data.Length || data[position++] != (byte)':')
            return false;

        if (value < 0 || position + value > data.Length)
            return false;

        start = position;
        length = (int)value;
        position += length;
        return true;
    }

    private static bool SkipBencodeValue(byte[] data, ref int position, int depth)
    {
        if (depth > 128 || position >= data.Length)
            return false;

        byte token = data[position];
        if (token >= (byte)'0' && token <= (byte)'9')
            return TryReadBencodeString(data, ref position, out _, out _);

        if (token == (byte)'i')
        {
            position++;
            while (position < data.Length && data[position] != (byte)'e')
                position++;
            return position < data.Length && data[position++] == (byte)'e';
        }

        if (token != (byte)'l' && token != (byte)'d')
            return false;

        bool dictionary = token == (byte)'d';
        position++;
        while (position < data.Length && data[position] != (byte)'e')
        {
            if (dictionary && !TryReadBencodeString(data, ref position, out _, out _))
                return false;
            if (!SkipBencodeValue(data, ref position, depth + 1))
                return false;
        }

        return position < data.Length && data[position++] == (byte)'e';
    }

    private static bool CollectBencodeStrings(byte[] data, ref int position, HashSet<string> values, int depth)
    {
        if (depth > 16 || position >= data.Length)
            return false;

        if (data[position] >= (byte)'0' && data[position] <= (byte)'9')
        {
            if (!TryReadBencodeString(data, ref position, out int start, out int length))
                return false;
            string value = Encoding.UTF8.GetString(data, start, length);
            if (Uri.TryCreate(value, UriKind.Absolute, out _))
                values.Add(value);
            return true;
        }

        if (data[position] != (byte)'l')
            return SkipBencodeValue(data, ref position, depth);

        position++;
        while (position < data.Length && data[position] != (byte)'e')
        {
            if (!CollectBencodeStrings(data, ref position, values, depth + 1))
                return false;
        }
        return position < data.Length && data[position++] == (byte)'e';
    }

    [HttpGet, AllowAnonymous]
    [Route("jackett/resolve")]
    public async Task<IActionResult> JackettResolve(string token)
    {
        SetHeadersNoCache();

        try
        {
            var config = GetJackettConfig();
            if (!config.enabled || string.IsNullOrEmpty(config.apiKey))
                return StatusCode(503, new { error = "Jackett is disabled or api_key is empty" });

            string path = DecodeJackettPath(token);
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("/dl/", StringComparison.OrdinalIgnoreCase) ||
                !Uri.TryCreate($"http://127.0.0.1:{config.port}{path}", UriKind.Absolute, out var source))
            {
                return BadRequest(new { error = "Invalid Jackett download token" });
            }

            var resolved = await ResolveJackettMagnet(source, config.apiKey, config.port);
            if (string.IsNullOrWhiteSpace(resolved.Magnet))
            {
                Serilog.Log.Warning("Jackett resolve failed for {Path}: {Error}", source.PathAndQuery, resolved.Error);
                return StatusCode(502, new { error = "Jackett could not resolve this torrent to a magnet", detail = resolved.Error });
            }

            return Ok(new { magnet = resolved.Magnet });
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { error = ex.Message });
        }
    }

    [HttpGet, AllowAnonymous]
    [Route("jackett/api/v2.0/indexers/all/results")]
    public async Task<IActionResult> JackettResults()
    {
        SetHeadersNoCache();

        try
        {
            var config = GetJackettConfig();
            if (!config.enabled || string.IsNullOrEmpty(config.apiKey))
                return StatusCode(503, new { error = "Jackett is disabled or api_key is empty" });

            var query = HttpUtility.ParseQueryString(HttpContext.Request.QueryString.Value ?? string.Empty);
            query["apikey"] = config.apiKey;
            string target = $"http://127.0.0.1:{config.port}/api/v2.0/indexers/all/results?{query}";

            using var upstream = await LocalJackettHttpClient.GetAsync(target, HttpContext.RequestAborted);
            string body = await upstream.Content.ReadAsStringAsync(HttpContext.RequestAborted);
            if (!upstream.IsSuccessStatusCode)
                return StatusCode((int)upstream.StatusCode, body);

            var payload = JObject.Parse(body);
            if (config.proxyDownloads && payload["Results"] is JArray results)
            {
                foreach (JObject result in results.OfType<JObject>())
                {
                    string link = result.Value<string>("Link");
                    if (string.IsNullOrWhiteSpace(link))
                        continue;

                    link = link.Replace("&amp;", "&", StringComparison.OrdinalIgnoreCase);
                    if (!Uri.TryCreate(link, UriKind.Absolute, out var linkUri) &&
                        !Uri.TryCreate($"http://127.0.0.1:{config.port}/{link.TrimStart('/')}", UriKind.Absolute, out linkUri))
                    {
                        continue;
                    }

                    if (linkUri.AbsolutePath.StartsWith("/dl/", StringComparison.OrdinalIgnoreCase))
                    {
                        var linkQuery = HttpUtility.ParseQueryString(linkUri.Query);
                        linkQuery.Remove("apikey");
                        linkQuery.Remove("jackett_apikey");
                        string path = linkUri.AbsolutePath + (linkQuery.Count > 0 ? $"?{linkQuery}" : string.Empty);
                        result["Link"] = $"{host}/jackett/download?token={EncodeJackettPath(path)}";
                    }
                }
            }

            return Content(payload.ToString(Formatting.None), "application/json; charset=utf-8");
        }
        catch (TaskCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested == false)
        {
            return StatusCode(504, new { error = "Jackett search timeout" });
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { error = ex.Message });
        }
    }

    [HttpGet, AllowAnonymous]
    [Route("jackett/download")]
    public async Task<IActionResult> JackettDownload(string token)
    {
        SetHeadersNoCache();

        try
        {
            var config = GetJackettConfig();
            if (!config.enabled || string.IsNullOrEmpty(config.apiKey))
                return StatusCode(503, "Jackett is disabled or api_key is empty");

            string path = DecodeJackettPath(token);
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("/dl/", StringComparison.OrdinalIgnoreCase) ||
                !Uri.TryCreate($"http://127.0.0.1:{config.port}{path}", UriKind.Absolute, out var source))
            {
                return BadRequest("Only Jackett /dl/ paths are accepted");
            }

            // Never fetch a client-supplied authority. Rebuild the URL on local
            // Jackett and inject the private API key server-side. Follow the full
            // /dl/ redirect chain (with the shared cookie jar) ourselves.
            var fetched = await FetchJackettTorrent(source, config.apiKey, config.port);

            // A magnet redirect cannot be served as a .torrent file download.
            if (!string.IsNullOrEmpty(fetched.MagnetLocation))
                return StatusCode(409, new { error = "This result is a magnet link; use jackett/resolve", magnet = fetched.MagnetLocation });

            if (fetched.Torrent == null)
                return StatusCode(502, new { error = "Jackett could not download this torrent", detail = fetched.Error });

            byte[] torrent = fetched.Torrent;
            if (torrent.Length < 16 || torrent[0] != (byte)'d' || torrent.AsSpan().IndexOf("4:info"u8) < 0)
                return StatusCode(502, "Jackett returned a non-torrent response");

            return File(torrent, "application/x-bittorrent", "jackett.torrent");
        }
        catch (TaskCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested == false)
        {
            return StatusCode(504, "Jackett torrent download timeout");
        }
        catch (Exception ex)
        {
            return StatusCode(502, ex.Message);
        }
    }

    [HttpGet, AllowAnonymous]
    [Route("jackett.js")]
    public ActionResult JackettJs()
    {
        SetHeadersNoCache();

        try
        {
            var config = GetJackettConfig();
            if (!config.enabled || string.IsNullOrEmpty(config.apiKey))
                return Content("// Jackett integration is disabled or api_key is empty.\n", "application/javascript; charset=utf-8");

            string url = config.proxyDownloads ? $"{host}/jackett" : config.publicUrl;
            if (string.IsNullOrEmpty(url))
                url = new UriBuilder("http", HttpContext.Request.Host.Host, config.port).Uri.GetLeftPart(UriPartial.Authority);

            string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/jackett.js", "jackett.js")
                .Replace("__JACKETT_URL__", JsonConvert.SerializeObject(url))
                .Replace("__JACKETT_API_KEY__", JsonConvert.SerializeObject(config.proxyDownloads ? "lampac-proxy" : config.apiKey));

            return ContentTo(plugin, "application/javascript; charset=utf-8");
        }
        catch (Exception ex)
        {
            return Content($"// Invalid Jackett configuration: {ex.Message.Replace("\n", " ").Replace("\r", " ")}\n", "application/javascript; charset=utf-8");
        }
    }

    [HttpGet, AllowAnonymous]
    [Route("stremiosub.js")]
    public ActionResult StremioSub()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/stremiosub.js", "stremiosub.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("stremiosub-mx.js")]
    public ActionResult StremioSubMx()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/stremiosub-mx.js", "stremiosub-mx.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("aioeppick.js")]
    public ActionResult AioEpPick()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/aioeppick.js", "aioeppick.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("aioeppick2.js")]
    public ActionResult AioEpPick2()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/aioeppick2.js", "aioeppick2.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("torboxeppick.js")]
    public ActionResult TorBoxEpPick()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/torboxeppick.js", "torboxeppick.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("colehubeppick.js")]
    public ActionResult ColeHubEpPick()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/colehubeppick.js", "colehubeppick.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("torfasteppick.js")]
    public ActionResult TorFastEpPick()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/torfasteppick.js", "torfasteppick.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    [HttpGet, AllowAnonymous]
    [Route("javdbeppick.js")]
    public ActionResult JavdbEpPick()
    {
        SetHeadersNoCache();
        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/javdbeppick.js", "javdbeppick.js");
        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }

    // MX Bridge relay: plugin day sub tim duoc len server truoc, app bridge
    // lay ve khi nhan intent video-only (khong cho menu hien sau MX).
    sealed class MxOffer
    {
        public string Video;
        public string Title;
        public List<string> Subs = new();
        public DateTime Expires;
    }

    static readonly Dictionary<string, MxOffer> MxOffers = new();
    static readonly object MxOffersLock = new();

    [HttpPost, AllowAnonymous]
    [Route("mxbridge/offer")]
    public ActionResult MxOfferPost([FromBody] System.Text.Json.JsonElement body)
    {
        try
        {
            string video = body.TryGetProperty("video", out var v) ? v.GetString() : null;
            if (string.IsNullOrWhiteSpace(video))
                return Content("{\"ok\":false}", "application/json; charset=utf-8");

            string title = body.TryGetProperty("title", out var t) ? (t.GetString() ?? "") : "";
            var subs = new List<string>();
            if (body.TryGetProperty("subs", out var s) && s.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var item in s.EnumerateArray())
                {
                    string u = item.ValueKind == System.Text.Json.JsonValueKind.String
                        ? item.GetString()
                        : (item.TryGetProperty("url", out var su) ? su.GetString() : null);
                    if (!string.IsNullOrWhiteSpace(u) && (u.StartsWith("http://") || u.StartsWith("https://")))
                        subs.Add(u);
                    if (subs.Count >= 10)
                        break;
                }
            }

            lock (MxOffersLock)
            {
                foreach (var k in MxOffers.Where(kv => kv.Value.Expires < DateTime.UtcNow).Select(kv => kv.Key).ToList())
                    MxOffers.Remove(k);
                while (MxOffers.Count >= 20)
                    MxOffers.Remove(MxOffers.OrderBy(kv => kv.Value.Expires).First().Key);
                MxOffers[video] = new MxOffer { Video = video, Title = title, Subs = subs, Expires = DateTime.UtcNow.AddMinutes(3) };
            }

            return Content("{\"ok\":true}", "application/json; charset=utf-8");
        }
        catch
        {
            return Content("{\"ok\":false}", "application/json; charset=utf-8");
        }
    }

    [HttpGet, AllowAnonymous]
    [Route("mxbridge/offer")]
    public ActionResult MxOfferGet(string video)
    {
        MxOffer found = null;
        lock (MxOffersLock)
        {
            if (!string.IsNullOrWhiteSpace(video) && MxOffers.TryGetValue(video, out var exact) && exact.Expires >= DateTime.UtcNow)
                found = exact;
            else
                found = MxOffers.Values.Where(o => o.Expires >= DateTime.UtcNow).OrderByDescending(o => o.Expires).FirstOrDefault();
        }

        if (found == null)
            return Content("{\"ok\":false}", "application/json; charset=utf-8");

        return Content(JsonConvert.SerializeObject(new { ok = true, video = found.Video, title = found.Title, subs = found.Subs }), "application/json; charset=utf-8");
    }

    // Server-side fetcher cho SubSense: trình duyệt bị chặn CORS khi tải file
    // phụ đề trực tiếp từ các nguồn như OpenSubtitles, nên tải qua server.
    private static readonly System.Net.Http.HttpClient SubSenseHttpClient = CreateSubSenseHttpClient();

    private static System.Net.Http.HttpClient CreateSubSenseHttpClient()
    {
        var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) SubSense/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        return client;
    }

    [HttpGet, AllowAnonymous]
    [Route("subsense/file")]
    public async Task<IActionResult> SubSenseFile(string url)
    {
        SetHeadersNoCache();

        if (string.IsNullOrWhiteSpace(url) || !Regex.IsMatch(url, "^https?://", RegexOptions.IgnoreCase))
            return BadRequest();

        try
        {
            var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Referer", "https://dl.opensubtitles.org/");
            req.Headers.TryAddWithoutValidation("Accept", "*/*");

            using var resp = await SubSenseHttpClient.SendAsync(req, System.Net.Http.HttpCompletionOption.ResponseHeadersRead);

            if (!resp.IsSuccessStatusCode)
                return StatusCode((int)resp.StatusCode);

            var data = new IO.MemoryStream();
            await resp.Content.CopyToAsync(data);

            if (data.Length > 50 * 1024 * 1024)
                return BadRequest("file too large");

            data.Position = 0;
            string contentType = resp.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
            return File(data, contentType);
        }
        catch
        {
            return StatusCode(502);
        }
    }
    #endregion

    #region dorama.js
    [HttpGet, AllowAnonymous, Staticache(manually: true)]
    [Route("dorama.js")]
    [Route("dorama/js/{token}")]
    public ActionResult Dorama(string token)
    {
        SetHeadersNoCache();

        string plugin = FileCache.ReadAllText($"{ModInit.modpath}/plugins/dorama.js", "dorama.js")
            .Replace("{localhost}", host)
            .Replace("{token}", HttpUtility.UrlEncode(token ?? string.Empty));

        return ContentTo(plugin, "application/javascript; charset=utf-8");
    }
    #endregion

    #region subfinder.js
    private static readonly System.Net.Http.HttpClient SubFinderHttpClient = new System.Net.Http.HttpClient
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    static ApiController()
    {
        SubFinderHttpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) SubFinder/1.0");
        SubFinderHttpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    private static string ReadInitConfRaw()
    {
        try { return System.IO.File.ReadAllText("init.conf", System.Text.Encoding.UTF8); }
        catch { return "{}"; }
    }

    private string GetSubdlApiKey()
    {
        try
        {
            var root = Newtonsoft.Json.Linq.JObject.Parse(ReadInitConfRaw());
            var sf = root["SubFinder"] as Newtonsoft.Json.Linq.JObject;
            return sf?["subdl_api_key"]?.ToString() ?? string.Empty;
        }
        catch { }
        return string.Empty;
    }

    private string GetSubsourceApiKey()
    {
        try
        {
            var root = Newtonsoft.Json.Linq.JObject.Parse(ReadInitConfRaw());
            var sf = root["SubFinder"] as Newtonsoft.Json.Linq.JObject;
            return sf?["subsource_api_key"]?.ToString() ?? string.Empty;
        }
        catch { }
        return string.Empty;
    }

    [HttpGet, AllowAnonymous]
    [Route("subfinder/search")]
    public async Task<IActionResult> SubFinderSearch(string q, string query, string type, int? season, int? episode, string languages)
    {
        SetHeadersNoCache();

        var apiKey = GetSubdlApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            return Ok(new { subtitles = Array.Empty<object>(), error = "subdl_api_key not configured" });

        // Accept both 'q' (SubDL native) and 'query' (from plugin fallback)
        var searchQuery = !string.IsNullOrWhiteSpace(q) ? q : query;
        if (string.IsNullOrWhiteSpace(searchQuery))
            return Ok(new { subtitles = Array.Empty<object>(), error = "no search query" });

        try
        {
            // Step 1: search movie to get sd_id
            var searchUrl = $"https://api.subdl.com/api/v2/movies/search?q={Uri.EscapeDataString(searchQuery)}&type={type ?? "movie"}&limit=1";
            var searchReq = new System.Net.Http.HttpRequestMessage(new System.Net.Http.HttpMethod("GET"), searchUrl);
            searchReq.Headers.TryAddWithoutValidation("Authorization", $"Bearer {apiKey}");
            using var searchResp = await SubFinderHttpClient.SendAsync(searchReq);
            var searchBody = await searchResp.Content.ReadAsStringAsync();
            var searchRoot = Newtonsoft.Json.Linq.JObject.Parse(searchBody);
            var searchResults = searchRoot["results"] as Newtonsoft.Json.Linq.JArray;
            if (searchResults == null || searchResults.Count == 0)
                return Ok(new { subtitles = Array.Empty<object>(), error = "movie not found" });
            var sdId = searchResults[0]["sd_id"]?.ToString();
            if (string.IsNullOrWhiteSpace(sdId))
                return Ok(new { subtitles = Array.Empty<object>(), error = "no sd_id" });

            // Step 2: search subtitles using sd_id
            var url = $"https://api.subdl.com/api/v2/subtitles/search?sd_id={sdId}&unpack=1";
            if (season.HasValue) url += $"&season={season}";
            if (episode.HasValue) url += $"&episode={episode}";
            if (!string.IsNullOrWhiteSpace(languages)) url += $"&languages={languages}";
            else url += "&languages=vi";

            var req = new System.Net.Http.HttpRequestMessage(new System.Net.Http.HttpMethod("GET"), url);
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {apiKey}");

            using var resp = await SubFinderHttpClient.SendAsync(req);
            var body = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
                return Content(body, "application/json");

            var root = Newtonsoft.Json.Linq.JObject.Parse(body);
            var result = new List<object>();

            if (root["subtitles"] is Newtonsoft.Json.Linq.JArray subsArr)
            {
                foreach (Newtonsoft.Json.Linq.JObject sub in subsArr)
                {
                    var releaseName = sub["release_name"]?.ToString() ?? sub["filename"]?.ToString() ?? string.Empty;
                    var lang = sub["lang"]?.ToString() ?? sub["language"]?.ToString() ?? string.Empty;
                    var format = "unknown";

                    // Prefer unpack_files (individual .srt) over zip URL
                    var unpackFiles = sub["unpack_files"] as JArray;
                    if (unpackFiles != null && unpackFiles.Count > 0)
                    {
                        foreach (JObject uf in unpackFiles)
                        {
                            var ufUrl = uf["url"]?.ToString() ?? string.Empty;
                            if (!string.IsNullOrWhiteSpace(ufUrl) && ufUrl.StartsWith("/"))
                                ufUrl = "https://dl.subdl.com" + ufUrl;
                            var ufFormat = uf["format"]?.ToString() ?? "srt";
                            if (!string.IsNullOrWhiteSpace(ufUrl))
                                result.Add(new { url = ufUrl, label = releaseName, lang = lang, format = ufFormat });
                        }
                    }
                    else
                    {
                        // Fallback to zip URL
                        var subUrl = sub["url"]?.ToString() ?? sub["download_link"]?.ToString() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(subUrl) && subUrl.StartsWith("/"))
                            subUrl = "https://dl.subdl.com" + subUrl;
                        if (!string.IsNullOrWhiteSpace(subUrl))
                            result.Add(new { url = subUrl, label = releaseName, lang = lang, format = "zip" });
                    }
                }
            }

            return Ok(new { subtitles = result });
        }
        catch (Exception ex)
        {
            return Ok(new { subtitles = Array.Empty<object>(), error = ex.Message });
        }
    }

    [HttpGet, AllowAnonymous]
    [Route("subfinder/search-source")]
    public async Task<IActionResult> SubFinderSearchSource(string imdb, string query, string type, int? season, int? episode, string languages)
    {
        SetHeadersNoCache();

        var apiKey = GetSubsourceApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            return Ok(new { subtitles = Array.Empty<object>(), error = "subsource_api_key not configured" });

        try
        {
            var searchVal = !string.IsNullOrWhiteSpace(imdb) ? imdb : query;
            if (string.IsNullOrWhiteSpace(searchVal))
                return Ok(new { subtitles = Array.Empty<object>(), error = "no search value" });

            var url = $"https://api.subsource.net/api/getMovie?type={(type == "tv" ? "tv" : "movie")}&imdb={Uri.EscapeDataString(searchVal)}";
            if (season.HasValue) url += $"&season={season}";
            if (episode.HasValue) url += $"&episode={episode}";

            var req = new System.Net.Http.HttpRequestMessage(new System.Net.Http.HttpMethod("GET"), url);
            req.Headers.TryAddWithoutValidation("X-API-Key", apiKey);

            using var resp = await SubFinderHttpClient.SendAsync(req);
            var body = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
                return Ok(new { subtitles = Array.Empty<object>(), error = $"SubSource HTTP {resp.StatusCode}" });

            var root = Newtonsoft.Json.Linq.JObject.Parse(body);
            var result = new List<object>();

            if (root["subs"] is Newtonsoft.Json.Linq.JArray subsArr)
            {
                foreach (Newtonsoft.Json.Linq.JObject sub in subsArr)
                {
                    var subUrl = sub["url"]?.ToString() ?? string.Empty;
                    var releaseName = sub["release"]?.ToString() ?? string.Empty;
                    var lang = sub["lang"]?.ToString() ?? string.Empty;

                    if (!string.IsNullOrWhiteSpace(languages) && !string.IsNullOrWhiteSpace(lang))
                    {
                        var langLower = lang.ToLower();
                        var langs = languages.ToLower().Split(',');
                        bool langMatch = false;
                        foreach (var langItem in langs) { if (langLower.Contains(langItem.Trim())) { langMatch = true; break; } }
                        if (!langMatch) continue;
                    }

                    if (!string.IsNullOrWhiteSpace(subUrl))
                        result.Add(new { url = subUrl, label = releaseName, lang = lang });
                }
            }

            return Ok(new { subtitles = result });
        }
        catch (Exception ex)
        {
            return Ok(new { subtitles = Array.Empty<object>(), error = ex.Message });
        }
    }

    [HttpGet, AllowAnonymous]
    [Route("subfinder/file")]
    public async Task<IActionResult> SubFinderFile(string url)
    {
        SetHeadersNoCache();

        if (string.IsNullOrWhiteSpace(url) || !Regex.IsMatch(url, "^https?://", RegexOptions.IgnoreCase))
            return BadRequest();

        try
        {
            var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Referer", "https://subdl.com/");
            req.Headers.TryAddWithoutValidation("Accept", "*/*");
            using var resp = await SubFinderHttpClient.SendAsync(req, System.Net.Http.HttpCompletionOption.ResponseHeadersRead);
            if (!resp.IsSuccessStatusCode)
                return StatusCode((int)resp.StatusCode);

            var data = new IO.MemoryStream();
            await resp.Content.CopyToAsync(data);

            if (data.Length > 50 * 1024 * 1024)
                return BadRequest("file too large");

            data.Position = 0;
            string contentType = resp.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
            return File(data, contentType);
        }
        catch
        {
            return StatusCode(502);
        }
    }
    #endregion
}
