using Microsoft.AspNetCore.Mvc;
using Microsoft.Playwright;
using Shared;
using Shared.Attributes;
using Shared.Models.Base;
using Shared.Models.SISI.Base;
using Shared.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace VNsexTop1;

public class VNsexTop1Controller : BaseSisiController
{
    static readonly HttpClient httpClient = FriendlyHttp.CreateHttpClient();

    public VNsexTop1Controller() : base(ModInit.conf) { }

    [HttpGet, Staticache(manually: true)]
    [Route("vnsextop1")]
    async public Task<ActionResult> Index(string search, string c, string sort, int pg = 1, string rel = null)
    {
        if (!string.IsNullOrWhiteSpace(rel))
            return await Related(rel, pg);

        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        if (pg < 1) pg = 1;

        // Site khong co sort -> ClampSort tra null, giu de nhan sort an toan
        sort = VNsexTop1To.ClampSort(sort, search, c);

        var menu = VNsexTop1To.MenuHead(host, search, sort, c);
        menu.AddRange(VNsexTop1To.MenuBase(host));

        var cache = await InvokeCacheResult(ipkey($"vnsextop1:v1:{search}:{c}:{sort}:{pg}"), 10, jsonContext.ListPlaylistItem, async e =>
        {
            List<PlaylistItem> playlists = null;

            await httpHydra.GetSpan(VNsexTop1To.Uri(init.host, search, c, pg), span =>
            {
                playlists = VNsexTop1To.Playlist("vnsextop1/vidosik", span.ToString());
            }, addheaders: HeadersModel.Init(
                ("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36"),
                ("Referer", "https://vnsextop1.com/")
            ));

            if (playlists == null || playlists.Count == 0)
                return e.Fail("playlists", refresh_proxy: string.IsNullOrEmpty(search));

            return e.Success(playlists);
        });

        if (rch?.enable == true)
            StatiCacheDisabled = true;

        return PlaylistResult(cache, menu);
    }

    static object EmptyPopup() => new { items = new object[0], groups = new object[0] };

    async Task<string> FetchHtmlAsync(string url, string accept = null)
    {
        string body = null;
        var headers = new List<(string, string)>
        {
            ("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36"),
            ("Referer", VNsexTop1To.SiteHost + "/")
        };
        if (!string.IsNullOrEmpty(accept))
            headers.Add(("Accept", accept));

        try
        {
            await httpHydra.GetSpan(url, span => { body = span.ToString(); },
                addheaders: HeadersModel.Init(headers.ToArray()));
        }
        catch { }
        if (!string.IsNullOrEmpty(body) && body.Length > 200)
            return body;
        try
        {
            body = await Http.Get(url, timeoutSeconds: 20, httpversion: init.httpversion, proxy: proxy,
                headers: HeadersModel.Init(headers.ToArray()));
        }
        catch { }
        return body;
    }

    static string SlugFromPage(string pageUrl)
    {
        var m = Regex.Match(pageUrl ?? "", @"/phim-sex/([a-z0-9\-]+)");
        return m.Success ? m.Groups[1].Value : null;
    }

    [HttpGet]
    [Route("vnsextop1/genres")]
    async public Task<ActionResult> Genres(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return Json(EmptyPopup());

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string pageUrl = VNsexTop1To.NormalizePageUrl(uri);
        if (string.IsNullOrEmpty(pageUrl))
            return Json(EmptyPopup());

        string memKey = ipkey($"vnsextop1:info:{pageUrl}");
        if (!hybridCache.TryGetValue(memKey, out List<(string name, string path)> chips))
        {
            string page = await FetchHtmlAsync(pageUrl);
            chips = VNsexTop1To.Chips(page);
            if (chips != null && chips.Count > 0)
                hybridCache.Set(memKey, chips, cacheTime(360));
        }

        var groups = new List<object>();

        if (chips != null && chips.Count > 0)
            groups.Add(new
            {
                title = "Thể loại",
                items = chips.Select(x => new
                {
                    title = x.name,
                    url = $"{host}/vnsextop1?c={HttpUtility.UrlEncode(x.path)}"
                }).ToList()
            });

        groups.Add(new
        {
            title = "Liên quan",
            items = new[]
            {
                new
                {
                    title = "Phim liên quan",
                    url = $"{host}/vnsextop1?rel={HttpUtility.UrlEncode(pageUrl)}",
                    plain = true
                }
            }
        });

        return Json(new { items = new object[0], groups });
    }

