using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace CheckPorno;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("checkporno", conf, "checkporno")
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
        conf = ModuleInvoke.Init("CheckPorno", new SisiSettings("CheckPorno", "https://checkporno.com")
        {
            displayindex = 57,
            // get_file 302 -> chck0.vids69.com/remote_control.php; player Android khong theo
            // duoc redirect nay ("no supported source") => bat streamproxy de Lampac fetch/serve.
            streamproxy = true
        });
    }
}
