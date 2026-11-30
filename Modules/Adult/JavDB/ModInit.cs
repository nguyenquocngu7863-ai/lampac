using Microsoft.AspNetCore.Http;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.SISI.Base;
using Shared.Services;
using System.Collections.Generic;

namespace JavDB;

public class ModInit : IModuleLoaded, IModuleSisi
{
    public static SisiSettings conf;
    public static string modpath;

    public List<SisiModuleItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, SisiEventsModel args)
    {
        return new List<SisiModuleItem>()
        {
            new("JavDB", conf, "javdb")
        };
    }

    public void Loaded(InitspaceModel baseconf)
    {
        modpath = baseconf.path;
        updateConf();
        EventListener.UpdateInitFile += updateConf;
    }

    public void Dispose()
    {
        EventListener.UpdateInitFile -= updateConf;
    }

    void updateConf()
    {
        // javdb.com: HTML server-side, tra MAGNET link (BitTorrent).
        // Khong co stream mp4 -> KHONG bat streamproxy; client tu mo magnet
        // hoac qua TorrServer neu nguoi dung cau hinh.
        conf = ModuleInvoke.Init("JavDB", new SisiSettings("JavDB", JavdbTo.SiteHost)
        {
            displayindex = 47,
            httpversion = 1,
            httptimeout = 20,
            rch_access = "apk",
            stream_access = "apk",
            headers_stream = HeadersModel.Init(
                ("User-Agent", JavdbTo.ChromeUA),
                ("Referer", JavdbTo.SiteHost + "/")
            ).ToDictionary(),
            headers_image = HeadersModel.Init(
                ("User-Agent", JavdbTo.ChromeUA),
                ("Referer", JavdbTo.SiteHost + "/")
            ).ToDictionary()
        });
    }
}