    async Task<ActionResult> Related(string uri, int pg)
    {
        if (pg > 1)
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        string pageUrl = VNsexTop1To.NormalizePageUrl(uri);
        string slug = SlugFromPage(pageUrl);
        if (string.IsNullOrEmpty(pageUrl) || string.IsNullOrEmpty(slug))
            return Json(new { total_pages = 1, list = new List<PlaylistItem>() });

        var cache = await InvokeCacheResult<List<PlaylistItem>>(
            ipkey($"vnsextop1:rel:{slug}"), 20, async e =>
        {
            string json = await FetchHtmlAsync(
                $"{VNsexTop1To.SiteHost}/ajax/suggestions/{slug}",
                "application/json, text/plain, */*");

            var playlists = VNsexTop1To.Suggestions("vnsextop1/vidosik", json);
            if (playlists == null || playlists.Count == 0)
                return e.Success(new List<PlaylistItem>());

            return e.Success(playlists);
        });

        if (!cache.IsSuccess)
            return OnError(cache.ErrorMsg);

        return PlaylistResult(cache.Value, cache.ISingleCache, null, total_pages: 1);
    }

    async Task<(Dictionary<string, string> links, bool userch)> ResolveLinksAsync(string uri)
    {
        SemaphorManager semaphore = null;
        string semaphoreKey = $"vnsextop1:view:{uri}";

        if (rch?.enable != true)
        {
            semaphore ??= new SemaphorManager(semaphoreKey, System.TimeSpan.FromSeconds(30));
            bool _acquired = await semaphore.WaitAsync();
            if (!_acquired)
                return (null, false);
        }

        try
        {
            string memKey = ipkey(semaphoreKey);
            if (!hybridCache.TryGetValue(memKey, out (Dictionary<string, string> links, bool userch) cache))
            {
                var links = new Dictionary<string, string>();

                // Get embed URL from vnsextop1 page
                string pageUrl = uri;
                if (uri.StartsWith("/"))
                    pageUrl = "https://vnsextop1.com" + uri;
                else if (!uri.StartsWith("http"))
                    pageUrl = "https://vnsextop1.com/phim-sex/" + uri.Trim('/');

                // Bookmark dang day du ?uri=... -> cat lay URL goc
                if (pageUrl.Contains("?uri="))
                    pageUrl = pageUrl.Split("?uri=")[0].TrimEnd('/');

                string pageHtml = null;
                await httpHydra.GetSpan(pageUrl, span =>
                {
                    pageHtml = span.ToString();
                }, addheaders: HeadersModel.Init(
                    ("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36"),
                    ("Referer", "https://vnsextop1.com/")
                ));

                if (string.IsNullOrEmpty(pageHtml))
                    return (null, false);

                var embeds = VNsexTop1To.GetEmbeds(pageHtml);
                if (embeds.Count == 0)
                    return (null, false);

                foreach (var (label, embed) in embeds)
                {
                    // Lay het cac server (khong break): moi embed
                    // co the hong rieng, hong thi bo qua sang cai sau
                    Dictionary<string, string> streamLinks = null;
                    try
                    {
                        streamLinks = await GetStreamFromPlaywrightAsync(embed, pageUrl);
                    }
                    catch { }
                    if (streamLinks == null)
                        continue;
                    foreach (var kv in streamLinks)
                    {
                        string key = label;
                        if (streamLinks.Count > 1 || links.ContainsKey(key))
                            key = label + " " + kv.Key;
                        if (!links.ContainsValue(kv.Value))
                            links.TryAdd(key, kv.Value);
                    }
                }

                if (links.Count == 0)
                    return (null, false);

                cache.links = links;
                proxyManager?.Success();
                cache.userch = rch?.enable == true;
                hybridCache.Set(memKey, cache, cacheTime(20));
            }

            return (cache.links, cache.userch);
        }
        finally
        {
            semaphore?.Release();
        }
    }

