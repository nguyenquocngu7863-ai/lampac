# Oxax (`/oxax`)

Nguồn: `https://ox.oxax.tv` (site khai `oxax.tv` → redirect `ox.oxax.tv`) — live TV người lớn (RU),
HTML server-side, **41 kênh, 1 trang**. Module tự làm, port từ `Modules/NextHUB/sites/oxax.yaml`
(yaml `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/oxax` | danh sách 41 kênh (từ `https://ox.oxax.tv/spisok`), `total_pages: 1` |
| `/oxax?uri=<slug>.html` | trang kênh |
| `/oxax?rel=<uri>` | "Kênh khác" (toàn bộ list kênh), `total_pages: 1` |
| `/oxax/menu` | 1 submenu `Kênh` (41 mục) |
| `/oxax/genres?uri=` | 1 nhóm `Liên quan` (chip "Kênh khác" `plain:true`) |
| `/oxax/vidosik?uri=` | `{qualitys:{auto}}` — URL proxy về `video.m3u8` |
| `/oxax/video.m3u8?uri=&q=` | resolve token tươi rồi 302 → HostStreamProxy |

Site **không có** sort / search / category / phân trang → menu không có `Tìm kiếm`/`Sắp xếp`.

## Chuỗi resolve stream (đo 2026-12-24)

1. Danh sách kênh: trang `/porno-kanaly.html` in khung rỗng rồi JS `$.get("spisok")` → HTML
   `<div class="tv_sp" title="TEN"><a href="/slug.html">` (41 mục). Dùng thẳng `/spisok`.
2. Trang kênh `/oh-ah.html` có inline script:
   ```js
   var kodk="1/index.m3u8?k=<tok>"; var kos="<key>";
   var player = new Playerjs("#F<b64>");
   ```
3. **Playerjs bản obfuscate** (lib `/p_20_02.js`, P.A.C.K.E.R + `salt`/`pepper` + `o.u`):
   chuỗi `#F<b64>` được `QAETASeQ` xử lý: `a = x.substr(2)` (bỏ `#F`); loop `i=4..0`
   bỏ `F + btoa(encodeURIComponent(bk_i))` (thay **lần đầu**); `atob` → JSON
   `{"id":"pl_ok","file":"https://s.oxax.tv/{v1}<x>{v2}<y> or ..."}`.
   `bk0..bk4 = 556G3, 556G3D, 556G3DQ, 556G3DQ1, 556G3DQ1V`, separator `F` — lấy từ `o.u`
   của lib; **lib đổi version (`p_XX_XX.js`) thì phải cập nhật bk** (decode `o.u`).
4. Thay `{v1}=kodk`, `{v2}=kos`, bỏ đoạn ` or <bản relative trùng>` → URL m3u8
   `https://s.oxax.tv/1/index.m3u8?k=…`.
5. GET m3u8 → **302** `/<token>/<ch>/<ts>/index.m3u8` → playlist live 10 s/segment → segment
   200 TS (`0x47`). **Không** dùng URL sau 302 trực tiếp — token path bind thời gian;
   `video.m3u8` resolve lại mỗi lần phát, `streamproxy=true` (HLS cần Referer `ox.oxax.tv/`).

## Parse

- Card kênh: `<div class="tv_sp" title="TÊN"><a href="/<slug>.html">` → `name`; `time=null`, `quality=null`.
- 3 kênh tên Cyrillic được dịch tĩnh: `ОХ-АХ HD`→`OX-AX HD`, `Русская ночь`→`Đêm Nga`,
  `Шалун`→`Shalun` (menu 0 ký tự Cyrillic/CJK).
- Popup: site không có diễn viên/thẻ → chỉ nhóm "Liên quan".

## Verify (đo 2026-12-24)

- `check.sh` 0 error; `nrestart` 25 s; `/sisi` 136 channel, 0 trùng.
- `/oxax` 41 item tp=1; menu 41 mục 0 CJK/Cyrillic; `vidosik` `qualitys.auto`;
  m3u8 qua proxy `#EXTM3U` (live, MEDIA-SEQUENCE tăng).
- `popup.sh oxax` **PASS** (genres 1 nhóm/1 chip, rel 41 item tp=1).
- `splay oxax` **rs=4, err=null, d=55** (`PLAYER DECODE DUOC`).

## Ghi chú vận hành

- `SiteHost` dùng `https://ox.oxax.tv` (HTTP `oxax.tv` redirect; httpHydra gọi thẳng host cuối ổn định hơn).
- Nếu `/oxax/vidosik` trả `stream_links` trong khi trang kênh 200: kiểm lib version
  (`p_XX_XX.js`) có đổi → cập nhật `Bk[]` / `File3Separator` trong `Service.cs`.
