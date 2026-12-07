---
name: lampac-popup
description: Làm popup (menu giữ / long-press) cho module Lampac — hợp đồng route /<mod>/genres?uri=, shape JSON {groups:[{title,items:[{title,url,plain,play}]}]}, cách sisi.js render, cache, chip danh mục/diễn viên/thẻ và mục "Liên quan", kèm popup chọn nguồn phát ở vidosik. Dùng khi người dùng nói "popup", "menu giữ", "long-press", "chip thể loại", "popup phim liên quan", "popup chọn server/nguồn".
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: adult-module
---

# Lampac Popup

## 0. Popup ở đây là gì

Trong Lampa/Lampac có **hai** thứ đều bị gọi là "popup" — xác định đúng loại trước khi code:

| Loại | Người dùng thấy | Module trả về |
|---|---|---|
| **A. Info popup** (long-press / giữ thẻ phim) | menu: Thêm dấu trang · các chip `Thể loại: ...`, `Diễn viên: ...` · "Video liên quan" · "Tương tự" | route `/<mod>/genres?uri=<uri detail>` |
| **B. Popup nguồn phát** (bấm phim → chọn server/DP) | danh sách nguồn `DP 0`, `DP 1`, `Server 1`… | route `/<mod>/vidosik?uri=...` trả nhiều `videos__line` (`method: play`) |

Nếu user chỉ nói "popup" mà không nói rõ: mặc định là **A**, vì đó là thứ plugin SISI gọi trực tiếp
bằng tên `genres`.

## 1. Hợp đồng với sisi.js (không được đoán)

`SISI/plugins/sisi.js` lấy `element.video`, regex `/(?:^|\/)([^\/?]+)\/vidosik\?(?:[^#]*&)?uri=([^&]+)/i`
rồi gọi:

```
GET {lampac}/<mod>/genres?uri=<uri đã encode>
```

→ **Bắt buộc**: route tên đúng `genres`, tham số đúng tên `uri`. Đổi tên là popup trống, không báo lỗi.

Response hợp lệ:

```json
{
  "items": [],
  "groups": [
    { "title": "Diễn viên", "items": [ { "title": "Tên", "url": "..." } ] },
    { "title": "Thể loại",  "items": [ { "title": "Slug", "url": "..." } ] },
    { "title": "Liên quan", "items": [ { "title": "Video liên quan", "url": "...", "plain": true } ] }
  ]
}
```

Fallback: nếu `groups` rỗng mà có `items` → sisi.js tự bọc thành 1 nhóm tên **"Thể loại"**.
Vì vậy module mới chỉ có thể loại thì trả `{ items: [...] }` cũng chạy.

Field của một item (đọc từ `menu$2` trong sisi.js):

| field | ý nghĩa |
|---|---|
| `title` | chữ hiện ra |
| `url` | link mở khi bấm (thường `{host}/<mod>?c=<kind>/<slug>`) |
| `plain: true` | **không** ghép tiền tố tên nhóm (dùng cho "Video liên quan", "Tương tự") |
| `play: true` | thêm `▶ ` trước title (mục phát trực tiếp) |
| `name` | tên gốc, dùng cho tìm kiếm/log — mặc định = `title` |

Không có `plain`/`play` → hiện dạng `Tên nhóm: Tiêu đề`.

## 2. LUẬT UX (đọc từ code, không phải cảm tính)

1. **Popup mở ngay, genres load sau.** sisi.js gọi `show(cached, false)` trước rồi mới `Api.genres(...)`.
   Route `genres` **phải nhanh** (<1s khi có cache). Fetch nặng → popup đứng, user tưởng app treo.
2. **Không bao giờ trả 500.** Lỗi/không parse được → `Json(new { items = new object[0], groups = new object[0] })`.
   Popup rỗng còn hơn popup lỗi.
3. **`title` nhóm ngắn, đúng 1 từ**: `Diễn viên`, `Thể loại`, `Nhà sản xuất`, `Đạo diễn`, `Nhãn`, `Series`, `Thẻ`.
4. **Mục mở danh sách** (không phải phim cụ thể) phải `plain: true` — nếu không sẽ thành `Liên quan: Video liên quan`.
5. **Thứ tự nhóm cố định**: người → phân loại → liên quan. Đừng để nhóm rỗng chen vào (bỏ hẳn).
6. Mục "Liên quan" luôn là **1 item `plain`** trỏ `?rel=<uri>`, không nhồi cả list phim vào popup.
7. **Route `?rel=` trả `total_pages: 1`, KHÔNG phải `0`.** Với SISI, `0` = "còn trang vô hạn" → app
   tự nạp tiếp và **lặp lại đúng list cũ mãi**. Mọi route list 1 trang (rel, kết quả phụ) đều trả `1`;
   `pg > 1` trả `{ total_pages = 1, list = [] }`. Đừng copy `total_pages: 0` từ route list chính (nơi
   `0` = "không phân trang") sang route `rel`.

## 3. LUẬT KỸ THUẬT

- **Test popup ≤ 60 giây/phim** (wifi nhanh): quá 60 s = lỗi cần sửa, không `sleep`/retry chờ.
- **Chỉ 1 fetch detail**, parse chip từ HTML đã tải (đừng fetch lại trang cho từng nhóm).
- **Kiểm tra host** trước khi fetch: `uri` phải thuộc host của site, nếu không → trả rỗng (chống SSRF).
- **Cache 360 phút** theo `ipkey($"<mod>:info:{uri}")`, lưu cả `(chips, related)` một cục.
- **Không POST chain trong genres.** Nếu site bắt POST mới ra link (PubJav), chỉ list nhãn server ở
  `vidosik`, còn resolve để **warm-up nền** (`_ = Task.Run(...)`), không `await` trong request popup.
