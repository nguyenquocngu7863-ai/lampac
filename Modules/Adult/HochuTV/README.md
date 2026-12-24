# HochuTV (`/hochutv`)

Nguồn: `https://hochu.tv` — live TV người lớn (RU), HTML server-side, **65 kênh, 1 trang**.
Module tự làm, port từ `Modules/NextHUB/sites/hochutv.yaml`
(yaml đổi tên `hochutv.yaml.disabled` — xem ghi chú cuối).

## Route

| route | ghi chú |
|---|---|
| `/hochutv` | danh sách 65 kênh (đọc từ `https://hochu.tv/`), `total_pages: 1` |
| `/hochutv?uri=<slug>.html` | trang kênh: `/hochutv/vidosik` dùng |
| `/hochutv?rel=<uri>` | "Kênh khác" (toàn bộ list kênh), `total_pages: 1` |
| `/hochutv/menu` | 1 submenu `Kênh` (65 mục) |
| `/hochutv/genres?uri=` | 1 nhóm `Liên quan` (chip "Kênh khác" `plain:true`) |
| `/hochutv/vidosik?uri=` | `{qualitys:{auto, M2}}` — URL proxy về `video.m3u8` |
| `/hochutv/video.m3u8?uri=&q=` | resolve `wmsAuthSign` tươi rồi 302 → HostStreamProxy |

Site **không có** sort / search / phân trang / category → menu không có dòng `Tìm kiếm`,
không có dòng `Sắp xếp`.

## Chuỗi resolve stream (đo 2026-12-24)

1. Trang kênh `/o-la-la.html` → `<iframe src="/iframes/olala.php">`.
2. iframe `/iframes/olala.php` → `<script src="https://hochu.tv/player/playerjs.php?ch=17">`.
3. `playerjs.php?ch=17` → `var generatedFile = "https://tvcdnpotok.com/17/index.m3u8?wmsAuthSign=<hash>-<ts>-<params> or https://tvlife.live/17/index.m3u8?wmsAuthSign=..."`.
4. GET m3u8 (có `wmsAuthSign`) → 302 `/<token>/17/<ts>/index.m3u8` → playlist live 5 s/segment → segment 200 TS (`0x47`).

**Bẫy header (quan trọng):** `/iframes/*.php` và `/player/playerjs.php` trả **403 Apache**
nếu thiếu `Sec-Fetch-*`. Header bắt buộc đã đo:

| request | header |
|---|---|
| trang kênh + iframe | `Sec-Fetch-Dest: iframe`, `Sec-Fetch-Mode: navigate`, `Sec-Fetch-Site: same-origin`, `Referer: https://hochu.tv/` |
| `playerjs.php?ch=` | `Sec-Fetch-Dest: script`, `Sec-Fetch-Mode: no-cors`, `Sec-Fetch-Site: same-origin`, `Referer: https://hochu.tv/iframes/<x>.php` |

`wmsAuthSign` có timestamp → `video.m3u8` resolve lại mỗi lần phát (không dùng URL cache).
`streamproxy = true` (HLS cần Referer `hochu.tv`).

## Parse

- Card kênh: `<td><a target="_blank" href="/<slug>.html"><img alt="TÊN смотреть онлайн" src="/images/<x>.png"><div class="titchan">TÊN</div></a></td>`
  → `name` từ `titchan`; `time = null`, `quality = null` (site không in duration/chất lượng).
- Popup: site không có diễn viên/thẻ → chỉ nhóm "Liên quan" (chip "Kênh khác").
- Menu tiếng Việt, 0 ký tự CJK/Cyrillic/Thái/Hàn.

## Verify (đo 2026-12-24)

- `check.sh` 0 error; `nrestart` 23–25 s; `/sisi` 136 channel, 0 trùng.
- `/hochutv` 65 item tp=1; menu 1 submenu 65 mục; `vidosik` 2 quality (`auto`, `M2`);
  m3u8 qua proxy `#EXTM3U`, segment 200 TS.
- `popup.sh hochutv` **PASS** (genres 1 nhóm/1 chip, rel 65 item tp=1).
- `splay hochutv` **rs=4, err=null, d=30** (`PLAYER DECODE DUOC`).

## Ghi chú vận hành

- Trong `Modules/NextHUB/sites/`, `hochutv.yaml` **phải đổi tên** `hochutv.yaml.disabled`:
  đo thật cho thấy `enable: false` của yaml này không được SISI tôn trọng (đổi displayname
  thì nạp được, nhưng kênh NextHUB vẫn hiện trùng) → đổi tên để `Directory.GetFiles("*.yaml")`
  không quét.
