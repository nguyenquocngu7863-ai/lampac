using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Uporno;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("uporno", conf, "uporno")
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
        conf = ModuleInvoke.Init("Uporno", new SisiSettings("Uporno", "https://www.uporno.xxx")
        {
            displayindex = 68,
            // video_url -> 302 sang stor4.uporno.xxx/remote_control.php; CDN doi Referer
            // (thieu -> 403) => streamproxy + headers_stream.
            streamproxy = true,
            headers_stream = HeadersModel.Init(
                ("User-Agent", UpornoTo.ChromeUA),
                ("Referer", "https://www.uporno.xxx/")
            ).ToDictionary(),
            headers_image = HeadersModel.Init(
                ("User-Agent", UpornoTo.ChromeUA),
                ("Referer", "https://www.uporno.xxx/")
            ).ToDictionary()
        });
    }
}