- Tên đẹp (category/tag thật) lấy từ WP REST/taxonomy cache 12h rồi **ghi đè** tên raw trên trang —
  đừng parse tên từ slug.
- Danh mục/thẻ phải lấy **động** từ trang detail, không hardcode list.
- `Menu dòng 2` (sort list): nếu sort không đúng context thì **ẩn hẳn dòng 2**, không thay bằng mục khác.

## 4. Mẫu tham chiếu trong repo

| module | đọc gì |
|---|---|
| `Modules/Adult/QmhSex/Controller.cs` | `Genres()` + `InfoResult()` — chips + related, `plain`, cache, fallback rỗng |
| `Modules/Adult/QmhSex/Service.cs` | `Chips()`, `PlaylistRelated()`, `PageNames()` |
| `Modules/Adult/MissAV/Controller.cs` | `missav/genres` — gom **mọi** kind (diễn viên/thể loại/nhà SX/đạo diễn/nhãn/series/tag) |
| `Modules/Adult/Javtiful/Service.cs` | `Chips()` parse khối `watch-detail`, map label → kind |
| `Modules/Adult/PubJav/Controller.cs` | popup nguồn phát: list server trước, resolve sau |

Skeleton copy-paste: `references/popup-skeleton.md`.

## 5. Popup nguồn phát (loại B)

- Trả **nhiều** `videos__line`, mỗi nguồn 1 card `data-json={"method":"play","url":...}` với label `DP 0/1/2`.
- `vidosik` chỉ **liệt kê** (1 fetch detail + parse danh sách server), **không** resolve từng nguồn —
  resolve khi user bấm (`/<mod>/video?q=...`).
- Resolve xong thì **warm-up nền** nguồn tốt nhất để bấm là phát <1s.
- Nếu site có nhiều chất lượng trong 1 m3u8 (master) → trả 1 nguồn, để player tự chọn variant;
  chỉ tách DP khi site thật sự có nhiều file khác nhau.

## 6. Test (đủ 3 bước mới bàn giao)

```bash
# 1. JSON popup đúng shape, không rỗng
# Route KHONG co tien to /lite (/lite/<mod> -> 404, do 2026-11-23)
curl -s 'http://127.0.0.1:9118/<mod>/genres?uri=<uri detail>' | jq '.groups[] | {title, n: (.items|length)}'

# 2. Mục liên quan mở được danh sách
curl -s 'http://127.0.0.1:9118/<mod>?rel=<uri detail>' | jq '.list | length'

# 3. Nguồn phát thật sự phát được — KHÔNG tin HTTP 200.
#    play.sh tự chạy khối SMOKE với URL Lampac: ffprobe codec + ffmpeg decode 5s đầu/cuối
#    + segment qua /proxy/ + AES key 16 byte. Cần PASS, không thì ghi rõ WARN/FAIL.
~/lampac-native/play.sh 'http://127.0.0.1:9118/<mod>/video.m3u8?uri=...&q=...'; echo "exit=$?"
# (chi tiết + cách phân tầng khi FAIL: skill lampac-smoke)
```

Cuối cùng mới long-press trên app để xem chữ/nhóm hiển thị đúng.

## 7. Checklist trước khi báo xong

- [ ] Route đúng `/<mod>/genres`, tham số `uri`
- [ ] `{items:[], groups:[{title, items:[{title, url}]}]}`, nhóm rỗng bị bỏ
- [ ] Lỗi → JSON rỗng, không 500
- [ ] Có cache; request popup không fetch quá 1 trang
- [ ] Route `?rel=` trả `total_pages: 1` (không phải `0`) — tránh app nạp lặp vô hạn
- [ ] Mục "Video liên quan" có `plain: true`
- [ ] `play.sh` xác nhận phát được
- [ ] Không hardcode danh mục/thẻ

## 7b. Popup xong CHƯA phải module xong

Popup chỉ là 1 trong 5 mục. Điều kiện để đánh dấu `[x]` nằm ở skill `lampac-adult-module`
§ "ĐỊNH NGHĨA MODULE HOÀN CHỈNH": list (+`pg=2`) · genre/category/tag · sort (nếu site có) ·
popup · check play. Thiếu bất kỳ mục nào thì module vẫn là "chưa xong".

## 8. Anti-pattern (đã từng sai)

- Đặt tên route `info`, `chips`, `menu` → sisi.js không gọi, popup trống.
- Item list trả `video = "<mod>/vidosik?vkey=..."` **không có `uri=`** → regex của sisi.js không khớp,
  popup không bao giờ được gọi (dù route `genres` đã có). Phải thêm `uri=<uri detail>` vào `video`
  (đo 2026-11-28 ở `PornHub`).
- Trả `groups` mà item thiếu `url` → bấm không có gì xảy ra.
- Fetch cả 40 trang taxonomy trong `genres` → popup 10–20s (PubJav từng bị).
- Trả `plain` cho chip thể loại → mất tiền tố nhóm, user không biết chip thuộc nhóm nào.
- Dùng `title` nhóm dài kiểu "Danh mục của video này" → menu bị xuống dòng, xấu.
- Copy `total_pages: 0` từ route list chính sang route `rel` → "Video liên quan" tự nạp lặp mãi
  (SISI hiểu `0` = còn trang vô hạn); đã dính ở DuJav 2026-11-06.
