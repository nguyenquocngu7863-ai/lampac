using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Fpo;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("fpo", conf, "fpo")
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
        conf = ModuleInvoke.Init("Fpo", new SisiSettings("Fpo", "https://www.fpo.xxx")
        {
            displayindex = 36,
            // get_file 302 -> videosNN.fpo.xxx/remote_control.php; player Android khong theo redirect
            // va CDN doi Referer/Origin trang site -> bat streamproxy de Lampac fetch/serve.
            streamproxy = true,
            headers_stream = HeadersModel.Init(Http.defaultFullHeaders,
                ("Referer", "https://www.fpo.xxx/"),
                ("Origin", "https://www.fpo.xxx")
            ).ToDictionary()
        });
    }
}
