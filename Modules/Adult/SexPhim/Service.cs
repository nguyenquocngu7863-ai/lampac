using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web;

namespace SexPhim;

/// <summary>
/// sexphim.blog — WordPress, HTML server-side (khong CSR).
///   LUU Y: host KHONG co `www.` tra 502 tu Cloudflare (do 2026-12-06) -> luon dung www.
///   home    : /
///   list    : /danh-sach/phim-moi?page=N
///   the loai: /the-loai/<slug>?page=N
///   quoc gia: /quoc-gia/<slug>?page=N
///   tu khoa : /tu-khoa/<slug>?page=N
///   tim kiem: /?search=<kw>&page=N
///   detail  : /phim/<slug>
///   player  : <a class="server" data-type="m3u8" data-link="/storage/m3u8/<slug>/index.m3u8">1</a>
/// </summary>
public static class SpbTo
{
    public static string SiteHost = "https://www.sexphim.blog";

    public static string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

    // ================= URL =================
    public static string Uri(string host, string search, string c, int pg)
    {
        host = (string.IsNullOrEmpty(host) ? SiteHost : host).TrimEnd('/');

        if (pg < 1)
            pg = 1;

        if (!string.IsNullOrWhiteSpace(search))
        {
            string u = host + "/?search=" + HttpUtility.UrlEncode(search.Trim());
            if (pg > 1)
                u += "&page=" + pg;
            return u;
        }

        if (!string.IsNullOrWhiteSpace(c))
        {
            string p = c.Trim().Trim('/');
            string u = p.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? p
                : host + "/" + p;

            if (pg > 1)
                u += (u.Contains("?") ? "&" : "?") + "page=" + pg;

            return u;
        }

        string list = host + "/danh-sach/phim-moi";
        if (pg > 1)
            list += "?page=" + pg;
        return list;
    }

