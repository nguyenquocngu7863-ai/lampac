using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace SexPorno;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("sexporno", conf, "sexporno")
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
        conf = ModuleInvoke.Init("SexPorno", new SisiSettings("SexPorno", SexPornoTo.SiteHost)
        {
            displayindex = 69,
            // Host chinh sexporno.pics redirect detail sang mirror (sexporno6.site).
            // Stream: vc.pckcdn.net 302 -> s8/s9.pckcdn.net (trong module da resolve sang URL CDN cuoi,
            // mp4 206 khong can Referer). Bat streamproxy de player app luon nhan /proxy/<hash>.mp4
            // (URL CDN truc tiep tu trinh duyet Chrome cua splay hay bi Format error).
            streamproxy = true
        });
    }
}
