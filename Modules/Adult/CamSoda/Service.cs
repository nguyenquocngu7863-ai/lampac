using Newtonsoft.Json.Linq;
using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace CamSoda;

public static class CamSodaTo
{
    public static readonly (string slug, string label)[] Genders =
    {
        ("girls", "Nữ"),
        ("couples", "Cặp đôi"),
        ("trans", "Chuyển giới")
    };

    public static readonly (string slug, string label)[] Sorts =
    {
        ("", "Mặc định"),
        ("new", "Mới"),
        ("top-rated", "Top")
    };

    public static readonly (string slug, string label)[] Cats =
    {
        ("anal","Anal"),("arab","Ả Rập"),("asian","Châu Á"),("asmr","ASMR"),("athletic","Thể thao"),
        ("bbw","BBW"),("big-ass","Mông lớn"),("big-tits","Ngực lớn"),("blonde-hair","Tóc vàng"),
        ("blowjob","Blowjob"),("brown-hair","Tóc nâu"),("cuckold","Cuckold"),("dirty-talk","Nói bậy"),
        ("ebony","Da đen"),("elite","Elite"),("emo","Emo"),("foot-fetish","Bàn chân"),
        ("fuck","Fuck"),("fuck-machine","Fuck machine"),("gamer","Gamer"),("goth","Goth"),
        ("granny","Granny"),("hairy","Có lông"),("hairy-pussy","Lông mu"),("hd","HD"),
        ("indian","Ấn Độ"),("joi","JOI"),("latex","Latex"),("latina","Latinh"),("lesbian","Lesbian"),
        ("lingerie","Nội y"),("lovense","Lovense"),("mature","Trưởng thành"),("middle-aged","Trung niên"),
        ("milf","MILF"),("office","Công sở"),("petite","Nhỏ nhắn"),("pornstar","Pornstar"),
        ("red-hair","Tóc đỏ"),("role-play","Nhập vai"),("sexy","Sexy"),("skinny","Mảnh mai"),
        ("squirt","Squirt"),("striptease","Thoát y"),("swingers","Swingers"),("tattoos","Hình xăm"),
        ("teen-18","18–19"),("toys","Đồ chơi"),("twerk","Twerk"),("video-games","Game"),
        ("vr-sex","VR"),("white","Da trắng"),("yoga","Yoga"),("young-adult","Trẻ")
    };

    static readonly Regex rxFilterItem = new("<a class=\"filter-module__sectionItem[^>]*\" href=\"([^\"]+)\">([^<]+)</a>", RegexOptions.Compiled);
    static readonly Regex rxSection = new("<strong class=\"filter-module__sectionTitle[^>]*>([^<]+)</strong>|<a class=\"filter-module__sectionItem[^>]*\" href=\"([^\"]+)\">([^<]+)</a>", RegexOptions.Compiled);

    static readonly Regex rxAllowPath = new("^/(girls|language|region|couples|trans)(/[a-z0-9/_-]*)?$", RegexOptions.Compiled);

    public static string SafePath(string path)
    {
        string p = (path ?? "").Trim().ToLowerInvariant();
        return rxAllowPath.IsMatch(p) ? p : null;
    }

    // Panel Filters cua /girls: nhom -> [{label, href}] (bo "My Pages" vi can dang nhap)
    public static List<(string title, List<(string label, string href)> items)> Filters(string html)
    {
        var res = new List<(string, List<(string, string)>)>();
        if (string.IsNullOrEmpty(html))
            return res;

        int at = html.IndexOf("filter-module__labelWrapper");
        if (at < 0)
            return res;

        int end = html.IndexOf("</aside>", at);
        if (end < 0) end = Math.Min(html.Length, at + 60000);
        string seg = html.Substring(at, end - at);

        string cur = null;
        var items = new List<(string, string)>();

        foreach (Match m in rxSection.Matches(seg))
        {
            string title = m.Groups[1].Value;
            string href = m.Groups[2].Value;
            string label = m.Groups[3].Value;

            if (!string.IsNullOrEmpty(title))
            {
                if (cur != null && items.Count > 0 && cur != "My Pages")
                    res.Add((cur, items));
                cur = title.Trim();
                items = new List<(string, string)>();
                continue;
            }

            if (cur == null || string.IsNullOrWhiteSpace(href))
                continue;

            href = href.Trim();
            if (!rxAllowPath.IsMatch(href))
                continue;

            items.Add((System.Web.HttpUtility.HtmlDecode(label).Trim(), href));
        }

        if (cur != null && items.Count > 0 && cur != "My Pages")
            res.Add((cur, items));

        return res;
    }

