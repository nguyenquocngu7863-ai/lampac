using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;
namespace BigBoss;
public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;
    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("bigboss", conf, "bigboss")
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
        conf = ModuleInvoke.Init("BigBoss", new SisiSettings("BigBoss", "https://bigboss.video")
        {
            displayindex = 44,
            // getvideo 302 -> cdn*.vids69.com; CDN cần Referer/Origin trang site.
            streamproxy = true,
            headers_stream = HeadersModel.Init(Http.defaultFullHeaders,
                ("Referer", "https://bigboss.video/"),
                ("Origin", "https://bigboss.video")
            ).ToDictionary()
        });
    }
}
