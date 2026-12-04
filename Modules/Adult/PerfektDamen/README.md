# PerfektDamen (`/perfektdamen`)

Nguồn: `https://www.perfektdamen.co` — tube (EN), HTML server-side, card
`div.item.thumb-bl-video`. Module tự làm (nhóm A tĩnh), port từ
`Modules/NextHUB/sites/perfektdamen.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/perfektdamen` | Mới nhất, page N `/{N}/` |
| `/perfektdamen?sort=popular` | `Phổ biến` (`/popular/{N}/`) |
| `/perfektdamen?sort=trending` | `Thịnh hành` (`/trending/{N}/`) |
| `/perfektdamen?c=<slug>` | thể loại (`/tags/{slug}/`, page `/tags/{slug}/{N}/`) |
| `/perfektdamen?search=<q>` | tìm kiếm (`/search/{q}/{N}/`) |
| `/perfektdamen?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/perfektdamen/menu` | Tìm kiếm · Sắp xếp · Thể loại |
| `/perfektdamen/genres?uri=` | Diễn viên · Kênh · Thẻ · Liên quan (cache 360 s) |
| `/perfektdamen/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. Khi đang ở thể loại, site không hỗ trợ sort theo
tag → bỏ dòng "Sắp xếp". Khi đang tìm kiếm → menu chỉ còn "Tìm kiếm".

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/`, page N: `/{N}/` |
| sort | `/popular/{N}/`, `/trending/{N}/` |
| category | `/tags/{slug}/`, page N: `/tags/{slug}/{N}/` |
| search | `/search/{q}/{N}/` (q nối `+`) |
| detail | `/video/<id>/` |

- Phân trang: `<div class="pagination">` → `li.pagination-last > a[href=/.../{max}/]`.
  Trang chủ **không in** `pagination-last` (chỉ có `pagination-next`) → coi là vô hạn:
  `Pages()` trả `pg + 1` khi còn `pagination-next`; trang vượt cuối trả 404 → Controller
  trả **200 rỗng** (`count=0`) để client dừng, không 503.
- Đo: `/popular/1/` → `tp=172`, `/trending/1/` → `tp=60`, `/tags/brunette/` → `tp=3573`,
  `/search/milf/1/` → `tp=3096`. Trang chủ: `p=5000` còn, `p=20000` → 404.

## Parse

- Card: `<div class="  item thumb-bl thumb-bl-video video_N">`
  → `a[href=/video/<id>/]` (title = `a[title]`), `img[data-original]`,
  `a[data-preview-custom]` (preview mp4), thời lượng ở
  `li > i.fa-clock-o + span` (vd `15:21`).
- Site **không in** nhãn chất lượng dạng chữ trên card → `quality = null`.
- Detail: `var videoUrl = '.../<id>_720p.mp4/';` và các `<source ... title="360p|480p|720p">`.
- Detail info: `Channel:` (`/channels/<slug>/`), `Pornstars:` (`/pornstars/<slug>/`),
  `ul.video-tags` (`/tags/<slug>/`). Related sau marker `class="related_title"`.

## Stream (đo 2026-12-04)

- URL `get_file/.../<id>_720p.mp4/` **redirect** sang master HLS
  (`application/vnd.apple.mpegurl`) trên `nvms4.cdn.privatehost.com`.
- Vì vậy URL stream được nối thêm `#.m3u8` (fragment không gửi lên server, chỉ để
  Lampac nhận diện HLS) và đặt `streamproxy = true` để route kết thúc `.m3u8` —
  app chọn đúng HLS player.
- CDN không đòi Referer (đo cả có/không Referer đều 200).
- `play.sh` decode h264 640x360 OK (5 s đầu/cuối).

## Verify (2026-12-04)

home 59/`tp=2` · pg2 59/`tp=3` · popular 59/`tp=172` + pg2 · trending 59/`tp=60` ·
category brunette 59/`tp=3573` + pg2 · search milf 59/`tp=3096` + pg2 (0 trùng) ·
sort rác → home · trang vượt cuối `pg=99999` → 200 rỗng (không 500/503) ·
detail 1 video (time `15:21`, quality `null`) · vidosik `720p,auto` · genres
2 nhóm / 23 chip · rel 14/`tp=1`, pg2 rỗng · uri rác → 503 (không 500) ·
menu 0 CJK-Cyrillic · `popup.sh perfektdamen` **PASS** · `play.sh` **PHÁT ĐƯỢC**
(h264 640x360) · `check.sh` 0 error, đã deploy + `nrestart`. `perfektdamen.yaml`
→ `enable:false`.
