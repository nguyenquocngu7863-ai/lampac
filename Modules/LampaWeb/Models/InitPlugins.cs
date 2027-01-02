namespace LampaWeb;

public class InitPlugins
{
    public bool pirate_store { get; set; }

    public bool jacred { get; set; }

    /// <summary>Syncs the local Jackett URL and API key into Lampa parser settings.</summary>
    public bool jackett { get; set; } = true;

    public bool dlna { get; set; }

    public bool tracks { get; set; }

    public bool transcoding { get; set; }

    public bool tmdbProxy { get; set; }

    public bool cubProxy { get; set; }

    public bool online { get; set; }

    /// <summary>Loads compact responsive styles for Online result cards.</summary>
    public bool onlineCompact { get; set; } = true;

    /// <summary>Loads the persistent Vietnamese localization overlay after addons.</summary>
    public bool vietnamese { get; set; } = true;

    public bool catalog { get; set; }

    public bool dorama { get; set; }

    /// <summary>Installs the built-in Vietnamese SubSense subtitle plugin in Lampa.</summary>
    /// <remarks>Opt-in: the stable default is StremioSub below.</remarks>
    public bool subsenseAuto { get; set; }

    public bool sisi { get; set; }

    /// <summary>Loads the SISI restyle plugin (16:9 grid, user rows/cols).
    /// Safe without SISI: it only styles sisi_* activities.</summary>
    public bool sisiRestyle { get; set; } = true;

    public bool torrserver { get; set; }

    public bool backup { get; set; }

    public bool sync { get; set; }

    public bool bookmark { get; set; }

    public bool timecode { get; set; }

    public bool watch_together { get; set; }

    /// <summary>Loads the legacy direct SubSense provider.</summary>
    /// <remarks>Opt-in; enable only instead of <see cref="stremiosub"/>.</remarks>
    public bool subsense { get; set; }

    /// <summary>Loads the SubDL/SubSource API provider.</summary>
    /// <remarks>Opt-in; enable only instead of <see cref="stremiosub"/>.</remarks>
    public bool subfinder { get; set; }

    /// <summary>Loads the stable Stremio SubDL/SubSource provider.</summary>
    public bool stremiosub { get; set; } = true;

    /// <summary>Auto-selects the preferred audio (default English) and subtitle
    /// (default Vietnamese) track when the player loads track lists.</summary>
    public bool autotracks { get; set; } = true;

    /// <summary>Loads the in-Lampa Admin Panel (password once, no WebView).</summary>
    public bool adminpanel { get; set; } = true;

    /// <summary>Loads AIOEpPick — popup chọn nguồn cho tập phim AIOStreams.</summary>
    public bool aioeppick { get; set; } = true;

    /// <summary>Loads AIOEpPick2 — popup chọn nguồn cho tập phim AIOStreams 2.</summary>
    public bool aioeppick2 { get; set; } = true;

    /// <summary>Loads TorBoxEpPick — popup chọn nguồn cho tập phim TorBox.</summary>
    public bool torboxeppick { get; set; } = true;

    /// <summary>Loads ColeHubEpPick — popup chọn nguồn cho tập phim Cole Hub.</summary>
    public bool colehubeppick { get; set; } = true;

    /// <summary>Loads TorFastEpPick — popup chọn nguồn cho tập phim Tor Fast.</summary>
    public bool torfasteppick { get; set; } = true;

    /// <summary>Loads JavdbEpPick — popup chọn nguồn torrent cho module JavDB.</summary>
    public bool javdbeppick { get; set; } = true;

    /// <summary>Loads FastHide — ẩn control player nhanh hơn mặc định của Lampa.</summary>
    public bool fasthide { get; set; } = true;

    /// <summary>Loads the GStreamer player helper when the GStreamer module is installed.</summary>
    public bool gst { get; set; } = true;

    /// <summary>Loads AutoLandscape — tự xoay ngang khi vào player (cần fullscreen).</summary>
    public bool autoLandscape { get; set; } = true;

    /// <summary>Loads SubsBridge — nút "Phát bằng player ngoài" (VLC/MX) kèm sub lampac.</summary>
    public bool subsbridge { get; set; } = false;

    /// <summary>Loads PlayerChoice — chọn player riêng cho Online và SISI
    /// (SISI mở bằng player Lampa, Online mở bằng player Android).</summary>
    public bool playerChoice { get; set; } = true;
}
