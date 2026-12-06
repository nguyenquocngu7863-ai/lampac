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
        ("Mỹ", "tagLanguageUSModels"),
        ("Canada", "tagLanguageCanadian"),
        ("Mexico", "tagLanguageMexican"),
        ("Trung Mỹ", "tagLanguageCentralAmerican"),
        ("Guatemala", "tagLanguageGuatemalan"),
        ("Honduras", "tagLanguageHonduran"),
        ("Nicaragua", "tagLanguageNicaraguan"),
        ("Panama", "tagLanguagePanamanian"),
        ("El Salvador", "tagLanguageSalvadoran"),
        ("Vùng Caribe", "tagLanguageCaribbean"),
        ("Cộng hòa Dominica", "tagLanguageDominican"),
        ("Jamaica", "tagLanguageJamaican"),
        ("Puerto Rico", "tagLanguagePuertoRican"),
        ("Argentina", "tagLanguageArgentinian"),
        ("Brazil", "tagLanguageBrazilian"),
        ("Chile", "tagLanguageChilean"),
        ("Colombia", "tagLanguageColombian"),
        ("Ecuador", "tagLanguageEcuadorian"),
        ("Peru", "tagLanguagePeruvian"),
        ("Uruguay", "tagLanguageUruguayan"),
        ("Venezuela", "tagLanguageVenezuelan"),
        ("Bolivia", "tagLanguageBolivian"),
        ("Paraguay", "tagLanguageParaguayan"),
        ("Bỉ", "tagLanguageBelgian"),
        ("Bulgaria", "tagLanguageBulgarian"),
        ("Croatia", "tagLanguageCroatian"),
        ("Séc", "tagLanguageCzech"),
        ("Hà Lan", "tagLanguageDutch"),
        ("Đan Mạch", "tagLanguageDanish"),
        ("Estonia", "tagLanguageEstonian"),
        ("Phần Lan", "tagLanguageFinnish"),
        ("Pháp", "tagLanguageFrench"),
        ("Đức", "tagLanguageGermanSpeaking"),
        ("Hy Lạp", "tagLanguageGreek"),
        ("Hungary", "tagLanguageHungarian"),
        ("Ireland", "tagLanguageIrish"),
        ("Ý", "tagLanguageItalian"),
        ("Latvia", "tagLanguageLatvian"),
        ("Litva", "tagLanguageLithuanian"),
        ("Bắc Âu", "tagLanguageNordic"),
        ("Na Uy", "tagLanguageNorwegian"),
        ("Ba Lan", "tagLanguagePolish"),
        ("Bồ Đào Nha", "tagLanguagePortuguese"),
        ("Romania", "tagLanguageRomanian"),
        ("Serbia", "tagLanguageSerbian"),
        ("Slovakia", "tagLanguageSlovakian"),
        ("Slovenia", "tagLanguageSlovenian"),
        ("Tây Ban Nha", "tagLanguageSpanish"),
        ("Thụy Điển", "tagLanguageSwedish"),
        ("Thụy Sĩ", "tagLanguageSwiss"),
        ("Anh", "tagLanguageUKModels"),
        ("Ukraine", "tagLanguageUkrainian"),
        ("Áo", "tagLanguageAustrian"),
        ("Gruzia", "tagLanguageGeorgian"),
        ("Châu Âu", "european"),
        ("Trung Quốc", "tagLanguageChinese"),
        ("Nhật Bản", "tagLanguageJapanese"),
        ("Hàn Quốc", "tagLanguageKorean"),
        ("Philippines", "tagLanguageFilipino"),
        ("Indonesia", "tagLanguageIndonesian"),
        ("Malaysia", "tagLanguageMalaysian"),
        ("Thái Lan", "tagLanguageThai"),
        ("Việt Nam", "tagLanguageVietnamese"),
        ("Ấn Độ", "ethnicityIndian"),
        ("Bangladesh", "tagLanguageBangladeshi"),
        ("Sri Lanka", "tagLanguageSriLankan"),
        ("Nepal", "tagLanguageNepali"),
        ("Úc", "tagLanguageAustralian"),
        ("New Zealand", "tagLanguageKiwi"),
        ("Châu Phi", "tagLanguageAfrican"),
        ("Kenya", "tagLanguageKenyan"),
        ("Madagascar", "tagLanguageMalagasy"),
        ("Nigeria", "tagLanguageNigerian"),
        ("Nam Phi", "tagLanguageSouthAfrican"),
        ("Uganda", "tagLanguageUgandan"),
        ("Zimbabwe", "tagLanguageZimbabwean"),
        ("Maroc", "tagLanguageMoroccan"),
        ("Ai Cập", "tagLanguageEgyptian"),
        ("Algérie", "tagLanguageAlgerian"),
        ("Ghana", "tagLanguageGhanaian"),
        ("Trung Đông", "ethnicityMiddleEastern"),
        ("Israel", "tagLanguageIsraeli"),
        ("Thổ Nhĩ Kỳ", "tagLanguageTurkish"),
        ("Azerbaijan", "tagLanguageAzerbaijani"),
        ("Nga (nói tiếng Nga)", "tagLanguageRussianSpeaking"),
        ("Tây Ban Nha (nói)", "tagLanguageSpanishSpeaking"),
        ("Bồ Đào Nha (nói)", "tagLanguagePortugueseSpeaking"),
        ("Assam", "tagLanguageAssamese"),
        ("Bengal", "tagLanguageBengali"),
        ("Gujarat", "tagLanguageGujarati"),
        ("Hindi", "tagLanguageHindi"),
        ("Kannada", "tagLanguageKannada"),
        ("Malayalam", "tagLanguageMalayalam"),
        ("Marathi", "tagLanguageMarathi"),
        ("Odia", "tagLanguageOdia"),
        ("Punjab", "tagLanguagePunjabi"),
        ("Tamil", "tagLanguageTamil"),
        ("Telugu", "tagLanguageTelugu"),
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

    // Ngoại hình + filter: nhãn Việt lấy từ vi.stripchats.io/tags/girls,
    // alias đối chiếu bằng count modelsLive của /api/front/models/liveTags.
    public static readonly (string label, string tag)[] Ages = new[]
    {
        ("Gái Trẻ 18+", "ageTeen"),
        ("Trẻ 22+", "ageYoung"),
        ("Mẹ MILF", "ageMilf"),
        ("Trưởng thành", "ageMature"),
        ("Bà lão", "ageOld")
    };

    public static readonly (string label, string tag)[] Ethnicities = new[]
    {
        ("Ả Rập", "ethnicityMiddleEastern"),
        ("Châu Á", "ethnicityAsian"),
        ("Da màu", "ethnicityEbony"),
        ("Người Ấn", "ethnicityIndian"),
        ("Latina", "ethnicityLatino"),
        ("Con Lai", "ethnicityMultiracial"),
        ("Da trắng", "ethnicityWhite")
    };

    public static readonly (string label, string tag)[] BodyTypes = new[]
    {
        ("Nhỏ nhắn", "bodyTypePetite"),
        ("Gầy", "bodyTypeSkinny"),
        ("Thể thao", "bodyTypeAthletic"),
        ("Cơ bắp", "bodyTypeMuscular"),
        ("Vừa", "bodyTypeMedium"),
        ("Tròn trịa", "bodyTypeCurvy"),
        ("Đầy đặn", "bodyTypeChunky"),
        ("BBW", "bodyTypeBBW"),
        ("To lớn", "bodyTypeBig")
    };

    public static readonly (string label, string tag)[] HairColors = new[]
    {
        ("Tóc vàng", "hairColorBlonde"),
        ("Tóc nâu", "hairColorBrown"),
        ("Tóc đen", "hairColorBlack"),
        ("Tóc đỏ", "hairColorRed"),
        ("Sặc sỡ", "hairColorColorful")
    };

    public static readonly (string label, string tag)[] Specifics = new[]
    {
        ("Hói", "hairColorHairless"),
        ("BBC", "specificBBC"),
        ("Mông to", "specificsBigAss"),
        ("Âm vật lớn", "specificBigClit"),
        ("Núm vú lớn", "specificBigNipples"),
        ("Dương vật lớn", "specificsBigCock"),
        ("Ngực khủng", "specificsBigTits"),
        ("Nách rậm lông", "specificHairyArmpits"),
        ("Bướm rậm lông", "specificsHairy"),
        ("Người rậm lông", "specificHairyMan"),
        ("Cạo lông", "specificShaven"),
        ("Dương vật nhỏ", "specificSmallCock"),
        ("Ngực nhỏ", "specificSmallTits"),
        ("Tỉa gọn", "specificTrimmed")
    };

    // Cột "Giá & Loại Buổi Diễn" của filter
    public static readonly (string label, string tag)[] Pricing = new[]
    {
        ("8-12 tk", "privatePriceEight"),
        ("16-24 tk", "privatePriceSixteenToTwentyFour"),
        ("32-60 tk", "privatePriceThirtyTwoSixty"),
        ("90+ tk", "privatePriceNinetyPlus"),
        ("Riêng tư tốt nhất", "autoTagBestPrivates"),
        ("Cam2Cam (P2P)", "autoTagP2P"),
        ("Riêng tư ghi lại được", "autoTagRecordablePrivate"),
        ("Xem lén", "autoTagSpy"),
        ("Công khai ghi lại được", "autoTagRecordablePublic"),
        ("HD", "autoTagHd"),
        ("VR", "autoTagVr"),
        ("Di động", "mobile"),
        ("POV", "specificPOV"),
        ("Múa thoát y", "doStriptease")
    };

    public static readonly (string label, string tag)[] Activities = new[]
    {
        ("Ahegao", "doAhegao"),
        ("Banh rộng lỗ", "doGape"),
        ("Bắn đầy mặt", "doBukkake"),
        ("Bắn tinh", "doCumshot"),
        ("Bú tràn họng", "doDeepThroat"),
        ("Nói gợi dục", "doTalk"),
        ("Chơi nắm tay", "doFisting"),
        ("Chơi tay ba", "doThreesome"),
        ("Chơi tay tư", "doFoursome"),
        ("Máy làm tình", "fuckMachine"),
        ("Dildo/máy rung", "doDildoOrVibrator"),
        ("Cực khoái", "doOrgasm"),
        ("Cực mạnh", "doHardcore"),
        ("Dây strapon", "doStrapon"),
        ("Diễn với dầu", "doOilShow"),
        ("Đánh đòn", "doSpanking"),
        ("Đánh giá dương vật", "cockRating"),
        ("Đóng vai", "doRolePlay"),
        ("Đồ chơi hậu môn", "doAnalToys"),
        ("Đồ chơi núm vú", "doNippleToys"),
        ("Đồ chơi tình dục", "doSexToys"),
        ("Đổi đào", "subcultureSwingers"),
        ("Hằn khe camel toe", "doCamelToe"),
        ("Hậu môn", "doAnal"),
        ("Hóa trang", "doCosplay"),
        ("Hướng dẫn tự sướng", "jerkOffInstruction"),
        ("Kẹp ngực", "doTittyFuck"),
        ("Kiểu cưỡi ngựa", "doCowgirl"),
        ("Làm nhục", "doHumiliation"),
        ("Liếm bướm", "doPussyLicking"),
        ("Lộ hàng", "doFlashing"),
        ("Lỗ xuyên tường", "doGloryHole"),
        ("Mát-xa", "doMassage"),
        ("Móc cua", "doFingering"),
        ("Mông đến miệng", "doAssToMouth"),
        ("Múa thoát y", "doStriptease"),
        ("Nghẹn", "doGagging"),
        ("Ngồi lên mặt", "doFacesitting"),
        ("Nhảy khiêu dâm", "doEroticDance"),
        ("Nhắn tin sex", "sexting"),
        ("Ở trần", "doTopless"),
        ("Pegging", "doPegging"),
        ("Phụt nước", "doSquirt"),
        ("Kiểu doggy", "doDoggyStyle"),
        ("Quan hệ tập thể", "doGangbang"),
        ("Sóc lọ", "doHandjob"),
        ("Tắm vòi sen", "doShower"),
        ("Thâm nhập kép", "doDoublePenetration"),
        ("Thế 69", "do69Position"),
        ("Thổi kèn", "doBlowjob"),
        ("Thủ dâm", "doMasturbation"),
        ("Twerk", "doTwerk"),
        ("Vén váy", "doUpskirt"),
        ("Xóc bằng chân", "doFootjob"),
        ("Xuất lên mặt", "doFacial"),
        ("Xuất trong", "doCreamPie"),
        ("Yoga", "doYoga")
    };

    public static readonly (string label, string tag)[] Toys = new[]
    {
        ("Máy làm tình", "fuckMachine"),
        ("Dildo/máy rung", "doDildoOrVibrator"),
        ("Dây strapon", "doStrapon"),
        ("Đồ chơi hậu môn", "doAnalToys"),
        ("Đồ chơi núm vú", "doNippleToys"),
        ("Đồ chơi tình dục", "doSexToys"),
        ("Kiiroo", "autoTagKiiroo"),
        ("Lovense", "autoTagLovense")
    };

    public static readonly (string label, string tag)[] Subcultures = new[]
    {
        ("Bà nội trợ", "subcultureHousewives"),
        ("E-girl", "subcultureEgirl"),
        ("Emo", "subcultureEmo"),
        ("Gái anime", "subcultureAnime"),
        ("Gái club", "subcultureClubber"),
        ("Game thủ", "subcultureGamers"),
        ("Goth", "subcultureGoth"),
        ("Kiêu sa", "subcultureGlamour"),
        ("Lãng mạn", "subcultureRomantic"),
        ("Mọt sách", "subcultureNerds"),
        ("Nàng mê gym", "subcultureGymBabe"),
        ("Punk", "subculturePunks"),
        ("Queer", "specificQueer"),
        ("Sinh viên", "subcultureStudent"),
        ("Thần tượng Hàn", "subcultureKpop"),
        ("Tomboy", "specificTomboy")
    };

    public static readonly (string label, string tag)[] ShowTypes = new[]
    {
        ("ASMR", "asmr"),
        ("Đa chủng tộc", "specificInterracial"),
        ("Nấu ăn", "doCooking"),
        ("Ngoài trời", "doPublicPlace"),
        ("Ngôi sao khiêu dâm", "pornStar"),
        ("Già & trẻ 22+", "autoTagOldYoung"),
        ("POV", "specificPOV"),
        ("Sex theo nhóm", "tagGroupSex"),
        ("Trò chơi điện tử", "videoGames"),
        ("Văn phòng", "doOffice")
    };

    // Cột "Ngoại hình" của filter (tuổi, dân tộc, dáng, tóc, đặc điểm) — cộng dồn.
    public static readonly (string label, string tag)[] Appearance =
        Ages.Concat(Ethnicities).Concat(BodyTypes).Concat(HairColors).Concat(Specifics).ToArray();

    // Cột "Hoạt động" — gộp hoạt động + thiết bị + phong cách + loại show, bỏ trùng tag.
    public static readonly (string label, string tag)[] AllActivities =
        Activities.Concat(Toys).Concat(Subcultures).Concat(ShowTypes)
            .GroupBy(x => x.tag, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToArray();

    // Danh muc = toan bo tag cua web (ngoai hinh + hoat dong + quoc gia), bo trung.
    public static readonly (string label, string tag)[] Categories =
        Appearance.Concat(AllActivities).Concat(Countries)
            .GroupBy(x => x.tag, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToArray();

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

        // c = cac tag cong don: "tagA|tagB|..." (bo loc ngoai hinh + hoat dong).
        // Moi tag nam 1 nhom rieng [["a"],["b"]] = AND (do 2026-12-06:
        // [["ageOld","specificBigClit"]] tra 1000 = OR, con [["ageOld"],["specificBigClit"]] tra 8 = AND).
        var tags = new List<string>(8);
        tags.AddRange(Tags(c));
        if (!string.IsNullOrWhiteSpace(co) && SafeTag.IsMatch(co) && !tags.Contains(co))
            tags.Add(co);

        if (tags.Count > 0)
        {
            url.Append("&filterGroupTags=");
            url.Append(HttpUtility.UrlEncode("[" + string.Join(",", tags.Select(x => "[\"" + x + "\"]")) + "]"));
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
    public static List<PlaylistItem> Playlist(string route, ReadOnlySpan<char> json, string imgBase = null, Func<PlaylistItem, PlaylistItem> onplaylist = null)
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

            string img = Thumb(t, imgBase);

            int viewers = t.Value<int?>("viewersCount") ?? 0;

            string pageUrl = (string.IsNullOrEmpty(imgBase) ? "https://vi.stripchat.com" : imgBase.TrimEnd('/')) + "/" + username;

            var pl = new PlaylistItem()
            {
                name = username,
                video = $"{route}?uri={HttpUtility.UrlEncode(username) + "~" + HttpUtility.UrlEncode(id ?? "")}&id={HttpUtility.UrlEncode(id ?? "")}",
                picture = img,
                quality = "LIVE",
                time = "LIVE",
                json = true,
                // co che SISI bookmark: model + bookmark -> "them model yeu thich",
                // hien trong row Bookmark va loc theo "Model:".
                model = new ModelItem(username, pageUrl),
                bookmark = new Bookmark() { site = "stripchat", href = pageUrl, image = img }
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
    public static List<PlaylistItem> TopPlaylist(string route, ReadOnlySpan<char> html, string imgBase = null)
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

                    var pl = TopItem(route, m, w.Value<int?>("position") ?? 0, imgBase);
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

                var pl = TopItem(route, m, it.Value<int?>("position") ?? 0, imgBase);
                if (pl != null)
                    playlists.Add(pl);
            }
        }

        return playlists.Count == 0 ? null : playlists;
    }

    // Anh live: site dung https://img.doppiocdn.org/snapshot/<streamName>/<ts> (khung tu webcam),
    // con previewUrlThumbSmall chi la anh tinh (de bi giong avatar). Host snapshot doi Referer nen
    // di qua route /strip/img cua module; khong co streamName thi fallback thumb-big/avatar.
    static string Thumb(JToken t, string imgBase = null)
    {
        string thumb = t.Value<string>("previewUrlThumbBig")
                    ?? t.Value<string>("previewUrlThumbSmall") ?? "";

        if (!string.IsNullOrEmpty(thumb))
        {
            thumb = thumb.Replace("\\", "");
            if (thumb.Contains("-thumb-small", StringComparison.Ordinal))
                thumb = thumb.Replace("-thumb-small", "-thumb-big");
        }

        string avatar = (t.Value<string>("avatarUrl") ?? "").Replace("\\", "");
        string stream = t.Value<string>("streamName");

        if (!string.IsNullOrWhiteSpace(imgBase) && !string.IsNullOrWhiteSpace(stream))
        {
            string fb = string.IsNullOrEmpty(thumb) ? avatar : thumb;
            return $"{imgBase}/strip/img?id={HttpUtility.UrlEncode(stream)}&fb={HttpUtility.UrlEncode(fb)}";
        }

        return string.IsNullOrEmpty(thumb) ? avatar : thumb;
    }

    static PlaylistItem TopItem(string route, JObject m, int position, string imgBase = null)
    {
        string username = m.Value<string>("username");
        if (string.IsNullOrWhiteSpace(username))
            return null;

        bool live = m.Value<bool?>("isLive") == true;

        string img = Thumb(m, imgBase);

        var parts = new List<string>(3);
        if (position > 0) parts.Add($"#{position}");
        parts.Add(live ? "LIVE" : "Ngoại tuyến");

        string pageUrl = (string.IsNullOrEmpty(imgBase) ? "https://vi.stripchat.com" : imgBase.TrimEnd('/')) + "/" + username;

        return new PlaylistItem()
        {
            name = username,
            video = $"{route}?uri={HttpUtility.UrlEncode(username)}&id=",
            picture = img,
            quality = string.Join(" · ", parts),
            time = live ? "LIVE" : "OFFLINE",
            json = true,
            model = new ModelItem(username, pageUrl),
            bookmark = new Bookmark() { site = "stripchat", href = pageUrl, image = img }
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

    // c = "tagA|tagB|..." (cong don, AND). Tuong thich cu: 1 tag.
    public static List<string> Tags(string c)
    {
        var res = new List<string>(8);
        if (string.IsNullOrWhiteSpace(c))
            return res;

        foreach (string part in c.Split('|'))
        {
            string t = part.Trim();
            if (t.Length > 0 && SafeTag.IsMatch(t) && !res.Contains(t))
                res.Add(t);
        }

        return res;
    }

    static string JoinTags(List<string> tags) => tags == null || tags.Count == 0 ? null : string.Join("|", tags);

    public static List<MenuItem> Menu(string host, string sort, string c, string top = null, string ct = null, string co = null)
    {
        var memoryCache = HybridCache.GetMemory();
        string menuKey = $"Stripchat_menu_{host}_{sort}_{c}_{top}_{ct}_{co}";

        if (memoryCache.TryGetValue(menuKey, out List<MenuItem> menu))
            return menu;

        var selected = Tags(c);

        // co (tương thích URL cũ) gộp vào danh sách tag cộng dồn
        if (!string.IsNullOrWhiteSpace(co) && SafeTag.IsMatch(co) && !selected.Contains(co))
            selected.Add(co);

        var selSet = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
        string cJoin = JoinTags(selected);

        // đổi giới tính: giữ nguyên toàn bộ filter + bảng xếp hạng
        var sortmenu = new List<MenuItem>(4)
        {
            new("Nữ", ListUrl(host, "girls", cJoin, top, ct, null)),
            new("Nam", ListUrl(host, "men", cJoin, top, ct, null)),
            new("Cặp đôi", ListUrl(host, "couples", cJoin, top, ct, null)),
            new("Chuyển giới", ListUrl(host, "trans", cJoin, top, ct, null))
        };

        string genderTitle = sort switch
        {
            "men" => "Nam",
            "couples" => "Cặp đôi",
            "trans" => "Chuyển giới",
            _ => "Nữ"
        };

        // Bảng xếp hạng: trang /top (period, châu lục) -> chọn là bỏ filter
        //   Bây giờ  = top giờ, toàn cầu (không có bản theo châu lục)
        //   Tháng này = top tháng, site chỉ có theo châu lục (mặc định Châu Á - TBD)
        string effCt = IsContinent(ct) ? ct : "asia-and-pacific";
        string period = IsPeriod(top) ? top : (IsContinent(ct) ? "current-month" : null);

        var topmenu = new List<MenuItem>(Periods.Length + 1)
        {
            new("Tất cả", ListUrl(host, sort, cJoin, null, null, null))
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

        menu = new List<MenuItem>(16)
        {
            new MenuItem()
            {
                title = $"Giới tính: {genderTitle}",
                playlist_url = "submenu",
                submenu = sortmenu
            }
        };

        if (selected.Count > 0)
        {
            menu.Add(new MenuItem()
            {
                title = $"Bỏ lọc ({selected.Count})",
                playlist_url = "submenu",
                submenu = new List<MenuItem>() { new MenuItem("Xoá tất cả lọc", ListUrl(host, sort, null, null, null, null)) }
            });
        }

        // Danh mục = tag (như mở trang tag của site): chọn 1 tag, bỏ filter đang có.
        void AddTagGroup(string title, (string label, string tag)[] items)
        {
            var sub = new List<MenuItem>(items.Length + 1)
            {
                new("Tất cả", ListUrl(host, sort, null, null, null, null))
            };

            string cur = "tất cả";
            foreach (var (label, tag) in items)
            {
                bool on = selected.Count == 1 && selSet.Contains(tag);
                if (on)
                    cur = label;

                sub.Add(new MenuItem((on ? "✓ " : "") + label, ListUrl(host, sort, tag, null, null, null)));
            }

            menu.Add(new MenuItem()
            {
                title = $"{title}: {cur}",
                playlist_url = "submenu",
                submenu = sub
            });
        }

        // Nhóm filter cong don: bấm 1 mục = bật/tắt tag đó, các tag khác giữ nguyên.
        void AddGroup(string title, (string label, string tag)[] items)
        {
            var groupTags = new HashSet<string>(items.Select(x => x.tag), StringComparer.OrdinalIgnoreCase);
            var rest = selected.Where(t => !groupTags.Contains(t)).ToList();

            var sub = new List<MenuItem>(items.Length + 1)
            {
                new("Tất cả", ListUrl(host, sort, JoinTags(rest), null, null, null))
            };

            var active = new List<string>(2);

            foreach (var (label, tag) in items)
            {
                bool on = selSet.Contains(tag);
                if (on)
                    active.Add(label);

                var next = new List<string>(selected);
                if (on)
                    next.RemoveAll(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
                else
                    next.Add(tag);

                sub.Add(new MenuItem((on ? "✓ " : "") + label, ListUrl(host, sort, JoinTags(next), null, null, null)));
            }

            string cur = active.Count == 0 ? "tất cả" : string.Join(", ", active);
            menu.Add(new MenuItem()
            {
                title = $"{title}: {cur}",
                playlist_url = "submenu",
                submenu = sub
            });
        }

        AddTagGroup("Danh mục", Categories);
        AddGroup("Ngoại hình", Appearance);
        AddGroup("Quốc gia", Countries);
        AddGroup("Giá & Loại buổi diễn", Pricing);
        AddGroup("Hoạt động theo yêu cầu", AllActivities);
        menu.Add(new MenuItem()
        {
            title = $"Bảng xếp hạng: {topTitle}",
            playlist_url = "submenu",
            submenu = topmenu
        });
        menu.Add(new MenuItem()
        {
            title = $"Khu vực: {ctTitle}",
            playlist_url = "submenu",
            submenu = ctmenu
        });

        if (CoreInit.conf.lowMemoryMode == false)
            memoryCache.Set(menuKey, menu, TimeSpan.FromDays(1));

        return menu;
    }
    #endregion


    #region Room info (popup)
    // username -> (model id, broadcastGender) tu list JSON; popup chi co username
    public static Dictionary<string, (int id, string gender)> IdMap(string json)
    {
        var res = new Dictionary<string, (int, string)>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(json))
            return res;

        try
        {
            var root = JObject.Parse(json);
            if (root["models"] is not JArray arr)
                return res;

            foreach (var m in arr)
            {
                string username = m.Value<string>("username");
                if (string.IsNullOrWhiteSpace(username))
                    continue;

                int id = m.Value<int?>("id") ?? 0;
                string gender = m.Value<string>("broadcastGender") ?? "female";
                if (id > 0)
                    res[username] = (id, gender);
            }
        }
        catch { }

        return res;
    }

    // broadcastGender -> primaryTag cua API related/list
    public static string PrimaryTag(string gender) => gender switch
    {
        "male" => "men",
        "couple" => "couples",
        "trans" => "trans",
        _ => "girls"
    };

    static readonly Regex rxModelId = new("\"modelId\"\\s*:\\s*(\\d+)", RegexOptions.Compiled);
    static readonly Regex rxIdAny = new("\"id\"\\s*:\\s*(\\d{6,})", RegexOptions.Compiled);
    static readonly Regex rxGender = new("\"broadcastGender\"\\s*:\\s*\"([a-z]+)\"", RegexOptions.Compiled);

    // Trang room SSR co "modelId":<id> -> khong can cache tu list.
    public static (int id, string gender) ModelIdFromHtml(string html)
    {
        if (string.IsNullOrEmpty(html))
            return (0, "female");

        var m = rxModelId.Match(html);
        if (!m.Success)
            m = rxIdAny.Match(html);

        int id = m.Success && int.TryParse(m.Groups[1].Value, out int v) ? v : 0;

        var g = rxGender.Match(html);
        return (id, g.Success ? g.Groups[1].Value : "female");
    }

    // /api/front/models/<id>/tags -> nhom tag that cua phong (bo mixedTags = tag ghep)
    public static List<(string title, List<string> tags)> RoomTagGroups(string json)
    {
        var res = new List<(string, List<string>)>(4);
        if (string.IsNullOrEmpty(json))
            return res;

        try
        {
            int at = json.IndexOf('{');
            if (at > 0) json = json.Substring(at);

            var root = JObject.Parse(json);
            if (root["tagGroups"] is not JArray groups)
                return res;

            foreach (var g in groups)
            {
                string id = g.Value<string>("id") ?? "";
                string title = id switch
                {
                    "specifics" => "Đặc điểm",
                    "publicActivities" => "Hoạt động công khai",
                    "privateActivities" => "Hoạt động riêng tư",
                    "mixedTags" => "Danh mục hỗn hợp",
                    _ => null
                };

                if (title == null || g["tags"] is not JArray arr)
                    continue;

                var tags = new List<string>(arr.Count);
                foreach (var t in arr)
                {
                    string tag = t.Value<string>();
                    if (string.IsNullOrWhiteSpace(tag))
                        continue;
                    if (tag == "girls" || tag == "mobile" || tags.Contains(tag))
                        continue;
                    tags.Add(tag);
                }

                if (tags.Count > 0)
                    res.Add((title, tags));
            }
        }
        catch { }

        return res;
    }

    static readonly (string label, string tag)[][] LabelTables = new[]
    {
        Ages, Ethnicities, BodyTypes, HairColors, Specifics, Activities, Toys, Subcultures, ShowTypes, Pricing, Countries
    };

    public static string TagLabel(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return tag;

        foreach (var table in LabelTables)
            foreach (var (label, alias) in table)
                if (string.Equals(alias, tag, StringComparison.OrdinalIgnoreCase))
                    return label;

        return tag;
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
