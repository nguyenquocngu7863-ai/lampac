using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace AdultMix;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("Tổng hợp 18+", conf, "mix")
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
        conf = ModuleInvoke.Init("AdultMix", new SisiSettings("Tổng hợp 18+", "http://127.0.0.1:9118")
        {
            spider = false,
            displayindex = 0,
            rch_access = "apk,cors",
            stream_access = "apk,cors,web",
            kit = false,
            rhub = false,
            streamproxy = false
        });

        conf.kit = false;
        conf.rhub = false;
        conf.streamproxy = false;
    }
}
