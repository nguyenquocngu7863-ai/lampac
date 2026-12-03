using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
namespace Vtrahe;
public static class VtraheTo
{
    // site: DLE + cp1251, CDN vstor.top, player jwplayers.js
    public const string SiteHost = "https://x.vtrahe.io";

    // home: / ; page: /latest-updates/page/{pg}/
    // category: /{slug}/[{page}/{pg}/] ; list: /top/ , /most-popular/
    // search: /index.php?do=search&subaction=search&story={q}[&search_start={pg}&result_from={(pg-1)*12+1}]
    public static string Uri(string host, string category, string search, int pg, string list = null)
    {
        if (!string.IsNullOrEmpty(search))
        {
            string u = $"{host}/index.php?do=search&subaction=search&story={HttpUtility.UrlEncode(search)}";
            if (pg > 1)
                u += $"&search_start={pg}&result_from={(pg - 1) * 12 + 1}";
            return u;
        }

        if (!string.IsNullOrEmpty(category))
            return pg > 1 ? $"{host}/{category}/page/{pg}/" : $"{host}/{category}/";

        if (IsList(list))
            return pg > 1 ? $"{host}/{list}/page/{pg}/" : $"{host}/{list}/";

        return pg > 1 ? $"{host}/latest-updates/page/{pg}/" : $"{host}/";
    }

    // danh sách toàn cục (đo 2026-12-03: tập phim khác nhau, có phân trang)
    public static readonly (string slug, string label)[] Lists =
    {
        ("latest-updates", "Mới nhất"),
        ("top", "Top đánh giá"),
        ("most-popular", "Phổ biến")
    };

    public static bool IsList(string list)
        => !string.IsNullOrEmpty(list) && Array.Exists(Lists, x => x.slug == list);

    public static string ClampList(string list, string search, string category)
        => string.IsNullOrEmpty(search) && string.IsNullOrEmpty(category) && IsList(list) ? list : null;

    public static string ListLabel(string list)
        => Array.Find(Lists, x => x.slug == list).label;

    // Thể loại lấy động từ #leftcat của trang chủ; nhãn tiếng Việt (luật menu VN/EN)
    static readonly Dictionary<string, string> CatLabel = new()
    {
        ["fullhd"] = "Full HD",
        ["ultra-hd-4k-porn"] = "4K",
        ["aziatskoe-porno"] = "Châu Á",
        ["analnoe-porno"] = "Lỗ nhị",
        ["bolshie-siski"] = "Vú to",
        ["bolshie-chleny"] = "Hàng khủng",
        ["gruppovoe-porno"] = "Tập thể",
        ["domashnee-porno"] = "Tự quay",
        ["zrelye-zhenshhiny"] = "Chín chắn",
        ["kastingi"] = "Casting",
        ["konchayushhie"] = "Bắn tinh",
        ["drochka-i-masturbaciya"] = "Thủ dâm",
        ["minet-i-oralnyj-seks"] = "Oral",
        ["porno-s-negrami-i-mulatkami"] = "Da màu",
        ["porno-vecherinki"] = "Tiệc tùng",
        ["porno-zvyozdy"] = "Ngôi sao",
        ["porno-35"] = "Dưới 35 tuổi",
        ["porno-parodies"] = "Nhại phim",
        ["seks-po-pyani"] = "Say rượu",
        ["russkoe-porno"] = "Nga",
        ["seks-na-ulice-i-nudisty"] = "Ngoài trời",
        ["skrytaya-kamera"] = "Camera ẩn",
        ["sperma"] = "Tinh dịch",
        ["tolstushki"] = "Mập",
        ["fetish-i-prochee"] = "Fetish",
        ["sorts"] = "Tuyển chọn"
    };

    public static bool IsCategory(string slug)
        => !string.IsNullOrEmpty(slug) && CatLabel.ContainsKey(slug);

