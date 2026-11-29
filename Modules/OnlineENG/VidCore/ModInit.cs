using Microsoft.AspNetCore.Http;
using Shared;
using Shared.Models.Base;
using Shared.Models.Events;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Models.Online.Settings;
using Shared.Services;
using System.Collections.Generic;

namespace VidCore;

/// <summary>
/// VidCore (https://vidcore.io) — embed host do CSX/CineStream dùng, có 4K.
///
/// Từ 2026-11-29 player là Next.js + VM VFM3/VFS3 nên không còn endpoint HTTP để
/// giải mã: Controller mở trang bằng Chrome/Playwright và bắt request master.m3u8.
/// `apihost` (enc-dec.app) chỉ còn là cấu hình cũ, chuỗi đó đã chết.
///
/// `enabled: true` để VidCore vẫn hiện khi cả nhóm ENG bị `disableEng` ẩn.
/// </summary>
public class ModInit : IModuleLoaded, IModuleOnline
{
    public static OnlinesSettings conf;

    public List<ModuleOnlineItem> Invoke(HttpContext httpContext, RequestModel requestInfo, string host, OnlineEventsModel args)
    {
        var online = new List<ModuleOnlineItem>();

        // Resolver chạy bằng Chrome/Playwright (bắt master.m3u8); chuỗi enc-dec HTTP cũ đã chết.
        bool allowWhenEngDisabled = conf?.enabled == true;
        if ((args.original_language == null || args.original_language == "en") &&
            (CoreInit.conf.disableEng == false || allowWhenEngDisabled))
        {
            if (args.source != null && (args.source is "tmdb" or "cub") && long.TryParse(args.id, out long id) && id > 0)
                online.Add(new(conf, "vidcore", "VidCore", " (ENG)"));
        }

        return online;
    }

    public void Loaded(InitspaceModel baseconf)
    {
        UpdateConf();
        EventListener.UpdateInitFile += UpdateConf;
        EventListener.OnlineApiQuality += OnlineApiQuality;
    }

    public void Dispose()
    {
        EventListener.UpdateInitFile -= UpdateConf;
        EventListener.OnlineApiQuality -= OnlineApiQuality;
    }

    private void UpdateConf()
    {
        conf = ModuleInvoke.Init("VidCore", new OnlinesSettings("VidCore", "https://vidcore.io", "https://enc-dec.app/api")
        {
            displayindex = 1076,
            kit = false,
            rhub = false,
            httptimeout = 25,
            streamproxy = true,

            // enable = true: đây là GIÁ TRỊ MẶC ĐỊNH của module, không phải bản ghi đè.
            // ModuleInvoke.Init hợp nhất section trong init.conf lên trên nó, nên anh
            // vẫn tắt được bằng "VidCore": { "enable": false }. Nếu không có dòng này
            // thì khi base.conf để disableEng:true, init.conf chưa có section VidCore
            // => BaseSettings.enable = false => IsRequestBlockedRchOrDisable trả
            // OnError("disable", 403) và KHÔNG in log nào (nguồn vẫn hiện trong
            // danh sách vì Invoke() chỉ cần conf.enabled == true).
            enable = true,
            enabled = true
        });

        conf.kit = false;
        conf.rhub = false;
        conf.httptimeout = 25;
        conf.streamproxy = true;

        // TUYỆT ĐỐI KHÔNG set conf.overridehost / conf.overridehosts ở đây.
        // Trong Lampac đó không phải "danh sách domain của nguồn" — đó là cơ chế
        // chuyển request sang một Lampac instance khác: BaseOnlineController.IsRequestBlocked
        // gọi IsOverridehost() => InvokeOverridehost() => RedirectResult(host + querystring)
        // và DỪNG Ở ĐÓ. Nghĩa là Index()/Video() của module không chạy một dòng nào,
        // không log gì, Lampa chỉ nhận được 302 -> "Nguồn (vidcore) không trả về kết quả".
        // (Đây chính xác là bug đã xảy ra khi còn để `overridehosts = ["https://vidcore.io"]`.)

        // Stream đi qua CDN của VidCore: thiếu Referer là 403.
        // `??=` để anh vẫn override được trong init.conf.
        conf.headers_stream ??= HeadersModel.Init(
            ("User-Agent", Http.UserAgent),
            ("Referer", $"{conf.host.TrimEnd('/')}/"),
            ("Accept", "*/*")
        ).ToDictionary();
    }

    private string OnlineApiQuality(EventOnlineApiQuality e)
    {
        return e.balanser == "vidcore" ? " ~ 4K" : null;
    }
}