    // ================= Playlist =================
    // Card: <a class="m-block movie-item" href="/phim/..." title="..."> ... <img src="...">
    // Sidebar "list-top-movie-item-vn" cung chua chuoi "movie-item" -> PHAI doi ca
    // token class "m-block" de khong lot sidebar/trung lap.
    static readonly Regex ReTag = new Regex("<a\\s[^>]*>", RegexOptions.Singleline);
    static readonly Regex ReHref = new Regex("href\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
    static readonly Regex ReClass = new Regex("class\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);
    static readonly Regex ReTitle = new Regex("title\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);

    public static List<PlaylistItem> Playlist(string route, string html)
    {
        var list = new List<PlaylistItem>();
        if (string.IsNullOrEmpty(html))
            return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match tag in ReTag.Matches(html))
        {
            string attr = tag.Value;

            var cm = ReClass.Match(attr);
            if (!cm.Success)
                continue;

            string cls = cm.Groups[1].Value;
            if (cls.IndexOf("m-block", StringComparison.OrdinalIgnoreCase) < 0 ||
                cls.IndexOf("movie-item", StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            var hm = ReHref.Match(attr);
            if (!hm.Success)
                continue;

            string href = HttpUtility.HtmlDecode(hm.Groups[1].Value.Trim());
            if (href.IndexOf("/phim/", StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            if (href.StartsWith("/"))
                href = SiteHost + href;
            if (!href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;

            var tm = ReTitle.Match(attr);
            if (!tm.Success)
                continue;

            string name = Regex.Replace(HttpUtility.HtmlDecode(tm.Groups[1].Value), "\\s+", " ").Trim();
            if (string.IsNullOrEmpty(name))
                continue;

            if (!seen.Add(href))
                continue;

            string poster = null;
            int len = Math.Min(2500, html.Length - tag.Index);
            if (len > 0)
            {
                string chunk = html.Substring(tag.Index, len);

                var pm = Regex.Match(chunk, "data-original\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                if (!pm.Success)
                    pm = Regex.Match(chunk, "data-src\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                if (!pm.Success)
                    pm = Regex.Match(chunk, "<img\\b[^>]*\\bsrc\\s*=\\s*\"(https?://[^\"]+)\"", RegexOptions.IgnoreCase);

                if (pm.Success)
                {
                    poster = HttpUtility.HtmlDecode(pm.Groups[1].Value);
                    if (poster.StartsWith("//"))
                        poster = "https:" + poster;
                    else if (poster.StartsWith("/"))
                        poster = SiteHost + poster;
                }
            }

            list.Add(new PlaylistItem()
            {
                video = route + "?uri=" + HttpUtility.UrlEncode(href),
                name = name,
                picture = poster,
                json = true,
                bookmark = new Bookmark() { site = "sexphim", href = href, image = poster }
            });
        }

        return list;
    }

    // ================= Servers (player) =================
    public static List<(string label, string type, string link)> Servers(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match tag in ReTag.Matches(html))
        {
            var cm = ReClass.Match(tag.Value);
            if (!cm.Success || cm.Groups[1].Value.IndexOf("server", StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            var lm = Regex.Match(tag.Value, "data-link\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
            if (!lm.Success)
                continue;

            string link = HttpUtility.HtmlDecode(lm.Groups[1].Value.Trim());
            if (string.IsNullOrEmpty(link) || link.Contains("${"))
                continue;

            if (link.StartsWith("//"))
                link = "https:" + link;
            else if (link.StartsWith("/"))
                link = SiteHost + link;

            if (!link.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!seen.Add(link))
                continue;

            var tm = Regex.Match(tag.Value, "data-type\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
            string type = tm.Success ? tm.Groups[1].Value.Trim().ToLowerInvariant() : "m3u8";

            string label = "HLS";
            if (link.IndexOf(".mp4", StringComparison.OrdinalIgnoreCase) >= 0)
                label = "MP4";
            else if (type == "embed")
                label = "Embed";

            res.Add((label, type, link));
        }

        return res;
    }

    // ================= Taxonomy (menu) =================
    static readonly Regex ReTax = new Regex(
        "<a\\b[^>]*\\bhref\\s*=\\s*\"(?<href>[^\"]*?/(?<kind>the-loai|quoc-gia)/(?<slug>[a-z0-9\\-]+))\"[^>]*>(?<label>[\\s\\S]*?)</a>",
        RegexOptions.IgnoreCase);

    public static List<(string kind, string slug, string name)> Taxonomy(string html)
    {
        var res = new List<(string, string, string)>();
        if (string.IsNullOrEmpty(html))
            return res;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in ReTax.Matches(html))
        {
            string kind = m.Groups["kind"].Value.ToLowerInvariant();
            string slug = m.Groups["slug"].Value.ToLowerInvariant();
            if (string.IsNullOrEmpty(slug))
                continue;

            string name = Clean(m.Groups["label"].Value);
            if (string.IsNullOrEmpty(name))
                name = slug;

            if (!seen.Add(kind + "/" + slug))
                continue;

            res.Add((kind, slug, name));
        }

        return res;
    }

    public static List<(string kind, string slug, string name)> FallbackTax = new List<(string, string, string)>()
    {
        ("quoc-gia", "viet-nam", "Việt Nam"),
        ("the-loai", "vietsub", "Vietsub"),
        ("the-loai", "jav-hd", "JAV HD"),
        ("the-loai", "jav", "JAV"),
        ("the-loai", "sex-khong-che", "Không Che"),
        ("the-loai", "sexhd", "SexHD"),
        ("the-loai", "tap-the", "Tập Thể"),
        ("the-loai", "vung-trom", "Vụng Trộm"),
        ("the-loai", "gai-xinh", "Gái Xinh"),
        ("quoc-gia", "trung-quoc", "Trung Quốc"),
        ("quoc-gia", "han-quoc", "Hàn Quốc"),
        ("quoc-gia", "au-my", "Âu Mỹ")
    };

    // 4 category NAV co tren site nhung trang rong: theme chi in widget "top phim tuan"
    // (ul#list-top-film-week, khong co card m-block) -> mo ra trang trong. Do 2026-12-06
    // bang cach so 40 link cua trang voi widget home (trung 39/40).
    static readonly HashSet<string> EmptySlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "the-loai/chau-au",
        "the-loai/sexhd",
        "the-loai/tap-the",
        "the-loai/viet-nam-clip"
    };

    public static List<MenuItem> Menu(string host, List<(string kind, string slug, string name)> tax = null, string c = null)
    {
        host = host.TrimEnd('/');
        string root = host + "/sexphim";

        if (tax == null || tax.Count == 0)
            tax = FallbackTax;

        var genres = new List<MenuItem>();
        var countries = new List<MenuItem>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in tax)
        {
            if (EmptySlugs.Contains(t.kind + "/" + t.slug))
                continue;

            // Cung 1 nhan xuat hien o ca the-loai va quoc-gia (vd "Phim Sex Trung Quoc") ->
            // giu muc dau tien, bo ban trung ten de menu khong lap.
            if (!names.Add(t.name))
                continue;

            string url = root + "?c=" + HttpUtility.UrlEncode(t.kind + "/" + t.slug);
            if (t.kind == "quoc-gia")
                countries.Add(new MenuItem(t.name, url));
            else
                genres.Add(new MenuItem(t.name, url));
        }

        // §9c: chi `search_on` duoc o root. Muc root khong `submenu` bam chi mo lai
        // menu (sisiViewFilter khong push) -> moi muc dieu huong PHAI nam trong submenu.
        var menu = new List<MenuItem>()
        {
            new MenuItem() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
        };

        // Nhan "Danh mục: <dang chon>" — c la path site ("the-loai/x", "quoc-gia/y", "danh-sach/phim-le").
        string cc = (c ?? "").Trim('/').ToLowerInvariant();
        string sel = null;
        if (!string.IsNullOrEmpty(cc))
        {
            if (cc == "danh-sach/phim-le")
                sel = "Phim lẻ";
            else
            {
                foreach (var t in tax)
                {
                    if (string.Equals((t.kind + "/" + t.slug).ToLowerInvariant(), cc, StringComparison.OrdinalIgnoreCase))
                    {
                        sel = t.name;
                        break;
                    }
                }
            }
        }

        var all = new List<MenuItem>() { new MenuItem("Mới nhất", root) };

        // List toan cuc cua site: /danh-sach/phim-le co item that (20/trang, co phan trang);
        // /danh-sach/phim-bo tra 0 card (chi widget top tuan) -> khong len menu.
        all.Add(new MenuItem("Phim lẻ", root + "?c=" + HttpUtility.UrlEncode("danh-sach/phim-le")));

        all.AddRange(genres);
        all.AddRange(countries);

        if (all.Count > 0)
            menu.Add(new MenuItem() { title = "Danh mục: " + (sel ?? "Tất cả"), playlist_url = "submenu", submenu = all });

        return menu;
    }

    // ================= Phan trang =================
    static readonly Regex RePage = new Regex("[?&]page=(\\d+)", RegexOptions.IgnoreCase);

    public static int Pages(string html)
    {
        if (string.IsNullOrEmpty(html))
            return 0;

        int max = 0;
        foreach (Match m in RePage.Matches(html))
            if (int.TryParse(m.Groups[1].Value, out int p) && p > max)
                max = p;

        return max;
    }

    // ================= Popup (detail chips) =================
    public static string DetailUrl(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        string u = uri.Trim();
        if (u.StartsWith("//"))
            u = "https:" + u;
        if (u.StartsWith("/"))
            u = SiteHost + u;

        if (!u.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
            !System.Uri.TryCreate(u, UriKind.Absolute, out Uri parsed))
            return null;

        if (!parsed.Host.EndsWith("sexphim.blog", StringComparison.OrdinalIgnoreCase))
            return null;

        if (!parsed.AbsolutePath.StartsWith("/phim/", StringComparison.OrdinalIgnoreCase))
            return null;

        return u;
    }

    static void AddLinks(string block, string kind, List<(string name, string path)> into, HashSet<string> seen)
    {
        foreach (Match tag in ReTag.Matches(block))
        {
            var hm = ReHref.Match(tag.Value);
            if (!hm.Success)
                continue;

            string href = HttpUtility.HtmlDecode(hm.Groups[1].Value);
            int i = href.IndexOf("/" + kind + "/", StringComparison.OrdinalIgnoreCase);
            if (i < 0)
                continue;

            string slug = href.Substring(i + kind.Length + 2).Trim('/');
            if (string.IsNullOrEmpty(slug) || slug.IndexOf('/') >= 0 || slug.IndexOf('?') >= 0)
                continue;

            var tm = ReTitle.Match(tag.Value);
            string name = tm.Success ? Clean(tm.Groups[1].Value) : null;
            if (string.IsNullOrEmpty(name))
                name = slug.Replace('-', ' ');

            if (!seen.Add(kind + "/" + slug))
                continue;

            into.Add((name, kind + "/" + slug));
        }
    }

    // Trang detail in <div id="extras">...The loai:|Tu khoa:|Dien vien:</div>;
    // nhom bang nhan tieng Viet trong div (site khong co khoi khac).
    public static (List<(string name, string path)> countries,
                   List<(string name, string path)> genres,
                   List<(string name, string path)> tags)
        Chips(string html)
    {
        var genres = new List<(string, string)>();
        var tags = new List<(string, string)>();
        var countries = new List<(string, string)>();

        if (string.IsNullOrEmpty(html))
            return (countries, genres, tags);

        var seen = new HashSet<string>();

        foreach (Match m in Regex.Matches(html, "<div id=\"extras\">(.*?)</div>", RegexOptions.Singleline))
        {
            string block = m.Groups[1].Value;
            string label = Regex.Replace(block, "<[^>]+>", " ");

            if (label.IndexOf("Thể loại", StringComparison.OrdinalIgnoreCase) >= 0)
                AddLinks(block, "the-loai", genres, seen);
            else if (label.IndexOf("Từ khóa", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     label.IndexOf("Từ khoá", StringComparison.OrdinalIgnoreCase) >= 0)
                AddLinks(block, "tu-khoa", tags, seen);
            else if (label.IndexOf("Diễn viên", StringComparison.OrdinalIgnoreCase) >= 0)
                AddLinks(block, "the-loai", tags, seen);
        }

        // Quoc gia: chi lay tu BreadcrumbList JSON-LD (dung quoc gia cua phim);
        // quet ca trang se lot menu footer (6 nuoc cua site).
        var bc = Regex.Match(html, "BreadcrumbList[\\s\\S]{0,4000}?\\]\\}", RegexOptions.IgnoreCase);
        if (bc.Success)
        {
            foreach (Match m in Regex.Matches(bc.Value, "\"name\"\\s*:\\s*\"([^\"]*)\"\\s*,\\s*\"item\"\\s*:\\s*\"([^\"]*?/quoc-gia/([a-z0-9\\-]+))\"", RegexOptions.IgnoreCase))
            {
                string name = Clean(m.Groups[1].Value);
                string slug = m.Groups[3].Value.ToLowerInvariant();
                if (string.IsNullOrEmpty(name) || !seen.Add("quoc-gia/" + slug))
                    continue;
                countries.Add((name, "quoc-gia/" + slug));
            }
        }

        return (countries, genres, tags);
    }

    // Khoi "Co the ban thich?" = ul#more-movie (giu nguyen quy uoc cua theme).
    public static List<PlaylistItem> Related(string html, string selfUri)
    {
        if (string.IsNullOrEmpty(html))
            return new List<PlaylistItem>();

        int box = html.IndexOf("Có thể bạn thích", StringComparison.Ordinal);
        if (box < 0)
            return new List<PlaylistItem>();

        int ul = html.IndexOf("<ul", box, StringComparison.OrdinalIgnoreCase);
        if (ul < 0)
            return new List<PlaylistItem>();

        int end = html.IndexOf("</ul>", ul, StringComparison.OrdinalIgnoreCase);
        string block = end > ul ? html.Substring(ul, end - ul) : html.Substring(ul);

        var items = Playlist("sexphim/vidosik", block);

        string self = DetailUrl(selfUri);
        if (!string.IsNullOrEmpty(self))
            items.RemoveAll(x => string.Equals(x.bookmark?.href, self, StringComparison.OrdinalIgnoreCase));

        return items;
    }

    // ================= Helper =================
    public static bool IsBlocked(string html)
    {
        if (string.IsNullOrEmpty(html) || html.Length < 1000)
            return true;

        string h = html.Substring(0, Math.Min(8000, html.Length)).ToLowerInvariant();

        if (h.Contains("just a moment") ||
            h.Contains("cf-chl") ||
            h.Contains("checking your browser") ||
            h.Contains("attention required") ||
            h.Contains("bad gateway") ||
            h.Contains("error 1020") ||
            h.Contains("access denied"))
            return true;

        return !h.Contains("sexphim");
    }

    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s))
            return null;

        s = Regex.Replace(s, "<[^>]+>", " ");
        s = HttpUtility.HtmlDecode(s);
        s = Regex.Replace(s, "\\s+", " ").Trim();
        return s;
    }
}
