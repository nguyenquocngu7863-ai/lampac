using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Lenkino;

public static class LenkinoTo
{
    // KVS tube (RU), UTF-8. HTTP thuong (curl_cffi) tai duoc list/detail/stream (200 video/mp4).
    public const string SiteHost = "https://wes.lenkino.adult";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== danh sach (top-level) =====
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("top-porno", "Hay nhất"),
        ("hot-porno", "Người đẹp")
    };

    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        switch (sort)
        {
            case "top-porno":
            case "hot-porno":
            case "top":
                return sort;
        }
        return "";
    }

    public static string SortLabel(string sort)
    {
        sort = ClampSort(sort);
        foreach (var x in Sorts)
        {
            if (x.slug == sort)
                return x.label;
        }
        if (sort == "top")
            return "Hay nhất";
        return "Mới nhất";
    }

    // c = "<slug>" (the loai dang path /<slug>/page/N)
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$", RegexOptions.IgnoreCase))
            return null;
        return c.ToLowerInvariant();
    }

    // Phan trang:
    //   home:     "/" ; "/page/{N}"
    //   sort:     "/{sort}/page/{N}"
    //   category: "/<slug>/page/{N}"
    //   catsort:  "/<slug>-top/page/{N}"
    //   search:   "/search/{q}/page/{N}"
    public static string Uri(string host, string search, string c, int pg, string sort)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(search))
        {
            string q = HttpUtility.UrlEncode(search.Trim().Replace(" ", "-"));
            return $"{host}/search/{q}/page/{pg}";
        }

        c = ClampC(c);
        sort = ClampSort(sort);

        if (!string.IsNullOrEmpty(c))
            return sort == "top"
                ? $"{host}/{c}-top/page/{pg}"
                : $"{host}/{c}/page/{pg}";

        if (!string.IsNullOrEmpty(sort))
            return $"{host}/{sort}/page/{pg}";

        return pg > 1 ? $"{host}/page/{pg}" : host + "/";
    }

    // ===== danh sach video =====
    // card: <div class="item"> <a href="https://www.lenkino.adult/<id>" class="len_pucl">
    //         <div class="itm-img" style="--vns-bg-img:url(...)"> <img data-srcset="...">
    //         <div class="itm-dur fnt-cs">28:02</div> </div>
    //         <div class="itm-tit"> TEN </div> </a> </div>
    const string CardSplit = "<div class=\"item\">";

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (html.IsEmpty)
            return null;

        var cards = Rx.Split(CardSplit, html, 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var card in cards.Rows())
        {
            string href = card.Match("href=\"(https?://(?:www\\.)?lenkino\\.adult/\\d+)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("class=\"itm-tit\">\\s*([^<]+?)\\s*</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+data-srcset=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            string preview = card.Match("data-preview=\"([^\"]+)\"");

            // Site chi in duration, KHONG in nhan chat luong dang chu -> quality = null.
            string dur = card.Match("class=\"itm-dur[^\"]*\">\\s*([^<]{1,20}?)\\s*</div>", trim: true);
            if (dur != null && dur.Length == 0)
                dur = null;

            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                picture = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img),
                time = string.IsNullOrEmpty(dur) ? null : HttpUtility.HtmlDecode(dur),
                json = true,
                quality = null,
                bookmark = new Bookmark()
                {
                    site = "lenkino",
                    href = href,
                    image = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img)
                }
            };

            if (!string.IsNullOrEmpty(preview))
                item.preview = HttpUtility.HtmlDecode(preview);

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    public static int Pages(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return 1;

        string t = html.ToString();
        var m = Regex.Match(t, "class=\"pgn-num\">\\s*\\d+\\s*/\\s*(\\d+)\\s*</span>", RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int n) && n > 1)
            return n;
        return 1;
    }

    // ===== detail / stream =====
    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        uri = uri.Trim();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            if (!Regex.IsMatch(uri, "^https?://(?:www\\.)?lenkino\\.adult/", RegexOptions.IgnoreCase))
                return null;
            uri = new Uri(uri).AbsolutePath;
        }
        if (!Regex.IsMatch(uri, "^/\\d+$"))
            return null;
        // /2257 la trang thong tin 18 U.S.C., khong phai video.
        if (uri == "/2257")
            return null;
        return uri;
    }

    // video_url: '...' + video_url_text: '480p'
    // video_alt_url: '...' + video_alt_url_text: '720p'
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        Match url = Regex.Match(html, "video_url:[\\t ]*'([^']+)'", RegexOptions.IgnoreCase);
        Match alt = Regex.Match(html, "video_alt_url:[\\t ]*'([^']+)'", RegexOptions.IgnoreCase);
        Match urlText = Regex.Match(html, "video_url_text:[\\t ]*'([^']+)'", RegexOptions.IgnoreCase);
        Match altText = Regex.Match(html, "video_alt_url_text:[\\t ]*'([^']+)'", RegexOptions.IgnoreCase);

        Add(qualitys, url, urlText, "auto");
        Add(qualitys, alt, altText, "720p");

        if (qualitys.Count == 0)
            return qualitys;

        if (!qualitys.ContainsKey("auto"))
        {
            foreach (string q in new[] { "1080p", "720p", "480p", "360p", "240p" })
            {
                if (qualitys.TryGetValue(q, out string u)) { qualitys["auto"] = u; break; }
            }
        }

        return qualitys;
    }

    static void Add(Dictionary<string, string> qualitys, Match url, Match text, string fallback)
    {
        if (!url.Success)
            return;
        string u = HttpUtility.HtmlDecode(url.Groups[1].Value.Trim());
        if (u.StartsWith("//", StringComparison.Ordinal))
            u = "https:" + u;
        if (!u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return;
        string q = text.Success ? text.Groups[1].Value.Trim().ToLowerInvariant() : fallback;
        if (string.IsNullOrEmpty(q))
            q = fallback;
        if (!qualitys.ContainsKey(q))
            qualitys[q] = u;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("list_videos_related_videos", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("list_videos_related_videos", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== taxonomy =====
    // Ten the loai lay tu site la tieng Nga -> dung ban dich tieng Viet tinh (dung slug).
    public static List<(string name, string slug)> CategoryList(ReadOnlySpan<char> html)
        => new List<(string name, string slug)>(CatsFallback);

    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Nga", "a1-russian"),
        ("Trưởng thành", "milf-porn"),
        ("Hình ảnh đẹp", "beautiful"),
        ("Mẹ kế giả tưởng", "stepmom"),
        ("Hậu môn", "anal-porno"),
        ("Ngực lớn", "big-tits"),
        ("Gợi cảm", "erotic"),
        ("Đồng tính nữ", "lesbi-porno"),
        ("Quan hệ nhóm tập thể", "group-videos"),
        ("POV", "pov"),
        ("BDSM", "bdsm"),
        ("Webcam", "webcam"),
        ("Gangbang", "gangbang"),
        ("Tự quay", "amateur"),
        ("Hai nữ một nam", "threesome-ffm"),
        ("Thử vai", "casting"),
        ("Khẩu giao nữ", "cunnilingus"),
        ("Mát-xa", "massage"),
        ("Thủ dâm nữ", "masturbation"),
        ("Khẩu giao", "blowjob"),
        ("Đơn", "solo"),
        ("Quan hệ mạnh", "hardcore"),
        ("Hai nam một nữ", "threesome-mmf"),
        ("Séc", "czech"),
        ("Tự quay Nga", "russian-amateur"),
        ("Người trẻ 18+", "teen"),
        ("Trưởng thành và trẻ", "old-young"),
        ("Sinh viên", "student"),
        ("Châu Á", "asian"),
        ("Mỹ Latin", "latina"),
        ("Bác sĩ và y tá", "nurse"),
        ("Thư ký", "secretary"),
        ("Người giữ trẻ", "babysitter"),
        ("Cheerleader", "cheerleader"),
        ("Nữ sinh viên", "schoolgirl"),
        ("Người hầu", "maid"),
        ("Giáo viên và học sinh", "teacher"),
        ("Tóc vàng", "blonde"),
        ("Tóc nâu", "brunette"),
        ("Tóc đỏ", "redhead"),
        ("Tóc ngắn", "short-hair"),
        ("Tóc dài", "long-hair"),
        ("Tóc tết", "pigtails"),
        ("Phòng tắm", "bathroom"),
        ("Trong xe", "car"),
        ("Văn phòng", "office"),
        ("Phòng ngủ", "bedroom"),
        ("Phòng tập", "gym"),
        ("Nhà bếp", "kitchen"),
        ("Bãi biển", "beach"),
        ("Ngoài trời", "outdoor"),
        ("Ghế sofa", "sofa"),
        ("Trên bàn", "table"),
        ("Thâm nhập kép", "double-penetration"),
        ("Cận cảnh", "close-up"),
        ("Rimming", "rimjob"),
        ("Giữa ngực", "titjob"),
        ("Tư thế cưỡi", "cowgirl"),
        ("Cực khoái", "orgasm"),
        ("Tư thế 69", "69"),
        ("Tư thế từ phía sau", "doggy-style"),
        ("Squirt", "squirt"),
        ("Thoát y", "striptease"),
        ("Mông lớn", "big-ass"),
        ("Kích thước rất lớn da đen", "bbc"),
        ("Dương vật lớn", "big-cock"),
        ("Dẻo dai", "flexible"),
        ("Ngực đẹp", "nice-tits"),
        ("Ngực nhỏ", "small-tits"),
        ("Ngực tự nhiên", "natural-tits"),
        ("Mông đẹp", "nice-ass"),
        ("Đã cạo", "shaved"),
        ("Không cạo", "hairy"),
        ("Đầy đặn", "bbw"),
        ("Mảnh mai", "skinny"),
        ("Ngực thẩm mỹ", "fake-tits"),
        ("Tạo hình vùng kín", "trimmed"),
        ("Da rám nắng", "tanned"),
        ("Sếp nam", "boss"),
        ("Bác sĩ", "doctor"),
        ("Huấn luyện viên", "trainer"),
        ("Đồ lót", "lingerie"),
        ("Vớ dài", "stockings"),
        ("Giày cao gót", "heels"),
        ("Vớ cao", "socks"),
        ("Latex", "latex"),
        ("Máy rung", "vibrator"),
        ("Dildo", "dildo"),
        ("Châu Âu", "european"),
        ("Yoga", "yoga"),
        ("Cuckold", "cuckold"),
        ("Quốc tế", "interracial"),
        ("Nơi công cộng", "public"),
        ("Làm quen", "pickup"),
        ("Swinger", "swingers"),
        ("Đồ chơi", "sex-toys"),
        ("Strap-on", "strapon"),
        ("Nút hậu môn", "buttplug"),
        ("Trói buộc", "bondage"),
        ("Nữ thống trị", "femdom"),
        ("Phục tùng", "submissive"),
        ("Fisting", "fisting"),
        ("Tôn sùng bàn chân", "footjob"),
        ("Nam da đen", "black"),
        ("Phụ nữ da đen", "ebony"),
        ("Da đen và tóc vàng", "black-blonde"),
        ("Bukkake", "bukkake"),
        ("Tinh dịch", "cumshot"),
        ("Chảy", "creampie"),
        ("Xuất tinh lên ngực", "cum-on-tits"),
        ("Xuất tinh lên mặt", "facial"),
        ("Nuốt tinh", "cum-swallow"),
        ("Xuất tinh lên mông", "cum-on-ass"),
        ("Xuất tinh lên vùng kín", "cum-on-pussy")
    };

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string sort, string c)
    {
        host = host.TrimEnd('/');
        string root = host + "/lenkino";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search))
            return res;

        c = ClampC(c);

        var sub = new List<MenuItem>();
        if (!string.IsNullOrEmpty(c))
        {
            sub.Add(new MenuItem("Mới nhất", root + "?c=" + HttpUtility.UrlEncode(c)));
            sub.Add(new MenuItem("Hay nhất", root + "?c=" + HttpUtility.UrlEncode(c) + "&sort=top"));
        }
        else
        {
            foreach (var x in Sorts)
            {
                string q = string.IsNullOrEmpty(x.slug) ? "" : "?sort=" + HttpUtility.UrlEncode(x.slug);
                sub.Add(new MenuItem(x.label, root + q));
            }
        }

        res.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort),
            playlist_url = "submenu",
            submenu = sub
        });

        return res;
    }

    public static List<MenuItem> Menu(
        string host,
        List<(string name, string slug)> categories)
    {
        host = host.TrimEnd('/');

        var menu = new List<MenuItem>(8);
        if (categories != null && categories.Count > 0)
        {
            foreach (var batch in ToChunks(categories, 25))
            {
                var sub = new List<MenuItem>(batch.Count);
                foreach (var x in batch)
                    sub.Add(new MenuItem(x.name, host + "/lenkino?c=" + HttpUtility.UrlEncode(x.slug)));
                menu.Add(new MenuItem()
                {
                    title = "Thể loại",
                    playlist_url = "submenu",
                    submenu = sub
                });
            }
        }

        return menu;
    }

    static IEnumerable<List<(string name, string slug)>> ToChunks(List<(string name, string slug)> src, int size)
    {
        for (int i = 0; i < src.Count; i += size)
        {
            int n = Math.Min(size, src.Count - i);
            yield return src.GetRange(i, n);
        }
    }

    // ===== popup long-press =====
    // Detail: div.vid-cat (the loai) + div.vid-mdl (dien vien).
    static bool HasCyrillic(string text)
        => !string.IsNullOrEmpty(text) && Regex.IsMatch(text, "[\\u0400-\\u04ff]");

    static string PrettifySlug(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return slug;
        var parts = slug.Split('-', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0)
                continue;
            parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
        }
        return string.Join(" ", parts);
    }

    static string CatName(string slug, string raw)
    {
        foreach (var x in CatsFallback)
        {
            if (string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return HasCyrillic(raw) ? PrettifySlug(slug) : raw;
    }

    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var models = new List<PopupItem>();
        var seenM = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int mi = html.IndexOf("vid-mdl", StringComparison.OrdinalIgnoreCase);
        if (mi >= 0)
        {
            int mend = html.IndexOf("</div></div></div>", mi, StringComparison.OrdinalIgnoreCase);
            string mseg = mend > mi ? html.Substring(mi, mend - mi) : html.Substring(mi);
            foreach (Match m in Regex.Matches(mseg,
                "<a[^>]+href=\"https?://(?:www\\.)?lenkino\\.adult/pornstar/([a-z0-9\\-]+)\"[^>]*>(.*?)</a>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                string slug = m.Groups[1].Value;
                string name = Regex.Match(m.Groups[2].Value, "alt=\"([^\"]+)\"").Groups[1].Value;
                if (string.IsNullOrWhiteSpace(name))
                    name = Regex.Match(m.Groups[2].Value, "class=\"itm-tit\">\\s*([^<]+?)\\s*</div>").Groups[1].Value;
                name = HttpUtility.HtmlDecode(Regex.Replace(name, "\\s+", " ").Trim());
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenM.Add(slug))
                    continue;
                if (HasCyrillic(name))
                    name = PrettifySlug(slug);
                models.Add(new PopupItem
                {
                    title = name,
                    url = host + "/lenkino?search=" + HttpUtility.UrlEncode(name)
                });
            }
        }

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ci = html.IndexOf("vid-cat", StringComparison.OrdinalIgnoreCase);
        if (ci >= 0)
        {
            int cend = html.IndexOf("vid-mdl", ci, StringComparison.OrdinalIgnoreCase);
            string cseg = cend > ci ? html.Substring(ci, cend - ci) : html.Substring(ci);
            foreach (Match m in Regex.Matches(cseg,
                "<a class=\"item\" href=\"https?://(?:www\\.)?lenkino\\.adult/([a-z0-9\\-]+)\"[^>]*>\\s*([^<]{1,50}?)\\s*</a>",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value;
                string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                name = CatName(slug, name);
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/lenkino?c=" + HttpUtility.UrlEncode(slug)
                });
            }
        }

        if (models.Count > 0)
            groups.Add(new PopupGroup { title = "Diễn viên", items = models });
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
                        url = host + "/lenkino?rel=" + HttpUtility.UrlEncode(uri)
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
