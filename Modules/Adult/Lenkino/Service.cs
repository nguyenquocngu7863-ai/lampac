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

    // Trang embed tra link thuc; link tu trang detail (mob.lenkino.love) tra placeholder
    // https://www.lenembed.com/static/vid/ahl.mp4 (302). Do 2026-12-15.
    public const string EmbedHost = "https://www.lenembed.com";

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

    // Embed page (lenembed.com/embed/<id>/) tra video_url thuc (480p); video_alt_url
    // trong embed la link trang chu -> chi lay duoc 480p tu embed.
    public static string EmbedUrl(string page)
    {
        if (string.IsNullOrEmpty(page))
            return null;
        string id = page.Trim('/');
        if (!Regex.IsMatch(id, "^\\d+$"))
            return null;
        return EmbedHost + "/embed/" + id + "/";
    }

    public static bool IsPlaceholder(string url)
        => string.IsNullOrEmpty(url)
           || url.IndexOf("lenembed.com/static/vid/", StringComparison.OrdinalIgnoreCase) >= 0;

    // Embed co video_alt_url tro ve nam root lenembed.com/<id> (khong phai file stream).
    public static bool IsEmbedHome(string url)
        => !string.IsNullOrEmpty(url)
           && url.IndexOf("/video_file/", StringComparison.OrdinalIgnoreCase) < 0
           && url.IndexOf("lenembed.com/", StringComparison.OrdinalIgnoreCase) >= 0;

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
    // ValueTuple KHONG serialize duoc qua hybridCache (doc lai ra list rong) -> dung class.
    public sealed class TaxItem
    {
        public string name { get; set; }
        public string slug { get; set; }
    }

    public static List<TaxItem> CategoryList(ReadOnlySpan<char> html)
        => new List<TaxItem>(CatsFallback);

    public static readonly TaxItem[] CatsFallback =
    {
        new TaxItem { name = "Nga", slug = "a1-russian" },
        new TaxItem { name = "Trưởng thành", slug = "milf-porn" },
        new TaxItem { name = "Hình ảnh đẹp", slug = "beautiful" },
        new TaxItem { name = "Mẹ kế giả tưởng", slug = "stepmom" },
        new TaxItem { name = "Hậu môn", slug = "anal-porno" },
        new TaxItem { name = "Ngực lớn", slug = "big-tits" },
        new TaxItem { name = "Gợi cảm", slug = "erotic" },
        new TaxItem { name = "Đồng tính nữ", slug = "lesbi-porno" },
        new TaxItem { name = "Quan hệ nhóm tập thể", slug = "group-videos" },
        new TaxItem { name = "POV", slug = "pov" },
        new TaxItem { name = "BDSM", slug = "bdsm" },
        new TaxItem { name = "Webcam", slug = "webcam" },
        new TaxItem { name = "Gangbang", slug = "gangbang" },
        new TaxItem { name = "Tự quay", slug = "amateur" },
        new TaxItem { name = "Hai nữ một nam", slug = "threesome-ffm" },
        new TaxItem { name = "Thử vai", slug = "casting" },
        new TaxItem { name = "Khẩu giao nữ", slug = "cunnilingus" },
        new TaxItem { name = "Mát-xa", slug = "massage" },
        new TaxItem { name = "Thủ dâm nữ", slug = "masturbation" },
        new TaxItem { name = "Khẩu giao", slug = "blowjob" },
        new TaxItem { name = "Đơn", slug = "solo" },
        new TaxItem { name = "Quan hệ mạnh", slug = "hardcore" },
        new TaxItem { name = "Hai nam một nữ", slug = "threesome-mmf" },
        new TaxItem { name = "Séc", slug = "czech" },
        new TaxItem { name = "Tự quay Nga", slug = "russian-amateur" },
        new TaxItem { name = "Người trẻ 18+", slug = "teen" },
        new TaxItem { name = "Trưởng thành và trẻ", slug = "old-young" },
        new TaxItem { name = "Sinh viên", slug = "student" },
        new TaxItem { name = "Châu Á", slug = "asian" },
        new TaxItem { name = "Mỹ Latin", slug = "latina" },
        new TaxItem { name = "Bác sĩ và y tá", slug = "nurse" },
        new TaxItem { name = "Thư ký", slug = "secretary" },
        new TaxItem { name = "Người giữ trẻ", slug = "babysitter" },
        new TaxItem { name = "Cheerleader", slug = "cheerleader" },
        new TaxItem { name = "Nữ sinh viên", slug = "schoolgirl" },
        new TaxItem { name = "Người hầu", slug = "maid" },
        new TaxItem { name = "Giáo viên và học sinh", slug = "teacher" },
        new TaxItem { name = "Tóc vàng", slug = "blonde" },
        new TaxItem { name = "Tóc nâu", slug = "brunette" },
        new TaxItem { name = "Tóc đỏ", slug = "redhead" },
        new TaxItem { name = "Tóc ngắn", slug = "short-hair" },
        new TaxItem { name = "Tóc dài", slug = "long-hair" },
        new TaxItem { name = "Tóc tết", slug = "pigtails" },
        new TaxItem { name = "Phòng tắm", slug = "bathroom" },
        new TaxItem { name = "Trong xe", slug = "car" },
        new TaxItem { name = "Văn phòng", slug = "office" },
        new TaxItem { name = "Phòng ngủ", slug = "bedroom" },
        new TaxItem { name = "Phòng tập", slug = "gym" },
        new TaxItem { name = "Nhà bếp", slug = "kitchen" },
        new TaxItem { name = "Bãi biển", slug = "beach" },
        new TaxItem { name = "Ngoài trời", slug = "outdoor" },
        new TaxItem { name = "Ghế sofa", slug = "sofa" },
        new TaxItem { name = "Trên bàn", slug = "table" },
        new TaxItem { name = "Thâm nhập kép", slug = "double-penetration" },
        new TaxItem { name = "Cận cảnh", slug = "close-up" },
        new TaxItem { name = "Rimming", slug = "rimjob" },
        new TaxItem { name = "Giữa ngực", slug = "titjob" },
        new TaxItem { name = "Tư thế cưỡi", slug = "cowgirl" },
        new TaxItem { name = "Cực khoái", slug = "orgasm" },
        new TaxItem { name = "Tư thế 69", slug = "69" },
        new TaxItem { name = "Tư thế từ phía sau", slug = "doggy-style" },
        new TaxItem { name = "Squirt", slug = "squirt" },
        new TaxItem { name = "Thoát y", slug = "striptease" },
        new TaxItem { name = "Mông lớn", slug = "big-ass" },
        new TaxItem { name = "Kích thước rất lớn da đen", slug = "bbc" },
        new TaxItem { name = "Dương vật lớn", slug = "big-cock" },
        new TaxItem { name = "Dẻo dai", slug = "flexible" },
        new TaxItem { name = "Ngực đẹp", slug = "nice-tits" },
        new TaxItem { name = "Ngực nhỏ", slug = "small-tits" },
        new TaxItem { name = "Ngực tự nhiên", slug = "natural-tits" },
        new TaxItem { name = "Mông đẹp", slug = "nice-ass" },
        new TaxItem { name = "Đã cạo", slug = "shaved" },
        new TaxItem { name = "Không cạo", slug = "hairy" },
        new TaxItem { name = "Đầy đặn", slug = "bbw" },
        new TaxItem { name = "Mảnh mai", slug = "skinny" },
        new TaxItem { name = "Ngực thẩm mỹ", slug = "fake-tits" },
        new TaxItem { name = "Tạo hình vùng kín", slug = "trimmed" },
        new TaxItem { name = "Da rám nắng", slug = "tanned" },
        new TaxItem { name = "Sếp nam", slug = "boss" },
        new TaxItem { name = "Bác sĩ", slug = "doctor" },
        new TaxItem { name = "Huấn luyện viên", slug = "trainer" },
        new TaxItem { name = "Đồ lót", slug = "lingerie" },
        new TaxItem { name = "Vớ dài", slug = "stockings" },
        new TaxItem { name = "Giày cao gót", slug = "heels" },
        new TaxItem { name = "Vớ cao", slug = "socks" },
        new TaxItem { name = "Latex", slug = "latex" },
        new TaxItem { name = "Máy rung", slug = "vibrator" },
        new TaxItem { name = "Dildo", slug = "dildo" },
        new TaxItem { name = "Châu Âu", slug = "european" },
        new TaxItem { name = "Yoga", slug = "yoga" },
        new TaxItem { name = "Cuckold", slug = "cuckold" },
        new TaxItem { name = "Quốc tế", slug = "interracial" },
        new TaxItem { name = "Nơi công cộng", slug = "public" },
        new TaxItem { name = "Làm quen", slug = "pickup" },
        new TaxItem { name = "Swinger", slug = "swingers" },
        new TaxItem { name = "Đồ chơi", slug = "sex-toys" },
        new TaxItem { name = "Strap-on", slug = "strapon" },
        new TaxItem { name = "Nút hậu môn", slug = "buttplug" },
        new TaxItem { name = "Trói buộc", slug = "bondage" },
        new TaxItem { name = "Nữ thống trị", slug = "femdom" },
        new TaxItem { name = "Phục tùng", slug = "submissive" },
        new TaxItem { name = "Fisting", slug = "fisting" },
        new TaxItem { name = "Tôn sùng bàn chân", slug = "footjob" },
        new TaxItem { name = "Nam da đen", slug = "black" },
        new TaxItem { name = "Phụ nữ da đen", slug = "ebony" },
        new TaxItem { name = "Da đen và tóc vàng", slug = "black-blonde" },
        new TaxItem { name = "Bukkake", slug = "bukkake" },
        new TaxItem { name = "Tinh dịch", slug = "cumshot" },
        new TaxItem { name = "Chảy", slug = "creampie" },
        new TaxItem { name = "Xuất tinh lên ngực", slug = "cum-on-tits" },
        new TaxItem { name = "Xuất tinh lên mặt", slug = "facial" },
        new TaxItem { name = "Nuốt tinh", slug = "cum-swallow" },
        new TaxItem { name = "Xuất tinh lên mông", slug = "cum-on-ass" },
        new TaxItem { name = "Xuất tinh lên vùng kín", slug = "cum-on-pussy" },};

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

    // `c` = slug the loai dang mo -> nhan "Thể loại: <ten>" (khong in slug).
    public static string CatLabel(List<TaxItem> list, string c)
    {
        string cc = ClampC(c);
        if (cc == null || list == null) return "Tất cả";
        foreach (var x in list)
            if (string.Equals((x.slug ?? "").Trim('/').ToLowerInvariant(), cc, StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrEmpty(x.name) ? x.slug : x.name;
        return "Tất cả";
    }

    public static List<MenuItem> Menu(
        string host,
        List<TaxItem> categories,
        string c = null)
    {
        host = host.TrimEnd('/');

        var menu = new List<MenuItem>(8);
        if (categories != null && categories.Count > 0)
        {
            var sub = new List<MenuItem>(categories.Count);
            foreach (var x in categories)
                sub.Add(new MenuItem(x.name, host + "/lenkino?c=" + HttpUtility.UrlEncode(x.slug)));
            menu.Add(new MenuItem()
            {
                title = "Thể loại: " + CatLabel(categories, c),
                playlist_url = "submenu",
                submenu = sub
            });
        }

        return menu;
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
