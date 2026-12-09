# Pornone — pornone.com

Module SISI cho tube PornOne (HTML SSR, không cần Chrome, không cần relay).

## Đo site (2026-12-09)

| mục | URL |
|---|---|
| home | `/` — trang N: `/{N}/` |
| thể loại | `/{slug}/` — trang N: `/{slug}/{N}/` |
| search | `/search?q=<q>&page=N` |
| detail | `/{cat}/{slug}/{id}/` |
| sort | **không có** (đo `/{sort}/week/` = 35/35 trùng thứ tự) → menu không có dòng 2 |

**Host:** chỉ `pornone.com`. `www.pornone.com` bị **ERR_CONNECTION_CLOSED / timeout**
(đo cả HTTP/1.1 và HTTP/2, cả curl_cffi impersonate) → `SiteHost` phải là host trần.

## Bẫy đã gặp (đừng làm lại)

1. **Body rỗng ~60–75% request.** `pornone.com` trả 200 nhưng length 0 rất thường
   (đo: 3–4 lần liên tiếp `len=0`, lần thứ 4 mới 222 KB). `FetchHtmlAsync` phải **retry 4 lần**
   và chỉ nhận khi `Length > 2000`. Không có retry thì list trả `playlists` (503) ngẫu nhiên.
2. **Search không có kết quả vẫn ra 35 card.** Site in `No results found for this criteria.`
   rồi chèn block **"Popular Videos"** bên dưới. Không chặn thì module trả nhầm video phổ biến
   cho từ khoá rác → `Playlist()` trả rỗng khi HTML chứa `No results found`.
3. **Duration nằm sau `<img>`.** `span.durlabel` chứa `<img hd.svg>` trước con số:
   `<span class="durlabel"><img ...>38:46`. Regex `>\s*([0-9]{1,2}:[0-9]{2}...)` **không** khớp →
   52/53 card mất thời lượng. Đúng: `>(?:\s*<img[^>]*>)?\s*(\d{1,2}:\d{2}...)`.
4. **UA mobile trả layout khác** (126 KB / 37 card) so với desktop (222 KB / 73 card) → dùng UA desktop.
5. **`/shorts/` không có card SSR** (41 KB, 0 `popbop vidLinkFX`) → đã bỏ mục "Shorts" khỏi menu.
6. **Cache theo key**: sau khi sửa parser phải tăng version key (`pornone:vN:...`), nếu không
   10 phút TTL vẫn trả list cũ và tưởng là chưa fix.

## Parse

- Card: `a.popbop.vidLinkFX` → `href` = detail; title `div.videotitle`; ảnh `img.thumbimg[src]`;
  thời lượng `span.durlabel`.
- Phân trang: trang 1 chỉ có `<link rel="next">`, không có dãy số → `Pages()` trả 2 khi thấy `rel="next"`.
- Thể loại: `/categories/` → `a.popbop[href=/{slug}/]` + `<p>` tên (512 mục, chia nhóm A–Z).
- Popup `/pornone/genres?uri=`:
  - `Thể loại` — `#pageinfo a[id^=cat]`
  - `Liên quan` — `?rel=<uri>` (plain, `tp=1`, trang 2 rỗng)
- Stream: detail có nhiều `<source src label res>` (mp4 riêng từng quality) → `streamproxy = true`,
  route `/pornone/video.mp4?uri=&q=` → 302 `/proxy/...mp4` → 206 `video/mp4`.

## Verify

```
check.sh                                  0 error
/pornone /pg=2                            53 / 35 item, tp=2
/pornone?search=lesbian                   35 item
/pornone?search=zzzzqqq                   FAIL playlists (đúng, site không có kết quả)
/pornone?c=anal /1080p /720p              35 item mỗi context
/pornone/vidosik?uri=<detail>             qualitys 480p → 206 video/mp4
popup.sh pornone                          PASS (2 nhóm/10 chip, rel 11/tp=1)
sisi-play.sh pornone                      PLAYER DECODE DUOC (rs=4, t=2.1, d=2586)
```