    public static string CatName(string slug)
        => slug != null && CatLabel.TryGetValue(slug, out string label) ? label : null;

    public static List<MenuItem> Categories(string host, ReadOnlySpan<char> html)
    {
        var result = new List<MenuItem>();
        if (html.IsEmpty)
            return result;

        int idx = html.IndexOf("id=\"leftcat\"");
        if (idx < 0)
            return result;

        var block = html.Slice(idx);
        int end = block.IndexOf("</div>");
        if (end > 0)
            block = block.Slice(0, end);

        var rx = Rx.Split("href=\"" + SiteHost + "/", block, 1);
        if (rx.Count == 0)
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rx.Rows())
        {
            string slug = row.Match("^([a-z0-9-]+)/\"");
            if (string.IsNullOrEmpty(slug) || !seen.Add(slug))
                continue;
            if (!CatLabel.TryGetValue(slug, out string label))
                continue;
            result.Add(new MenuItem(label, host + "/vtrahe?c=" + slug));
        }
        return result;
    }

    public static List<PlaylistItem> Playlist(string host, ReadOnlySpan<char> html)
        => Cards(host, html);

    // "Похожие видео" của trang detail
    public static List<PlaylistItem> Related(string host, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int idx = html.IndexOf("relattitle");
        if (idx < 0)
            return null;
        return Cards(host, html.Slice(idx));
    }

    // card: <div class="preview_screen"><a href="...html"><img ...><div class="dlit">38:06</div>...<div class="quality">FULL HD</div></a></div>
    //       <div class="preview_title"><a href="...">Title</a></div>
    static List<PlaylistItem> Cards(string host, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        var cards = Rx.Split("<div class=\"preview_screen\">", html, 1);
        if (cards.Count == 0)
            return null;
        var playlists = new List<PlaylistItem>(cards.Count);
        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a href=\"([^\"]+\\.html)\"");
            if (string.IsNullOrEmpty(href))
                continue;
            string title = card.Match("class=\"preview_title\"><a href=\"[^\"]+\">([^<]+)</a>");
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(title))
                continue;
            string img = card.Match("<img src=\"([^\"]+)\"");
            string time = card.Match("<div class=\"dlit\">([^<]+)</div>", trim: true);
            string uri = href.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? href : host + (href.StartsWith("/") ? "" : "/") + href;
            uri = uri.Replace(SiteHost, "");
            playlists.Add(new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title),
                video = "vtrahe/vidosik?uri=" + HttpUtility.UrlEncode(uri),
                picture = img,
                time = time,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "vtrahe",
                    href = uri,
                    image = img
                }
            });
        }
        return playlists.Count > 0 ? playlists : null;
    }

    // chỉ nhận /YYYY/MM/DD/slug.html — chặn SSRF/host lạ
    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        uri = uri.Trim();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (!uri.StartsWith(SiteHost + "/", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = uri.Substring(SiteHost.Length);
        }
        if (!uri.StartsWith("/") || !uri.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            return null;
        if (uri.IndexOfAny(new[] { '?', '#', ' ', '\r', '\n' }) >= 0)
            return null;
        return uri;
    }
}

