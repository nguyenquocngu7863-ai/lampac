using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Porndig;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("porndig", conf, "porndig")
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
        conf = ModuleInvoke.Init("Porndig", new SisiSettings("Porndig", PorndigTo.SiteHost)
        {
            displayindex = 72,
            // video-cdn.porndig.com mp4 co md5+expires (~3h), 206 truc tiep. De streamproxy=false:
            // URL CDN het han sau 3h -> vidosik cache 30 phut, fetch lai detail de lay URL moi.
            // Neu player Android khong phat truc tiep duoc (Referer/Host) -> bat streamproxy.
            streamproxy = false
        });
    }
}
