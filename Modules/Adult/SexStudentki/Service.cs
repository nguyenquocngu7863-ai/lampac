using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace SexStudentki;

public static class SexStudentkiTo
{
    // Tube (RU), HTML server-side. NextHUB sex-studentki.yaml port (2026-12-24).
    //   list   : /videos?page={pg}          (24/tp, ?page=N)
    //   sort   : /videos/popular|trending|feed?page={pg}
    //   cat    : /{slug}?page={pg}          (300 muc, slug RUS co dau cach/tieng Nga -> UrlEncode)
    //   search : CSR (/sitemap/search.js) -> khong lam duoc server-side; menu KHONG co dong Tim kiem.
    // Detail: <video id="player"><source src="https://studentki.cloud/v/{id}.mp4?md5=&expires=">
    //   (expires ~3h) -> 206 video/mp4 khi co Referer x.sex-studentki.one.
    public const string SiteHost = "https://x.sex-studentki.one";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static readonly Regex HostRx = new("^(?:[a-z0-9-]+\\.)?sex-studentki\\.(?:one|live)$", RegexOptions.IgnoreCase);

    // Sort chi o list toan cuc (do that: /videos, /videos/popular, /videos/trending, /videos/feed
    // tra item khac nhau; category KHONG nhan sort — ?sort= bi bo qua => ClampSort theo c).
    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mới nhất"),
        ("popular", "Phổ biến"),
        ("trending", "Xu hướng"),
        ("feed", "Phổ biến nhất")
    };

    public static string ClampSort(string sort) => ClampSort(sort, null);

    public static string ClampSort(string sort, string c)
    {
        if (!string.IsNullOrWhiteSpace(c))
            return "";
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        foreach (var x in Sorts)
        {
            if (x.slug == sort)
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
        return "Mới nhất";
    }

    // Slug category co the chua dau cach / chu Cyrillic (vd "азиатки и японки", "секс за деньги").
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/');
        if (c.Length == 0 || c.Length > 80)
            return null;
        if (Regex.IsMatch(c, "[/\\\\?&#%]"))
            return null;
        return c;
    }

    // Phan trang: ?page=N (do 2026-12-24: /videos?page=2 24 item khac trang 1;
    // /videos/page/2 -> 404 => chi ?page=).
    public static string Uri(string host, string c, string sort, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        host = host.TrimEnd('/');

        c = ClampC(c);
        sort = ClampSort(sort, c);

        string path;
        if (!string.IsNullOrEmpty(c))
            path = "/" + System.Uri.EscapeDataString(c);
        else if (!string.IsNullOrEmpty(sort))
            path = "/videos/" + sort;
        else
            path = "/videos";

        return pg > 1 ? $"{host}{path}?page={pg}" : host + path;
    }

    // ===== danh sach video =====
    // <div id="124481" class="video trailer">
    //  <a href="/video/<slug>">
    //   <img class="image loading" src="/images/124481.webp" alt="...">
    //   <h3><div class="title" title="...">TEN</div>
    //     <div class="info">
    //       <span class="info-column column-model">...<div class="div-link model-name" data-href="/модель/x">Model</div></span>
    //       <span class="info-column"><i class="icon icon-clock"></i><span>26:06</span></span>
    //       <span class="info-column"><i class="icon icon-eye"></i><span>149K</span></span>
    //   </h3></a></div>
    // Card co 2 dang: "class=\"video trailer\"" (list) va "class=\"video mini trailer\""
    // (recomends trong detail) -> split theo 'class="video ' roi loc card co href /video/.
    const string CardSplit = "class=\"video ";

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
            string href = card.Match("href=\"(/video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href))
                href = card.Match("href=\"(https?://[^\"]*/video/[^\"]+)\"");
            if (string.IsNullOrEmpty(href) || !seen.Add(href))
                continue;

            string title = card.Match("class=\"title\"[^>]*title=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("class=\"title\"[^>]*>\\s*([^<]+?)\\s*</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("class=\"image[^\"]*\"[^>]*src=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            if (!string.IsNullOrEmpty(img) && img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            // duration tu span trong column icon-clock
            string dur = card.Match("icon-clock\"></i><span>([^<]{1,12})</span>", trim: true);
            if (dur != null && !Regex.IsMatch(dur, "^\\d{1,2}:\\d{2}$"))
                dur = null;

            // quality: site khong in badge chat luong tren card -> null.
            var item = new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title.Trim()),
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                picture = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img),
                time = string.IsNullOrEmpty(dur) ? null : dur,
                json = true,
                quality = null,
                bookmark = new Bookmark()
                {
                    site = "sexstudentki",
                    href = href,
                    image = string.IsNullOrEmpty(img) ? null : HttpUtility.HtmlDecode(img)
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Tong so trang: <div class="pagination">... last a[href*="?page=N"]  (chi in ~7 link dau).
    public static int Pages(ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return 1;
        string t = html.ToString();
        int i = t.IndexOf("class=\"pagination\"", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return 1;
        string seg = t.Substring(i, Math.Min(2000, t.Length - i));
        int max = 1;
        foreach (Match m in Regex.Matches(seg, "\\?page=(\\d+)"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max)
                max = n;
        }
        return Math.Max(max, 1);
    }

    // ===== detail / stream =====
    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrEmpty(uri))
            return null;
        uri = uri.Trim();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var u = new Uri(uri);
            if (!HostRx.IsMatch(u.Host))
                return null;
            uri = u.AbsolutePath;
        }
        if (!Regex.IsMatch(uri, "^/video/[^/?#]+$"))
            return null;
        return uri;
    }

    // <video id="player" ...><source src="https://studentki.cloud/v/12670.mp4?md5=..&expires=.."></video>
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        Match m = Regex.Match(html,
            "<source[^>]+src=\"(https?://[^\"]+\\.mp4[^\"]*)\"",
            RegexOptions.IgnoreCase);
        if (!m.Success)
        {
            m = Regex.Match(html,
                "\"file\"\\s*:\\s*\"(https?://[^\"]+\\.mp4[^\"]*)\"",
                RegexOptions.IgnoreCase);
        }
        if (!m.Success)
            return qualitys;

        string url = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim());
        qualitys["auto"] = url;
        return qualitys;
    }

    public static bool HasRelated(string html)
        => !string.IsNullOrEmpty(html)
            && html.IndexOf("videos-page mini", StringComparison.OrdinalIgnoreCase) >= 0;

    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int i = html.IndexOf("videos-page mini", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        return Playlist(route, html.Slice(i));
    }

    // ===== taxonomy =====
    // Site in ten the loai tieng Nga -> dung ban dich tieng Viet tinh theo slug that.
    public sealed class TaxItem
    {
        public string name { get; set; }
        public string slug { get; set; }
    }

    public static List<TaxItem> CategoryList(ReadOnlySpan<char> html)
        => new List<TaxItem>(CatsFallback);

    public static readonly TaxItem[] CatsFallback =
    {
        new TaxItem { name = "Nga", slug = "rus" },
        new TaxItem { name = "Tình dục đẹp", slug = "hq-porn" },
        new TaxItem { name = "Nga tự quay", slug = "home-rus" },
        new TaxItem { name = "Alt girl", slug = "alt-girl" },
        new TaxItem { name = "Nga trò chuyện", slug = "talking-rus" },
        new TaxItem { name = "Hậu môn", slug = "anal" },
        new TaxItem { name = "Ngoại tình", slug = "cheating" },
        new TaxItem { name = "Mạnh bạo", slug = "rough" },
        new TaxItem { name = "Mẹ và người già", slug = "milfs" },
        new TaxItem { name = "Xuất tinh trong", slug = "creampie" },
        new TaxItem { name = "Ngực lớn", slug = "big-tits" },
        new TaxItem { name = "Châu Á", slug = "азиатки и японки" },
        new TaxItem { name = "Khẩu giao nữ", slug = "pussy-licking" },
        new TaxItem { name = "Anh em", slug = "bro-sis" },
        new TaxItem { name = "Cưỡng bức", slug = "forced" },
        new TaxItem { name = "MFM", slug = "mfm" },
        new TaxItem { name = "Dễ thương", slug = "cuties" },
        new TaxItem { name = "Cực khoái rung người", slug = "shiver" },
        new TaxItem { name = "Thủ dâm nữ", slug = "masturbation" },
        new TaxItem { name = "POV", slug = "pov" },
        new TaxItem { name = "Mập", slug = "chubby" },
        new TaxItem { name = "Mẹ và con trai", slug = "mother-and-son" },
        new TaxItem { name = "Dương vật lớn", slug = "big-cocks" },
        new TaxItem { name = "Mông đẹp", slug = "elastic-ass" },
        new TaxItem { name = "Nhỏ nhắn", slug = "mini" },
        new TaxItem { name = "Khiêu dâm", slug = "erotic" },
        new TaxItem { name = "Ngủ", slug = "sleeping" },
        new TaxItem { name = "Người đẹp", slug = "beauties" },
        new TaxItem { name = "Có trò chuyện", slug = "talking" },
        new TaxItem { name = "Quần tất", slug = "stockings" },
        new TaxItem { name = "Loạn luân", slug = "incest" },
        new TaxItem { name = "Quan hệ nhóm", slug = "group" },
        new TaxItem { name = "Thâm nhập kép", slug = "double" },
        new TaxItem { name = "Khẩu giao", slug = "blowjob" },
        new TaxItem { name = "Say", slug = "drunked" },
        new TaxItem { name = "Cận cảnh", slug = "zoomed" },
        new TaxItem { name = "Khẩu giao sâu", slug = "deep-blowjob" },
        new TaxItem { name = "Squirt", slug = "squirt" },
        new TaxItem { name = "Nữ với nữ", slug = "girls-love" },
        new TaxItem { name = "Mông lớn", slug = "большие попки" },
        new TaxItem { name = "FMF", slug = "fmf" },
        new TaxItem { name = "Cưỡi", slug = "riding" },
        new TaxItem { name = "Mẹ Nga", slug = "milfs-rus" },
        new TaxItem { name = "Tình dục nóng", slug = "hot-sex" },
        new TaxItem { name = "Bố và con gái", slug = "father-and-daughter" },
        new TaxItem { name = "Mát-xa", slug = "massage" },
        new TaxItem { name = "Tự nhiên", slug = "real" },
        new TaxItem { name = "Cuckold", slug = "cuckold" },
        new TaxItem { name = "Xuất tinh vào họng", slug = "cum-throat" },
        new TaxItem { name = "Váy", slug = "skirts" },
        new TaxItem { name = "Gầy trẻ", slug = "skinny-teens" },
        new TaxItem { name = "Xuất tinh vào miệng", slug = "cum-mouth" },
        new TaxItem { name = "Hậu môn Nga", slug = "russian-anal" },
        new TaxItem { name = "Trinh", slug = "defloration" },
        new TaxItem { name = "Phòng tắm", slug = "bathroom" },
        new TaxItem { name = "Từ phía sau", slug = "doggystyle" },
        new TaxItem { name = "Cực khoái nữ", slug = "woman-orgasms" },
        new TaxItem { name = "Quan hệ nhóm Nga", slug = "rus-orgy" },
        new TaxItem { name = "Đồ chơi tình dục", slug = "sex-toys" },
        new TaxItem { name = "Bạn bè", slug = "friends" },
        new TaxItem { name = "Người lạ", slug = "strangers" },
        new TaxItem { name = "Khác chủng tộc", slug = "interracial" },
        new TaxItem { name = "Tóc vàng", slug = "blondes" },
        new TaxItem { name = "Gái gọi", slug = "whores" },
        new TaxItem { name = "Swingers", slug = "свингеры" },
        new TaxItem { name = "Mại dâm", slug = "секс за деньги" },
        new TaxItem { name = "Hậu môn đau", slug = "painful-anal" },
        new TaxItem { name = "Ngực săn chắc", slug = "firm-tits" },
        new TaxItem { name = "Solo", slug = "соло" },
        new TaxItem { name = "Ngồi lên mặt", slug = "facesitting" },
        new TaxItem { name = "Trong xe", slug = "в авто" },
        new TaxItem { name = "Ngực đẹp", slug = "perfect-tits" },
        new TaxItem { name = "Trên xe", slug = "tights" },
        new TaxItem { name = "Loạn luân Nga", slug = "russian-incest" },
        new TaxItem { name = "Cực khoái hậu môn", slug = "anal-orgasm" },
        new TaxItem { name = "Sexwife", slug = "sexwife" },
        new TaxItem { name = "Sục cho nam", slug = "jerking" },
        new TaxItem { name = "Giáo viên", slug = "teacher" },
        new TaxItem { name = "Nga dài", slug = "long-rus" },
        new TaxItem { name = "BDSM", slug = "бдсм" },
        new TaxItem { name = "Da đen", slug = "негритянки" },
        new TaxItem { name = "Nhiều tinh dịch", slug = "много спермы" },
        new TaxItem { name = "Đồ lót đẹp", slug = "sexy-underwear" },
        new TaxItem { name = "Cọ xát", slug = "трутся о член" },
        new TaxItem { name = "Pickup", slug = "pickuped" },
        new TaxItem { name = "Nụ hôn", slug = "kisses" },
        new TaxItem { name = "Ngoài trời", slug = "nature" },
        new TaxItem { name = "Nằm ngửa", slug = "on-back" },
        new TaxItem { name = "Tóc nâu", slug = "brunette" },
        new TaxItem { name = "Quan hệ mạnh", slug = "hardcore" },
        new TaxItem { name = "Trói", slug = "bondage" },
        new TaxItem { name = "Mông đẹp", slug = "nice-ass" },
        new TaxItem { name = "Quần tất đen", slug = "black-stockings" },
        new TaxItem { name = "Cho nữ", slug = "for-girls" },
        new TaxItem { name = "Hậu môn với mẹ", slug = "anal-mature" },
        new TaxItem { name = "Giáo viên và sinh viên", slug = "студент" },
        new TaxItem { name = "Xuất tinh vào mông", slug = "кончают в попку" },
        new TaxItem { name = "Ba người", slug = "threesome" },
        new TaxItem { name = "Xuất tinh lên mặt", slug = "facial" },
        new TaxItem { name = "Đứng", slug = "секс стоя" },
        new TaxItem { name = "Tự quay", slug = "home-porn" },
        new TaxItem { name = "Cosplay", slug = "косплей" },
        new TaxItem { name = "Nhà bếp", slug = "kitchen" },
        new TaxItem { name = "Ngực nhỏ", slug = "small-tits" },
        new TaxItem { name = "Rên đẹp", slug = "groan" },
        new TaxItem { name = "Nơi công cộng", slug = "на публике" },
        new TaxItem { name = "Cuckold nữ", slug = "женский куколдинг" },
        new TaxItem { name = "Tóc đỏ", slug = "redhead" },
        new TaxItem { name = "Mỹ Latin", slug = "латинки" },
        new TaxItem { name = "Dildo", slug = "дилдо" },
        new TaxItem { name = "Nhà tắm", slug = "в бане" },
        new TaxItem { name = "Nhẹ nhàng", slug = "нежный секс" },
        new TaxItem { name = "Rimming nam", slug = "rimming-for-man" },
        new TaxItem { name = "Chân", slug = "ножки" },
        new TaxItem { name = "Mỹ", slug = "американское" },
        new TaxItem { name = "Mặc quần áo", slug = "dressed" },
        new TaxItem { name = "Hậu môn mạnh", slug = "rough-anal" },
        new TaxItem { name = "Tư thế 69", slug = "sex69" },
        new TaxItem { name = "Foot fetish", slug = "футфетиш" },
        new TaxItem { name = "Tiệc", slug = "vpiska" },
        new TaxItem { name = "Lừa", slug = "шантаж" },
        new TaxItem { name = "Bao cao su", slug = "condoms" },
        new TaxItem { name = "Khách sạn", slug = "в отеле" },
        new TaxItem { name = "Ký túc xá", slug = "hostel" },
        new TaxItem { name = "Mang thai", slug = "pregnant" },
        new TaxItem { name = "Nhìn trộm", slug = "peeping" },
        new TaxItem { name = "Sỉ nhục", slug = "унижение девушки" },
        new TaxItem { name = "Quyến rũ", slug = "seduced" },
        new TaxItem { name = "Văn phòng", slug = "office" },
        new TaxItem { name = "Fisting", slug = "fisting" },
        new TaxItem { name = "Hậu môn trẻ", slug = "anal-young-girls" },
        new TaxItem { name = "Ngực tự nhiên", slug = "натуральные сиськи" },
        new TaxItem { name = "Hầu gái", slug = "maid" },
        new TaxItem { name = "Dương vật nhỏ", slug = "cocks-comfort" },
        new TaxItem { name = "Tổng hợp", slug = "подборки" },
        new TaxItem { name = "Liếm ngực", slug = "boobs-licking" },
        new TaxItem { name = "Âm vật lớn", slug = "большой клитор" },
        new TaxItem { name = "Nói bậy Nga", slug = "dirty-talk-russian" },
        new TaxItem { name = "Mông nhỏ", slug = "маленькие попки" },
        new TaxItem { name = "Âm đạo ướt", slug = "wet-pussies" },
        new TaxItem { name = "Với sếp", slug = "boss-male" },
        new TaxItem { name = "Đại học", slug = "university" },
        new TaxItem { name = "Dương vật to", slug = "толстые члены" },
        new TaxItem { name = "Rimming nữ", slug = "rimming-for-girls" },
        new TaxItem { name = "Tất", slug = "socks" },
        new TaxItem { name = "Camera ẩn", slug = "hidden-cam" },
        new TaxItem { name = "Mẹ và con gái", slug = "mother-and-daughter" },
        new TaxItem { name = "Âm đạo đẹp", slug = "сочные киски" },
        new TaxItem { name = "Bác sĩ và y tá", slug = "медсестра" },
        new TaxItem { name = "Lỗ nhỏ", slug = "узкие дырочки" },
        new TaxItem { name = "Không ngực", slug = "no-boobs" },
        new TaxItem { name = "Vợ chồng", slug = "married" },
        new TaxItem { name = "Nằm nghiêng", slug = "секс боком" },
        new TaxItem { name = "Núm vú lớn", slug = "soski" },
        new TaxItem { name = "Trẻ", slug = "молодые" },
        new TaxItem { name = "Trên tàu", slug = "в поезде" },
        new TaxItem { name = "Khẩu giao đẹp", slug = "красивый минет" },
        new TaxItem { name = "Tư thế lạ", slug = "необычные позы" },
        new TaxItem { name = "Bodysuit", slug = "в боди" },
        new TaxItem { name = "Cao", slug = "tall-girls" },
        new TaxItem { name = "Cặp đôi", slug = "couples" },
        new TaxItem { name = "Tóc bob", slug = "hair-kare" },
        new TaxItem { name = "Xuất tinh vào quần lót", slug = "кончают в трусики" },
        new TaxItem { name = "Đánh mông", slug = "порка" },
        new TaxItem { name = "JOI", slug = "joi" },
        new TaxItem { name = "Khẩu giao ướt", slug = "слюнявый минет" },
        new TaxItem { name = "Đồ bơi", slug = "в купальнике" },
        new TaxItem { name = "Webcam", slug = "webcam" },
        new TaxItem { name = "Xuất tinh tập thể", slug = "creampie-gangbang" },
        new TaxItem { name = "Sinh viên nữ", slug = "студентка" },
        new TaxItem { name = "Tinh dịch nữ", slug = "женская сперма" },
        new TaxItem { name = "Dương vật khổng lồ", slug = "огромные члены" },
        new TaxItem { name = "Năm mới", slug = "new-year-porn" },
        new TaxItem { name = "Giày cao gót", slug = "shoes" },
        new TaxItem { name = "Đeo kính", slug = "glasses" },
        new TaxItem { name = "Thư ký", slug = "секретарша" },
        new TaxItem { name = "Hậu môn gầy", slug = "skinny-anal" },
        new TaxItem { name = "Cầu thang", slug = "в подъезде" },
        new TaxItem { name = "Quý bà", slug = "госпожа" },
        new TaxItem { name = "Nga ngắn", slug = "short-rus" },
        new TaxItem { name = "Phòng ngủ", slug = "в спальне" },
        new TaxItem { name = "Nga nóng", slug = "hot-russian-sex" },
        new TaxItem { name = "Kẹp ngực", slug = "tits-fuck" },
        new TaxItem { name = "POV nữ", slug = "женский pov" },
        new TaxItem { name = "Cởi đồ", slug = "раздевание" },
        new TaxItem { name = "Da nâu", slug = "смуглые" },
        new TaxItem { name = "TikTok", slug = "tiktok" },
        new TaxItem { name = "Bế trên tay", slug = "on-hands" },
        new TaxItem { name = "Không cạo", slug = "unshaved" },
        new TaxItem { name = "Dầu", slug = "oiled" },
        new TaxItem { name = "Ăn tinh dịch", slug = "едят сперму" },
        new TaxItem { name = "Quần tất trắng", slug = "white-stockings" },
        new TaxItem { name = "Chân (footjob)", slug = "footjob" },
        new TaxItem { name = "Áo choàng", slug = "в халате" },
        new TaxItem { name = "Nói bậy", slug = "пошлые разговоры" },
        new TaxItem { name = "Âm đạo đẹp", slug = "pussies" },
        new TaxItem { name = "Thủ dâm nữ", slug = "мастурбируют девушке" },
        new TaxItem { name = "Quan hệ tập thể", slug = "ебут толпой" },
        new TaxItem { name = "Rên sung sướng", slug = "кричат от удовольствия" },
        new TaxItem { name = "Nằm sấp", slug = "секс на животе" },
        new TaxItem { name = "Khẩu giao nữ với mẹ", slug = "cuni-mature" },
        new TaxItem { name = "Thủ dâm cùng nhau", slug = "взаимная мастурбация" },
        new TaxItem { name = "Khiêu dâm Nga", slug = "erotic-rus" },
        new TaxItem { name = "Máy tình dục", slug = "секс-машины" },
        new TaxItem { name = "Cực khoái đẹp", slug = "orgasm" },
        new TaxItem { name = "Ông già và béo", slug = "old-n-fat" },
        new TaxItem { name = "Nút hậu môn", slug = "анальная пробка" },
        new TaxItem { name = "Phòng gym", slug = "в спортзале" },
        new TaxItem { name = "Thử vai", slug = "casting" },
        new TaxItem { name = "Cô ruột", slug = "тётя" },
        new TaxItem { name = "Dịch bôi trơn", slug = "женская смазка" },
        new TaxItem { name = "Nam tập gym", slug = "накаченные" },
        new TaxItem { name = "Biến thái", slug = "perverts" },
        new TaxItem { name = "Bệnh viện", slug = "в больнице" },
        new TaxItem { name = "Nhút nhát", slug = "modest" },
        new TaxItem { name = "Âm đạo rộng", slug = "wide-pussy" },
        new TaxItem { name = "Nuốt tinh dịch", slug = "слизала сперму" },
        new TaxItem { name = "Ngón tay vào hông", slug = "палец в попку" },
        new TaxItem { name = "Khẩu giao nhẹ nhàng", slug = "нежный минет" },
        new TaxItem { name = "Bất tỉnh", slug = "unconscious" },
        new TaxItem { name = "Đồng phục", slug = "uniform" },
        new TaxItem { name = "Hậu môn với quần tất", slug = "anal-stockings" },
        new TaxItem { name = "Xuất tinh lên ngực", slug = "cum-tits" },
        new TaxItem { name = "Chia sẻ tinh dịch", slug = "sperm-share" },
        new TaxItem { name = "Strap-on", slug = "страпон" },
        new TaxItem { name = "Trên bàn", slug = "на столе" },
        new TaxItem { name = "Phòng thay đồ", slug = "в раздевалке" },
        new TaxItem { name = "Âm đạo cạo", slug = "shaved-pussy" },
        new TaxItem { name = "Nga với dương vật lớn", slug = "russian-big-cock" },
        new TaxItem { name = "Xuất tinh lên đồ lót", slug = "cum-wear" },
        new TaxItem { name = "Đồ ngủ", slug = "в пижаме" },
        new TaxItem { name = "Phủ đầy tinh dịch", slug = "all-in-cum" },
        new TaxItem { name = "Bãi biển", slug = "на пляже" },
        new TaxItem { name = "Cọ âm đạo nhau", slug = "трутся кисками" },
        new TaxItem { name = "Tóc lạ", slug = "unusual" },
        new TaxItem { name = "Nga đẹp", slug = "rus-hq" },
        new TaxItem { name = "Rất mạnh bạo", slug = "очень жёсткое" },
        new TaxItem { name = "Tất golf", slug = "in-golfs" },
        new TaxItem { name = "Nước ngoài", slug = "norus" },
        new TaxItem { name = "Da trắng", slug = "pale" },
        new TaxItem { name = "Xuất tinh lên âm đạo", slug = "cum-vagina" },
        new TaxItem { name = "Có hình xăm", slug = "tattooed" },
        new TaxItem { name = "Kiến thức", slug = "познавательное" },
        new TaxItem { name = "Liếm tinh hoàn", slug = "лижут яйца" },
        new TaxItem { name = "Hồ bơi", slug = "в бассейне" },
        new TaxItem { name = "Tóc mái", slug = "с чёлкой" },
        new TaxItem { name = "Ngực silicon", slug = "силиконовая грудь" },
        new TaxItem { name = "Thoát y", slug = "стриптиз" },
        new TaxItem { name = "Bukkake", slug = "буккаке" },
        new TaxItem { name = "Đức", slug = "немецкое" },
        new TaxItem { name = "Tây Ban Nha", slug = "испанское" },
        new TaxItem { name = "Quần tất da", slug = "skin-stockings" },
        new TaxItem { name = "Chú và cháu gái", slug = "дядя и племянница" },
        new TaxItem { name = "Mông tròn", slug = "круглые попки" },
        new TaxItem { name = "Tỉa lông", slug = "интимные стрижки" },
        new TaxItem { name = "Tiểu", slug = "pissing" },
        new TaxItem { name = "Ngoài đường", slug = "на улице" },
        new TaxItem { name = "Nữ sếp", slug = "начальница" },
        new TaxItem { name = "Cao su", slug = "латекс" },
        new TaxItem { name = "Âm đạo bị chơi nhiều", slug = "раздолбанная пизда" },
        new TaxItem { name = "Ghế sofa", slug = "на диване" },
        new TaxItem { name = "Tiết sữa", slug = "lactation" },
        new TaxItem { name = "Hentai thật", slug = "хентай в реале" },
        new TaxItem { name = "Tóc ngắn", slug = "short-hair" },
        new TaxItem { name = "Da rám nắng", slug = "загорелые" },
        new TaxItem { name = "Tóc tết", slug = "с косичками" },
        new TaxItem { name = "Âm đạo đỏ", slug = "excited-pussy" },
        new TaxItem { name = "Ngực nhún", slug = "прыгающая грудь" },
        new TaxItem { name = "Áo ngủ", slug = "в пеньюаре" },
        new TaxItem { name = "Làm nhục nam", slug = "унижение парня" },
        new TaxItem { name = "Pháp", slug = "французское" },
        new TaxItem { name = "Ý", slug = "итальянское" },
        new TaxItem { name = "Cực khoái cùng lúc", slug = "одновременный оргазм" },
        new TaxItem { name = "Xuất tinh lên tóc", slug = "cum-hair" },
        new TaxItem { name = "Xuất tinh vào bao", slug = "кончают в презерватив" },
        new TaxItem { name = "Xuất tinh lên bụng", slug = "cum-stomach" },
        new TaxItem { name = "Tóc nâu", slug = "brown-haired" },
        new TaxItem { name = "Séc", slug = "чешское" },
        new TaxItem { name = "Núm vú xuyên", slug = "проколотые соски" },
        new TaxItem { name = "Porn 2016-2017", slug = "porn2016-2017" },
        new TaxItem { name = "Ukraine", slug = "украинское" },
        new TaxItem { name = "ASMR", slug = "asmr" },
        new TaxItem { name = "Mơn trớn lâu", slug = "длительные ласки" },
        new TaxItem { name = "Tóc dài", slug = "long-hair" },
        new TaxItem { name = "Phim dài", slug = "long-vids" },
        new TaxItem { name = "Bóp cổ", slug = "придушивают" },
        new TaxItem { name = "Thô bạo", slug = "брутальные" },
        new TaxItem { name = "Phim ngắn", slug = "short-vids" },
        new TaxItem { name = "Porn 2019", slug = "porn-2019" },
        new TaxItem { name = "Porn 2020", slug = "porn-2020" },
        new TaxItem { name = "Cực khoái núm vú", slug = "оргазм сосков" },
        new TaxItem { name = "Thay đồ", slug = "переодевание" },
        new TaxItem { name = "Nam có râu", slug = "бородатые" },
        new TaxItem { name = "Bôi trơn", slug = "смазка" },
        new TaxItem { name = "Xuất tinh lên quần tất", slug = "на чулки" },
        new TaxItem { name = "Porn Nga 2025", slug = "rus-porn-2025" },
        new TaxItem { name = "Cực khoái", slug = "оргазмы" },
        new TaxItem { name = "Kích thích núm vú", slug = "стимуляция сосков" },
        new TaxItem { name = "Xuất tinh lên mông", slug = "cum-ass" },
        new TaxItem { name = "Porn 2021", slug = "porn-2021" },
        new TaxItem { name = "Dương vật đẹp", slug = "красивые члены" }
    };

    public static string CatTitle(string c)
    {
        c = ClampC(c);
        if (c == null)
            return null;
        foreach (var x in CatsFallback)
        {
            if (string.Equals(x.slug, c, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return c;
    }

    public static string CatName(string slug, string raw)
    {
        foreach (var x in CatsFallback)
        {
            if (string.Equals(x.slug, slug, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return PrettifySlug(slug);
    }

    public static List<MenuItem> MenuHead(string host, string search, string sort, string c)
    {
        var menu = new List<MenuItem>();
        if (string.IsNullOrWhiteSpace(search))
        {
            // Sort chi co o list toan cuc (category khong nhan sort).
            if (string.IsNullOrWhiteSpace(c))
            {
                var sub = new List<MenuItem>(Sorts.Length);
                foreach (var s in Sorts)
                    sub.Add(new MenuItem(s.label, host + "/sexstudentki?sort=" + HttpUtility.UrlEncode(s.slug)));
                menu.Add(new MenuItem()
                {
                    title = "Sắp xếp: " + SortLabel(sort),
                    playlist_url = "submenu",
                    submenu = sub
                });
            }
        }
        return menu;
    }

    static string CatLabel(List<TaxItem> cats, string c)
    {
        c = ClampC(c);
        if (c == null)
            return "Tất cả";
        foreach (var x in cats)
        {
            if (string.Equals(x.slug, c, StringComparison.OrdinalIgnoreCase))
                return x.name;
        }
        return c;
    }

    public static List<MenuItem> Menu(string host, List<TaxItem> categories, string c = null)
    {
        host = host.TrimEnd('/');
        var menu = new List<MenuItem>(1);
        if (categories == null || categories.Count == 0)
            return menu;

        // Chia nhom <= 300/submenu (o day ~200 muc => 1 submenu).
        var sub = new List<MenuItem>(categories.Count);
        foreach (var x in categories)
            sub.Add(new MenuItem(x.name, host + "/sexstudentki?c=" + HttpUtility.UrlEncode(x.slug)));

        menu.Add(new MenuItem()
        {
            title = "Thể loại: " + CatLabel(categories, c),
            playlist_url = "submenu",
            submenu = sub
        });
        return menu;
    }

    // ===== popup long-press =====
    // Detail: tags info-rows -> <a href="/slug" class="button button-white">ten</a>
    //   model: <a class="tag-modifier" href="/модель/miss nimpho"> -> chi hien thi (search CSR -> khong bam duoc)
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var models = new List<PopupItem>();
        var seenM = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string modelName = null;
        Match mm = Regex.Match(html, "class=\"tag-modifier\"[^>]*href=\"(/[^\"]+)\"[^>]*>.*?<span itemprop=\"name\">([^<]+)</span>", RegexOptions.Singleline);
        if (mm.Success)
        {
            modelName = HttpUtility.HtmlDecode(mm.Groups[2].Value.Trim());
            string href = mm.Groups[1].Value;
            if (!string.IsNullOrEmpty(modelName) && seenM.Add(modelName) && !HasCyrillic(modelName))
            {
                models.Add(new PopupItem
                {
                    title = modelName,
                    url = host + "/sexstudentki?c=" + HttpUtility.UrlEncode(href.Trim('/'))
                });
            }
        }

        var cats = new List<PopupItem>();
        var seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int ti = html.IndexOf("tags info-rows", StringComparison.OrdinalIgnoreCase);
        if (ti >= 0)
        {
            int tend = html.IndexOf("tags-alt info-rows", ti, StringComparison.OrdinalIgnoreCase);
            string tseg = tend > ti ? html.Substring(ti, tend - ti) : html.Substring(ti);
            foreach (Match m in Regex.Matches(tseg,
                "<a href=\"([^\"]+)\"\\s+class=\"button button-white\">\\s*([^<]{1,60}?)\\s*</a>",
                RegexOptions.IgnoreCase))
            {
                string slug = m.Groups[1].Value.Trim('/');
                string name = HttpUtility.HtmlDecode(m.Groups[2].Value.Trim());
                if (string.IsNullOrEmpty(slug) || string.IsNullOrWhiteSpace(name) || !seenC.Add(slug))
                    continue;
                if (HasCyrillic(name))
                    name = CatName(slug, name);
                cats.Add(new PopupItem
                {
                    title = name,
                    url = host + "/sexstudentki?c=" + HttpUtility.UrlEncode(slug)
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
                        url = host + "/sexstudentki?rel=" + HttpUtility.UrlEncode(uri)
                    }
                }
            });
        }

        return groups.Count > 0 ? new PopupResult { groups = groups } : null;
    }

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
