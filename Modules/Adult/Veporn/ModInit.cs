using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Veporn;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("veporn", conf, "veporn")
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
        conf = ModuleInvoke.Init("Veporn", new SisiSettings("Veporn", "https://veporn.com")
        {
            displayindex = 69,
            // contentUrl -> cdn.veporn.com/...mp4 tra 206 truc tiep (khong 302).
            streamproxy = true,
            headers_stream = HeadersModel.Init(
                ("User-Agent", VepornTo.ChromeUA),
                ("Referer", "https://veporn.com/")
            ).ToDictionary(),
            headers_image = HeadersModel.Init(
                ("User-Agent", VepornTo.ChromeUA),
                ("Referer", "https://veporn.com/")
            ).ToDictionary()
        });
    }
}
