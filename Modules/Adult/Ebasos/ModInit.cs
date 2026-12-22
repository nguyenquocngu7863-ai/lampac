using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Ebasos;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("ebasos", conf, "ebasos")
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
        conf = ModuleInvoke.Init("Ebasos", new SisiSettings("Ebasos", EbasosTo.SiteHost)
        {
            displayindex = 71,
            // slavnoe.net/get_file 302 sang vid*.prscdn.work/remote_control.php (206, can cookie phien embed)
            // => bat streamproxy de Lampac fetch/serve qua /proxy/ + giu cookie.
            streamproxy = true
        });
    }
}
