using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web;

namespace JavhdVn;

public class JavhdVnController : BaseSisiController
{
    public JavhdVnController() : base(ModInit.conf) { }

    static List<HeadersModel> SiteHeaders(string referer = null) =>
        HeadersModel.Init(
            ("User-Agent", JavhdVnTo.ChromeUA),
            ("Referer", referer ?? JavhdVnTo.SiteHost + "/")
        );

    [HttpGet, Staticache(manually: true)]
    [Route("javhdvn")]
    async public Task<ActionResult> Index(string search, string c, int pg = 1, string rel = null)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (!string.IsNullOrWhiteSpace(rel))
            return await RelatedList(rel, pg);

        if (pg < 1) pg = 1;

        var cache = await InvokeCacheResult(
            ipkey($"javhdvn:{search}:{c}:{pg}"), 10,
            jsonContext.ListPlaylistItem, async e =>
            {
                string html = null;
                await httpHydra.GetSpan(JavhdVnTo.Uri(init.host, search, c, pg), span =>
                {
                    html = span.ToString();
                }, addheaders: SiteHeaders());

                var playlists = JavhdVnTo.Playlist("javhdvn/vidosik", html);

                if (playlists == null || playlists.Count == 0)
                    return e.Fail("playlists", refresh_proxy: string.IsNullOrEmpty(search));

                return e.Success(playlists);
            });

