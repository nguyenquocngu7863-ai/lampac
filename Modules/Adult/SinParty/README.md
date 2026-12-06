# SinParty

Module Lampac cho `https://sinparty.com` — cam site (live models).

## Filter (cộng dồn như sort)

- `c=f/<key>=<value>|<key>=<value>` — nhiều filter cùng lúc.
- Site: **AND giữa các nhóm**, **OR trong cùng nhóm** (đo: bbw 62 + asian = 111; age 18-19 + bbw = 2).
- Menu sinh theo context hiện tại: mục đang chọn có `✓`, bấm lại để bỏ; mỗi mục tự giữ các filter còn lại
  + `search` đang dùng. Có mục "Bỏ lọc (N)" khi đang lọc.

## Route

| route | việc |
|---|---|
| `GET /sinparty` | list sống: `c=cat/<slug>`, `pg`, `rel` |
| `GET /sinparty/vidosik?uri=` | qualitys (HLS) |
| `GET /sinparty/video.m3u8?uri=&q=` | 302 sang streamproxy |
| `GET /sinparty/genres?uri=` | popup: Thể loại (filters) + Liên quan |

## API

- list: `GET https://api.sinparty.com/v2/web/live-cams/web-rtc/girls?per_page=24&page=N[&category[]=x]`
- filters: `GET /v2/web/live-cams/list/filters` → `data.filters.category.girls` (62 danh mục)
- search: thêm `&sq=<từ khoá>` (đã đo: `sq=reina` → 23 model, total thu hẹp)
- header: `User-Agent` Chrome, `Referer: https://sinparty.com/`, `Accept: application/json`
- bundle JS có map `or`=sortOption / `od`=sortOrder nhưng **site không render UI sort cho list live**
  và thử `or=viewers|popular|newest|alphabetical|age` đều không đổi kết quả ⇒ không làm dòng sort

## Bảy (đã đo 2026-12-06)

1. API trả **2 schema ngẫu nhiên** (AB):
   - `default`: `slug`, `title`, `playback_url` (master HLS), `thumbnail_url`, `viewers`
   - `ctr_fixed_v1`: chỉ `Nickname`, không có stream
   ⇒ List lấy 1-2 lần để ưu tiên schema `default`; item schema cũ vẫn dùng được bằng
   `https://manifest-server.naiadsystems.com/live/s:<Nickname>.json` → `formats["mp4-hls"].encodings[].location`
   (chứa btk token). Model private/offline → 403/404 ⇒ trả `stream_links` (bình thường với cam).
2. `category[]` chỉ nhận đúng 62 slug ở filters; slug sai trả **trang HTML** (không phải JSON) ⇒ 503.
3. Search có (`sq`). Sort: KHÔNG có hiệu lực (xem trên) ⇒ menu chỉ có Tìm kiếm, không có dòng "Sắp xếp".
4. Stream: master HLS (4 quality) hoặc ICF HLS (720p/432p/144p), segment `.ts`, cần proxy + Referer.

## Verify

- `csc/check.sh`: 0 error
- `termux-module-test.sh sinparty`: PASS list/pagination/category/popup/vidosik/manifest
- `sisi-play.sh sinparty`: readyState 4, err null (cả schema mới và ICF)
5. **Người xem (viewers)**: schema `default` có field `viewers`; schema `ctr_fixed_v1` **không có**
   ⇒ trước đây chỉ ~1/5 card hiện số. Fix 2026-12-06: với card thiếu, đọc `viewCount` từ manifest ICF
   `https://manifest-server.naiadsystems.com/live/s:<Nickname>.json` (song song tối đa 6 request,
   cache 1 phút) rồi ghép vào tên: `Tên · tuổi · quốc gia · <viewCount> 👤` (icon người như web, không phải mắt).

## Bài học (ghi lại trước khi tắt 2026-12-06)

- Site **ít phòng, ít người xem**: list girls ~921 model nhưng phần lớn 1-8 viewers; nhiều model
  offline/private (manifest 403/404). Không đáng giữ slot menu so với các site khác.
- API list trả **2 schema trộn theo từng item** (AB test, ổn định theo model chứ không đổi mỗi request):
  - `default` (lowercase keys): `slug`, `title`, `playback_url`, `thumbnail_url`, `viewers`, `online_hours`
  - `ctr_fixed_v1` (CamelCase keys): chỉ `Nickname`, `PerformerId`, `Age`, `Country`, `Thumbnail`…
  ⇒ Đừng giả định "gọi lại là ra schema khác": phải xử lý được **cả 2 loại trong cùng response**.
  `PerformerId` (ctr) ↔ `model_id` (default) là cùng một id nếu cần merge.
- **Viewers**: `ctr_fixed_v1` không có field `viewers`. Nguồn số duy nhất cho mọi model là
  `viewCount` trong manifest ICF `https://manifest-server.naiadsystems.com/live/s:<Nickname>.json`.
- Chi tiết model `web-rtc/bl/<nick>` **không có viewers**; `bl/<nick>/viewers` trả 0 khi không có
  session (đừng dùng).
- Stream: `playback_url` (master HLS) hoặc ICF `s:<Nick>.json` → `formats["mp4-hls"].encodings[].location`.
- Lý do tắt: nội dung nghèo + trùng chủ đề với Stripchat/Chaturbate (nhiều phòng, nhiều view hơn).
  Bật lại: đặt `"enable": true` trong `manifest.json` rồi `lampac nreload SinParty`.
