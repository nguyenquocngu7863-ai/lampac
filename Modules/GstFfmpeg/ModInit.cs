using GstFfmpeg.Services;
using Shared;
using Shared.Models.AppConf;
using Shared.Models.Events;
using Shared.Models.Base;
using Shared.Models.Module;
using Shared.Models.Module.Interfaces;
using Shared.Services;

namespace GstFfmpeg;

public class ModInit : IModuleLoaded
{
    public static string modpath;

    public static ModuleConf conf;

    public void Loaded(InitspaceModel initspace)
    {
        modpath = initspace.path;

        updateConf();
        EventListener.UpdateInitFile += updateConf;

        foreach (var m in conf.limit_map ?? new())
            CoreInit.conf.WAF.limit_map.Insert(0, m);
    }

    public void Dispose()
    {
        FfService.Dispose();
        EventListener.UpdateInitFile -= updateConf;
    }

    void updateConf()
    {
        conf = ModuleInvoke.Init("GstFfmpeg", new ModuleConf()
        {
            enable = true,
            inactiveMinutes = 10,
            maxTasks = 3,
            segment_seconds = 6,
            limit_map = new System.Collections.Generic.List<WafLimitRootMap>
            {
                new("^/gst/", new WafLimitMap { limit = 50, second = 1 })
            }
        });
    }
}
