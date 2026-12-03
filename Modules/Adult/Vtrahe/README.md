# Vtrahe — x.vtrahe.io

Site Nga (DLE, HTML **cp1251**), CDN `vstor.top`, player jwplayers.js.

- Route: `/vtrahe` · chi tiết: `/vtrahe/vidosik?uri=` · popup: `/vtrahe/genres?uri=` · menu: `/vtrahe/menu`
- Trang: home `/` · `latest-updates/page/N/` · category `/{slug}/page/N/` · list `/top/`, `/most-popular/`
- Search: `index.php?do=search&subaction=search&story={q}[&search_start=N&result_from=(N-1)*12+1]` — **12 item/trang**
- Detail: `/YYYY/MM/DD/slug.html` (chỉ nhận path này, chặn SSRF)
- **Site không có sort** → không có dòng 2 trong menu.

## Stream (đo 2026-12-03)

`data-q` trên `#player` = `quality;md5;label;size;ts;token,...`, `data-n` = node CDN (`d3`), `data-id` = id.

```
https://{data-n}.vstor.top/whlvid/{ts}/{token}/{floor(id/1000)*1000}/{id}/{id}{_q}.mp4/{id}{_q}.mp4
_q = "" khi 720p, "_quality" cho 1080p/480p/240p
```

Khác FapClub: `whlvid` (không phải `whpvid`) và path `.mp4` lặp 2 lần — công thức lấy từ `js/jqry.js` (đã giải obfuscate).

Verify: cả 4 quality trả `206 video/mp4` + box `ftyp`; auto = 1080p → 480p → 240p → 720p.

## Ghi chú

- `Http.GetSpan(..., Encoding.GetEncoding(1251))` bắt buộc, UTF8 sẽ vỡ tiếng Nga.
- `d3.vstor.top` có IPv6 không route trên mạng nhà — script test phải ép IPv4, còn app player tự xử.
- Menu thể loại: 26 slug từ `#leftcat`, nhãn tiếng Việt tĩnh trong `VtraheTo.CatLabel`.
