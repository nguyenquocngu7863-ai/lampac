# JavDB (Lampac Adult module)

Nguồn dữ liệu: `https://javdb.com` (list, detail, search, popup).
Nguồn **magnet**: `https://sukebei.nyaa.si` (torrent khoẻ hơn, chọn theo seeder) — xem §Nguồn magnet.
Phát qua **TorrServer**.

## Tính năng (đã verify 2026-11-30)

| Route | Việc | Đo |
|---|---|---|
| `/javdb` | Mới nhất, 40/trang | ✅ 40 items |
| `/javdb?pg=N` | Phân trang | ✅ total_pages nối tiếp |
| `/javdb?search=<q>` | Tìm kiếm (`/search?f=all&q=`) | ✅ `SSIS` → 40 phim SSIS |
| `/javdb?sort=date` | Sắp xếp theo **ngày phát hành** (`?vft=1&vst=1`) | ✅ thứ tự khác hẳn mặc định |
| `/javdb?c=series/PVea` | Duyệt theo series/maker/actor/ranking | ✅ 40–60 items |
| `/javdb/vidosik?uri=/v/<id>` | **Danh sách nguồn torrent** (seed + dung lượng) + 12 phim liên quan | ✅ 2–10 nguồn |
| `/javdb/video?uri=/v/<id>` | **302 → `/ts/stream?...`** (nguồn seed cao nhất) | ✅ `video/mp4` 46MB |
| `/javdb/video?uri=/v/<id>&h=<infohash>` | Phát đúng torrent user chọn trong popup | ✅ |
| `/javdb/genres?uri=/v/<id>` | Popup: Diễn viên / Hãng / Series / Mã phim / Đạo diễn / Liên quan | ✅ 5 nhóm |

## Nguồn magnet (Sukebei)

Vì sao không lấy magnet từ JavDB: torrent của JavDB và Sukebei phần lớn **cùng hash**,
nhưng JavDB chỉ trả magnet đầu tiên, còn Sukebei có **số seeder** nên chọn được bản khoẻ nhất.

Luồng (`Controller.StreamAsync`):

1. Đọc mã phim từ trang detail JavDB: `title="Copy ID" data-clipboard-text="SSIS-960"`
   (fallback: `<strong>ID:</strong> … <span class="value">`, rồi `<h2 class="title is-4"><strong>`)
2. Search Sukebei với **nhiều biến thể** mã phim (vì tên torrent viết đủ kiểu):
   `SSIS-960` → `SSIS 960` → `SSIS960` → `SSIS_960`
3. Regex khớp mã trong tên torrent cho phép `-` `_` ` ` `.` thay nhau và **không dính số**
   (`SSIS-960` không khớp `SSIS-9600`)
4. Chọn magnet có **seeder cao nhất** (`&s=seeders&o=desc`)
5. Cache 6 giờ theo mã; không tìm thấy → **fallback magnet JavDB**

Đo 2026-11-30: `SSIS-960` → 14 torrent, chọn hash `2571eb6d…` (7 seed);
`WAAA-714` → resolve 0,78 s; gọi lại 2,5 ms (cache).

Lưu ý: **OneJAV không dùng được** — `onejav.com` chặn toàn site bằng Cloudflare
"Just a moment" (curl_cffi, mirror, cả Jina Reader đều 403). Sukebei không có Cloudflare.

## Chọn nguồn torrent trong popup

Bấm phim → Lampa hỏi nguồn; module trả **mỗi torrent Sukebei là 1 nguồn**, có sẵn
`seed` và dung lượng, sắp xếp seed giảm dần (tối đa 10):

```
1. FHD · 159 seed · 5.7 GiB
2. 124 seed · 3.1 GiB
3. 80 seed · 1.4 GiB
```

- Bỏ torrent `0 seed` khi còn lựa chọn khác (không ai seed = gần như không phát được).
- Chọn xong → `GET /javdb/video?uri=…&h=<infohash>` → dựng magnet từ hash + 5 tracker công khai.
- Không có mã/torrent nào → fallback 1 nguồn `TorrServer` (magnet JavDB) như cũ.
- Cache danh sách 6 giờ theo mã phim.

## Menu 2 tầng

`MenuHead` (mỗi request) + `Menu` (cache 6h):

| Dòng | Nhóm | Nội dung |
|---|---|---|
| 1 | Tìm kiếm | `search_on` → `/javdb` |
| 2 | `Sắp xếp: <đang mở>` | Mới nhất (mặc định) · Ngày phát hành — **chỉ ở home** |
| 3 | Danh sách | Mới nhất · Mới ra mắt · Có phụ đề · Có review · Tất cả |
| 4 | Bảng xếp hạng | Censored + Western: ngày / tuần / tháng |
| 5 | Series | taxonomy `/series` (4 trang, tên Latin) |
| 6 | Hãng sản xuất | taxonomy `/makers` (4 trang, tên Latin) |

