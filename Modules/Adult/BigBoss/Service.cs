using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;
namespace BigBoss;
public static class BigBossTo
{
    // KVS/Porntex tube, UTF-8, stream /common/getvideo/video.mp4?q=<quality> (302 -> cdn*.vids69.com).
    // Đo 2026-12-03: HTTP thường (urllib) tải được cả list/detail/stream (206 video/mp4) => không cần Chrome.
    public const string SiteHost = "https://bigboss.video";

    // list: latest /latest/ ; popular /videos/popular.html
    // category: /{slug}.html ; page N: /category/{slug}_page-{N}.html
    // search: /search/{q}/page/{pg}/
    public static readonly (string slug, string label)[] Lists =
    {
        ("latest", "Mới nhất"),
        ("popular", "Phổ biến")
    };

    public static bool IsList(string list)
        => !string.IsNullOrEmpty(list) && Array.Exists(Lists, x => x.slug == list);

    public static string ClampList(string list, string search, string category)
        => string.IsNullOrEmpty(search) && string.IsNullOrEmpty(category) && IsList(list) ? list : null;

    public static string ListLabel(string list)
        => Array.Find(Lists, x => x.slug == list).label;

    // Thể loại: slug THẬT lấy từ nav ./<slug>.html (yaml cũ lệch: aziatki/hentai/boooobs/orgia...).
    // Nhãn tiếng Việt (luật menu VN/EN).
    public static readonly (string slug, string label)[] Cats =
    {
        ("azians", "Châu Á"),
        ("anal", "Quan hệ hậu môn"),
        ("anilingys", "Rimming"),
        ("hentay", "Hentai"),
        ("bd-sm", "BDSM"),
        ("beremennie", "Mang thai"),
        ("bi-sexual", "Lưỡng tính"),
        ("big-butt", "Mông lớn"),
        ("bigtits", "Ngực lớn"),
        ("big-penis", "Dương vật lớn"),
        ("brat-i-sestra", "Anh em giả tưởng"),
        ("vrporn", "VR"),
        ("hairy", "Không cạo"),
        ("other", "Khác"),
        ("hotgays", "Đồng tính nam"),
        ("group", "Quan hệ nhóm"),
        ("nice-sex", "Dành cho nữ"),
        ("domashka", "Tự quay"),
        ("drochka-telkam", "Kích thích cho nữ"),
        ("dro4ka", "Kích thích bằng tay"),
        ("hard-sex", "Quan hệ mạnh"),
        ("webcam", "Ghi hình webcam"),
        ("stars", "Sao"),
        ("zrelye", "Trưởng thành"),
        ("kukold", "Cuckold"),
        ("hot-incest", "Gia đình giả tưởng"),
        ("kasting", "Thử vai"),
        ("kunnilingus", "Khẩu giao nữ"),
        ("lesbiyanka", "Đồng tính nữ"),
        ("milf", "Phụ nữ trưởng thành"),
        ("blackman", "Khác chủng tộc"),
        ("minet-video", "Khẩu giao"),
        ("molodue", "Người trẻ 18+"),
        ("sexmult", "Hoạt hình"),
        ("kamshotu", "Xuất tinh lên mặt"),
        ("pov-sex", "Góc nhìn thứ nhất"),
        ("parodii-i-kosplei", "Hóa trang"),
        ("funny-porn", "Hài hước"),
        ("retro-video", "Cổ điển"),
        ("rus", "Nga"),
        ("bbc", "Nam da đen"),
        ("svingeru", "Swinger"),
        ("sekretarshi", "Thư ký"),
        ("seks-vaif", "Chia sẻ bạn đời"),
        ("spy-cam", "Camera ẩn"),
        ("slyzhanki", "Người hầu"),
        ("solo-telki", "Solo nữ"),
        ("soloman", "Solo nam"),
        ("stydenti", "Sinh viên"),
        ("bbwsex", "Đầy đặn"),
        ("lady-boy", "Người chuyển giới"),
        ("fetish", "Fetish"),
        ("fisting", "Fisting"),
        ("classic-sex", "Gợi cảm")
    };

    static readonly Dictionary<string, string> CatLabel = BuildCatLabel();
    static Dictionary<string, string> BuildCatLabel()
    {
        var d = new Dictionary<string, string>(Cats.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var x in Cats) d[x.slug] = x.label;
        return d;
    }

    public static bool IsCategory(string slug)
        => !string.IsNullOrEmpty(slug) && CatLabel.ContainsKey(slug);

    public static string CatName(string slug)
        => slug != null && CatLabel.TryGetValue(slug, out string label) ? label : null;

