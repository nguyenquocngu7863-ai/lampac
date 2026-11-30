using Microsoft.Extensions.Caching.Memory;
using Newtonsoft.Json.Linq;
using Shared;
using Shared.Models.SISI.Base;
using Shared.Services.Hybrid;
using Shared.Services.Pools;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace Stripchat;

public static class StripchatTo
{
    public const string ChromeUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // Quốc gia / ngôn ngữ (ưu tiên Việt Nam)
    public static readonly (string label, string tag)[] Countries = new[]
    {
        ("Việt Nam",    "tagLanguageVietnamese"),
        ("Nhật Bản",    "tagLanguageJapanese"),
        ("Hàn Quốc",    "tagLanguageKorean"),
        ("Trung Quốc",  "tagLanguageChinese"),
        ("Thái Lan",    "tagLanguageThai"),
        ("Philippines", "tagLanguageFilipino"),
        ("Indonesia",   "tagLanguageIndonesian"),
        ("Malaysia",    "tagLanguageMalaysian"),
        ("Nga",         "tagLanguageRussianSpeaking"),
        ("Colombia",    "tagLanguageColombian"),
        ("Brazil",      "tagLanguageBrazilian"),
    };

    // Bảng xếp hạng: trang /top/<giới tính>/<period>[-<châu lục>] (SSR,
    // danh sách top nằm trong __PRELOADED_STATE__ -> api.queries["getTopModels(...)"])
    public static readonly (string label, string tag)[] Periods = new[]
    {
        ("Bây giờ",   "recent"),
        ("Tháng này", "current-month"),
    };

    public static readonly (string label, string tag)[] Continents = new[]
    {
        ("Châu Á - TBD", "asia-and-pacific"),
        ("Châu Âu",      "europe"),
        ("Bắc Mỹ",       "north-america"),
        ("Nam Mỹ",       "south-america"),
        ("Châu Phi",     "africa"),
    };

    static readonly Regex rxPreloaded = new(@"window\.__PRELOADED_STATE__\s*=\s*(\{.*?\});?\s*</script>", RegexOptions.Compiled | RegexOptions.Singleline);
    static readonly Regex rxPsch = new(@"#EXT-X-MOUFLON:PSCH:([^:\r\n]+):([^\r\n]+)", RegexOptions.Compiled);    static readonly Regex rxStreamInf = new(@"#EXT-X-STREAM-INF:(.*)", RegexOptions.Compiled);
    static readonly Regex rxMouflonUri = new(@"^#EXT-X-MOUFLON:URI:(\S+)", RegexOptions.Compiled);
    static readonly Regex rxName = new("NAME=\"([^\"]+)\"", RegexOptions.Compiled);
    static readonly Regex rxRes = new("RESOLUTION=([0-9]+)x([0-9]+)", RegexOptions.Compiled);
    static readonly Regex rxBand = new("BANDWIDTH=([0-9]+)", RegexOptions.Compiled);
    static readonly Regex rxToken = new(@"_(\d+)_([^_]+)_(\d+)", RegexOptions.Compiled);
    static readonly Regex rxPKeyQ = new(@"[?&]pkey=([^&]+)", RegexOptions.Compiled);
    static readonly Regex SafeTag = new("^[a-zA-Z0-9_-]+$", RegexOptions.Compiled);

