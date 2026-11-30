# JAVGG

Nguồn: `https://javgg.com` (JAV, KVS tube; HTML server-side, stream MP4 trực tiếp).
Porndude: mục "Asian Porn Sites", #13 (cao nhất còn trống sau khi đã có MissAV/JavGuru/Javtiful…).

## Route

| Route | Ý nghĩa |
|---|---|
| `/javgg` | Mới nhất (`/latest-updates/`, sort `post_date`) |
| `/javgg?sort=rating_month` | Xếp hạng tháng |
| `/javgg?sort=duration` | Dài nhất |
| `/javgg?c=cat:<slug>` | Thể loại (`/categories/<slug>/`) |
| `/javgg?c=model:<slug>` | Diễn viên (`/models/<slug>/`) |
| `/javgg?c=chan:<slug>` | Kênh (`/channels/<slug>/`) |
| `/javgg?c=tag:<slug>` | Thẻ (`/tags/<slug>/`) |
| `/javgg?search=<q>` | Tìm kiếm (`/search/?q=`) |
| `/javgg?pg=N` | Trang N (ajax `from=N`) |
| `/javgg?rel=<uri>` | Phim liên quan (khối Related trong trang detail) |
| `/javgg/vidosik?uri=/video/<id>/<slug>/` | `qualitys` + `recomends` |
| `/javgg/video.mp4?uri=/video/<id>/<slug>/` | 302 → MP4 qua `HostStreamProxy` |
| `/javgg/genres?uri=/video/<id>/<slug>/` | Popup long-press (diễn viên / thẻ / kênh / liên quan) |

## Phân trang (KVS ajax)

- Mặc định 24 item/trang.
- Trang N lấy bằng **một** request ajax:
  `/latest-updates/?mode=async&function=get_block&block_id=list_videos_common_videos_list&sort_by=<sort>&from=<N>`
- **Search dùng block riêng** `list_videos_videos_list_search_result` với tham số
  `from_videos=N&from_albums=N` (block thường trả 0 byte → listing báo `playlists`).
- Site không trả tổng số trang trong fragment async; module suy ra "còn trang sau" khi
  trang hiện tại ≥ 20 item (`PageSize - 4`).

## Stream

- Trang detail nhúng `video_url: '.../get_file/3/<hash>/<id>/<id>_720p.mp4/?v-acctoken=...'`.
- URL `get_file` **gắn với IP + UA** → bật `streamproxy = true`, headers Referer `https://javgg.com/`.
- 720p MP4 (~180–360 MB/phim), có Range → tua được; `play.sh` PASS (206, h264 1920x1080).

## Menu (2 tầng)

- Dòng 1: `Tìm kiếm`.
- Dòng 2: `Sắp xếp: <đang mở>` (Mới nhất / Xếp hạng / Dài nhất) — giữ `search`/`c` khi đổi sort.
- Dòng 3+: `Thể loại (19)`, `Diễn viên (100)`, `Kênh (11)` — lấy động từ `/categories/`,
  `/models/`, `/channels/`. `/models/` có 2 kiểu markup (swiper 40 + list phân trang 60) nên
  parser gộp cả hai.

## Popup (long-press)

`/javgg/genres?uri=` trả `groups`: `Diễn viên` / `Thẻ` / `Kênh` lấy từ `video-page__tags` của
trang detail, cộng nhóm `Liên quan` (`plain:true`, mở `?rel=`). Video không có metadata vẫn trả
nhóm `Liên quan` để popup không rỗng.

## Ghi chú

- Video detail **bắt buộc có slug** (`/video/<id>/` trần → 404), nên card giữ nguyên đường dẫn
  đầy đủ thay vì ghép lại từ id.
- `displayindex = 42` (40 đã bị JavQuick chiếm).