    public static string Uri(string host, string category, string search, int pg, string list = null)
    {
        if (!string.IsNullOrEmpty(search))
            return $"{host}/search/{HttpUtility.UrlEncode(search)}/page/{pg}/";

        if (!string.IsNullOrEmpty(category))
            return pg > 1
                ? $"{host}/category/{category}_page-{pg}.html"
                : $"{host}/{category}.html";

        if (list == "popular")
            return pg > 1
                ? $"{host}/videos/popular_page-{pg}.html"
                : $"{host}/videos/popular.html";

        return pg > 1 ? $"{host}/latest/page-{pg}.html" : $"{host}/latest/";
    }

    public static List<MenuItem> ListMenu(string host)
    {
        var items = new List<MenuItem>(Lists.Length);
        foreach (var x in Lists)
            items.Add(new MenuItem(x.label, host + "/bigboss?list=" + x.slug));
        return items;
    }

    // Parse slug thể loại THẬT từ nav trang list (./<slug>.html) rồi map nhãn Việt.
    // Không parse được thì dùng nguyên bảng Cats.
    public static List<MenuItem> Categories(string host, ReadOnlySpan<char> html)
    {
        var result = new List<MenuItem>();

        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!html.IsEmpty)
        {
            int idx = html.IndexOf("main__filters");
            if (idx >= 0)
            {
                var block = html.Slice(idx);
                var rx = Rx.Split("href=\"./", block, 1);
                foreach (var row in rx.Rows())
                {
                    string slug = row.Match("^([a-z0-9-]+)\\.html\"");
                    if (!string.IsNullOrEmpty(slug) && CatLabel.ContainsKey(slug))
                        present.Add(slug);
                }
            }
        }

