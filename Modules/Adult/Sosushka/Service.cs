using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Sosushka;

public static class SosushkaTo
{
    // Tube (RU), HTML server-side. NextHUB sosushka.yaml port.
    //   list: /new/page{N}/  (page1 = /new/)
    //   sort: /top/all/month/  /bests/all/month/
    //   cat:  /{slug}/page{N}/  catsort: /{slug}/popular/  /{slug}/rating/
    //   search: /search/{q}/  (site 1 trang)
    // Stream: detail co iframe /embed/<id>/ -> 4 source mp4 (1080/720/480/240) tren gi.sosushka.vip,
    // link video_* se 302 sang idcdn.top -> streamproxy=true.
    public const string SiteHost = "https://gi.sosushka.vip";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly Regex HostRx = new("^(?:[a-z0-9-]+\\.)?sosushka\\.(?:vip|me|tv)$", RegexOptions.IgnoreCase);

    // ===== sort =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("new", "Mới nhất"),
        ("top", "Phổ biến"),
        ("best", "Hay nhất")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "new";
        sort = sort.Trim().ToLowerInvariant();
        return sort switch
        {
            "top" => "top",
            "best" => "best",
            _ => "new"
        };
    }

    public static string SortLabel(string sort)
    {
        sort = ClampSort(sort);
        return sort == "top" ? "Phổ biến" : sort == "best" ? "Hay nhất" : "Mới nhất";
    }

    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (c.StartsWith("model:") || c.StartsWith("tag:"))
        {
            string v = c.Substring(c.IndexOf(':') + 1);
            return Regex.IsMatch(v, "^[a-z0-9_\\-]+$") ? v.Trim() : null;
        }
        if (!Regex.IsMatch(c, "^[a-z0-9_\\-]+$"))
            return null;
        switch (c)
        {
            case "new":
            case "top":
            case "bests":
            case "category":
            case "tags":
            case "models":
            case "studios":
            case "search":
            case "favorites":
            case "seks-videos":
                return null;
        }
        return c;
    }

    // 86 the loai (do tu /category/ 2026-12-21) — ten Nga -> bang Viet hoa duoi day.
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Châu Á", "asian"),
        ("Hậu môn", "anal"),
        ("BDSM", "bdsm"),
        ("Tóc vàng", "blonde"),
        ("Mông lớn", "big_ass"),
        ("Ngực lớn", "big_tits"),
        ("Núm vú lớn", "big_nipples"),
        ("Dương vật lớn", "big_dick"),
        ("Đã cạo", "shaved"),
        ("Tóc nâu", "brunette"),
        ("Mặc quần áo", "clothes"),
        ("Rậm lông", "hairy"),
        ("Nuốt tinh dịch", "swallow"),
        ("Khẩu giao sâu", "deepthroat"),
        ("Quan hệ nhóm", "group"),
        ("Thâm nhập kép", "double_penetration"),
        ("Tóc dài", "long_hair"),
        ("Tự quay", "amateur"),
        ("Thủ dâm", "wanking"),
        ("Châu Âu", "european"),
        ("Quan hệ mạnh", "hardcore"),
        ("FMF", "ffm"),
        ("Đồ chơi", "toys"),
        ("Cắt tỉa", "scissoring"),
        ("Tây Ban Nha", "spanish"),
        ("Kazakhstan", "kazahskoe"),
        ("Xuất tinh", "cumshot"),
        ("Xuất tinh vào miệng", "cum_in_mouth"),
        ("Xuất tinh bên trong", "creampie"),
        ("Tóc buộc đuôi", "pigtails"),
        ("Mông đẹp", "perfect_ass"),
        ("Nội y", "lingerie"),
        ("Người đẹp", "beautiful"),
        ("Ngực đẹp", "beautiful_tits"),
        ("Cận cảnh", "close_up"),
        ("Khẩu giao nữ", "pussy_licking"),
        ("Mỹ Latin", "latina"),
        ("Đồng tính nữ", "lesbiyanochki"),
        ("Tư thế ngược", "reverse_cowgirl"),
        ("Ngực nhỏ", "small_tits"),
        ("MILF", "milf"),
        ("Mát-xa", "massage"),
        ("Thủ dâm nữ", "masturbation"),
        ("Quốc tế", "interracial"),
        ("MFM", "mfm"),
        ("Dễ thương", "cute"),
        ("Khẩu giao", "blowjob"),
        ("Nhỏ nhắn", "petite"),
        ("Người trẻ", "teen"),
        ("Cao gót", "high_heels"),
        ("Ngoài trời", "outdoor"),
        ("Nơi công cộng", "public"),
        ("Tư thế cưỡi", "riding"),
        ("Ngực tự nhiên", "natural_tits"),
        ("Da đen", "ebony"),
        ("Cực khoái", "orgasm"),
        ("Góc nhìn thứ nhất", "pov"),
        ("Xỏ khuyên", "piercings"),
        ("Đi tiểu", "peeing"),
        ("Hôn", "kissing"),
        ("Tư thế từ phía sau", "doggystyle"),
        ("Nôn nao", "gagging"),
        ("Sinh hoạt tình dục thực tế", "reality"),
        ("Rimming", "rimming"),
        ("Lãng mạn", "romantic"),
        ("Người Nga", "russian"),
        ("Tóc đỏ", "redhead"),
        ("Với phụ nữ Nhật", "japanese"),
        ("Quan hệ ba người", "threesome"),
        ("Cặp đôi", "couple"),
        ("Ngực silicon", "fake_tits"),
        ("Xinh xắn", "babe"),
        ("Squirt", "squirting"),
        ("Một mình", "solo_girl"),
        ("Tinh dịch trên ngực", "cum_on_tits"),
        ("Xuất tinh lên mặt", "facial"),
        ("Thể thao", "workout"),
        ("Thoát y", "striptease"),
        ("Hình xăm", "tattoo"),
        ("Ngồi lên mặt", "facesitting"),
        ("BDSM nhẹ", "fetish"),
        ("Dùng ngón tay", "fingering"),
        ("Fisting", "fisting"),
        ("Mảnh mai", "skinny"),
        ("Tất chân", "stockings"),
        ("Khiêu dâm", "softcore")
    };

    public static string CatTitle(string slug)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(slug))
            return null;
        foreach (var x in CatsFallback)
            if (x.slug == slug) return x.name;
        return Regex.Replace(slug.Replace('_', ' ').Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // URL do 2026-12-21:
    //   new  : /new/ ; /new/page{N}/
    //   top  : /top/all/month/ ; /top/all/month/page{N}/
    //   best : /bests/all/month/ ; /bests/all/month/page{N}/
    //   cat  : /{c}/ ; /{c}/page{N}/   (top: /{c}/popular/ ; best: /{c}/rating/)
    //   search: /search/{q}/  (1 trang)
    public static string Uri(string host, string search, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');
        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
            return $"{host}/search/{HttpUtility.UrlEncode(search.Trim().Replace(' ', '-'))}/";

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
        {
            string tail = sort == "top" ? "/popular" : sort == "best" ? "/rating" : "";
            return pg > 1 ? $"{host}/{c}{tail}/page{pg}/" : $"{host}/{c}{tail}/";
        }

        string sortPath = sort == "top" ? "/top/all/month" : sort == "best" ? "/bests/all/month" : "/new";
        return pg > 1 ? $"{host}{sortPath}/page{pg}/" : $"{host}{sortPath}/";
    }

    // ===== danh sach video =====
    //   <div class="thumb">
    //     <div class="item" data-preview-video="true" data-preview-src="...mp4">
    //       <a href="https://gi.sosushka.vip/video/<slug>/">
    //         <div class="thumb-image wide-ratio">
    //           <img ... data-src=".../50500_5min.jpg" alt="TEN">
    //           <span class="overlay top-right">FULL HD</span>
    //         <div class="meta">... <span class="right"><i class="far fa-clock"></i> 30:57</span></div>
    //         <p><i class="fa fa-play"></i> TEN</p>
    const string CardSplit = "<div class=\"thumb\">";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        string t = html.ToString();
        // Chi lay khoi danh sach chinh (bo qua block "Популярные" / sidebar cung class thumb).
        int start = t.IndexOf("thumbs-wrap", StringComparison.OrdinalIgnoreCase);
        if (start > 0)
            t = t.Substring(start);
        int end = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        if (end > 0 && end > 200)
            t = t.Substring(0, end);

        var cards = Rx.Split(CardSplit, t.AsSpan(), 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("<a href=\"(https?://[^\"]+/video/[^\"]+/)\"");
            if (string.IsNullOrWhiteSpace(href))
                continue;

            string abs = HttpUtility.HtmlDecode(href.Trim());
            string path = abs;
            if (abs.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!System.Uri.TryCreate(abs, UriKind.Absolute, out var u))
                    continue;
                path = u.AbsolutePath;
            }
            var m = Regex.Match(path, "^/video/([^/]+)/?$");
            if (!m.Success)
                continue;
            string slug = m.Groups[1].Value;
            if (!seen.Add(slug))
                continue;

            string title = card.Match("<p><i[^>]*></i>\\s*([^<]+)</p>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true);
            title = HttpUtility.HtmlDecode(Regex.Replace(title ?? "", "<[^>]+>", "").Trim());
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-src=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();

            string dur = card.Match("class=\"right\"><i\\s+class=\"far fa-clock\"></i>\\s*([0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)", trim: true);

            // Site in badge chat luong "FULL HD" / "HD" o goc phai (span.overlay.top-right) -> quality.
            string quality = card.Match("<span class=\"overlay top-right\">([^<]+)</span>", trim: true);

            playlists.Add(new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                quality = string.IsNullOrEmpty(quality) ? null : HttpUtility.HtmlDecode(quality),
                json = true,
                bookmark = new Bookmark()
                {
                    site = "sosushka",
                    href = abs,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            });
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Phan trang: data-more-pages="598" (tong so trang). Search khong co pagination -> 1.
    public static int Pages(ReadOnlySpan<char> html, int pg)
    {
        if (html.IsEmpty)
            return pg;

        var m = Regex.Match(html.ToString(), "data-more-pages=\"(\\d+)\"", RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int total) && total >= pg)
            return total;
        return pg;
    }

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
        var m = Regex.Match(uri, "^/video/([^/]+)/?$");
        if (!m.Success)
            return null;
        return "/video/" + m.Groups[1].Value + "/";
    }

    // <iframe id="frame-player" src="https://gi.sosushka.vip/embed/50500/">
    public static string EmbedUrl(string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;
        var m = Regex.Match(html, "<iframe[^>]+src=\"(https?://[^\"]+/embed/[^\"]+)\"", RegexOptions.IgnoreCase);
        if (!m.Success)
            return null;
        return HttpUtility.HtmlDecode(m.Groups[1].Value).Trim();
    }

    // <source src=".../video_full_hd/<slug>" type="video/mp4" size="1080">
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        foreach (Match m in Regex.Matches(html, "<source[^>]+src=\"(https?://[^\"]+)\"[^>]*size=\"(\\d+)\"", RegexOptions.IgnoreCase))
        {
            string url = HttpUtility.HtmlDecode(m.Groups[1].Value).Trim();
            string q = m.Groups[2].Value + "p";
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || qualitys.ContainsKey(q))
                continue;
            qualitys[q] = url;
        }

        if (qualitys.Count > 0)
        {
            foreach (var k in new[] { "720p", "480p", "240p", "1080p" })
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

    const string RelatedHeading = "Похожие видео";

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html) && html.IndexOf(RelatedHeading, StringComparison.OrdinalIgnoreCase) >= 0;

    // Khoi "Похожие видео" (video-or-model video-related): cung class thumb.
    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("video-related", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // class="full-links": 3 block full-links-items:
    //   [fa-tags]  <a href="/<slug>/">... (categories)
    //   [fa-user]  <a href="/model/<slug>/">...
    //   [fa-hashtag] <a href="/tags/<slug>/">...
    public static List<(string kind, string slug, string name)> Links(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        int i = html.IndexOf("class=\"full-links\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return res;
        string seg = html.Substring(i, Math.Min(9000, html.Length - i));

        var blocks = Regex.Split(seg, "<div class=\"full-links-items\">", RegexOptions.IgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var block in blocks)
        {
            string kind = block.Contains("fa-user") ? "model"
                : block.Contains("fa-hashtag") ? "tag"
                : block.Contains("fa-tags") || block.Contains("fa-tag") ? "cat"
                : null;
            if (kind == null)
                continue;

            string pattern = kind == "model"
                ? "<a href=\"https?://[^\"]+/model/([^/\"]+)/\">\\s*<i[^>]*></i>\\s*([^<]+?)\\s*</a>"
                : kind == "tag"
                    ? "<a href=\"https?://[^\"]+/tags/([^/\"]+)/\">\\s*<i[^>]*></i>\\s*([^<]+?)\\s*</a>"
                    : "<a href=\"https?://[^\"]+/([a-z0-9_]+)/\">\\s*<i class=\"fa fa-tag\"></i>\\s*([^<]+?)\\s*</a>";

            foreach (Match m in Regex.Matches(block, pattern, RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value.ToLowerInvariant();
                string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
                if (string.IsNullOrWhiteSpace(name) || !seen.Add(kind + ":" + slug))
                    continue;
                res.Add((kind, slug, name));
            }
        }
        return res;
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        var menu = new List<MenuItem>
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/sosushka" }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return menu;

        var sub = new List<MenuItem>(3);
        foreach (var s in Sorts)
        {
            string cq = string.IsNullOrEmpty(ClampC(c)) ? "" : "&c=" + HttpUtility.UrlEncode(ClampC(c));
            sub.Add(new MenuItem(s.label, host + "/sosushka?sort=" + HttpUtility.UrlEncode(s.slug) + cq));
        }
        menu.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort),
            playlist_url = "submenu",
            submenu = sub
        });
        return menu;
    }

    public static List<MenuItem> Menu(string host, List<(string name, string slug)> categories, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/sosushka";
        var menu = new List<MenuItem>(1);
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
                string url = kind == "model" ? host + "/sosushka?c=model:" + HttpUtility.UrlEncode(x.slug)
                    : kind == "tag" ? host + "/sosushka?c=tag:" + HttpUtility.UrlEncode(x.slug)
                    : host + "/sosushka?c=" + HttpUtility.UrlEncode(x.slug);
                items.Add(new PopupItem { title = name, url = url });
            }
            if (items.Count > 0)
                groups.Add(new PopupGroup { title = title, items = items });
        }

        addGroup("cat", "Thể loại");
        addGroup("model", "Diễn viên");
        addGroup("tag", "Thẻ");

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
                        url = host + "/sosushka?rel=" + HttpUtility.UrlEncode(uri)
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
