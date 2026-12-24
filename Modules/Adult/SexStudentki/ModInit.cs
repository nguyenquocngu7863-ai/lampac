using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace SexStudentki;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("sexstudentki", conf, "sexstudentki")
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
        conf = ModuleInvoke.Init("SexStudentki", new SisiSettings("Sex Studentki", SexStudentkiTo.SiteHost)
        {
            displayindex = 109,
            // MP4 tren studentki.cloud (md5+expires ~3h) — 206 truc tiep khi co Referer.
            // Bat streamproxy de client khong can Referer; token het han -> /video.mp4 resolve lai.
            streamproxy = true
        });
    }
}
