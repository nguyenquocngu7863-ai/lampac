using Shared.Models.SISI.Base;
using Shared.Models.SISI.OnResult;
using Shared.Services.RxEnumerate;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace Rusvideos;

public static class RusvideosTo
{
    // Tube Nga (theme rusvideos), HTML server-side, UTF-8.
    // Stream: detail co `file: '/videorolik/<token>?exp=..&sig=..'` (Playerjs) -> 302 sang
    //         nodepulse.net/.../*.mp4?ip=... => bat streamproxy.
    public const string SiteHost = "https://rusvideos.org";

    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== sap xep =====
    // Moi nhat = "/{pg}/" ; pho bien = "/{pg}?sortirovka=popularnoe"
    public static string ClampSort(string sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return "";
        sort = sort.Trim().ToLowerInvariant();
        return sort == "popularnoe" ? "popularnoe" : "";
    }

    public static string SortLabel(string sort)
        => ClampSort(sort) == "popularnoe" ? "Phổ biến" : "Mới nhất";

    // The loai = "/{cat}/" ; trang N = "/{cat}/{N}"
    public static string ClampC(string c)
    {
        if (string.IsNullOrWhiteSpace(c))
            return null;
        c = c.Trim().Trim('/').ToLowerInvariant();
        if (!Regex.IsMatch(c, "^[a-z0-9\\-]+$"))
            return null;
        foreach (var x in CatsFallback)
        {
            if (x.slug == c)
                return c;
        }
        return null;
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
            return pg > 1 ? $"{host}/{c}/{pg}" : $"{host}/{c}/";

        string s = ClampSort(sort);
        if (s == "popularnoe")
            return $"{host}/{pg}?sortirovka=popularnoe";

        return $"{host}/{pg}/";
    }

    // Trang 1 = /poisk/{q} ; trang N = /poisk/{q}/{N}
    public static string SearchUrl(string host, string search, int pg)
    {
        if (string.IsNullOrEmpty(host))
            host = SiteHost;
        if (pg < 1)
            pg = 1;
        string q = HttpUtility.UrlEncode((search ?? "").Trim()).Replace("+", "%20");
        return pg > 1 ? $"{host.TrimEnd('/')}/poisk/{q}/{pg}" : $"{host.TrimEnd('/')}/poisk/{q}";
    }

    // ===== danh sach video =====
    // <div class="thumb wide">
    //   <a class="thumb-in" href="/rolik/<slug>.html">
    //     <img class="thumb-cover" src="https://rvcdn.net/..." data-video="https://contents.../preview.mp4">
    //     <span class="ttime">17 мин</span>
    //     <div class="thumb-title">TEN</div>
    const string CardSplit = "class=\"thumb wide\"";

    static readonly Regex VideoPath = new Regex("^/rolik/[a-z0-9\\-]+\\.html$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> html, Func<PlaylistItem, PlaylistItem> onplaylist = null)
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
            string href = card.Match("<a[^>]+href=\"([^\"]*?/rolik/[^\"]+)\"");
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
            if (!VideoPath.IsMatch(path) || !seen.Add(path))
                continue;

            string title = card.Match("<div class=\"thumb-title\">(.*?)</div>", trim: true);
            title = Regex.Replace(title ?? "", "<[^>]+>", " ").Trim();
            title = HttpUtility.HtmlDecode(title);
            if (string.IsNullOrWhiteSpace(title))
                title = HttpUtility.HtmlDecode(card.Match("<img[^>]+alt=\"([^\"]+)\"", trim: true));
            if (string.IsNullOrWhiteSpace(title))
                continue;

            string img = card.Match("<img[^>]+src=\"([^\"]+)\"");
            img = HttpUtility.HtmlDecode(img ?? "").Trim();
            if (img.StartsWith("//", StringComparison.Ordinal))
                img = "https:" + img;
            else if (img.StartsWith("/", StringComparison.Ordinal))
                img = SiteHost + img;

            string dur = card.Match("<span class=\"ttime\">([^<]{1,20}?)</span>", trim: true);
            dur = Regex.Replace(HttpUtility.HtmlDecode(dur ?? "").Trim(), "\\s*мин\\.?$", " phút");

            var item = new PlaylistItem()
            {
                name = title,
                video = route + "?uri=" + HttpUtility.UrlEncode(path),
                picture = string.IsNullOrEmpty(img) ? null : img,
                time = string.IsNullOrEmpty(dur) ? null : dur,
                json = true,
                bookmark = new Bookmark()
                {
                    site = "rusvideos",
                    href = SiteHost + path,
                    image = string.IsNullOrEmpty(img) ? null : img
                }
            };

            if (onplaylist != null)
                item = onplaylist(item);

            playlists.Add(item);
        }