Ghi chú đo 2026-11-30:

- Sort thật của site là `vft`/`vst` (`vst=2` = cập nhật magnet, `vst=1` = ngày phát hành).
  `sb=` trong code cũ là **no-op**.
- `?search=` bỏ qua `vft/vst` (cùng id, cùng thứ tự) → **không có dòng 2** khi tìm kiếm.
- `/tags/uncensored`, `/makers/<id>`, `/rankings/playback`, `/rankings/top`, `/video_codes`
  đòi đăng nhập (trả trang Sign in) → không dùng làm danh mục.
- `/rankings/movies` chỉ mở với `t=censored|western`; `t=uncensored|fc2` → Sign in.
- Tên Nhật/Trung bị lọc khỏi menu (luật ngôn ngữ menu) — tên phim vẫn giữ nguyên.

## Chọn file trong torrent (quan trọng)

Torrent JAV thường chứa file `.nfo` (34 byte) đứng **trước** file `.mp4` (8.4 GB).
Module **không** hardcode `index=0`:

1. `POST /torrents {"action":"get","hash":…}` → đọc `file_stats[]` (`id`, `path`, `length`)
2. Chọn `id` có `length` lớn nhất
3. Nếu metadata chưa có → chờ tối đa 3×2.5 s rồi đọc lại

Đo thật: `.nfo`=id 1 (34B) bị bỏ, mp4=id 2 (8 408 331 393 B) được chọn.

## TorrServer

Module dùng **TorrServer local** (bản `android-arm64` chạy native, không proot, không auth):

```csharp
// Service.cs
public const string TorrHost = "http://127.0.0.1:9085";
public const string TorrPass = "";   // bật --httpauth thì điền pass vào đây
```

Giữ TorrServer sống: `ts-keepalive start|stop|status` (binary
`~/lampac-run/data/ts/TorrServer-android-arm64`, MatriX.152).

Luồng phát:

1. `POST {TorrHost}/torrents` `{"action":"add","link":<magnet>,"save_to_db":true}`
   → torrent **vào DB**, giữ seed và cache lâu dài (không phải add tạm).
2. `POST {TorrHost}/torrents` `{"action":"get","hash":…}` → đọc `file_stats[]`
3. Chọn `id` có `length` lớn nhất (bỏ `.nfo` 34 byte)
4. `302 → {TorrHost}/stream?link=<hash>&index=<id>&play`

**Ngâm trước:** khi mở bảng chọn nguồn (`vidosik`), module add sẵn bản seed cao
nhất vào DB và kéo ~4 MB đầu ở nền; user đọc danh sách vài giây là torrent đã có peer.
Gọi lại `/video` không add trùng (cache hash 6h + TorrServer báo "already exists").

Đo 2026-11-30 (local 9085): `vidosik` → DB có hash `1bfcdb84…` (title `WAAA-714`),
`loaded_size` 10,6 MB sau ~5 s; `/video` → **302** `127.0.0.1:9085/stream?...&play`;
stream **200 video/mp4**, 123,8 MB / 25 s = **4,95 MB/s**.

Ghi chú: đổi server bằng cách sửa đúng 1 dòng `TorrHost` (không sửa file config nào).

## Config Lampac

```json
"TorrServer": { "enable": true, "checkfile": false }
```

`checkfile: false` để module không tải lại binary x86-64 ghi đè wrapper.


## Badge trên poster

JavDB **không có seed/leech** (đã kiểm tra: trang list, trang detail, endpoint `/magnets` — 404).
Thay vào đó module gắn **tag có sẵn** của JavDB vào đầu tên phim:

| Tag JavDB gốc | Hiển thị |
|---|---|
| `DL` | `[DL]` |
| `CnSub DL` | `[CnSub]` (= có phụ đề Trung) |
| `Playable` | `[HD]` |
| `Playable CN` | `[CN]` |
| `1st Today/Yest.`, `Today` | bỏ (tag thời gian, rác) |

Ví dụ: `[CN] [CnSub] SSIS-960 …`

## Ghi chú

- Tên phim giữ tiếng Nhật gốc — đó là tên phim, không phải UI (menu/popup đều tiếng Việt).
- Search phải dùng `/search?f=all&q=…`; `/?q=` trả về trang chủ (đã đo).
- Magnet phụ thuộc peer: lần đầu 141 peers, tốc độ ~170 KB/s.
- Magnet lấy từ Sukebei theo mã phim; JavDB chỉ là nguồn dữ liệu (list/detail/popup).
