using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace JAVGG;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;
    public static string modpath;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("JAVGG", conf, "javgg")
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
        // javgg.com: KVS tube, HTML server-side; stream la mp4 truc tiep
        // (get_file co v-acctoken gan IP/UA) -> phai di qua streamproxy.
        conf = ModuleInvoke.Init("JAVGG", new SisiSettings("JAVGG", JavggTo.SiteHost)
        {
            displayindex = 42,
            streamproxy = true,
            httpversion = 1,
            httptimeout = 20,
            rch_access = "apk",
            stream_access = "apk",
            headers_stream = HeadersModel.Init(
                ("User-Agent", JavggTo.ChromeUA),
                ("Referer", JavggTo.SiteHost + "/")
            ).ToDictionary(),
            headers_image = HeadersModel.Init(
                ("User-Agent", JavggTo.ChromeUA),
                ("Referer", JavggTo.SiteHost + "/")
            ).ToDictionary()
        });
    }
}
