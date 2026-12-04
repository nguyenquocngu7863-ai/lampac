using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace PornoAkt;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("pornoakt", conf, "pornoakt")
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
        conf = ModuleInvoke.Init("PornoAkt", new SisiSettings("PornoAkt", "https://a.pornoakt.club")
        {
            displayindex = 61,
            // Danh sach/luu tru cung host, mp4 206 khong redirect. Van giu streamproxy=true
            // theo luat mac dinh 2026-12-04 (chi tat sau khi user test app PASS).
            streamproxy = true
        });
    }
}