    async Task<Dictionary<string, string>> GetStreamFromPlaywrightAsync(string embedUrl, string referer)
    {
        try
        {
            using (var browser = new Shared.PlaywrightCore.PlaywrightBrowser())
            {
                var page = await browser.NewPageAsync(init.plugin, new Dictionary<string, string>
                {
                    ["User-Agent"] = "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36",
                    ["Referer"] = referer
                }, keepopen: false);

                if (page == null)
                    return null;

                var links = new Dictionary<string, string>();
                var probe = new Dictionary<string, string>();

                // Intercept network requests to find m3u8/mp4
                // (chi de fallback: hay dinh link quang cao VAST)
                page.Request += (_, request) =>
                {
                    var url = request.Url;
                    if ((url.Contains(".m3u8") || url.Contains(".mp4"))
                        && !VNsexTop1To.IsAdUrl(url))
                    {
                        if (!probe.ContainsValue(url))
                            probe.TryAdd("P" + probe.Count, url);
                    }
                };

                // Also intercept API config response
                string configJson = null;
                page.Response += (_, response) =>
                {
                    var url = response.Url;
                    if (url.Contains("/config"))
                    {
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                configJson = await response.TextAsync();
                            }
                            catch { }
                        });
                    }
                };

                await page.GotoAsync(embedUrl, new PageGotoOptions
                {
                    Timeout = 15000,
                    WaitUntil = WaitUntilState.DOMContentLoaded
                });

                // Wait for JW Player to load
                await Task.Delay(3000);

                // Try to click play button
                try
                {
                    var playButton = await page.QuerySelectorAsync("#play-btn");
                    if (playButton != null)
                    {
                        await playButton.ClickAsync();
                        await Task.Delay(5000);
                    }
                }
                catch { }

                // Try to get sources from JW Player API
                try
                {
                    var sources = await page.EvaluateAsync<object>(@"() => {
                        try {
                            var p = jwplayer('player');
                            if (p && p.getPlaylist) {
                                var pl = p.getPlaylist();
                                if (pl && pl[0] && pl[0].sources) {
                                    return pl[0].sources;
                                }
                            }
                        } catch(e) {}
                        return null;
                    }");

                    if (sources != null)
                    {
                        var json = System.Text.Json.JsonSerializer.Serialize(sources);
                        var matches = Regex.Matches(json, @"""file""\s*:\s*""(https?[^""]+)""");
                        foreach (Match m in matches)
                        {
                            string file = VNsexTop1To.UnescapeUrl(m.Groups[1].Value);
                            if (VNsexTop1To.IsAdUrl(file))
                                continue;
                            if (file.Contains(".m3u8") || file.Contains(".mp4"))
                            {
                                string label = file.Contains(".m3u8") ? "HLS" : "MP4";
                                string key = label + (links.Count == 0 ? "" : " " + (links.Count + 1));
                                if (!links.ContainsValue(file))
                                    links.TryAdd(key, file);
                            }
                        }
                    }
                }
                catch { }

                // Also check config JSON
                if (links.Count == 0 && !string.IsNullOrEmpty(configJson))
                {
                    var parsed = VNsexTop1To.StreamLinksFromConfig(configJson);
                    foreach (var kv in parsed)
                    {
                        if (!links.ContainsValue(kv.Value))
                            links.TryAdd(kv.Key, kv.Value);
                    }
                }

                // Fallback: chi dung khi jwplayer/config khong ra
                // (network hay dinh rendition le + quang cao)
                if (links.Count == 0)
                {
                    foreach (var url in probe.Values)
                    {
                        if (links.ContainsValue(url))
                            continue;
                        string label = url.Contains(".m3u8") ? "HLS" : "MP4";
                        string key = label + (links.Count == 0 ? "" : " " + (links.Count + 1));
                        links.TryAdd(key, url);
                    }
                }

