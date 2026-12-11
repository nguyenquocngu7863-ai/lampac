using Microsoft.AspNetCore.Http;
using Shared;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Xozilla;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;
    public static string modpath;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("Xozilla", conf, "xozilla")
        };
    }

    public void Loaded(InitspaceModel baseconf)
    {
        modpath = baseconf.path;
        updateConf();
        EventListener.UpdateInitFile += updateConf;
    }

    public void Dispose()
    {
        EventListener.UpdateInitFile -= updateConf;
    }

    void updateConf()
    {
        conf = ModuleInvoke.Init("Xozilla", new SisiSettings("Xozilla", "https://www.xozilla.com")
        {
            displayindex = 215,
            streamproxy = true,
            httpversion = 1,
            rch_access = "apk",
            stream_access = "apk",
            // KHONG gui Referer khi tai mp4: origin tra 403 voi Referer la host Lampac
            headers_stream = HeadersModel.Init(
                ("User-Agent", XozillaTo.ChromeUA)
            ).ToDictionary(),
            headers_image = HeadersModel.Init(
                ("User-Agent", XozillaTo.ChromeUA),
                ("Referer", "https://www.xozilla.com/")
            ).ToDictionary()
        });
    }
}
