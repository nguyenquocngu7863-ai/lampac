using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace OMGJAV;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;
    public static string modpath;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("OMGJAV", conf, "omgjav")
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
        // omgjav.com: Astro static, listing cursor-based, video la HLS cua CDN rieng
        // (b6.<ip>.xyz) — CDN bat buoc Referer omgjav -> phai di qua streamproxy.
        conf = ModuleInvoke.Init("OMGJAV", new SisiSettings("OMGJAV", OmgjavTo.SiteHost)
        {
            displayindex = 41,
            streamproxy = true,
            httpversion = 1,
            httptimeout = 20,
            rch_access = "apk",
            stream_access = "apk",
            headers_stream = HeadersModel.Init(
                ("User-Agent", OmgjavTo.ChromeUA),
                ("Referer", OmgjavTo.SiteHost + "/")
            ).ToDictionary(),
            headers_image = HeadersModel.Init(
                ("User-Agent", OmgjavTo.ChromeUA),
                ("Referer", OmgjavTo.SiteHost + "/")
            ).ToDictionary()
        });
    }
}
