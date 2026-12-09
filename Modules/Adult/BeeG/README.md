# BeeG (beeg.com)

Module standalone port từ `Modules/NextHUB/sites/beeg.yaml`. Khác NextHUB: **không cần
Playwright/Chrome** — beeg.com là SPA shell, toàn bộ dữ liệu đi qua API JSON riêng của
externulls (đã đo bằng Chrome thật qua `x.sh`, 2026-12-07).

## Endpoint API (Referer = `https://beeg.com/`)

| host | vai trò |
|---|---|
| `store.externulls.com` | list `/tag/videos/<slug>`, detail `/facts/file/<id>`, stream `/video/play_url/<id>` |
| `video.beeg.com` | master/variant m3u8 signed (path = kết quả `play_url`) |
| `thumbs.externulls.com` | poster `videos/<id>/<offset>.webp?size=320x180` |
| `vp.externulls.com` | preview loop mp4 `/<id>/0-0.mp4` |

## SORT / FILTER / PAGINATION (đo 2026-12-07)

- **Filter cộng dồn (kiểu Cam4)**: `?c=slug1|slug2|...` → API `/tag/videos/<a>,<b>` = **AND**
  (đo: 3 tag `japanese,school,bigtits` = 2 item; OR thì trang 1 sẽ trùng tag đơn — thực tế
  0 overlap). Web beeg ghép bằng `+` (`/Japanese+JapaneseSchoolgirl`) — cùng ngữ nghĩa.
  Menu: bật/tắt `✓` từng slug trong nhóm **Thể loại** / **Hãng phim** (mỗi nhóm 100 mục từ
  `/tag/recommends?type=other|brand&slug=index`), "Tất cả" chỉ bỏ nhóm đó, "Bỏ lọc (N)" xoá hết.
  Search context ẩn 2 nhóm filter (search là 1 slug riêng, không trộn).

- **Sort**: query `order=` — API trả whitelist **chính thức** `["created","views"]`
  (giá trị khác → 400 `error.bad_request`).
  - `created` = mới nhất (mặc định, trùng hash list không-param)
  - `views` = xem nhiều nhất (pool khác: overlap 0/48 với created, nhưng offset
    phân trang lien mạch → sort thật của cùng collection)
  - Áp dụng ở **mọi context** (home, tag, search — cùng 1 endpoint).
- **Filter**: site không có filter panel; chỉ có tag (xem Popup). Menu không hứa gì thêm.
- **Phân trang**: `offset=(pg-1)*48`, `limit=48` (API đòi `limit >= 10`; nhỏ hơn → 400).
  Không có field total (response là mảng trần) → dựa vào độ dài trang (48 = còn trang sau).
- **Search**: slug 1 từ — xoá mọi ký tự không `[a-z0-9]`, lowercase
  (`"step sister"` → `stepsister`). Nhiều tag AND bằng dấu phẩy
  (`anal,creampie`). Tag không tồn tại → mảng rỗng (không phải lỗi).
- **Category/tag**: `/tag/videos/<slug-lowercase>` (đo: `?f=VixenCom` trên web
  → `tag/videos/vixencom`).

## Stream (đã verify ffprobe/segment)

1. `GET store.externulls.com/video/play_url/<id>` → path signed `key=...,end=.../...m3u8`
2. Master = `https://video.beeg.com/<path>` — 5 variant (240p…1080p, avc1 + mp4a), hls.js tự ABR
3. Variant/segment là path tương đối `/key=...` trên cùng host; segment = MPEG-TS thật (0x47)

Chú ý: **detail id = `file.id`** (15 chữ số). `fc_facts[0].id` là id khác, `facts/file` +
`play_url` đều không nhận. Detail URL chuẩn web: `https://beeg.com/-0<fileid>`
(`video_route_symbol: "-0"` trong bundle).

## Thumbnail

Poster = `thumbs.externulls.com/videos/<id>/<fc_thumbs[cuối]>.webp?size=320x180`
(bundle truyền `offset = fc_thumbs[fc_thumbs.length-1]`; thiếu mảng → dùng `0`).
`quality` derive từ `fl_height` (1080→"1080p"…), `time` từ `fl_duration` (giây → mm:ss).

## Menu

- Dòng 1: Tìm kiếm · Dòng 2: Sắp xếp (Mới nhất / Xem nhiều) — mọi context đều sort được
- Dòng 3 (khi có filter): Bỏ lọc (N)
- Dòng 4+: **Thể loại** + **Hãng phim** — động từ `/tag/recommends` (100 mục/nhóm, cache 6h,
  fallback tĩnh khi API hỏng); toggle cộng dồn AND. Không có row Diễn viên (user bỏ — chip
  diễn viên trong popup vẫn mở tag thường). Slug đã quét 100/100 (sửa `MYLF`→`mylf`,
  `FreeUse MILF`→`FreeUse`/`freeuse` — mục tĩnh fallback).

## Popup long-press (`/beeg/genres?uri=`)

- **Diễn viên** (`is_person: true` trong mảng `tags` của `/facts/file/<id>`)
- **Thể loại** (các tag còn lại) — chip mở `/beeg?c=<slug>`
- **Liên quan** → `/beeg?rel=` : lấy tag đầu tiên (ưu tiên diễn viên) →
  `/tag/videos/<slug>`, `total_pages: 1`, `pg=2` rỗng
- `uri` rác → shape rỗng HTTP 200

## Giới hạn

- **Row Diễn viên (100 mục `recommends?type=person`)**: cố tình KHÔNG đưa vào menu theo yêu
  cầu user 2026-12-07; chip diễn viên trong popup vẫn mở tag thường.
- **Live cams strip trên trang chủ beeg** (`go.stripchat.beeg.com/api/models`): promo nhúng
  của Stripchat, không phải tag/filter của beeg → không port (module Stripchat đã có sẵn).
- Search là tag-match (site thật cũng chỉ suggest tag qua WebSocket
  `wss://search.externulls.com` rồi nhảy trang tag) — không phải full-text.
- `limit` tối thiểu 10; response list không có total.
- `play_url` trả URL signed có `end=` (hạn dài) — cache resolve 20 phút.
