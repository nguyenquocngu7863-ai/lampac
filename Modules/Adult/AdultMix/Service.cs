using Newtonsoft.Json.Linq;
using Shared.Models.SISI.Base;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdultMix;

public static class AdultMixTo
{
    // Nhóm nguồn tiêu biểu. Alias = route của module tương ứng (/<alias>).
    public static readonly Dictionary<string, string[]> Sources = new()
    {
        ["tay"] = new[]
        {
            "xds", "xmr", "epr", "hqr", "pornhat", "txxx", "hclips",
            "upornia", "vjav", "anysex", "fpv", "ptx", "sxyprn"
        },
        ["viet"] = new[]
        {
            "xnhau", "vlxx", "mbbg", "qmhsex", "sexvietdam", "sexviettuyenchon",
            "viet69z", "viet69av", "vnchich", "heovl", "xviet", "topgai",
            "thichsex", "tangthon", "suong3x"
        },
        ["jav"] = new[]
        {
            "javhdtoday", "javguru", "javmoi", "javquick", "javsub",
            "av01", "javbangers", "javtiful", "kawaijav", "missav"
        },
        ["cam"] = new[]
        {
            "bgs", "runetki"
        }
    };

    public static readonly (string key, string label)[] Groups = new[]
    {
        ("all", "Tất cả"),
        ("tay", "Tây"),
        ("viet", "Việt"),
        ("jav", "JAV"),
        ("cam", "Cam")
    };

    public static string GroupLabel(string c)
        => Groups.FirstOrDefault(x => x.key == c).label ?? Groups[0].label;

    /// <summary>Chọn ngẫu nhiên nguồn cho 1 trang feed.</summary>
    public static string[] PickSources(string c, int pg)
    {
        var rnd = new Random(c.GetHashCode() * 397 ^ pg * 7919 ^ Random.Shared.Next());

        if (c != null && c != "all" && Sources.TryGetValue(c, out var only))
            return only.OrderBy(_ => rnd.Next()).Take(10).ToArray();

        // all: 2 nguồn mỗi nhóm -> 8 nguồn, giữ thời gian trả ~4s
        var picked = new List<string>();
        foreach (string g in new[] { "jav", "tay", "viet", "cam" })
            picked.AddRange(Sources[g].OrderBy(_ => rnd.Next()).Take(2));
        return picked.ToArray();
    }

    /// <summary>Parse JSON list của module nguồn, lấy ngẫu nhiên tối đa take item.</summary>
    public static void Collect(ReadOnlySpan<char> json, string host, int take, List<PlaylistItem> into)
    {
        if (json.IsEmpty)
            return;

        JObject root;
        try { root = JObject.Parse(json.ToString()); }
        catch { return; }

        if (root["list"] is not JArray arr || arr.Count == 0)
            return;

        int n = Math.Min(take, arr.Count);
        foreach (int i in Enumerable.Range(0, arr.Count).OrderBy(_ => Random.Shared.Next()).Take(n))
        {
            var t = arr[i];
            string video = t.Value<string>("video");
            if (string.IsNullOrWhiteSpace(video))
                continue;

            if (!video.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                video = host + "/" + video.TrimStart('/');

            string picture = t.Value<string>("picture") ?? "";
            if (!string.IsNullOrEmpty(picture) && !picture.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                picture = host + "/" + picture.TrimStart('/');

            into.Add(new PlaylistItem()
            {
                name = t.Value<string>("name") ?? "",
                video = video,
                picture = picture,
                quality = t.Value<string>("quality") ?? "",
                time = t.Value<string>("time") ?? "",
                json = t.Value<bool?>("json") ?? true,
                preview = t.Value<string>("preview") ?? ""
            });
        }
    }
}
