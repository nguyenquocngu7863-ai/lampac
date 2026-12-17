using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Porno365;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("porno365", conf, "porno365")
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
        conf = ModuleInvoke.Init("Porno365", new SisiSettings("Porno365", "https://porno365x.blue")
        {
            displayindex = 56,
            // CDN cdnv365 tra 301 (doi host) nen Chrome MEDIA_ELEMENT_ERROR khi doc truc tiep.
            // Proxy bóc chuỗi redirect roi tra 200/206.
            streamproxy = true
        });
    }
}