    // Nhãn tiếng Việt -> tag alias của Stripchat (lấy từ /api/front/models/liveTags)
    public static readonly (string label, string tag)[] Categories = new[]
    {
        ("18+", "ageTeen"),
        ("Trẻ", "ageYoung"),
        ("MILF", "ageMilf"),
        ("Chín", "ageMature"),
        ("Lớn tuổi", "ageOld"),
        ("Châu Á", "ethnicityAsian"),
        ("Da đen", "ethnicityEbony"),
        ("Ấn Độ", "ethnicityIndian"),
        ("Latin", "ethnicityLatino"),
        ("Ả Rập", "ethnicityMiddleEastern"),
        ("Đa chủng", "ethnicityMultiracial"),
        ("Da trắng", "ethnicityWhite"),
        ("Mảnh mai", "bodyTypePetite"),
        ("Thể thao", "bodyTypeAthletic"),
        ("Đầy đặn", "bodyTypeCurvy"),
        ("BBW", "bodyTypeBBW"),
        ("Tóc vàng", "hairColorBlonde"),
        ("Tóc đen", "hairColorBlack"),
        ("Tóc đỏ", "hairColorRed"),
        ("Nhuộm tóc", "hairColorColorful"),
        ("Big tits", "specificsBigTits"),
        ("Big ass", "specificsBigAss"),
        ("Có lông", "specificsHairy"),
        ("Xăm", "specificsTattoos"),
        ("Xỏ khuyên", "specificsPiercing"),
        ("Anal", "doAnal"),
        ("Squirt", "doSquirt"),
        ("Blowjob", "doBlowjob"),
        ("Fisting", "doFisting"),
        ("Tự sướng", "doMasturbation"),
        ("Bàn chân", "doFootFetish"),
        ("Cosplay", "doCosplay"),
        ("Yoga", "doYoga"),
        ("ASMR", "asmr"),
        ("Đồ chơi", "doSexToys"),
        ("Lovense", "autoTagLovense"),
        ("Nhóm", "tagGroupSex"),
        ("Interracial", "specificInterracial"),
        ("Latex", "latex"),
        ("Da", "leather")
    };

    // pkey (từ #EXT-X-MOUFLON:PSCH:v2:<pkey>) -> pdkey giải mã token segment.
    // Bảng công khai của player hiện hành (mmp v2.8.x); pkey lạ -> segment giữ nguyên.
    static readonly Dictionary<string, string> KnownPdKeys = new()
    {
        ["Zokee2OhPh9kugh4"] = "Quean4cai9boJa5a",
        ["Zeechoej4aleeshi"] = "ubahjae7goPoodi6",
        ["Ook7quaiNgiyuhai"] = "EQueeGh2kaewa3ch",
        ["Fq6m2TO2ZeBkRPm9"] = "xb6di1NF9EFXHUwb",
        ["GrRncsoByZmsiT6L"] = "NigHYyOD9l4rvAEb",
        ["1Dzcc6OjP73LKbtI"] = "Y64UVwX5RrIWnOLp",
        ["N2oLovTIXb0o28Uj"] = "ABE7Sj8jh3oPM2ae",
        ["NTK9aqcLmNFMWrpQ"] = "tOcYOap4Ty1l9Jzb",
        ["7uUnbD0jMCB9GH32"] = "lzCQ6QBTnLpB0zMF",
        ["Ohi7eTRBpkAuML0l"] = "kExe29N2sLFrHGqu",
        ["OLzu7QlySkG2fVRn"] = "CsovScFH9VirSJ4Z"
    };

    #region Uri
    // stripchat.com chặn TLS mọi client không phải Chrome trên IP này
    // -> API list/room lấy qua reader của jina (egress riêng) khi fetch trực tiếp hỏng.
    public static string JinaUri(string url) => "https://r.jina.ai/" + url;

    public static string Uri(string host, string sort, string c, string co, int pg)
    {
        // primaryTag: girls | men | couples | trans
        string primaryTag = sort switch
        {
            "men" => "men",
            "couples" => "couples",
            "trans" => "trans",
            _ => "girls"
        };
        var url = StringBuilderPool.ThreadInstance;
        url.Append(host);
        url.Append("/api/front/models?limit=60&filterGroup=presets&primaryTag=");
        url.Append(primaryTag);

        // filterGroupTags=[["<alias>"]] (alias từ liveTags); danh mục + quốc gia = AND
        var tags = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(c) && SafeTag.IsMatch(c)) tags.Add(c);
        if (!string.IsNullOrWhiteSpace(co) && SafeTag.IsMatch(co)) tags.Add(co);

        if (tags.Count > 0)
        {
            url.Append("&filterGroupTags=");
            url.Append(HttpUtility.UrlEncode("[[\"" + string.Join("\",\"", tags) + "\"]]"));
        }

