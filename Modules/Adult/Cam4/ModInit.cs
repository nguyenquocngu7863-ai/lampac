using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Cam4;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("cam4", conf, "cam4")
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
        const string site = "https://vi.cam4.eu";

        conf = ModuleInvoke.Init("Cam4", new SisiSettings("Cam4", site)
        {
            spider = false,
            httpversion = 1,
            displayindex = 63,
            rch_access = "apk,cors",
            stream_access = "apk,cors,web",

            // HLS + ảnh nằm trên *.xcdnpro.com; segment trả trực tiếp cho client
            // (đo 2026-12-03: 200 video/mp2t, không cần Referer) -> không proxy stream.
            streamproxy = false,
            qualitys_proxy = false,
            kit = false,
            rhub = false,
            rhub_fallback = true,
            rhub_streamproxy = false,
            url_reserve = false,

            headers = HeadersModel.Init(
                ("User-Agent", Cam4To.ChromeUA),
                ("Referer", site + "/"),
                ("Accept-Language", "en-US,en;q=0.9")
            ).ToDictionary(),
            headers_stream = HeadersModel.Init(
                ("User-Agent", Cam4To.ChromeUA),
                ("Referer", site + "/"),
                ("Origin", site),
                ("Accept", "*/*"),
                ("Accept-Language", "en-US,en;q=0.9")
            ).ToDictionary()
        });

        conf.kit = false;
        conf.rhub = false;
        conf.rhub_fallback = true;
        conf.rhub_streamproxy = false;
        conf.streamproxy = false;
        conf.qualitys_proxy = false;
        conf.url_reserve = false;
    }
}
