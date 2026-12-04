# RusPornoNet (`/ruspornonet`)

Nguồn: `https://russkoe-porno.net` (chuyển hướng → `wvw.russkoe-porno.net`) — tube Nga (KVS),
HTML server-side, card `div.item`. Module tự làm (nhóm A tĩnh), site **chưa có trong repo**
(nhánh "Site Nga mới", không thuộc NextHUB). Port tay từ khung CheckPorno/P123Porno.

## Route

| route | ghi chú |
|---|---|
| `/ruspornonet` | Mới nhất (`/latest-updates/`, page `/{N}/`) |
| `/ruspornonet?pg=N` | phân trang (tới trang cuối, xem `total_pages`) |
| `/ruspornonet?c=<slug>` | thể loại (`/category/<slug>/{N}/`) |
| `/ruspornonet?search=<q>` | `/search/<q>/` (q URL-encode, Cyrillic OK); pg>1 → `?from_videos=N` |
| `/ruspornonet?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/ruspornonet/menu` | Tìm kiếm · Thể loại |
| `/ruspornonet/genres?uri=` | Thể loại · Liên quan (cache 360 s) |
| `/ruspornonet/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. `displayindex = 59`, `streamproxy = true`.
Site **không có sort thật** (`?sort_by=` bị bỏ qua → trả cùng trang) ⇒ bỏ hẳn dòng "Sắp xếp",
menu chỉ còn Tìm kiếm + Thể loại. Chip thể loại trong popup dịch slug Nga → nhãn Việt
(map `CatsFallback`); tag/diễn viên tên Nga **bỏ khỏi popup** để tránh Cyrillic.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| list / mới nhất | `/latest-updates/` ; `/{N}/` |
| category | `/category/<slug>/` ; `/{N}/` |
| search | `/search/<q>/` ; `?from_videos={N}` |
| detail | `/<slug>/` (không phải `/video/<id>`) |

- Card: `<div class="item  ...">` →
  `<a href=".../<slug>/" title="TÊN">` →
  `<img data-original=".../contents/videos_screenshots/.../280x210/1.jpg" alt="TÊN">`
  + `<strong class="title">TÊN</strong>` + `<div class="duration">26:14</div>`.
  **Site không in quality chữ** trên card → `quality = null`.
- Container danh sách đổi theo trang: search `list_videos_videos_list_search_result_items`,
  category `list_videos_common_videos_list_items`, home p1 `list_videos_latest_videos_list_items`
  (riêng trang chủ `/` còn block "Смотрят прямо сейчас" — bị loại vì không nằm trong danh sách ưu tiên).
  Trang chủ có cả `list_videos_most_recent_videos_items`.
- Phân trang: KVS in tổng trang trong `class="last"` dạng `data-parameters="...from:120"` /
  search `from_videos+from_albums:67`. `Pages()` đọc số lớn nhất (**đây là số trang**, page1 next
  =`from:2`, page2 next=`from:3`) → `total_pages`. Trang vượt cuối trả 200 với 0 card.
- Detail: `h1` là tên (trang **không in thời lượng** → `time = null`); block
  `<span>Категории:</span>` → link `/category/<slug>`; `<span>Теги:</span>` →
  link `/tags/<slug>` (tag Nga, bỏ khỏi popup).
- Related: `id="list_videos_related_videos_items"` → cùng khung card (10 card) và
  `id="list_videos_sidebar_related_videos_items"` (14 card, sidebar — không dùng).
- Stream: JS `video_url: 'https://wvw.russkoe-porno.net/get_file/.../NNNN.mp4/?v-acctoken=...'`
  → chuẩn hoá `.mp4/?` → `.mp4?`. `get_file` **302** sang
  `russkoeporno.pornozw.com/remote_control.php`, **206 `video/mp4`, không cần Referer**,
  1 quality `qualitys = {"auto": ...}` (~103 MB).
  Player Android **không theo được redirect** này (log "no supported source")
  → **`streamproxy = true`** để Lampac fetch/serve qua `/proxy/`. `auto` = bản duy nhất.

## Verify (2026-12-04)

API: home 30/`tp=120` · pg2 30 · category `analnoe` 30/`tp=16` · search `мамки` 20/`tp=67` +
pg2 20 · vidosik 1 quality `auto` + recomends 10 · genres 2 nhóm (Thể loại / Liên quan, 3 chip) ·
rel 10/`tp=1`, rel&pg2 0 · menu 2 dòng gốc / 35 thể loại / 0 CJK-Cyrillic ·
`popup.sh ruspornonet` **PASS** · `check.sh` 0 error.

UI **click thật** (link trực tiếp `?url=.../ruspornonet&title=RusPornoNet&component=sisi_view_lampac&page=1`
qua Chrome headful + Playwright): home render 30 card → click card đầu → detail mở →
`<video>` **`readyState=4`, `currentTime` 4.5→12.53 (đang chạy), 854×480, err=null**,
src `http://127.0.0.1:9118/proxy/U_BRaDj...` → **PHÁT ĐƯỢC trong app UI**.
