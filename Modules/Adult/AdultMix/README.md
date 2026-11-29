# AdultMix — feed tổng hợp 18+

Channel "Tổng hợp 18+" trong SISI: trộn ngẫu nhiên nội dung từ các module Adult đang chạy,
giữ nguyên link phát của module gốc (bấm vào là phát/popup như chính module đó).

## Route

| route | việc |
|---|---|
| `/mix` | feed ngẫu nhiên 4 nhóm (Tây/Việt/JAV/Cam), 2 nguồn mỗi nhóm |
| `/mix?c=tay\|viet\|jav\|cam` | feed riêng 1 nhóm, tối đa 10 nguồn |
| `/mix?pg=N` | trang khác (seed khác) |
| `/mix?rnd=<id>` | mẻ mới ("Đổi nội dung") |

## Nhóm nguồn (alias module)

- **Tây**: `xds`, `xmr`, `epr`, `hqr`, `pornhat`, `txxx`, `hclips`, `upornia`,
  `vjav`, `anysex`, `fpv`, `ptx`, `sxyprn`
- **Việt**: `xnhau`, `vlxx`, `mbbg`, `qmhsex`, `sexvietdam`, `sexviettuyenchon`,
  `viet69z`, `viet69av`, `vnchich`, `heovl`, `xviet`, `topgai`, `thichsex`,
  `tangthon`, `suong3x`
- **JAV**: `javhdtoday`, `javguru`, `javmoi`, `javquick`, `javsub`, `av01`,
  `javbangers`, `javtiful`, `kawaijav`
  (loại `missav`: mỗi request mở Playwright/Chrome → phình RAM, Android kill Lampac)
- **Cam**: `bgs`, `runetki` (Stripchat/Chaturbate cần rch nên không gọi server-side)

## Cách chạy

1. Mỗi request chọn ngẫu nhiên nguồn theo nhóm.
2. Gọi `/{alias}?pg=1`: **tối đa 4 request song song**, trần cả mẻ **4 s**
   (tránh dồn module nặng làm OOM/Android kill).
3. Mỗi nguồn lấy ngẫu nhiên 6 item, gộp → khử trùng theo `video` → trộn → tối đa 60.
4. Cache 1 phút theo `(nhóm, trang, rnd)`.

## Menu

- `Nguồn: Tất cả/Tây/Việt/JAV/Cam` (submenu)
- `Đổi nội dung` — mẻ mới ngay

## Đã đo (2026-11-29)

- `/mix` → 200, **~1.1–1.6 s**, 48 item (8 nguồn × 6), 0 trùng
- `/mix?c=tay` → 60 item · `c=viet` 60 · `c=jav` 60 · `c=cam` 12 (2 nguồn)
- Item bấm vào trả `qualitys` thật (missav, javbangers…)
- `/sisi` có channel `Tổng hợp 18+`
