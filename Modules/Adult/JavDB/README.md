# JavDB (Lampac Adult module)

Nguồn: `https://javdb.com` — CSDL phim JAV, cung cấp **magnet link**, phát qua **TorrServer**.

## Tính năng (đã verify 2026-11-30)

| Route | Việc | Đo |
|---|---|---|
| `/javdb` | Mới nhất, 40/trang | ✅ 40 items |
| `/javdb?pg=N` | Phân trang | ✅ total_pages nối tiếp |
| `/javdb?search=<q>` | Tìm kiếm (`/search?f=all&q=`) | ✅ `SSIS` → 40 phim SSIS |
| `/javdb?sort=date` | Sắp xếp mới nhất (`sb=1`) | ✅ |
| `/javdb?c=series/PVea` | Duyệt theo series/maker/actor/code | ✅ 40 items |
| `/javdb/vidosik?uri=/v/<id>` | Magnet + 12 phim liên quan | ✅ cùng series |
| `/javdb/video?uri=/v/<id>` | **302 → `/ts/stream?...`** | ✅ `video/mp4` 46MB |
| `/javdb/genres?uri=/v/<id>` | Popup: Diễn viên / Hãng / Series / Mã phim / Đạo diễn / Liên quan | ✅ 5 nhóm |

## Chọn file trong torrent (quan trọng)

Torrent JAV thường chứa file `.nfo` (34 byte) đứng **trước** file `.mp4` (8.4 GB).
Module **không** hardcode `index=0`:

1. `POST /torrents {"action":"get","hash":…}` → đọc `file_stats[]` (`id`, `path`, `length`)
2. Chọn `id` có `length` lớn nhất
3. Nếu metadata chưa có → chờ tối đa 3×2.5 s rồi đọc lại

Đo thật: `.nfo`=id 1 (34B) bị bỏ, mp4=id 2 (8 408 331 393 B) được chọn.

## TorrServer

Module dùng **TorrServer NGOÀI** (không dùng bản built-in của Lampac):

```csharp
// Service.cs
public const string TorrHost = "http://88.210.13.145:8093";
public const string TorrPass = "";   // rỗng = không có --httpauth
```

Luồng phát (giống `Modules/PidTor`):

1. `POST {TorrHost}/torrents` `{"action":"add","link":<magnet>}` → lấy `hash`
2. `POST {TorrHost}/torrents` `{"action":"get","hash":…}` → đọc `file_stats[]`
3. Chọn `id` có `length` lớn nhất (bỏ `.nfo` 34 byte)
4. `302 → {TorrHost}/stream?link=<hash>&index=<id>&play`

Đo 2026-11-30: `200 video/mp4`, **5.28 MB/s**, 290 MB / 55 s.

Ghi chú: server cũ `165.227.152.91:8090` hỏng (`action=add` treo, 71 torrent
`stat:5` = không chạy) — đã chuyển sang `88.210.13.145:8093`.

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
