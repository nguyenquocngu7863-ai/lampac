using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Ebun;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("ebun", conf, "ebun")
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
        conf = ModuleInvoke.Init("Ebun", new SisiSettings("Ebun", "https://www1.ebun.tv")
        {
            displayindex = 67,
            // embed 666-emded.com -> get_file 302 sang remote_control.php; doi Referer = trang embed.
            streamproxy = true,
            headers_stream = HeadersModel.Init(("Referer", "https://666-emded.com/")).ToDictionary()
        });
    }
}