    public static string ClampGender(string s)
        => Genders.Any(x => x.slug == (s ?? "")) ? (s ?? "girls") : "girls";

    public static string ClampCat(string s)
        => !string.IsNullOrWhiteSpace(s) && Cats.Any(x => x.slug == s) ? s : null;

    public static string ClampSort(string s)
        => Sorts.Any(x => x.slug == (s ?? "")) ? (s ?? "") : "";

    public static string SafeUser(string uri)
    {
        string user = (uri ?? "").Trim().ToLowerInvariant();
        return Regex.IsMatch(user, "^[a-z0-9_-]{2,40}$") ? user : null;
    }

    public static string ListUrl(string host, string gender, string cat, string sort, int pg)
    {
        string url = host + "/" + gender;

        if (cat != null)
            url += "/" + cat;
        else if (!string.IsNullOrEmpty(sort))
            url += "/" + sort;

        if (pg > 1)
            url += "?p=" + pg;

        return url;
    }

    // HTML SSR nhung JSON: "userList":[{...}]
    static string Slice(string html, string key, char open, char close)
    {
        if (string.IsNullOrEmpty(html))
            return null;

        int at = html.IndexOf(key + ":" + open);
        if (at < 0)
            return null;

        int start = html.IndexOf(open, at);
        int depth = 0;
        bool str = false, esc = false;

        for (int i = start; i < html.Length; i++)
        {
            char c = html[i];

            if (str)
            {
                if (esc) esc = false;
                else if (c == '\\') esc = true;
                else if (c == '"') str = false;
                continue;
            }

            if (c == '"') { str = true; continue; }
            if (c == open) depth++;
            else if (c == close)
            {
                depth--;
                if (depth == 0)
                    return html.Substring(start, i - start + 1);
            }
        }

        return null;
    }

    public static List<PlaylistItem> Playlist(string route, string html, string host, out int total)
    {
        total = 0;
        string json = Slice(html, "\"userList\"", '[', ']');
        if (json == null)
            return null;

        JArray arr;
        try { arr = JArray.Parse(json); }
        catch { return null; }

        var list = new List<PlaylistItem>(arr.Count);

        foreach (var m in arr)
        {
            string user = m.Value<string>("username");
            if (string.IsNullOrWhiteSpace(user))
                continue;

            string img = m.Value<string>("thumbUrl");
            string display = m.Value<string>("displayName");
            string status = m.Value<string>("status");
            bool available = m.Value<bool?>("available") ?? false;

            if (status != null && !string.Equals(status, "online", StringComparison.OrdinalIgnoreCase) && !available)
                continue;

            SaveStream(user, m.Value<string>("streamEdgeUrl"), m.Value<string>("streamName"));

            string href = $"{host}/{user}";

            list.Add(new PlaylistItem()
            {
                name = string.IsNullOrWhiteSpace(display) ? user : display.Trim(),
                video = $"{route}?uri={user}",
                picture = img,
                time = "LIVE",
                quality = "LIVE",
                model = new ModelItem(user, href),
                bookmark = new Bookmark() { site = "camsoda", href = href, image = img },
                json = true
            });
        }

        var tm = Regex.Match(html ?? "", "\"totalCount\":\\s*(\\d+)");
        if (tm.Success && int.TryParse(tm.Groups[1].Value, out int t))
            total = t;

        return list;
    }

