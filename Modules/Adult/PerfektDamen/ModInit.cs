using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace PerfektDamen;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("perfektdamen", conf, "perfektdamen")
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
        conf = ModuleInvoke.Init("PerfektDamen", new SisiSettings("PerfektDamen", "https://www.perfektdamen.co")
        {
            displayindex = 53,
            // get_file redirect sang master HLS; proxy de URL route ket thuc ".m3u8"
            // (Lampac chon HLS player theo duoi URL). CDN khong doi Referer nhung van can proxy.
            streamproxy = true
        });
    }
}