        return playlists.Count > 0 ? playlists : null;
    }

    // Dem trang tu pagination cua site: home /{n}, cat /{cat}/{n}, search /poisk/{q}/{n},
    // sort popular /{n}?sortirovka=popularnoe.
    public static int Pages(ReadOnlySpan<char> html, string c, string search, int pg)
    {
        if (html.IsEmpty)
            return pg;

        string t = html.ToString();
        string pat;

        if (!string.IsNullOrWhiteSpace(search))
            pat = "/poisk/[^/\"']+/(\\d+)\"";
        else if (!string.IsNullOrEmpty(ClampC(c)))
            pat = "/[a-z0-9\\-]+/(\\d+)\"";
        else
            pat = "href=\"/(\\d+)(?:\\?sortirovka=popularnoe)?\"";

        int best = pg;
        foreach (Match m in Regex.Matches(t, pat, RegexOptions.IgnoreCase))
        {
            if (int.TryParse(m.Groups[1].Value, out int n) && n > best)
                best = n;
        }
        return best;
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
            if (!u.Host.Equals("rusvideos.org", StringComparison.OrdinalIgnoreCase)
                && !u.Host.EndsWith(".rusvideos.org", StringComparison.OrdinalIgnoreCase))
                return null;
            uri = u.AbsolutePath;
        }
        var m = Regex.Match(uri, "^(/rolik/[a-z0-9\\-]+\\.html)$", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    // <script> var js_player; function PlayerjsAsync(){ js_player = new Playerjs({id:'player_container2',
    //   file: '/videorolik/<token>?exp=..&sig=..', poster: '...'
    public static Dictionary<string, string> StreamLinks(string html)
    {
        var qualitys = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(html))
            return qualitys;

        var m = Regex.Match(html, "file:\\s*'([^']+)'");
        if (!m.Success)
            m = Regex.Match(html, "file:\\s*\"([^\"]+)\"");
        if (!m.Success)
            return qualitys;

        string url = HttpUtility.HtmlDecode(m.Groups[1].Value.Trim()).Replace("&amp;", "&");
        if (url.StartsWith("//", StringComparison.Ordinal))
            url = "https:" + url;
        else if (url.StartsWith("/", StringComparison.Ordinal))
            url = SiteHost + url;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return qualitys;

        qualitys["auto"] = url;
        return qualitys;
    }

    // Detail: khoi "Новые видео" (id=ajax_newest_videos) cung dung card "thumb wide".
    public static List<PlaylistItem> PlaylistRelated(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;
        string t = html.ToString();
        int i = t.IndexOf("thumb wide", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return null;
        i = t.LastIndexOf("class=", i, StringComparison.Ordinal);
        if (i < 0)
            return null;
        return Playlist(route, t.AsSpan(i));
    }

    // The loai tren detail nam trong mang JS: ["altushki","cosplay",...]
    public static List<string> Tags(string html)
    {
        var res = new List<string>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, "['\"]([a-z0-9\\-]{2,40})['\"]"))
        {
            string slug = m.Groups[1].Value;
            foreach (var x in CatsFallback)
            {
                if (x.slug == slug && seen.Add(slug))
                    res.Add(slug);
            }
        }
        return res;
    }

    // ===== taxonomy (menu the loai, khop yaml NextHUB) =====
    public static readonly (string name, string slug)[] CatsFallback =
    {
        ("Trưởng thành", "zrelye"),
        ("Trẻ", "molodye"),
        ("Lớn tuổi", "babuli"),
        ("Trưởng thành và trẻ", "zrelye-s-molodymi"),
        ("Loạn luân", "incest"),
        ("Mẹ và con trai", "mama-i-syn"),
        ("Hậu môn", "anal"),
        ("Khẩu giao", "minet"),
        ("Kích thích bằng miệng", "kunilingus"),
        ("Thâm nhập kép", "dvoynoe-proniknovenie"),
        ("Ngoại cỡ", "tolstye"),
        ("Mảnh mai", "xudenkie"),
        ("Cận cảnh", "krupnym-planom"),
        ("Đồng tính nữ", "lesbians"),
        ("Thủ dâm", "masturbaciya"),
        ("Đồ chơi người lớn", "seks-igrushki"),
        ("Một mình", "solo"),
        ("Nhóm", "gruppovuxi"),
        ("Làm quen", "pikap"),
        ("Tuyển chọn", "kastingi"),
        ("Ngoài đường", "na-ulice"),
        ("Cắm sừng", "rogonoscy-izmena"),
        ("Đang ngủ", "spyashhie"),
        ("Ngực lớn", "bolshie-siski"),
        ("Dương vật lớn", "bolshoj-chlen"),
        ("Mông lớn", "bolshie-zhopy"),
        ("Tinh dịch và xuất tinh", "sperma-i-kamshoty"),
        ("Tóc vàng", "blondinki"),
        ("Tóc nâu", "bryunetki"),
        ("Tóc đỏ", "redhead"),
        ("Trinh nữ", "celki"),
        ("Vớ dài", "v-chulkax-kolgotkax"),
        ("Đồ lót", "nizhnee-bele"),
        ("Đồng phục", "v-uniforme"),
        ("Fetish bàn chân", "fetish-nogami"),
        ("BDSM và fetish", "bdsm-i-izvrashheniya"),
        ("Nghiệp dư", "chastnoe-lyubitelskoe"),
        ("Góc nhìn thứ nhất", "ot-pervogo-lica"),
        ("Tự nhiên", "volosatye-shheli"),
        ("Cạo sạch", "britaya-pizda"),
        ("Webcam", "vebkam"),
        ("Cảnh đẹp", "krasivoe-porno"),
        ("Say xỉn", "pyanyj-seks"),
        ("Mạnh bạo", "zhestkoe"),
        ("Cưỡng ép", "po-prinuzhdeniyu"),
        ("Người Nga ở nước ngoài", "russkie-zagranicej")
    };

    static string CatTitle(string slug)
    {
        foreach (var x in CatsFallback)
        {
            if (x.slug == slug)
                return x.name;
        }
        return Regex.Replace((slug ?? "").Replace('-', ' '), "\\b\\w", m => m.Value.ToUpperInvariant());
    }

    // ===== menu =====
    public static List<MenuItem> MenuHead(string host, string search, string c, string sort)
    {
        host = host.TrimEnd('/');
        string root = host + "/rusvideos";

        var res = new List<MenuItem>(2)
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        if (!string.IsNullOrWhiteSpace(search) || !string.IsNullOrEmpty(ClampC(c)))
            return res;

        var sub = new List<MenuItem>(2)
        {
            new MenuItem("Mới nhất", root),
            new MenuItem("Phổ biến", root + "?sort=popularnoe")
        };
        res.Add(new MenuItem()
        {
            title = "Sắp xếp: " + SortLabel(sort),
            playlist_url = "submenu",
            submenu = sub
        });

        return res;
    }

    public static List<MenuItem> Menu(string host, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/rusvideos";

        var sub = new List<MenuItem>(CatsFallback.Length);
        foreach (var x in CatsFallback)
            sub.Add(new MenuItem(x.name, root + "?c=" + HttpUtility.UrlEncode(x.slug)));

        string cc = ClampC(c);
        string sel = string.IsNullOrEmpty(cc) ? null : CatTitle(cc);

        return new List<MenuItem>(1)
        {
            new MenuItem() { title = "Thể loại: " + (sel ?? "Tất cả"), playlist_url = "submenu", submenu = sub }
        };
    }

    // ===== popup long-press =====
    public static PopupResult Popup(string host, string uri, string html)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        host = host.TrimEnd('/');
        var groups = new List<PopupGroup>();

        var tags = Tags(html);
        if (tags.Count > 0)
        {
            var items = new List<PopupItem>(tags.Count);
            foreach (var slug in tags)
            {
                items.Add(new PopupItem
                {
                    title = CatTitle(slug),
                    url = host + "/rusvideos?c=" + HttpUtility.UrlEncode(slug)
                });
            }
            groups.Add(new PopupGroup { title = "Thể loại", items = items });
        }

        if (!string.IsNullOrEmpty(uri) && html.Contains("thumb wide"))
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
                        url = host + "/rusvideos?rel=" + HttpUtility.UrlEncode(uri)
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
