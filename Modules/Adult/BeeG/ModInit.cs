using Microsoft.AspNetCore.Http;
using Shared;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace BeeG;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("Beeg", conf, "beeg")
        };
    }

    public void Loaded(InitspaceModel baseconf)
    {
        updateConf();
        EventListener.UpdateInitFile += updateConf;
    }

    public void Dispose()
    {
        EventListener.UpdateInitFile -= updateConf;
    }

    void updateConf()
    {
        conf = ModuleInvoke.Init("BeeG", new SisiSettings("Beeg", "https://beeg.com")
        {
            displayindex = 30,
            streamproxy = true,
            stream_access = "apk",
            rch_access = "apk",
            headers_stream = HeadersModel.Init(
                ("User-Agent", BeeGTo.ChromeUA),
                ("Referer", "https://beeg.com/")
            ).ToDictionary(),
            headers_image = HeadersModel.Init(
                ("User-Agent", BeeGTo.ChromeUA),
                ("Referer", "https://beeg.com/")
            ).ToDictionary()
        });
    }
}