        return PlaylistResult(cache, await MenuAsync(c));
    }

    async Task<List<MenuItem>> MenuAsync(string c)
    {
        string key = ipkey("javhdvn:tags");
        if (!hybridCache.TryGetValue(key, out List<(string name, string slug)> tags)
            || tags == null || tags.Count == 0)
        {
            string html = null;
            await httpHydra.GetSpan(JavhdVnTo.SiteHost + "/", span =>
            {
                html = span.ToString();
            }, addheaders: SiteHeaders());

            tags = JavhdVnTo.Tags(html);
            if (tags.Count > 0)
                hybridCache.Set(key, tags, cacheTime(360));
        }

        var res = new List<MenuItem>()
        {
            new MenuItem()
            {
                title = "Tìm kiếm", search_on = "search_on", playlist_url = host + "/javhdvn"
            }
        };

        res.AddRange(JavhdVnTo.Menu(host, tags, c));
        return res;
    }

    async Task<string> DetailHtmlAsync(string uri)
    {
        string memKey = ipkey($"javhdvn:detail:{uri}");
        if (hybridCache.TryGetValue(memKey, out string cached) && !string.IsNullOrEmpty(cached))
            return cached;

        string pageUrl = uri;
        if (pageUrl.StartsWith("/"))
            pageUrl = JavhdVnTo.SiteHost + pageUrl;

        string html = null;
        await httpHydra.GetSpan(pageUrl, span =>
        {
            html = span.ToString();
        }, addheaders: SiteHeaders());

        if (!string.IsNullOrEmpty(html))
            hybridCache.Set(memKey, html, cacheTime(360));

        return html;
    }

    async Task<ActionResult> RelatedList(string rel, int pg)
    {
        if (pg > 1)
            return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
                "application/json; charset=utf-8");

        if (!Uri.TryCreate(rel.StartsWith("/") ? JavhdVnTo.SiteHost + rel : rel,
            UriKind.Absolute, out var u)
            || !u.Host.Equals(JavhdVnTo.SiteDomain, StringComparison.OrdinalIgnoreCase))
            return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
                "application/json; charset=utf-8");

        string html = await DetailHtmlAsync(u.ToString());
        var playlists = JavhdVnTo.Related("javhdvn/vidosik", html);

        if (playlists == null || playlists.Count == 0)
            return Content("{\"count\":0,\"total_pages\":1,\"menu\":[],\"list\":[]}",
                "application/json; charset=utf-8");

        return PlaylistResult(playlists, false, null, total_pages: 1);
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javhdvn/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        if (string.IsNullOrWhiteSpace(uri)
            || !Uri.TryCreate(uri.StartsWith("/") ? JavhdVnTo.SiteHost + uri : uri, UriKind.Absolute, out var u)
            || !u.Host.Equals(JavhdVnTo.SiteDomain, StringComparison.OrdinalIgnoreCase))
            return Json(new { items = new object[0], groups = new object[0] });

        string html = await DetailHtmlAsync(u.ToString());
        if (string.IsNullOrEmpty(html))
            return Json(new { items = new object[0], groups = new object[0] });

        var chips = JavhdVnTo.Chips(html);
        var groups = new List<object>();

        var cats = chips.Where(x => x.kind == "cat")
            .Select(x => new { title = x.name, url = host + "/javhdvn?c=" + HttpUtility.UrlEncode(x.slug.Trim('/')) })
            .ToList();
        if (cats.Count > 0)
            groups.Add(new { title = "Thể loại", items = cats });

        var tags = chips.Where(x => x.kind == "tag")
            .Select(x => new { title = x.name, url = host + "/javhdvn?c=search/" + HttpUtility.UrlEncode(x.slug) })
            .ToList();
        if (tags.Count > 0)
            groups.Add(new { title = "Thẻ", items = tags });

        groups.Add(new
        {
            title = "Liên quan",
            items = new[] { new { title = "Video liên quan", plain = true, url = host + "/javhdvn?rel=" + HttpUtility.UrlEncode(u.ToString()) } }
        });

        return Json(new { items = new object[0], groups });
    }

    static readonly System.Net.Http.HttpClient ajaxClient =
        new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All
        });

    static async Task<string> PostFormAsync(string url, string form, string referer, int timeoutSeconds)
    {
        try
        {
            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, url)
            {
                Content = new System.Net.Http.StringContent(form, System.Text.Encoding.UTF8,
                    "application/x-www-form-urlencoded")
            };
            req.Headers.TryAddWithoutValidation("User-Agent", JavhdVnTo.ChromeUA);
            req.Headers.TryAddWithoutValidation("Referer", referer);
            req.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
            req.Headers.TryAddWithoutValidation("Accept", "*/*");

            using var res = await ajaxClient.SendAsync(req,
                System.Net.Http.HttpCompletionOption.ResponseContentRead)
                .WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
            if (!res.IsSuccessStatusCode)
                return null;
            return await res.Content.ReadAsStringAsync();
        }
        catch { return null; }
    }

    static async Task<string> PostJsonAsync(string url, string json, string referer, int timeoutSeconds)
    {
        try
        {
            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, url)
            {
                Content = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8,
                    "application/json")
            };
            req.Headers.TryAddWithoutValidation("User-Agent", JavhdVnTo.ChromeUA);
            req.Headers.TryAddWithoutValidation("Referer", referer);
            req.Headers.TryAddWithoutValidation("Accept", "*/*");

            using var res = await ajaxClient.SendAsync(req,
                System.Net.Http.HttpCompletionOption.ResponseContentRead)
                .WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
            if (!res.IsSuccessStatusCode)
                return null;
            return await res.Content.ReadAsStringAsync();
        }
        catch { return null; }
    }

    static async Task<string> GetTextAsync(string url, string referer, int timeoutSeconds)
    {
        try
        {
            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", JavhdVnTo.ChromeUA);
            req.Headers.TryAddWithoutValidation("Referer", referer);
            req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,*/*;q=0.8");

            using var res = await ajaxClient.SendAsync(req,
                System.Net.Http.HttpCompletionOption.ResponseContentRead)
                .WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
            if (!res.IsSuccessStatusCode)
                return null;
            return await res.Content.ReadAsStringAsync();
        }
        catch { return null; }
    }

    async Task<bool> AliveAsync(string url, string referer)
    {
        string body = await GetTextAsync(url, referer, 3);
        return body != null && body.TrimStart().StartsWith("#EXTM3U");
    }

    // 1 = HLS TikTok CDN (base64 trong trang detail)
    // 2..N = iframe embed (POST /ajax -> hot embed) -> packer -> links.hls4/hls3/hls2
    async Task<(string master, string referer)> ResolveServerAsync(string uri, string detailHtml, int srv)
    {
        string key = ipkey($"javhdvn:srv:{srv}:{uri}");
        if (hybridCache.TryGetValue(key, out (string master, string referer) hit))
            return hit;

        string master = null, referer = JavhdVnTo.SiteHost + "/";

        if (srv == 1)
        {
            master = JavhdVnTo.MasterUrl(detailHtml);
            if (!string.IsNullOrEmpty(master) && !await AliveAsync(master, referer))
                master = null;
        }
        else
        {
            string id = JavhdVnTo.VideoId(detailHtml);
            if (!string.IsNullOrEmpty(id))
            {
                string body = await PostFormAsync(JavhdVnTo.SiteHost + "/ajax",
                    "id=" + id + "&server=" + srv, uri, 4);

                string embedUrl = JavhdVnTo.IframeUrl(body);
                if (!string.IsNullOrEmpty(embedUrl))
                {
                    var u = new Uri(embedUrl);
                    referer = u.Scheme + "://" + u.Host + "/";

                    // VidHide-family: API lay streaming_url truc tiep (nhanh, khong can packer).
                    string code = JavhdVnTo.FileCode(embedUrl);
                    if (!string.IsNullOrEmpty(code))
                    {
                        string api = await PostJsonAsync(referer + "api/stream",
                            "{\"filecode\":\"" + code + "\",\"device\":\"web\",\"codecs\":\"\"}", embedUrl, 4);

                        string apiMaster = JavhdVnTo.StreamingUrl(api);
                        if (!string.IsNullOrEmpty(apiMaster) && await AliveAsync(apiMaster, referer))
                            master = apiMaster;
                    }

                    if (string.IsNullOrEmpty(master))
                    {
                        string embed = await GetTextAsync(embedUrl, uri, 4);
                        string unpacked = JavhdVnTo.Unpack(embed);

                        var cands = JavhdVnTo.Candidates(unpacked, embedUrl);
                        if (cands.Count == 0)
                        {
                            string direct = JavhdVnTo.DirectMaster(unpacked ?? embed);
                            if (!string.IsNullOrEmpty(direct))
                                cands.Add(direct);
                        }

                        foreach (string cand in cands)
                        {
                            if (await AliveAsync(cand, referer))
                            {
                                master = cand;
                                break;
                            }
                        }
                    }
                }
            }
        }

        var res = (master, referer);
        hybridCache.Set(key, res, cacheTime(string.IsNullOrEmpty(master) ? 60 : 600));
        return res;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("javhdvn/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        string detailHtml = await DetailHtmlAsync(uri);
        if (string.IsNullOrEmpty(detailHtml))
            return OnError("stream_links", refresh_proxy: true);

        var servers = JavhdVnTo.Servers(detailHtml);
        if (servers.Count == 0)
            servers.Add(1);

        var probes = await Task.WhenAll(servers.Select(s => ResolveServerAsync(uri, detailHtml, s)));

        var qualitys = new Dictionary<string, string>();
        for (int i = 0; i < servers.Count; i++)
        {
            if (!string.IsNullOrEmpty(probes[i].master))
                qualitys[$"Server {servers[i]}"] = $"{host}/javhdvn/video.m3u8?uri={HttpUtility.UrlEncode(uri)}&q={servers[i]}";
        }

        if (qualitys.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        return Json(new
        {
            qualitys,
            recomends = new List<PlaylistItem>()
        });
    }

    [HttpGet]
    [Route("javhdvn/video")]
    [Route("javhdvn/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        int srv = int.TryParse(q, out int n) ? n : 1;
        string detailHtml = await DetailHtmlAsync(uri);
        var (master, referer) = await ResolveServerAsync(uri, detailHtml, srv);

        if (string.IsNullOrEmpty(master) && srv != 1)
        {
            // q khong hop le -> thu server 1
            (master, referer) = await ResolveServerAsync(uri, detailHtml, 1);
        }

        if (string.IsNullOrEmpty(master))
            return OnError("stream_links", refresh_proxy: true);

        return Redirect(HostStreamProxy(master, httpHeaders(init, HeadersModel.Init(
            ("User-Agent", JavhdVnTo.ChromeUA),
            ("Referer", referer)
        ))));
    }
}
