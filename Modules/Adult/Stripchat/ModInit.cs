using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace Stripchat;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        // Load module bất kể browser/proxy — dữ liệu list đi qua rch khi server bị chặn.
        return new List<SisiModuleItem>()
        {
            new("stripchat.com", conf, "strip") // hiển thị trong SISI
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
        // apex stripchat.com bị chặn TLS từ server; subdomain locale (vi.) mở bình thường.
        // CDN stream (edge-hls/media-hls doppiocdn.*) không đổi.
        const string site = "https://vi.stripchat.com";

        conf = ModuleInvoke.Init("Stripchat", new SisiSettings("Stripchat", site)
        {
            spider = false,
            httpversion = 2,
            displayindex = 63,
            rch_access = "apk,cors",
            stream_access = "apk,cors,web",

            // stripchat.com bị chặn TLS từ server -> list phải đi qua client (rch).
            // Master/playlist nằm trên edge-hls.doppiocdn.* thì server tự fetch được.
            kit = false,
            rhub = true,
            rhub_fallback = true,
            rhub_streamproxy = false,

            // KHÔNG proxy stream: segment CDN trả 404 cho HttpClient/curl
            // (chỉ browser/player thật qua được), nên playlist rewrite trả URL
            // segment trực tiếp cho client tự tải.
            streamproxy = false,
            qualitys_proxy = false,
            url_reserve = false,

            headers = HeadersModel.Init(
                ("User-Agent", StripchatTo.ChromeUA),
                ("Referer", site + "/"),
                ("Accept-Language", "en-US,en;q=0.9")
            ).ToDictionary(),
            headers_stream = HeadersModel.Init(
                ("User-Agent", StripchatTo.ChromeUA),
                ("Referer", site + "/"),
                ("Origin", site),
                ("Accept", "*/*"),
                ("Accept-Language", "en-US,en;q=0.9")
            ).ToDictionary()
        });

        // Không cho init.conf/Kit cũ bật lại proxy stream (sẽ chết vì segment 404).
        conf.kit = false;
        conf.rhub_fallback = true;
        conf.rhub_streamproxy = false;
        conf.streamproxy = false;
        conf.qualitys_proxy = false;
        conf.url_reserve = false;
    }
}
