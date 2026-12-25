using Shared.Models.Module;
using System.Collections.Generic;

namespace GstFfmpeg;

public class ModuleConf : ModuleBaseConf
{
    public bool enable { get; set; } = true;

    public int inactiveMinutes { get; set; } = 10;

    public int maxTasks { get; set; } = 3;

    public int segment_seconds { get; set; } = 6;

    public bool subtitles { get; set; } = true;

    public int aac_bitrate { get; set; } = 256;

    public int aac_channels { get; set; }

    public int video_bitrate { get; set; } = 14_000;

    public bool transcodeH265 { get; set; }

    public bool transcodeAV1 { get; set; }

    public bool hdr_to_sdr { get; set; }

    public bool x264Ultrafast { get; set; }

    public string ffmpeg { get; set; }

    public string ffprobe { get; set; }

    public string[] allowed_uids { get; set; }

    public Dictionary<string, ModuleConf> conf_uids { get; set; }
}
