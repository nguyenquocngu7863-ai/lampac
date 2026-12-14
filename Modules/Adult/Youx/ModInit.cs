using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Youx;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("youx.xxx", conf, "youx")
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
        const string browserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        conf = ModuleInvoke.Init("Youx", new SisiSettings("Youx", "https://www.youx.xxx")
        {
            httpversion = 1,
            displayindex = 27,
            rch_access = "apk,cors",
            stream_access = "apk,cors",

            kit = false,
            rhub = false,
            qualitys_proxy = false,

            // youx.xxx (Cloudflare) chan TLS .NET -> proxy qua server kem header
            // giong trinh duyet (giong Eporner: streamproxy + rchstreamproxy=web).
            streamproxy = false,
            url_reserve = true,
            headers = HeadersModel.Init(
                ("User-Agent", browserUserAgent),
                ("Referer", "https://www.youx.xxx/"),
                ("Accept-Language", "en-US,en;q=0.9")
            ).ToDictionary(),
            headers_stream = HeadersModel.Init(
                ("User-Agent", browserUserAgent),
                ("Referer", "https://www.youx.xxx/"),
                ("Origin", "https://www.youx.xxx"),
                ("Accept", "video/webm,video/mp4,video/*;q=0.9,*/*;q=0.5"),
                ("Accept-Language", "en-US,en;q=0.9")
            ).ToDictionary(),
            headers_image = HeadersModel.Init(
                ("Accept", "image/jpeg,image/png,image/*;q=0.8,*/*;q=0.5"),
                ("User-Agent", browserUserAgent),
                ("Referer", "https://www.youx.xxx/"),
                ("Cache-Control", "max-age=0")
            ).ToDictionary()
        });
    }
}
