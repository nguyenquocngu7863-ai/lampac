using Shared.Models.Base;
using System;

namespace TorFast;

public sealed class ModuleConf : BaseSettings, ICloneable
{
    public ModuleConf()
    {
        plugin = "torfast";
        displayname = "Tor Fast";
        displayindex = 1080;
        // TorFast is an optional Stremio add-on. The user enters the private
        // generated manifest URL in init.conf/AdminPanel; never ship one here.
        enable = false;
        manifest = string.Empty;
        streamproxy = true;
        streams = true;
        subtitles = false;
    }

    /// <summary>
    /// Configured Tor Fast Stremio manifest URL
    /// (e.g. https://tfast.giize.com/u/{token}/manifest.json).
    /// </summary>
    public string manifest { get; set; }

    /// <summary>HTTP timeout for the add-on request.</summary>
    public int timeoutSeconds { get; set; } = 25;

    /// <summary>Maximum number of HTTP streams shown for one title.</summary>
    public int maxStreams { get; set; } = 100;

    /// <summary>Read stream resources from the configured manifest.</summary>
    public bool streams { get; set; } = true;

    /// <summary>Read subtitle resources from the configured manifest.</summary>
    public bool subtitles { get; set; } = false;

    /// <summary>How long an add-on response may stay in Lampac memory cache.</summary>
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

public sealed record TorFastStreamItem(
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
