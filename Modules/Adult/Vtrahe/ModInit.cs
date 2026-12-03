using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;
namespace Vtrahe;
public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;
    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("vtrahe", conf, "vtrahe")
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
        conf = ModuleInvoke.Init("Vtrahe", new SisiSettings("Vtrahe", "https://x.vtrahe.io")
        {
            displayindex = 31
        });
    }
}
