using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Pornk;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("pornk", conf, "pornk")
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
        conf = ModuleInvoke.Init("Pornk", new SisiSettings("Pornk", "https://ps.pornk.top")
        {
            displayindex = 55,
            // get_file 302 -> CDN nội bộ 302 tiếp (awmcdn tạo Location mới theo edge) nên Chrome
            // tự follow tới location của node khác -> MEDIA_ELEMENT_ERROR. Proxy bóc chuỗi redirect.
            streamproxy = true
        });
    }
}
