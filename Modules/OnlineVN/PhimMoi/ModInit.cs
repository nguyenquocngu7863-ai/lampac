using Microsoft.AspNetCore.Http;
using Shared;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.Online.Settings;
using Shared.Services;
using System.Collections.Generic;

namespace PhimMoi;

/// <summary>
/// PhimMoi (phimmoichill.team) — phim Việt, HLS lấy trực tiếp trong trang xem.
/// </summary>
public class ModInit : IModuleLoaded, IModuleOnline, IModuleOnlineSpider
{
    public static OnlinesSettings conf;

    public List<ModuleOnlineItem> Invoke(
        HttpContext httpContext,
        RequestModel requestInfo,
        string host,
        OnlineEventsModel args)
    {
        return new List<ModuleOnlineItem>
        {
            new(conf, plugin: "phimmoi", name: "PhimMoi")
        };
    }

    public List<ModuleOnlineSpiderItem> Spider(
        HttpContext httpContext,
        RequestModel requestInfo,
        string host,
        OnlineSpiderModel args)
    {
        return new List<ModuleOnlineSpiderItem>
        {
            new(conf, "phimmoi-search")
        };
    }

    public void Loaded(InitspaceModel baseconf)
    {
        CoreInit.conf.online.with_search.Add("phimmoi");

        updateConf();
        EventListener.UpdateInitFile += updateConf;
        EventListener.OnlineApiQuality += onlineApiQuality;
    }

    public void Dispose()
    {
        EventListener.UpdateInitFile -= updateConf;
        EventListener.OnlineApiQuality -= onlineApiQuality;
    }

    private static void updateConf()
    {
        conf = ModuleInvoke.Init(
            "PhimMoi",
            new OnlinesSettings(
                "PhimMoi",
                "https://www.phimmoichill.team",
                streamproxy: true,
                rch_access: "apk,cors",
                stream_access: "apk,cors,web"
            )
            {
                displayindex = 595,
                headers = HeadersModel.Init(Http.defaultFullHeaders).ToDictionary(),
                headers_stream = HeadersModel.Init(
                    Http.defaultFullHeaders,
                    ("accept", "*/*"),
                    ("origin", "https://www.phimmoichill.team"),
                    ("referer", "https://www.phimmoichill.team/")
                ).ToDictionary()
            }
        );
    }

    private static string onlineApiQuality(EventOnlineApiQuality e)
    {
        return e.balanser == "phimmoi" ? " ~ 1080p" : null;
    }
}
