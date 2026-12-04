using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace HellPorno;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("hellporno", conf, "hellporno")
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
        conf = ModuleInvoke.Init("HellPorno", new SisiSettings("HellPorno", "https://hellporno.com")
        {
            displayindex = 46,
            // get_file 302: khong Referer -> oops.hellporno.com/hp-plug.mp4 (clip quang cao);
            // co Referer/Origin -> vids.hellporno.com -> ahcdn 206 video/mp4. Player Android
            // khong tu gan header, nen bat streamproxy de Lampac fetch/serve.
            streamproxy = true,
            headers_stream = HeadersModel.Init(Http.defaultFullHeaders,
                ("Referer", "https://hellporno.com/"),
                ("Origin", "https://hellporno.com")
            ).ToDictionary()
        });
    }
}
