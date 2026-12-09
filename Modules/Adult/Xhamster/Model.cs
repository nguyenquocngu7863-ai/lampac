using System.Collections.Generic;

namespace Xhamster;

public class Root
{
    public LayoutPage layoutPage { get; set; }

    public VideoListProps searchResult { get; set; }

    public LayoutPage pagesCategoryComponent { get; set; }
}

public class LayoutPage
{
    public VideoListProps videoListProps { get; set; }

    public VideoListProps trendingVideoListProps { get; set; }
}

public class VideoListProps
{
    public List<VideoThumbProps> videoThumbProps { get; set; }
}

public class VideoThumbProps
{
    public int duration { get; set; }

    public string title { get; set; }

    public string pageURL { get; set; }

    public string thumbURL { get; set; }

    public string trailerURL { get; set; }

    public string trailerFallbackUrl { get; set; }

    public bool isUHD { get; set; }
}

// ---- popup (detail page) ----

public class RootTag
{
    public VideoTagsComponent videoTagsComponent { get; set; }

    public RelatedVideosComponent relatedVideosComponent { get; set; }
}

public class VideoTagsComponent
{
    public List<VideoTag> tags { get; set; }
}

public class VideoTag
{
    public string name { get; set; }

    public string slug { get; set; }

    public string url { get; set; }

    public bool isChannel { get; set; }

    public bool isCategory { get; set; }

    public bool isTag { get; set; }

    public bool isPornstar { get; set; }

    public bool isCreator { get; set; }
}

public class RelatedVideosComponent
{
    public RelatedTabData videoTabInitialData { get; set; }
}

public class RelatedTabData
{
    public VideoListProps videoListProps { get; set; }
}
