using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Porndig;

public static class PorndigTo
{
    // Tube (EN/RU/DE), HTML server-side. NextHUB porndig.yaml port.
    //   list   : /video/page/{pg}
    //   sort   : /video?fltp=rating (load-more button "more videos" tren home)
    //   cat    : /channels/{id}/{slug}/page/{pg}
    //   search : /channels/33/{q}/page/{pg}  (NextHUB yaml; do lai 2026-12-21 van 200)
    // Detail: player prefetch link <link rel="prefetch" as="document" href="...">
    //   (videos.porndig.com/player/index/...) -> JSON "src":[{...master.mpd}, {multi-progressive
    //   av1 srcSet}, {multi-progressive h264 srcSet}] -> mp4 h264 360..2160p tren video-cdn.porndig.com
    //   (co md5+expires, ~3h; 206).
    public const string SiteHost = "https://www.porndig.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly Regex HostRx = new("^(?:[a-z0-9-]+\\.)?porndig\\.com$", RegexOptions.IgnoreCase);

    // The loai = {id}/{slug} trong channels/{cat}/page/{page} (90 muc, nextHUB yaml).
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("4K", "1172/uhd-4k"),
        ("Hậu môn", "33/anal"),
        ("Hậu môn trinh", "89/anal-virgins"),
        ("Ả Rập", "91/arab"),
        ("Châu Á", "38/asian"),
        ("BBW", "46/bbw"),
        ("BDSM", "55/bondage-bdsm"),
        ("Beach Porn", "1240/beach-porn"),
        ("Mông lớn", "1198/big-ass"),
        ("Ngực lớn", "43/big-boobs"),
        ("Dương vật lớn", "802/big-dick"),
        ("Da đen", "45/black"),
        ("Mông đen", "878/black-booty"),
        ("Tóc vàng", "36/blonde"),
        ("Khẩu giao", "52/blowjob"),
        ("Bokep", "1241/bokep"),
        ("Tóc nâu", "63/brunette"),
        ("Bukkake", "59/bukkake"),
        ("CFNM", "1226/cfnm"),
        ("Casting", "87/casting-porno"),
        ("Tổng hợp", "1127/compilation"),
        ("Cosplay", "1233/cosplay"),
        ("Creampie", "47/creampie"),
        ("Cuckold", "1236/cuckold"),
        ("Nuốt tinh dịch", "35/cum-swallowing"),
        ("Xuất tinh", "799/cumshot"),
        ("Khẩu giao nữ", "1173/cunnilingus"),
        ("Khẩu giao sâu", "80/deep-throat"),
        ("Thống trị", "73/domination"),
        ("Thâm nhập kép", "64/double-penetration"),
        ("Emo Gothic", "83/emo-gothic"),
        ("Châu Âu", "1117/european"),
        ("Bạn gái cũ", "820/ex-girlfriend"),
        ("Khoe hàng", "803/exhibitionist"),
        ("Cực đoan", "807/extreme"),
        ("Xuất tinh lên mặt", "50/facial-ejaculation"),
        ("Thân thiện nữ", "65/female-friendly"),
        ("Femdom", "1225/femdom"),
        ("Fetish", "57/fetish"),
        ("Fist Fucking", "66/fist-fucking"),
        ("Fetish chân", "875/foot-fetish"),
        ("Full HD", "882/full-hd"),
        ("GangBang", "82/gangbang"),
        ("Gloryhole", "1199/gloryhole"),
        ("Tắm vàng", "85/golden-shower"),
        ("Bà", "814/grandma"),
        ("Rậm lông", "855/hairy-pussy"),
        ("Hardcore", "1235/hardcore"),
        ("Hentai", "51/hentai"),
        ("Hentai 3D", "1230/hentai-3d"),
        ("Hentai không che", "1231/hentai-uncensored"),
        ("Quốc tế", "53/interracial"),
        ("Mỹ Latin", "54/latina"),
        ("Đồng tính nữ", "40/lesbian"),
        ("MILF", "39/milf"),
        ("Mát-xa", "74/massage"),
        ("Thủ dâm", "48/masturbation"),
        ("Trưởng thành", "41/mature"),
        ("Trưởng thành và trẻ", "77/mature-and-young-guy"),
        ("Lùn", "87/midgets"),
        ("Ngực lớn tự nhiên", "93/natural-big-tits"),
        ("Y tá", "1234/nurse"),
        ("Dầu", "1175/oil"),
        ("Ông già và trẻ", "76/old-man-young-girl"),
        ("Orgy", "42/orgy"),
        ("Ngoài trời", "884/outdoor"),
        ("Góc nhìn thứ nhất", "58/pov"),
        ("Sao nữ", "879/pornstar"),
        ("Bà bầu", "860/pregnant"),
        ("Tóc đỏ", "60/redhead"),
        ("Rimming", "1125/rimming"),
        ("Thư ký", "115/secretary"),
        ("Đồ chơi", "856/sextoys"),
        ("Nội y quyến rũ", "75/sexy-lingerie"),
        ("Ngực nhỏ", "67/small-tits"),
        ("Hút thuốc", "822/smoking"),
        ("Nhẹ nhàng", "805/soft"),
        ("Một mình", "178/solo"),
        ("Rình rập", "810/spying"),
        ("Squirt", "68/squirters"),
        ("Gia đình ghép", "1197/step-family"),
        ("Tất chân", "816/stockings"),
        ("Strap-on", "819/strapon"),
        ("Sinh viên", "79/student"),
        ("Quan hệ ba người", "1043/threesome"),
        ("Tit Wank", "86/tit-wank"),
        ("Đồng phục", "84/uniforms"),
        ("Upskirt", "1227/upskirt"),
        ("Vintage", "850/vintage"),
        ("Bạo lực", "1042/violent-sex"),
        ("Trinh", "88/virgin"),
        ("Webcam", "70/webcam"),
        ("XXX Scenario", "90/xxx-scenario"),
        ("Trẻ", "34/young"),
        ("Da đen trẻ", "812/young-black")
    };

    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (c.Contains('/'))
        {
            // {id}/{slug}
            if (!Regex.IsMatch(c, "^\\d+/[a-z0-9\\-]+$"))
                return null;
            return c;
        }
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$"))
            return null;
        switch (c)
        {
            case "video":
            case "channels":
            case "pornstars":
            case "studios":
            case "search":
                return null;
        }
        return c;
    }

    public static string CatTitle(string c)
    {
        c = (c ?? "").Trim().Trim('/').ToLowerInvariant();
        if (string.IsNullOrEmpty(c))
            return null;
        foreach (var x in CatsFallback)
            if (x.slug == c) return x.name;
        string slug = c.Contains('/') ? c.Substring(c.IndexOf('/') + 1) : c;
        return Regex.Replace(slug.Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // Sort: /video/page/{pg} (mac dinh) ; /video?fltp=rating (hay nhat) — NextHUB yaml "load-more"
    // button cua home co data-force_url="/video?fltp=rating". Do 2026-12-21 chi chac /video/page/N.
    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort == "fltp=rating" || sort == "rating" ? "rating" : "";
    }

    public static string SortLabel(string sort)
        => ClampSort(sort) == "rating" ? "Hay nhất" : "Mới nhất";

    // URL do 2026-12-21:
    //   list : /video/page/{pg}
    //   sort : /video?fltp=rating  (khong co page; NextHUB yaml khong khai sort)
    //   cat  : /channels/{c}/page/{pg}
    //   search: /channels/33/{q}/page/{pg}
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
            return $"{host}/channels/33/{HttpUtility.UrlEncode(search.Trim()).Replace("+", "%20")}/page/{pg}";

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
            return $"{host}/channels/{c}/page/{pg}";

        if (sort == "rating")
            return $"{host}/video?fltp=rating";

        return $"{host}/video/page/{pg}";
    }

    // ===== danh sach video =====
    //   <section id="recent_videos_homepage_260259" class="video_item_wrapper odd_item video_item_medium "
    //            data-post_id="260259" data-post_duration="600">
    //     <div class="video_item_section video_item_title"><header>
    //       <h2 class="video_item_section_container"><a href="/videos/260259/slug.html">TEN</a></h2>
    //       <i class="icon icon_19 icon-ic_19_qlt_4k pull-right"></i>
    //     </header></div>
    //     <a class="video_item_thumbnail ..." href="/videos/260259/slug.html">
    //       <img ... src="https://image-cdn.../320x180/clips/1.jpg">
    //       <div class="bubble bubble_duration"><span>10:00</span></div>
    const string CardSplit = "class=\"video_item_wrapper";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();
        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("href=\"(/videos/\\d+/[^\"]+\\.html)\"");
            if (string.IsNullOrWhiteSpace(href))
                continue;
            string abs = HttpUtility.HtmlDecode(href.Trim());
            if (!seen.Add(abs))
                continue;

            string title = card.Match("<h2 class=\"video_item_section_container\"><a[^>]*>([^<]+)</a>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            title = HttpUtility.HtmlDecode(Regex.Replace(title ?? "", "<[^>]+>", "").Trim());
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"(https?://image-cdn\\.[^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();

            string dur = card.Match("<div class=\"bubble bubble_duration\"><span>([0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)</span>", trim: true);

            // Badge chat luong: icon-ic_19_qlt_4k / _qlt_uhd / _qlt_full_hd / _qlt_hd
            string quality = null;
            string qraw = card.Match("icon-ic_19_qlt_([a-z0-9_]+)");
            if (!string.IsNullOrEmpty(qraw))
            {
                qraw = qraw.ToLowerInvariant();
                quality = qraw switch
                {
                    "4k" => "4K",
                    "uhd" => "UHD",
                    "full_hd" => "Full HD",
                    "hd" => "HD",
                    _ => qraw.Replace('_', ' ').ToUpperInvariant()
                };
            }

            playlists.Add(new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(abs),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                quality = quality,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "porndig",
                    href = SiteHost + abs,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            });
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Site khong in tong trang (load-more AJAX). Trang co 36-60 card va pagination khong co;
    // NextHUB cung khong khai Pages => tra pg+1 khi trang co card (vo han nhu NoodleMagazine).
    public static int Pages(ReadOnlySpan<char> html, int pg)
        => html.IsEmpty ? pg : pg + 1;

    // ===== detail / stream =====
    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        uri = uri.Trim();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var u))
                return null;
            if (!HostRx.IsMatch(u.Host))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/videos/(\\d+)/([^/]+)\\.html$");
        if (!m.Success)
            return null;
        return $"/videos/{m.Groups[1].Value}/{m.Groups[2].Value}.html";
    }

    // <link rel="prefetch" as="document" href="https://videos.porndig.com/player/index/...">
    public static string PlayerUrl(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        var m = Regex.Match(html, "<link[^>]+rel=\"prefetch\"[^>]+as=\"document\"[^>]+href=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        if (!m.Success)
            m = Regex.Match(html, "<link[^>]+href=\"([^\"]+)\"[^>]+rel=\"prefetch\"[^>]+as=\"document\"", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return HttpUtility.HtmlDecode(m.Groups[1].Value).Trim();
    }

    // Player JSON: "src":[{master.mpd}, {multi-progressive av1 srcSet}, {multi-progressive h264 srcSet}]
    // Lay h264 (avc1) truoc de tuong thich player Android; fallback av1/quality khac.
    public static Dictionary<string, string> StreamLinks(string playlistJson)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(playlistJson))
            return qualitys;

        int i = playlistJson.IndexOf("\"src\":[", StringComparison.Ordinal);
        if (i < 0)
            return qualitys;

        string seg = playlistJson.Substring(i, Math.Min(60000, playlistJson.Length - i));
        // Tach tung block multi-progressive: codec:"h264" / "av1"
        foreach (string codec in new[] { "h264", "av1" })
        {
            int ci = seg.IndexOf("\"codec\":\"" + codec + "\"", StringComparison.OrdinalIgnoreCase);
            if (ci < 0)
                continue;
            int end = seg.IndexOf("]}", ci, StringComparison.Ordinal);
            string block = end > ci ? seg.Substring(ci, end - ci + 2) : seg.Substring(ci);

            foreach (Match m in Regex.Matches(block, "\\{\"src\":\"([^\"]+)\"[^{}]*\"label\":\"([^\"]+)\""))
            {
                string url = m.Groups[1].Value.Replace("\\/", "/");
                string label = m.Groups[2].Value;
                if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !qualitys.ContainsKey(label))
                    qualitys[label] = url;
            }
            if (qualitys.Count > 0)
                break;
        }

        // Fallback: gan label cho moi URL .mp4 (khong xet codec)
        if (qualitys.Count == 0)
        {
            foreach (Match m in Regex.Matches(seg, "\\{\"src\":\"(https?[^\"]+?\\.mp4\\?[^\"]*)\"[^{}]*?\"label\":\"([^\"]+)\""))
            {
                string url = m.Groups[1].Value.Replace("\\/", "/");
                string label = m.Groups[2].Value;
                if (!qualitys.ContainsKey(label))
                    qualitys[label] = url;
            }
        }

        if (qualitys.Count > 0)
        {
            foreach (var k in new[] { "1080p", "720p", "540p", "360p", "2160p" })
            {
                if (qualitys.ContainsKey(k))
                {
                    qualitys["auto"] = qualitys[k];
                    break;
                }
            }
        }
        return qualitys;
    }

    const string RelatedMarker = "js_content_related_posts";

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html) && html.IndexOf(RelatedMarker, StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf(RelatedMarker, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // Detail: taxonomy in <script type="application/ld+json">:
    //   "keywords":"Cumswallowing Movies,Sucking Dick,Brunette porn,..."
    //   "actor":[{"@type":"Person","name":"Juan El Caballo Loco"},...]
    //   "productionCompany":{"@type":"Organization","name":"MyPervyFamily"}
    // Trang detail khong in the link <a> category/pornstar (menu sidebar la toan bo list).
    public static List<(string kind, string slug, string name)> Links(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        int i = html.IndexOf("application/ld+json", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return res;
        int start = html.IndexOf('>', i);
        int end = html.IndexOf("</script>", start, StringComparison.OrdinalIgnoreCase);
        if (start < 0 || end < 0)
            return res;
        string ld = html.Substring(start + 1, end - start - 1);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string kw = Regex.Match(ld, "\"keywords\":\"([^\"]*)\"").Groups[1].Value;
        foreach (string raw in kw.Split(','))
        {
            string name = raw.Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;
            string slug = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (slug.Length == 0 || !seen.Add("tag:" + slug)) continue;
            res.Add(("tag", slug, name));
        }

        foreach (Match m in Regex.Matches(ld, "\"@type\":\"Person\",\"name\":\"([^\"]+)\""))
        {
            string name = m.Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;
            string slug = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (slug.Length == 0 || !seen.Add("model:" + slug)) continue;
            res.Add(("model", slug, name));
        }

        string studio = Regex.Match(ld, "\"productionCompany\":\\{[^\\}]*\"name\":\"([^\"]+)\"").Groups[1].Value;
        if (!string.IsNullOrWhiteSpace(studio))
        {
            string slug = Regex.Replace(studio.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (slug.Length > 0 && seen.Add("studio:" + slug))
                res.Add(("studio", slug, studio.Trim()));
        }

        return res;
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        var menu = new List<MenuItem>
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/porndig" }
        };
        // NextHUB yaml: menu.categories format "channels/{cat}/page/{page}". Khong khai sort
        // => khong them dong "Sắp xếp" (site khong co URL sort on dinh do duoc).
        return menu;
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/porndig";
        var menu = new List<MenuItem>(1);
        if (categories == null || categories.Count == 0)
            return menu;

        // 90 muc => chia bucket theo chữ cai (30/bucket) de menu khong qua dai.
        string sel = string.IsNullOrEmpty(ClampC(c)) ? null : CatTitle(ClampC(c));
        var all = new List<MenuItem>(categories.Count + 1);
        foreach (var x in categories)
            all.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));

        menu.Add(new MenuItem()
        {
            title = "Thể loại: " + (sel ?? "Tất cả"),
            playlist_url = "submenu",
            submenu = all
        });
        return menu;
    }

    // ===== popup long-press =====
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();
        var links = Links(html);

        void addGroup(string kind, string title)
        {
            var items = new List<PopupItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in links)
            {
                if (x.kind != kind || !seen.Add(x.slug))
                    continue;
                string name = kind == "cat" ? CatTitle(x.slug) : x.name;
                if (string.IsNullOrWhiteSpace(name) || Regex.IsMatch(name, "[\\u0400-\\u04FF]"))
                    continue;
                string url = kind == "cat" ? host + "/porndig?c=" + HttpUtility.UrlEncode(x.slug)
                    : kind == "model" ? host + "/porndig?search=" + HttpUtility.UrlEncode(name)
                    : host + "/porndig?search=" + HttpUtility.UrlEncode(name);
                items.Add(new PopupItem { title = name, url = url });
            }
            if (items.Count > 0)
                groups.Add(new PopupGroup { title = title, items = items });
        }

        addGroup("tag", "Thẻ");
        addGroup("model", "Diễn viên");
        addGroup("studio", "Hãng phim");

        if (!string.IsNullOrEmpty(uri) && HasRelated(html))
        {
            groups.Add(new PopupGroup
            {
                title = "Liên quan",
                items = new List<PopupItem>
                {
                    new PopupItem
                    {
                        title = "Video liên quan",
                        plain = true,
                        url = host + "/porndig?rel=" + HttpUtility.UrlEncode(uri)
                    }
                }
            });
        }

        return groups.Count > 0 ? new PopupResult { groups = groups } : null;
    }

    public class PopupResult
    {
        public object[] items { get; set; } = new object[0];
        public List<PopupGroup> groups { get; set; }
    }

    public class PopupGroup
    {
        public string title { get; set; }
        public List<PopupItem> items { get; set; }
    }

    public class PopupItem
    {
        public string title { get; set; }
        public string url { get; set; }
        public bool plain { get; set; }
        public bool play { get; set; }
    }
}
