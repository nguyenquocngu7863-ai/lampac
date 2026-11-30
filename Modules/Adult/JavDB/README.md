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

## TorrServer trên Termux/Android — bắt buộc proot

Binary TorrServer là Go 1.22 gọi syscall **`faccessat2` (439)**, Android seccomp chặn →
`SIGSYS: bad system call`. Lampac không spawn được binary này trực tiếp.

Giải pháp đã triển khai:

```
~/lampac-run/data/ts/
├── TorrServer-linux       # ELF wrapper (C, gcc) → exec proot
├── TorrServer-linux.real  # binary AArch64 thật (MatriX.130)
└── accs.db                # pass Basic auth cho TorrServer
```

Wrapper C đổi `-p 9085` → `--port=9085` để tránh `pkill -f ' -p 9085 '` của module
TorrServer tự giết chính nó.

Bật/tắt thủ công (Lampac không tự spawn được trên máy này):

```sh
~/bin/ts-keepalive start|stop|status|once
```

`accs.db` bị Lampac **ghi đè mỗi lần restart** (pass mới) → luôn
`ts-keepalive stop && ts-keepalive start` sau `lampac restart`.

## Config Lampac

```json
"TorrServer": { "enable": true, "checkfile": false }
```

`checkfile: false` để module không tải lại binary x86-64 ghi đè wrapper.

## Ghi chú

- Tên phim giữ tiếng Nhật gốc — đó là tên phim, không phải UI (menu/popup đều tiếng Việt).
- Search phải dùng `/search?f=all&q=…`; `/?q=` trả về trang chủ (đã đo).
- Magnet phụ thuộc peer: lần đầu 141 peers, tốc độ ~170 KB/s.