        foreach (var x in Cats)
        {
            if (present.Count > 0 && !present.Contains(x.slug))
                continue;
            result.Add(new MenuItem(x.label, host + "/bigboss?c=" + x.slug));
        }
        return result;
    }

    // Tìm category thật khớp tên chip (so không dấu, không phân biệt hoa thường)
    public static string MatchCategorySlug(List<MenuItem> categories, string name)
    {
        if (categories == null || string.IsNullOrWhiteSpace(name))
            return null;
        string key = Fold(name);
        foreach (var c in categories)
        {
            string slug = System.Uri.UnescapeDataString(c.playlist_url ?? "");
            int i = slug.IndexOf("c=", StringComparison.Ordinal);
            if (i < 0)
                continue;
            string s = slug.Substring(i + 2);
            if (Fold(c.title) == key || s == Slug(name))
                return s;
        }
        return null;
    }

    static string Fold(string s)
    {
        s = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char ch in s)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return Regex.Replace(sb.ToString().Replace('đ', 'd').Replace('Đ', 'D').ToLowerInvariant(), "\\s+", " ").Trim();
    }

    public static string Slug(string name)
    {
        string s = Fold(name);
        s = Regex.Replace(s, "[^a-z0-9]+", "-").Trim('-');
        return s;
    }

    public static List<PlaylistItem> Playlist(string host, ReadOnlySpan<char> html)
        => Cards(host, html);

    // trang list có <div class="pagination"> ... page-744.html / page/2/ ; lấy số lớn nhất.
    public static int TotalPages(ReadOnlySpan<char> html)
    {
        int idx = html.IndexOf("class=\"pagination\"");
        if (idx < 0)
            return 1;
        int len = Math.Min(8000, html.Length - idx);
        string s = new string(html.Slice(idx, len));
        int max = 1;
        foreach (Match m in Regex.Matches(s, "page[-/]([0-9]+)"))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > max)
                max = n;
        }
        return max;
    }

    // khối "Похожие ролики" -> <div class="main__ct-items" id="related-videos-list">
    public static List<PlaylistItem> Related(string host, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        int idx = html.IndexOf("id=\"related-videos-list\"");
        if (idx < 0)
            return null;
        return Cards(host, html.Slice(idx));
    }

    // card: <div class="main__ct-item"> <a href="./video/<id>/" class="video-unit"> <img src/data-src>
    //       <div class="video-unit__label">HD</div> <div class="video-unit__caption">Tên</div>
    static List<PlaylistItem> Cards(string host, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        var cards = Rx.Split("<div class=\"main__ct-item\">", html, 1);
        if (cards.Count == 0)
            return null;

        var playlists = new List<PlaylistItem>(cards.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards.Rows())
        {
            string id = card.Match("video/([0-9]+)/");
            if (string.IsNullOrEmpty(id) || !seen.Add(id))
                continue;
            string href = "/video/" + id + "/";
            string title = card.Match("class=\"video-unit__caption\">([^<]+)</div>", trim: true);
            if (string.IsNullOrWhiteSpace(title))
                title = card.Match("<img[^>]+alt=\"([^\"]+)\"");
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("data-src=\"(https?://[^\"]+)\"");
            if (string.IsNullOrEmpty(img))
                img = card.Match("<img[^>]+src=\"(https?://[^\"]+)\"");

            // Card không in duration; label là badge chất lượng (HD/Full HD...) -> quality.
            string quality = card.Match("class=\"video-unit__label\">([^<]+)</div>", trim: true);

            playlists.Add(new PlaylistItem()
            {
                name = HttpUtility.HtmlDecode(title),
                video = "bigboss/vidosik?uri=" + HttpUtility.UrlEncode(href),
                picture = img,
                time = null,
                json = true,
                quality = string.IsNullOrWhiteSpace(quality) ? null : HttpUtility.HtmlDecode(quality),
                bookmark = new Bookmark()
                {
                    site = "bigboss",
                    href = host + href,
                    image = img
                }
            });
        }
        return playlists.Count > 0 ? playlists : null;
    }

    // chỉ nhận /video/<id>/ — chặn SSRF/host lạ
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
        if (!Regex.IsMatch(uri, "^/video/[0-9]+/?"))
            return null;
        if (uri.IndexOfAny(new[] { '?', '#', ' ', '\r', '\n' }) >= 0)
            return null;
        if (!uri.EndsWith("/", StringComparison.Ordinal))
            uri += "/";
        return uri;
    }

    // flashvars: var file = "[HD 720p]./common/getvideo/video.mp4?q=720... or ...,[SD 360p]..."
    public static StreamItem Stream(string host, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string file = Rx.Match(html, "var\\s+file\\s*=\\s*\"([^\"]+)\"");
        if (string.IsNullOrEmpty(file))
            return null;

        var qualitys = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(file, "\\[([^\\]]+)\\]\\.?/?((?:common/getvideo/)[^,\\s\"']+)"))
        {
            string label = m.Groups[1].Value;
            string raw = m.Groups[2].Value;
            string url = SiteHost + "/" + raw.TrimStart('.', '/');
            var qm = Regex.Match(label, "([0-9]{3,4})p", RegexOptions.IgnoreCase);
            string q = qm.Success ? qm.Groups[1].Value + "p" : label.Trim();
            if (string.IsNullOrEmpty(q) || qualitys.ContainsKey(q))
                continue;
            qualitys[q] = url;
        }
        if (qualitys.Count == 0)
            return null;

        if (!qualitys.ContainsKey("auto"))
        {
            foreach (string q in new[] { "2160p", "1080p", "720p", "540p", "480p", "360p" })
            {
                if (qualitys.TryGetValue(q, out string u)) { qualitys["auto"] = u; break; }
            }
            if (!qualitys.ContainsKey("auto"))
            {
                foreach (var kv in qualitys) { qualitys["auto"] = kv.Value; break; }
            }
        }

        return new StreamItem() { qualitys = qualitys };
    }

    // Popup long-press: Thể loại (map nhãn Việt) + Liên quan. Bỏ nhóm tag/diễn viên vì tên Cyrillic.
    public static PopupResult Popup(string host, string uri, string html, List<MenuItem> categories)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        var groups = new List<PopupGroup>();

        int a = html.IndexOf("Категории:</div>");
        if (a < 0)
            a = html.IndexOf("video__content-categories-gr-name");
        if (a >= 0)
        {
            int b = html.IndexOf("В этом видео:</div>", a);
            string blk = b > a ? html.Substring(a, b - a) : html.Substring(a, Math.Min(5000, html.Length - a));

            var items = new List<PopupItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(blk, "href=\"(?:https?://bigboss\\.video/|\\./)([a-z0-9-]+)\\.html\""))
            {
                string slug = m.Groups[1].Value;
                if (!seen.Add(slug) || !CatLabel.TryGetValue(slug, out string label))
                    continue;
                items.Add(new PopupItem { title = label, url = host + "/bigboss?c=" + slug });
            }
            if (items.Count > 0)
                groups.Add(new PopupGroup { title = "Thể loại", items = items });
        }

        if (!string.IsNullOrEmpty(uri) && html.IndexOf("id=\"related-videos-list\"") >= 0)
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
                        url = host + "/bigboss?rel=" + HttpUtility.UrlEncode(uri)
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
