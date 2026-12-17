using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Pornobriz;

public static class PornobrizTo
{
    // Tube Nga, UTF-8, HTML server-side.
    // Stream: /embed/<slug>/ -> 4 the <source ... size="1080|720|480|240">;
    //         moi URL 302 sang idcdn.top (*.mp4) => bat streamproxy de Lampac fetch/serve.
    // Tim kiem la POST /search/ (field "query"), chi an khop tieng Nga.
    public const string SiteHost = "https://pornobriz.com";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== sap xep (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("top", "Đánh giá cao"),
        ("best", "Phổ biến")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort switch
        {
            "top" => "top",
            "best" => "best",
            _ => ""
        };
    }

    public static string SortLabel(string sort)
    {
        string s = ClampSort(sort);
        foreach (var x in Sorts)
        {
            if (x.slug == s)
                return x.label;
        }
        return "Mới nhất";
    }

    // The loai = /{slug}/page{N}/
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9_\\-]+$", RegexOptions.IgnoreCase))
            return null;
        switch (c.ToLowerInvariant())
        {
            case "video":
            case "embed":
            case "search":
            case "tag":
            case "new":
            case "top":
            case "best":
            case "page":
            case "full_hd":
            case "login":
            case "registration":
            case "static":
            case "content":
                return null;
        }
        return c.ToLowerInvariant();
    }

    public static string Uri(string host, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        c = ClampC(c);
        if (!string.IsNullOrEmpty(c))
            return pg > 1 ? $"{host}/{c}/page{pg}/" : $"{host}/{c}/";

        // /top/page1/ va /best/page1/ bi site tra ve trang chu => trang 1 dung /top/ , /best/.
        string s = ClampSort(sort);
        if (s == "top")
            return pg > 1 ? $"{host}/top/page{pg}/" : $"{host}/top/";
        if (s == "best")
            return pg > 1 ? $"{host}/best/page{pg}/" : $"{host}/best/";

        return pg > 1 ? $"{host}/page{pg}/" : $"{host}/";
    }

    public static string SearchUrl(string host)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        return host.TrimEnd('/') + "/search/";
    }

    // ===== danh sach video =====
    // <div class="thumb_main">
    //   <a href="/video/<slug>/" rel="bookmark">
    //     <video data-preview="...">
    //     <img src="..." data-original="/content/screen/77/48988_11.jpg" alt="TEN">
    //     <div class="t-hd">FULL HD</div><div class="duration">47:03</div>
    //     <div class="th-title">TEN</div>
    const string CardSplit = "<div class=\"thumb_main\">";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();

        int pe = t.IndexOf("class=\"pag\"", StringComparison.OrdinalIgnoreCase);
        if (pe > 0)
            t = t.Substring(0, pe);

        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a href=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(href))
                continue;

            if (href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!System.Uri.TryCreate(href, UriKind.Absolute, out var u))
                    continue;
                href = u.AbsolutePath;
            }
            if (!Regex.IsMatch(href, "^/video/[a-z0-9_\\-]+/$", RegexOptions.IgnoreCase))
                continue;
            if (!seen.Add(href))
                continue;

            string title = card.Match("<div class=\"th-title\">(.*?)</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<[^>]+alt=\"([^\"]+)\"", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-original=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(/[^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            string dur = card.Match("<div class=\"duration\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);
            string hd = card.Match("<div class=\"t-hd\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);
            string quality = string.IsNullOrWhiteSpace(hd) ? null
                : (hd.IndexOf("FULL", StringComparison.OrdinalIgnoreCase) >= 0 ? "1080p" : "HD");

            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                quality = quality,
                bookmark = new Bookmark()
                {
                    site = "pornobriz",
                    href = href,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Listing: link /page{N}/ (home 342, category 9). Search (POST) khong co pager.
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        int best = pg;
        foreach (Match m in Regex.Matches(t, "/(?:[a-z0-9_\\-]+/)?page(\\d+)/", RegexOptions.IgnoreCase))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > best)
                best = n;
        }
        return best;
    }

    // ===== detail / embed / stream =====
    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        uri = uri.Trim();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (!System.Uri.TryCreate(uri, UriKind.Absolute, out var u))
                return null;
            if (!u.Host.Equals("pornobriz.com", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".pornobriz.com", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^/video/([a-z0-9_\\-]+)/$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return "/video/" + m.Groups[1].Value + "/";
    }

    public static string EmbedUrl(string detailUri)
    {
        var m = Regex.Match(detailUri ?? "", "^/video/([a-z0-9_\\-]+)/$", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return SiteHost + "/embed/" + m.Groups[1].Value + "/";
    }

    // <source src="https://.../xxx.mp4" type="video/mp4" size="1080">
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        string best = null;
        int bestH = 0;

        foreach (Match m in Regex.Matches(html,
            "<source[^>]+src=\"([^\"]+)\"[^>]+type=\"video/mp4\"[^>]+size=\"(\\d+)\"", RegexOptions.IgnoreCase))
        {
            string url = Normalize(m.Groups[1].Value);
            if (string.IsNullOrEmpty(url))
                continue;
            if (!int.TryParse(m.Groups[2].Value, out int h))
                continue;

            qualitys[h >= 1000 ? (h / 1000) + "080p" : h + "p"] = url;
            if (h > bestH)
            {
                bestH = h;
                best = url;
            }
        }

        if (best != null)
            qualitys["auto"] = best;

        return qualitys;
    }

    static string Normalize(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        url = HttpUtility.HtmlDecode(url.Trim()).Replace("\\u0026", "&").Replace("\\/", "/");
        if (url.StartsWith("//", StringComparison.Ordinal))
            url = "https:" + url;
        if (url.StartsWith("/", StringComparison.Ordinal))
            url = SiteHost + url;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        return url;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("floats clearfix related", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("floats clearfix related", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // ===== taxonomy =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Châu Á", "asian"),
        ("Quan hệ hậu môn", "anal"),
        ("BDSM", "bdsm"),
        ("Tóc vàng", "blonde"),
        ("Mông lớn", "big_ass"),
        ("Ngực lớn", "big_tits"),
        ("Dương vật lớn", "big_dick"),
        ("Đã cạo", "shaved"),
        ("Tóc nâu", "brunette"),
        ("Mặc quần áo", "clothes"),
        ("Không cạo", "hairy"),
        ("Nuốt tinh", "swallow"),
        ("Khẩu giao sâu", "deepthroat"),
        ("Quan hệ nhóm", "group"),
        ("Thâm nhập kép", "double_penetration"),
        ("Tóc dài", "long_hair"),
        ("Kích thích bằng tay", "wanking"),
        ("Quan hệ mạnh", "hardcore"),
        ("Hai nữ một nam", "ffm"),
        ("Đồ chơi", "toys"),
        ("Kazakhstan", "kazakh"),
        ("Tinh dịch", "cumshot"),
        ("Xuất tinh vào miệng", "cum_in_mouth"),
        ("Mông đẹp", "perfect_ass"),
        ("Đồ lót", "lingerie"),
        ("Người đẹp", "beautiful"),
        ("Ngực đẹp", "beautiful_tits"),
        ("Cận cảnh", "close_up"),
        ("Khẩu giao nữ", "pussy_licking"),
        ("Đồng tính nữ", "lesbian"),
        ("Nghiệp dư", "amateur"),
        ("Nhỏ nhắn", "petite"),
        ("Ngực nhỏ", "small_tits"),
        ("Phụ nữ trưởng thành", "milf"),
        ("Thủ dâm nữ", "masturbation"),
        ("Quốc tế", "interracial"),
        ("Hai nam một nữ", "mfm"),
        ("Đáng yêu", "cute"),
        ("Khẩu giao", "blowjob"),
        ("Người trẻ 18+", "seks-molodye"),
        ("Ngoài trời", "outdoor"),
        ("Nơi công cộng", "public"),
        ("Tư thế cưỡi", "riding"),
        ("Phụ nữ da đen", "ebony"),
        ("Cực khoái", "orgasm"),
        ("Góc nhìn thứ nhất", "pov"),
        ("Pissing", "peeing"),
        ("Hôn", "kissing"),
        ("Gagging", "gagging"),
        ("Không dàn dựng", "reality"),
        ("Rimming", "rimming"),
        ("Lãng mạn", "romantic"),
        ("Nga", "russian"),
        ("Tóc đỏ", "redhead"),
        ("Nhật Bản", "japanese"),
        ("Quan hệ ba người", "threesome"),
        ("Tư thế từ phía sau", "doggystyle"),
        ("Xinh xắn", "babe"),
        ("Squirt", "squirting"),
        ("Đơn", "solo_girl"),
        ("Xuất tinh lên mông", "creampie"),
        ("Xuất tinh lên ngực", "cum_on_tits"),
        ("Xuất tinh lên mặt", "facial"),
        ("Strap-on", "strap-on"),
        ("Thoát y", "striptease"),
        ("Tóc đen", "black-haired"),
        ("Fetish", "fetish"),
        ("Ngón tay", "fingering"),
        ("Fisting", "fisting"),
        ("Mảnh mai", "skinny"),
        ("Vớ dài", "stockings"),
        ("Gợi cảm", "erotika")
    };

    static string CatTitle(string slug)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(slug))
            return null;
        foreach (var x in CatsFallback)
        {
            if (x.slug == slug)
                return x.name;
        }
        return Regex.Replace(slug.Replace('_', ' ').Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornobriz";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search) || !string.IsNullOrEmpty(ClampC(c)))
            return res;

        var sub = new List<MenuItem>(Sorts.Length);
        foreach (var x in Sorts)
        {
            string q = string.IsNullOrEmpty(x.slug) ? "" : "?sort=" + HttpUtility.UrlEncode(x.slug);
            sub.Add(new MenuItem(x.label, root + q));
        }
        res.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort),
            playlist_url = "submenu",
            submenu = sub
        });

        return res;
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/pornobriz";

        var menu = new List<MenuItem>(4);
        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));
            string sel = string.IsNullOrEmpty(ClampC(c)) ? null : CatTitle(ClampC(c));
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + (sel ?? "Tất cả"),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return menu;
    }

    // ===== popup long-press =====
    // <div class="full-category">Категории: <a href="/blowjob/" title="Минет">... </div>
    // (Tags o <div class="full-category">Теги: ... -> bo qua)
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("full-category\">Категории:", StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            int end = html.IndexOf("</div>", ci, StringComparison.OrdinalIgnoreCase);
            string cseg = end > ci ? html.Substring(ci, end - ci) : html.Substring(ci, Math.Min(3000, html.Length - ci));
            foreach (Match m in Regex.Matches(cseg, "href=\"/([a-z0-9_\\-]+)/\"", RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value.ToLowerInvariant();
                if (ClampC(slug) == null || !seenC.Add(slug))
                    continue;
                string name = CatTitle(slug);
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/pornobriz?c=" + HttpUtility.UrlEncode(slug)
                });
            }
        }

        if (cats.Count > 0)
            groups.Add(new PopupGroup { title = "Thể loại", items = cats });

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
                        url = host + "/pornobriz?rel=" + HttpUtility.UrlEncode(uri)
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
