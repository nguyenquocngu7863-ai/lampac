using System.Collections.Generic;

namespace PhimMoi;

public sealed class PmSearchItem
{
    public string name { get; set; }
    public string original_name { get; set; }
    public string slug { get; set; }
    public string poster { get; set; }
    public int year { get; set; }
}

public sealed class PmDetail
{
    public string name { get; set; }
    public string original_name { get; set; }
    public string slug { get; set; }
    public string poster { get; set; }
    public int year { get; set; }
    public string description { get; set; }
    public List<PmServer> servers { get; set; }
}

public sealed class PmServer
{
    public string name { get; set; }
    public string lang { get; set; }
    public List<PmEpisode> episodes { get; set; }
}

public sealed class PmEpisode
{
    public int number { get; set; }
    public string name { get; set; }
    public string url { get; set; }
}
