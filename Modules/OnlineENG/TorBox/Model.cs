using Shared.Models.Base;
using System;

namespace TorBox;

public sealed class ModuleConf : BaseSettings, ICloneable
{
    public ModuleConf()
    {
        plugin = "torbox";
        displayname = "TorBox";
        displayindex = 1080;
        // TorBox is optional. The user enters a private generated
        // manifest URL in init.conf/AdminPanel; never ship one in the module.
        enable = false;
        manifest = string.Empty;
        streamproxy = true;
        streams = true;
        subtitles = true;
    }

    /// <summary>
    /// Configured Stremio manifest URL. It must expose the standard stream
    /// resource and should be an HTTPS URL from a source the user is allowed
    /// to access.
    /// </summary>
    public string manifest { get; set; }

    /// <summary>HTTP timeout for the add-on stream request.</summary>
    public int timeoutSeconds { get; set; } = 25;

    /// <summary>Maximum number of HTTP streams shown for one title.</summary>
    public int maxStreams { get; set; } = 100;

    /// <summary>Read stream resources from the configured TorBox manifest.</summary>
    public bool streams { get; set; } = true;

    /// <summary>Read subtitle resources from the configured TorBox manifest.</summary>
    public bool subtitles { get; set; } = true;

    /// <summary>
    /// Optional Stremio manifest URL to take subtitles from (e.g. the
    /// AIOStreams manifest). Empty = use <see cref="manifest"/>.
    /// </summary>
    public string subtitleManifest { get; set; }

    /// <summary>How long an AIO response may stay in Lampac memory cache.</summary>
    public int cacheSeconds { get; set; } = 120;

    /// <summary>
    /// Show detailed stream labels (release name, size, codec, HDR, audio,
    /// seeders) in the Lampa card list and the "select link" dialog.
    /// </summary>
    public bool detailedLabels { get; set; } = true;

    public ModuleConf Clone()
    {
        return (ModuleConf)MemberwiseClone();
    }

    object ICloneable.Clone()
    {
        return MemberwiseClone();
    }
}

public sealed record AIOStreamItem(
    string Url,
    string Name,
    string Title,
    string Quality,
    string Format,
    System.Collections.Generic.List<HeadersModel> Headers,
    string ReleaseName,
    string Size,
    string Seeders,
    string Video,
    string Hdr,
    string Audio
);