public static partial class VtraheStream
{
    // data-q = "1080p;md5;FHD 1080p;1985250;1796262254;TokenA,720p;md5;HD 720p;257250;..;TokenB,..."
    // data-n = node CDN (d3) ; data-id = id video
    // stream = https://{n}.vstor.top/whlvid/{ts}/{token}/{folder}/{id}/{id}{_q}.mp4/{id}{_q}.mp4
    //          folder = floor(id/1000)*1000 ; {_q} rỗng với 720p, "_"+quality với các mức khác
    // Đo 2026-12-03: cả 4 quality (1080p/720p/480p/240p) trả 206 video/mp4 + box ftyp.
    public static StreamItem Stream(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        string dataQ = Rx.Match(html, "id=\"player\"[^>]*data-q=\"([^\"]+)\"");
        string dataN = Rx.Match(html, "id=\"player\"[^>]*data-n=\"([^\"]+)\"");
        string dataId = Rx.Match(html, "id=\"player\"[^>]*data-id=\"([^\"]+)\"");
        if (string.IsNullOrEmpty(dataQ) || string.IsNullOrEmpty(dataN) || string.IsNullOrEmpty(dataId))
            return null;
        if (!int.TryParse(dataId, out int id) || id <= 0)
            return null;

        string folder = (id / 1000 * 1000).ToString();
        var qualitys = new Dictionary<string, string>();

        foreach (string part in dataQ.Replace("&nbsp;", " ").Split(','))
        {
            string[] f = part.Split(';');
            if (f.Length < 6)
                continue;
            string quality = f[0].Trim();
            string ts = f[4].Trim();
            string token = f[5].Trim();
            if (string.IsNullOrEmpty(quality) || string.IsNullOrEmpty(ts) || string.IsNullOrEmpty(token))
                continue;
            string suffix = quality.Equals("720p", StringComparison.OrdinalIgnoreCase) ? "" : "_" + quality;
            qualitys[quality] = $"https://{dataN}.vstor.top/whlvid/{ts}/{token}/{folder}/{id}/{id}{suffix}.mp4/{id}{suffix}.mp4";
        }

        if (qualitys.Count == 0)
            return null;

        foreach (string q in new[] { "1080p", "480p", "240p", "720p" })
        {
            if (qualitys.TryGetValue(q, out string u)) { qualitys["auto"] = u; break; }
        }

        return new StreamItem() { qualitys = qualitys };
    }

    // Dòng 3 "Danh sách" — list toàn cục, KHÔNG mang c/search
    public static List<MenuItem> ListMenu(string host)
    {
        var items = new List<MenuItem>(VtraheTo.Lists.Length);
        foreach (var x in VtraheTo.Lists)
            items.Add(new MenuItem(x.label, host + "/vtrahe?list=" + x.slug));
        return items;
    }

    // Chip thể loại của CHÍNH video: <div class="catspisok"><div class="catt">Категории:</div><a href=".../{slug}/">Tên</a>...
    public static List<PopupItem> Chips(string host, ReadOnlySpan<char> html)
    {
        var list = new List<PopupItem>();
        if (html.IsEmpty)
            return list;

        int idx = html.IndexOf("catspisok");
        if (idx < 0)
            return list;
        int end = html.Slice(idx).IndexOf("tagsspisok");
        var block = end > 0 ? html.Slice(idx, end) : html.Slice(idx);

        var rx = Rx.Split("href=\"" + VtraheTo.SiteHost + "/", block, 1);
        if (rx.Count == 0)
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rx.Rows())
        {
            string slug = row.Match("^([a-z0-9-]+)/\"");
            if (string.IsNullOrEmpty(slug) || !seen.Add(slug))
                continue;
            if (!VtraheTo.IsCategory(slug))
                continue;
            string title = row.Match(">([^<]+)</a>");
            string label = VtraheTo.CatName(slug);
            if (string.IsNullOrWhiteSpace(label))
                label = HttpUtility.HtmlDecode(title.Trim());
            list.Add(new PopupItem
            {
                title = label,
                url = host + "/vtrahe?c=" + slug
            });
        }
        return list;
    }

    // Popup long-press: thể loại của video + "Liên quan"
    public static PopupResult Popup(string host, string uri, ReadOnlySpan<char> html)
    {
        var groups = new List<PopupGroup>();

        var chips = Chips(host, html);
        if (chips.Count > 0)
            groups.Add(new PopupGroup { title = "Thể loại", items = chips });

        if (!string.IsNullOrEmpty(uri) && html.IndexOf("relattitle") >= 0)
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
                        url = host + "/vtrahe?rel=" + HttpUtility.UrlEncode(uri)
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
