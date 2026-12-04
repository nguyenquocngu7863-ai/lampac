# P123Porno (`/p123porno`)

Nguồn: `https://123porno.org` — tube Nga (KVS), HTML server-side, card
`div.item`. Module tự làm (nhóm A tĩnh), site **chưa có trong repo**
(nhánh "Site Nga mới", không thuộc NextHUB). Port tay từ khung CheckPorno.

## Route

| route | ghi chú |
|---|---|
| `/p123porno` | Mới nhất (`/latest-updates/`, page `/{N}/`) |
| `/p123porno?sort=rating` | Đánh giá cao (`/top-rated/`) |
| `/p123porno?sort=video_viewed` | Xem nhiều nhất (`/most-popular/`) |
| `/p123porno?c=<slug>` | thể loại (`/categories/<slug>/{N}/`, + `?sort_by=`) |
| `/p123porno?search=<q>` | `/search/<q>/{N}/` (q URL-encode, Cyrillic OK) |
| `/p123porno?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/p123porno/menu` | Tìm kiếm · Sắp xếp · Thể loại |
| `/p123porno/genres?uri=` | Thể loại · Liên quan (cache 360 s) |
| `/p123porno/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. `displayindex = 58`, `streamproxy = true`.
Chip thể loại trong popup dịch slug Nga → nhãn Việt (map `CatsFallback`); tag/diễn viên
tên Nga **bỏ khỏi popup** để tránh Cyrillic.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| list / mới nhất | `/latest-updates/` ; `/{N}/` |
| sort | `/top-rated/` · `/most-popular/` (path, `?sort_by=` bị bỏ qua) |
| category | `/categories/{slug}/` ; `/{N}/` (+ `?sort_by=rating\|video_viewed`) |
| search | `/search/{q}/` ; `/{N}/` |
| detail | `/video/<id>` (không slash cuối) |

- Card: `<div class="item  ...">` →
  `<a href=".../video/<id>" title="TÊN">` →
  `<img data-original=".../contents/videos_screenshots/.../280x210/1.jpg" alt="TÊN">`
  + `<strong class="title">TÊN</strong>` + `<div class="duration">20:02</div>`.
  **Site không in quality chữ** trên card → `quality = null`.
- Phân trang: KVS in tổng trang trong `class="last"`. `Pages()` đọc số này.
  Trang vượt cuối trả 200 với 0 card.
- Detail: `h1` là tên (trang **không in thời lượng** → `time = null`); 2 block
  `<span>Категории:</span>` → link `/categories/<slug>`, `<span>Теги:</span>` →
  link `/tags/<slug>` (tag Nga, bỏ khỏi popup).
- Related: `id="list_videos_related_videos_items"` → cùng khung card (10 card).
- Stream: JS `video_url: '.../get_file/1/<hash>/8000/<id>/<id>.mp4/?v-acctoken=...'`
  → chuẩn hoá `.mp4/?` → `.mp4?`. `get_file` **302** sang
  `*.pornozw.com/remote_control.php`, **206 `video/mp4`, không cần Referer**,
  1 quality `qualitys = {"auto": ...}`.
  Nhưng player Android **không theo được redirect** này (log "no supported source")
  → **`streamproxy = true`** để Lampac fetch/serve qua `/proxy/`. `auto` = bản duy nhất.

## Verify (2026-12-04)

API: home 30/`tp=38` · pg2 30 · sort rating/video_viewed 30 · category `analnoe`
30/`tp=6` · search `русские` 20/`tp=18` + pg2 20 · vidosik 1 quality `auto` +
recomends 10 · genres 2 nhóm (Thể loại 3 chip / Liên quan 1 chip) · rel 10/`tp=1`,
rel&pg2 0 · menu 4 dòng / 0 CJK-Cyrillic · `popup.sh p123porno` **PASS** ·
`check.sh` 0 error.

UI **click thật** (link trực tiếp `?url=.../p123porno&title=P123porno&component=sisi_view_lampac&page=1`
qua Chrome headful + Playwright): home render 30 card → click card đầu → detail mở →
`<video>` **`readyState=4`, `currentTime` 4.84→12.87 (đang chạy), 640×480, err=null**,
src `http://127.0.0.1:9118/proxy/s65P1nQK...` → **PHÁT ĐƯỢC trong app UI**.

Lưu ý `play.sh`: SMOKE có thể báo FAIL `rc=124` vì file lớn + redirect
`*.pornozw.com` khởi động chậm vượt budget 30 s của tool; browser decode qua
`/proxy/` thì chạy bình thường → stream thật phát được.