        if (pg > 1)
        {
            url.Append("&offset=");
            url.Append((pg - 1) * 60);
        }
        return url.ToString();
    }

    // Trang bảng xếp hạng: /top/girls/recent | /top/girls/current-month-asia-and-pacific
    public static string TopPageUri(string host, string sort, string type)
    {
        string primaryTag = sort switch
        {
            "men" => "men",
            "couples" => "couples",
            "trans" => "trans",
            _ => "girls"
        };
        return $"{host}/top/{primaryTag}/{type}";
    }

    // Fallback khi không đọc được state của trang top: API list sắp theo ranking của site
    public static string TopApiUri(string host, string sort, int pg)
    {
        string primaryTag = sort switch
        {
            "men" => "men",
            "couples" => "couples",
            "trans" => "trans",
            _ => "girls"
        };
        var url = StringBuilderPool.ThreadInstance;
        url.Append(host).Append("/api/front/models?limit=60&filterGroup=presets&primaryTag=").Append(primaryTag);
        url.Append("&sortBy=stripRanking");
        if (pg > 1) url.Append("&offset=").Append((pg - 1) * 60);
        return url.ToString();
    }
    #endregion

    #region Playlist
    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> json, Func<PlaylistItem, PlaylistItem> onplaylist = null)
    {
        if (json.IsEmpty)
            return null;

        string text = json.ToString();
        int at = text.IndexOf('{');
        if (at > 0) text = text.Substring(at);

        JObject root;
        try { root = JObject.Parse(text); }
        catch { return null; }

        if (root["models"] is not JArray arr)
            return null;

        var playlists = new List<PlaylistItem>(arr.Count);
        foreach (var t in arr)
        {
            string username = t.Value<string>("username");
            if (string.IsNullOrWhiteSpace(username))
                continue;

            string status = t.Value<string>("status") ?? "";
            if (status != "public" && status != "groupShow")
                continue;

            string id = t.Value<string>("streamName");
            if (string.IsNullOrWhiteSpace(id))
            {
                var idEl = t["id"];
                if (idEl != null && idEl.Type != JTokenType.Null)
                    id = idEl.ToString();
            }

            string img = t.Value<string>("previewUrlThumbBig")
                      ?? t.Value<string>("previewUrlThumbSmall")
                      ?? t.Value<string>("avatarUrl") ?? "";
            if (!string.IsNullOrEmpty(img))
                img = img.Replace("\\", "");

            int viewers = t.Value<int?>("viewersCount") ?? 0;

            var pl = new PlaylistItem()
            {
                name = username,
                video = $"{route}?baba={HttpUtility.UrlEncode(username)}&id={HttpUtility.UrlEncode(id ?? "")}",
                picture = img,
                quality = viewers > 0 ? $"{viewers} watching" : "LIVE",
                time = "LIVE",
                json = true
            };

            if (onplaylist != null)
                pl = onplaylist.Invoke(pl);

            playlists.Add(pl);
        }

        return playlists;
    }

    // Bảng xếp hạng: trang /top/* là SSR, danh sách nằm trong
    // window.__PRELOADED_STATE__ -> api.queries["getTopModels({...})"].data.pages[].items[]
    // (mỗi item { position, model{...} }). WebSocket chỉ dùng cho hydrate, không cần.
    public static List<PlaylistItem> TopPlaylist(string route, ReadOnlySpan<char> html)
    {
        if (html.IsEmpty)
            return null;

        // "__PRELOADED_STATE__" xuất hiện cả trong script loader -> phải bám đúng assignment
        var st = rxPreloaded.Match(html.ToString());
        if (!st.Success)
            return null;

        JObject root;
        try { root = JObject.Parse(st.Groups[1].Value); }
        catch { return null; }

        if (root["api"]?["queries"] is not JObject queries)
            return null;

        JToken top = null;
        bool hourly = false;
        foreach (var p in queries.Properties())
        {
            if (p.Name.StartsWith("getTopModels", StringComparison.Ordinal))
            {
                top = p.Value;
                break;
            }

            if (p.Name.StartsWith("getHourlyTop", StringComparison.Ordinal))
            {
                top = p.Value;
                hourly = true;
                break;
            }
        }

        if (top == null)
            return null;

        var playlists = new List<PlaylistItem>(100);

        if (hourly)
        {
            // getHourlyTop: data.tops[].winners[] = { position, model{...} }
            if (top["data"]?["tops"] is not JArray tops)
                return null;

            foreach (var t in tops)
            {
                if (t["winners"] is not JArray winners)
                    continue;

                foreach (var w in winners)
                {
                    if (w["model"] is not JObject m)
                        continue;

                    var pl = TopItem(route, m, w.Value<int?>("position") ?? 0);
                    if (pl != null)
                        playlists.Add(pl);
                }
            }

            return playlists.Count == 0 ? null : playlists;
        }

        if (top["data"]?["pages"] is not JArray pages)
            return null;

        foreach (var page in pages)
        {
            if (page["items"] is not JArray items)
                continue;

            foreach (var it in items)
            {
                if (it["model"] is not JObject m)
                    continue;

                var pl = TopItem(route, m, it.Value<int?>("position") ?? 0);
                if (pl != null)
                    playlists.Add(pl);
            }
        }

        return playlists.Count == 0 ? null : playlists;
    }

    static PlaylistItem TopItem(string route, JObject m, int position)
    {
        string username = m.Value<string>("username");
        if (string.IsNullOrWhiteSpace(username))
            return null;

        bool live = m.Value<bool?>("isLive") == true;

        string img = m.Value<string>("previewUrlThumbBig")
                  ?? m.Value<string>("previewUrlThumbSmall")
                  ?? m.Value<string>("avatarUrl") ?? "";
        if (!string.IsNullOrEmpty(img))
            img = img.Replace("\\", "");

        int viewers = m.Value<int?>("viewersCount") ?? 0;
        var parts = new List<string>(3);
        if (position > 0) parts.Add($"#{position}");
        if (live)
        {
            if (viewers > 0) parts.Add($"{viewers} watching");
            if (parts.Count == 0) parts.Add("LIVE");
        }
        else
        {
            parts.Add("Ngoại tuyến");
        }

        return new PlaylistItem()
        {
            name = username,
            video = $"{route}?baba={HttpUtility.UrlEncode(username)}",
            picture = img,
            quality = string.Join(" · ", parts),
            time = live ? "LIVE" : "OFFLINE",
            json = true
        };
    }
    #endregion

    #region Menu
    static string ListUrl(string host, string sort, string tag, string top = null, string ct = null, string co = null)
    {
        string url = host + "/strip";

        var query = new List<string>(5);
        if (!string.IsNullOrWhiteSpace(sort)) query.Add("sort=" + sort);
        if (!string.IsNullOrWhiteSpace(tag)) query.Add("c=" + System.Uri.EscapeDataString(tag));
        if (!string.IsNullOrWhiteSpace(co)) query.Add("co=" + System.Uri.EscapeDataString(co));
        if (!string.IsNullOrWhiteSpace(top)) query.Add("top=" + top);
        if (!string.IsNullOrWhiteSpace(ct)) query.Add("ct=" + ct);

        if (query.Count > 0)
            url += "?" + string.Join("&", query);

        return url;
    }

    // tag bảng xếp hạng (period + châu lục) -> type của trang /top/<gender>/<type>
    //   "recent" = top giờ (getHourlyTop, toàn cầu)
    //   "current-month[-<châu lục>]" = top tháng (getTopModels), site không có bản toàn cầu
    public static string TopType(string top, string ct)
    {
        if (!IsPeriod(top))
            return IsContinent(ct) ? "current-month-" + ct : null;

        if (top == "current-month")
            return "current-month-" + (IsContinent(ct) ? ct : "asia-and-pacific");

        return "recent";
    }

    static bool IsPeriod(string top) => !string.IsNullOrWhiteSpace(top) && Periods.Any(x => x.tag == top);

    static bool IsContinent(string ct) => !string.IsNullOrWhiteSpace(ct) && Continents.Any(x => x.tag == ct);

    public static List<MenuItem> Menu(string host, string sort, string c, string top = null, string ct = null, string co = null)
    {
        var memoryCache = HybridCache.GetMemory();
        string menuKey = $"Stripchat_menu_{host}_{sort}_{c}_{top}_{ct}_{co}";

        if (memoryCache.TryGetValue(menuKey, out List<MenuItem> menu))
            return menu;

        // đổi giới tính: giữ nguyên danh mục + quốc gia + bảng xếp hạng
        var sortmenu = new List<MenuItem>(4)
        {
            new("Nữ", ListUrl(host, "girls", c, top, ct, co)),
            new("Nam", ListUrl(host, "men", c, top, ct, co)),
            new("Cặp đôi", ListUrl(host, "couples", c, top, ct, co)),
            new("Chuyển giới", ListUrl(host, "trans", c, top, ct, co))
        };

        string genderTitle = sort switch
        {
            "men" => "Nam",
            "couples" => "Cặp đôi",
            "trans" => "Chuyển giới",
            _ => "Nữ"
        };

        // danh mục / quốc gia là filter của list API -> chọn là thoát bảng xếp hạng
        var catmenu = new List<MenuItem>(Categories.Length + 1)
        {
            new("Tất cả", ListUrl(host, sort, null, null, null, co))
        };
        foreach (var (label, tag) in Categories)
            catmenu.Add(new MenuItem(label, ListUrl(host, sort, tag, null, null, co)));

        string catTitle = "tất cả";
        if (!string.IsNullOrWhiteSpace(c) && SafeTag.IsMatch(c))
            catTitle = Categories.FirstOrDefault(x => x.tag == c).label ?? "tất cả";

        // Quốc gia (tag ngôn ngữ của site) — AND với danh mục
        var comenu = new List<MenuItem>(Countries.Length + 1)
        {
            new("Tất cả", ListUrl(host, sort, c, null, null, null))
        };
        foreach (var (label, tag) in Countries)
            comenu.Add(new MenuItem(label, ListUrl(host, sort, c, null, null, tag)));

        string coTitle = "tất cả";
        if (!string.IsNullOrWhiteSpace(co) && SafeTag.IsMatch(co))
            coTitle = Countries.FirstOrDefault(x => x.tag == co).label ?? "tất cả";

        // Bảng xếp hạng: trang /top (period, châu lục) -> chọn là bỏ danh mục/quốc gia
        //   Bây giờ  = top giờ, toàn cầu (không có bản theo châu lục)
        //   Tháng này = top tháng, site chỉ có theo châu lục (mặc định Châu Á - TBD)
        string effCt = IsContinent(ct) ? ct : "asia-and-pacific";
        string period = IsPeriod(top) ? top : (IsContinent(ct) ? "current-month" : null);

        var topmenu = new List<MenuItem>(Periods.Length + 1)
        {
            new("Tất cả", ListUrl(host, sort, null, null, null, null))
        };
        foreach (var (label, tag) in Periods)
        {
            topmenu.Add(new MenuItem(label, tag == "current-month"
                ? ListUrl(host, sort, null, tag, effCt, null)
                : ListUrl(host, sort, null, tag, null, null)));
        }

        string topTitle = "tất cả";
        if (period != null)
            topTitle = Periods.FirstOrDefault(x => x.tag == period).label.ToLowerInvariant();

        // Khu vực: continent của bảng xếp hạng tháng (site không có bảng tháng toàn cầu)
        var ctmenu = new List<MenuItem>(Continents.Length);
        foreach (var (label, tag) in Continents)
            ctmenu.Add(new MenuItem(label, ListUrl(host, sort, null, "current-month", tag, null)));

        string ctTitle = "tất cả";
        if (IsContinent(ct))
            ctTitle = Continents.FirstOrDefault(x => x.tag == ct).label;
        else if (period == "current-month")
            ctTitle = Continents.FirstOrDefault(x => x.tag == "asia-and-pacific").label;

        menu = new List<MenuItem>(5)
        {
            new MenuItem()
            {
                title = $"Giới tính: {genderTitle}",
                playlist_url = "submenu",
                submenu = sortmenu
            },
            new MenuItem()
            {
                title = $"Danh mục: {catTitle}",
                playlist_url = "submenu",
                submenu = catmenu
            },
            new MenuItem()
            {
                title = $"Quốc gia: {coTitle}",
                playlist_url = "submenu",
                submenu = comenu
            },
            new MenuItem()
            {
                title = $"Bảng xếp hạng: {topTitle}",
                playlist_url = "submenu",
                submenu = topmenu
            },
            new MenuItem()
            {
                title = $"Khu vực: {ctTitle}",
                playlist_url = "submenu",
                submenu = ctmenu
            }
        };

        if (CoreInit.conf.lowMemoryMode == false)
            memoryCache.Set(menuKey, menu, TimeSpan.FromDays(1));

        return menu;
    }
    #endregion

    #region StreamLinks
    // Master playlist live. Host doppiocdn.org/.media đều trả cùng master.
    public static string MasterUri(string streamId, string cdnHost = "doppiocdn.org")
        => $"https://edge-hls.{cdnHost}/hls/{streamId}/master/{streamId}_auto.m3u8?playlistType=lowLatency";

    // Trang room API trả streamName thật (có thể khác id model).
    public static string RoomUri(string host, string username)
        => $"{host}/api/front/v2/models/{HttpUtility.UrlEncode(username)}";

    public static string RoomStreamId(ReadOnlySpan<char> json)
    {
        if (json.IsEmpty)
            return null;

        try
        {
            string text = json.ToString();
            int at = text.IndexOf('{');
            if (at > 0) text = text.Substring(at);

            var root = JObject.Parse(text);
            var item = root["item"] as JObject;
            if (item == null)
                return null;

            if (item.Value<bool?>("isLive") == false)
                return null;

            string id = item.Value<string>("streamName");
            if (string.IsNullOrWhiteSpace(id))
            {
                var idEl = item["id"];
                if (idEl != null && idEl.Type != JTokenType.Null)
                    id = idEl.ToString();
            }
            return string.IsNullOrWhiteSpace(id) ? null : id;
        }
        catch { return null; }
    }

    /// <summary>
    /// Master -> danh sách quality với URL variant đã kèm psch/pkey.
    /// Thiếu psch/pkey thì CDN trả playlist quảng cáo 12s (#EXT-X-MOUFLON-ADVERT)
    /// chứ không phải stream thật — đây là lý do bản cũ chỉ play được quảng cáo.
    /// </summary>
    public static Dictionary<string, string> LiveLinks(ReadOnlySpan<char> master)
    {
        if (master.IsEmpty)
            return null;

        string text = master.ToString();
        var mt = rxPsch.Match(text);
        if (!mt.Success)
            return null;

        string psch = mt.Groups[1].Value.Trim();
        string pkey = mt.Groups[2].Value.Trim();

        var rows = new List<(int band, string name, string uri)>();
        string pendingName = null;
        int pendingBand = 0;

        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase))
            {
                var nm = rxName.Match(line);
                pendingName = nm.Success ? nm.Groups[1].Value : null;
                var bd = rxBand.Match(line);
                pendingBand = bd.Success ? int.Parse(bd.Groups[1].Value) : 0;
                var rs = rxRes.Match(line);
                if (string.IsNullOrWhiteSpace(pendingName) && rs.Success)
                    pendingName = rs.Groups[2].Value + "p";
                continue;
            }

            if (line[0] == '#')
                continue;

            if (pendingName != null || pendingBand > 0)
            {
                rows.Add((pendingBand, string.IsNullOrWhiteSpace(pendingName) ? "auto" : pendingName, line));
                pendingName = null;
                pendingBand = 0;
            }
        }

        if (rows.Count == 0)
            return null;

        var links = new Dictionary<string, string>(rows.Count);
        foreach (var r in rows.OrderByDescending(x => x.band))
        {
            string uri = r.uri;
            if (uri.Contains("playlistType=lowLatency", StringComparison.OrdinalIgnoreCase))
                uri = uri.Replace("playlistType=lowLatency", "playlistType=standard");
            uri += (uri.Contains('?') ? "&" : "?") + "psch=" + psch + "&pkey=" + pkey;

            links[r.name] = uri;
        }

        return links;
    }

    public static bool IsCdn(string uri)
    {
        if (!System.Uri.TryCreate(uri, System.UriKind.Absolute, out var u))
            return false;

        if (u.Scheme != "https")
            return false;

        string h = u.Host.ToLowerInvariant();
        return h.EndsWith(".doppiocdn.org") || h.EndsWith(".doppiocdn.media")
            || h.EndsWith(".doppiocdn.com") || h.EndsWith(".doppiocdn.net")
            || h.EndsWith(".doppiocdn.live");
    }

    /// <summary>
    /// Variant playlist của Stripchat giấu URL segment thật trong tag
    /// #EXT-X-MOUFLON:URI, còn dòng URI chỉ là placeholder ".../media.mp4"
    /// (gọi thẳng placeholder -> 418/404). Route này thay placeholder bằng
    /// URL thật, bỏ các tag MOUFLON để player thường (hls.js/ExoPlayer) đọc được.
    /// </summary>
    public static string Rewrite(ReadOnlySpan<char> playlist, string variantUrl)
    {
        if (playlist.IsEmpty)
            return null;

        string text = playlist.ToString();
        if (text.Contains("MOUFLON-ADVERT", StringComparison.Ordinal))
            return null;

        // pkey nằm ngay trong URL variant (?psch=v2&pkey=...) -> tra pdkey để giải mã token.
        string pdkey = null;
        var pq = rxPKeyQ.Match(variantUrl ?? "");
        if (pq.Success)
            KnownPdKeys.TryGetValue(pq.Groups[1].Value.Trim(), out pdkey);

        var sb = new StringBuilder(text.Length + 256);
        string realUri = null;

        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();

            if (line.Length == 0)
            {
                sb.Append('\n');
                continue;
            }

            var mu = rxMouflonUri.Match(line);
            if (mu.Success)
            {
                realUri = mu.Groups[1].Value;
                if (pdkey != null)
                    realUri = DecryptMouflon(realUri, pdkey);
                continue;
            }

            if (line.StartsWith("#EXT-X-MOUFLON", StringComparison.OrdinalIgnoreCase))
                continue;

            if (line[0] != '#' && line.Contains("media.mp4", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(realUri ?? line).Append('\n');
                realUri = null;
                continue;
            }

            sb.Append(line).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>
    /// MOUFLON v2: token segment = _&lt;seq&gt;_&lt;token&gt;_&lt;ts&gt;.mp4 với token đã bị
    /// XOR. Giải: reverse token -> base64 -> XOR SHA256(pdkey) lặp vòng.
    /// Token giải ra không phải printable ASCII => pdkey sai, giữ nguyên URI.
    /// </summary>
    static string DecryptMouflon(string uri, string pdkey)
    {
        var m = rxToken.Match(uri);
        if (!m.Success || m.Groups.Count < 3)
            return uri;

        string token = m.Groups[2].Value;
        if (token.Length < 4)
            return uri;

        char[] rev = token.ToCharArray();
        Array.Reverse(rev);
        string b64 = new string(rev);
        switch (b64.Length % 4)
        {
            case 2: b64 += "=="; break;
            case 3: b64 += "="; break;
        }

        byte[] raw;
        try { raw = Convert.FromBase64String(b64); }
        catch
        {
            try { raw = Convert.FromBase64String(b64.Replace('-', '+').Replace('_', '/')); }
            catch { return uri; }
        }

        if (raw.Length == 0)
            return uri;

        byte[] ks = SHA256.HashData(Encoding.UTF8.GetBytes(pdkey));
        var plain = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            byte b = (byte)(raw[i] ^ ks[i % ks.Length]);
            if (b < 0x20 || b > 0x7E)
                return uri;
            plain.Append((char)b);
        }

        return uri.Replace(token, plain.ToString(), StringComparison.Ordinal);
    }
    #endregion
}