    static string Balanced(string html, int start, char open = '{', char close = '}')
    {
        if (start < 0 || start >= html.Length || html[start] != open)
            return null;

        int depth = 0;
        bool str = false, esc = false;

        for (int i = start; i < html.Length; i++)
        {
            char c = html[i];

            if (str)
            {
                if (esc) esc = false;
                else if (c == '\\') esc = true;
                else if (c == '"') str = false;
                continue;
            }

            if (c == '"') { str = true; continue; }
            if (c == open) depth++;
            else if (c == close)
            {
                depth--;
                if (depth == 0)
                    return html.Substring(start, i - start + 1);
            }
        }

        return null;
    }

    // object JSON bao quanh 1 key (di nguoc tim '{' can bang)
    static string ObjectAround(string html, int keyAt)
    {
        int depth = 0;
        bool str = false, esc = false;

        for (int i = keyAt; i >= 0; i--)
        {
            char c = html[i];

            if (str)
            {
                if (esc) esc = false;
                else if (c == '\\') esc = true;
                else if (c == '"') str = false;
                continue;
            }

            if (c == '"') { str = true; continue; }
            if (c == '}') depth++;
            else if (c == '{')
            {
                if (depth == 0)
                    return Balanced(html, i);
                depth--;
            }
        }

        return null;
    }

    public class RoomInfo
    {
        public string streamName;
        public string token;
        public string gender;
        public List<(string name, string slug)> tags = new();
    }

    public static RoomInfo Room(string html)
    {
        // Trang that tra state dang chuoi escape (\u0022) -> giai ma truoc khi parse.
        if (html != null && html.Contains("\\u0022"))
            html = html.Replace("\\u0022", "\"").Replace("\\u002F", "/");

        string json = Slice(html, "\"roomByUsername\"", '{', '}');
        if (json == null)
            return null;

        try
        {
            var root = JObject.Parse(json);
            var room = root.Properties().Select(p => p.Value).FirstOrDefault(v => v is JObject) as JObject;
            if (room == null)
                return null;

            var res = new RoomInfo()
            {
                streamName = room["stream"]?.Value<string>("stream_name"),
                token = room["stream"]?.Value<string>("token"),
                gender = room["user"]?.Value<string>("gender") ?? "f"
            };

            // tagListNew: lay thang mang JSON ngay sau key (trang co the escape \u0022)
            int tagAt = html.IndexOf("\"tagListNew\"");
            JArray tags = null;
            if (tagAt > 0)
            {
                int arr = html.IndexOf('[', tagAt);
                string aj = Balanced(html, arr, '[', ']');
                if (aj != null) { try { tags = JArray.Parse(aj); } catch { } }
            }

            if (tags != null)
            {
                foreach (var t in tags)
                {
                    string slug = t.Value<string>("slug");
                    string name = t.Value<string>("name");
                    if (!string.IsNullOrWhiteSpace(slug) && !string.IsNullOrWhiteSpace(name))
                        res.tags.Add((name.Trim(), slug.Trim()));
                }
            }

            return res.streamName == null ? null : res;
        }
        catch { return null; }
    }

    // username -> (edge, stream_name) tu list JSON: moi phong co edge rieng
    static readonly Dictionary<string, (string edge, string name)> StreamCache = new(StringComparer.OrdinalIgnoreCase);
    static readonly object StreamLock = new();

    public static (string edge, string name) CachedStream(string user)
    {
        lock (StreamLock)
            return StreamCache.TryGetValue(user ?? "", out var v) ? v : (null, null);
    }

    static void SaveStream(string user, string edge, string name)
    {
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(edge) || string.IsNullOrWhiteSpace(name))
            return;

        lock (StreamLock)
        {
            if (StreamCache.Count > 4000)
                StreamCache.Clear();
            StreamCache[user] = (edge, name);
        }
    }

    public static string Edge(string edge, string streamName)
        => "https://" + edge.TrimEnd('/') + "/" + streamName + "_v1/index.ll.m3u8?token=";
}
