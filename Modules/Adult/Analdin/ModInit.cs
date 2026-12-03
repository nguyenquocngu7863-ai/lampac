using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
namespace Analdin;
public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;
    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("analdin", conf, "analdin")
        };
    }
    public void Loaded(InitspaceModel baseconf)
    {
        updateConf();
        EventListener.UpdateInitFile += updateConf;

        // Warm browser headful chạy NỀN (KHÔNG block Loaded: block async ở startup gây deadlock).
        // Fetch có retry page để chịu race lúc Chrome đang launch.
        _ = Task.Run(async () =>
        {
            try
            {
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
                    Environment.SetEnvironmentVariable("DISPLAY", "127.0.0.1:1");

                Shared.PlaywrightCore.Chromium.HeadlessOverride = false;
                try { await Shared.PlaywrightCore.Chromium.CreateAsync(); }
                finally { Shared.PlaywrightCore.Chromium.HeadlessOverride = null; }
            }
            catch { }
        });
    }
    public void Dispose()
    {
        EventListener.UpdateInitFile -= updateConf;
    }
    void updateConf()
    {
        conf = ModuleInvoke.Init("Analdin", new SisiSettings("Analdin", "https://www.analdin.com")
        {
            displayindex = 32,
            // CDN get_file bắt buộc Referer/Origin trang site — thiếu là 403
            headers_stream = HeadersModel.Init(Http.defaultFullHeaders,
                ("Referer", "https://www.analdin.com/"),
                ("Origin", "https://www.analdin.com")
            ).ToDictionary()
        });
    }
}