                return links.Count > 0 ? links : null;
            }
        }
        catch (Exception ex)
        {
            System.Console.WriteLine($"VNsexTop1: playwright error {ex.Message}");
            return null;
        }
    }

    // "Tiep theo" trong player: cung ajax suggestions cua popup.
    async Task<List<PlaylistItem>> RecomendsAsync(string uri)
    {
        string pageUrl = VNsexTop1To.NormalizePageUrl(uri);
        string slug = SlugFromPage(pageUrl);
        if (string.IsNullOrEmpty(pageUrl) || string.IsNullOrEmpty(slug))
            return new List<PlaylistItem>();

        string key = ipkey($"vnsextop1:rec:{slug}");
        if (hybridCache.TryGetValue(key, out List<PlaylistItem> hit) && hit != null)
            return hit;

        string json = await FetchHtmlAsync(
            $"{VNsexTop1To.SiteHost}/ajax/suggestions/{slug}",
            "application/json, text/plain, */*");

        var playlists = VNsexTop1To.Suggestions("vnsextop1/vidosik", json)
            ?? new List<PlaylistItem>();

        if (playlists.Count > 0)
            hybridCache.Set(key, playlists, cacheTime(60));

        return playlists;
    }

    [HttpGet, Staticache(manually: true)]
    [Route("vnsextop1/vidosik")]
    async public Task<ActionResult> Vidosik(string uri)
    {
        if (await IsRequestBlocked(rch: true, rch_keepalive: -1))
            return badInitMsg;

        var (links, userch) = await ResolveLinksAsync(uri);

        if (links == null || links.Count == 0)
            return OnError("stream_links", refresh_proxy: true);

        if (userch)
            return OnResult(links);

        var qualitys = links.ToDictionary(k => k.Key, v =>
            $"{host}/vnsextop1/video.m3u8?uri={HttpUtility.UrlEncode(uri)}&q={HttpUtility.UrlEncode(v.Key)}");

        return Json(new { qualitys, recomends = await RecomendsAsync(uri) });
    }

    [HttpGet]
    [Route("vnsextop1/video")]
    [Route("vnsextop1/video.m3u8")]
    async public Task<ActionResult> Video(string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var (links, _) = await ResolveLinksAsync(uri);
        if (links == null || !links.TryGetValue(q, out string link) || string.IsNullOrEmpty(link))
            return OnError("stream_links", refresh_proxy: true);

        // Master phai qua /proxy/ (cung origin, khong bi Origin 401):
        // wogplayer duoc ProxyApiOverride tai bang curl + rewrite,
        // segment f-seg-1 di proxy thuong (.NET tai duoc)
        var direct = httpHeaders(init, HeadersModel.Init(
            ("referer", "https://vnsextop1.com/")
        ));
        return Redirect(HostStreamProxy(link, direct));
    }

    [HttpGet]
    [Route("vnsextop1/strem")]
    async public Task<ActionResult> Strem(string link, string uri, string q)
    {
        if (await IsRequestBlocked(rch: true))
            return badInitMsg;

        var stremHeaders = HeadersModel.Init(
            ("referer", "https://vnsextop1.com/"),
            ("origin", "https://vnsextop1.com")
        );

        if (!string.IsNullOrEmpty(uri) && !string.IsNullOrEmpty(q))
        {
            var (links, _) = await ResolveLinksAsync(uri);
            if (links == null || !links.TryGetValue(q, out link) || string.IsNullOrEmpty(link))
                return OnError("stream_links", refresh_proxy: true);
        }

        if (string.IsNullOrEmpty(link))
            return OnError("link");

        var headers = httpHeaders(init, stremHeaders);

        // Giu buoc redirect cu (GetLocation + RCH) nhu Po85:
        // proxy thang route la app gay
        if (rch?.enable == true)
        {
            var res = await rch.Headers(
                init.cors(link, headers, requestInfo),
                null, headers);
            if (!string.IsNullOrEmpty(res.currentUrl))
                link = res.currentUrl;
        }
        else
        {
            string loc = await Http.GetLocation(
                init.cors(link, headers, requestInfo),
                timeoutSeconds: init.httptimeout,
                httpversion: init.httpversion,
                proxy: proxy, headers: headers);
            if (!string.IsNullOrEmpty(loc))
                link = loc;
        }

        return Redirect(HostStreamProxy(link, headers));
    }
}
