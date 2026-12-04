# CheckPorno (`/checkporno`)

Nguồn: `https://checkporno.com` — tube Nga (KVS), HTML server-side, card
`div.video.col-12.col-sm-6.col-md-4.col-lg-3`. Module tự làm (nhóm A tĩnh),
site **chưa có trong repo** (nhánh "Site Nga mới", không thuộc NextHUB).

## Route

| route | ghi chú |
|---|---|
| `/checkporno` | Mới nhất (`/videos`, page `?page=N`) |
| `/checkporno?sort=rating` | Đánh giá cao (`/videos?sort=rating`) |
| `/checkporno?sort=video_viewed` | Xem nhiều nhất (`/videos?sort=video_viewed`) |
| `/checkporno?c=<slug>` | thể loại (`/categories/<slug>?page=N`) |
| `/checkporno?search=<q>` | `/search/<q>?page=N` (q URL-encode, Cyrillic OK) |
| `/checkporno?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/checkporno/menu` | Tìm kiếm · Sắp xếp · Thể loại |
| `/checkporno/genres?uri=` | Thể loại · Liên quan (cache 360 s) |
| `/checkporno/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. `displayindex = 57`, `streamproxy = true`.
Chip thể loại trong popup dịch slug Nga → nhãn Việt (map `CatsFallback`); tag/diễn viên
tên Nga **bỏ khỏi popup** để tránh Cyrillic.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| list / mới nhất | `/videos` ; `?page={N}` |
| sort | `/videos?sort=rating` · `/videos?sort=video_viewed` |
| category | `/categories/{slug}` ; `?page={N}` (+ `?sort=`) |
| search | `/search/{q}` ; `?page={N}` |
| detail | `/videos/<slug>` (không slash cuối) |

- Card: `<div class="video col-12 col-sm-6 col-md-4 col-lg-3 ...">` →
  `<a class="preview-wrap ..." href=".../videos/<slug>" title="TÊN">` →
  `<img data-src=".../640x360/2.jpg" alt="TÊN">` + `<div class="duration">20:02</div>`.
  **Site không in quality chữ** trên card → `quality = null`.
- Phân trang: KVS in tổng trang trong nút "Показать еще":
  `data-max-queries="374"`. `Pages()` đọc số này (home 374, category 160, search 98).
  Trang vượt cuối trả 200 với 0 card.
- Detail: `h1` là tên; `itemprop="duration"` = `T20M02S`; block
  `<span class="desc-label"> Категории: </span>` → link `/categories/<slug>`,
  `<span class="desc-label"> Теги: </span>` → link `/tags/<slug>` (tag Nga, bỏ khỏi popup).
- Related: `id="list_videos_related_videos_items"` → cùng khung card (8–10 card).
- Stream: `<source src=".../16776_1080.mp4">` … `_720/_480/_360/_240.mp4`,
  bỏ `_preview.mp4`. URL mp4 `/get_file/2/<hash>/<a>/<b>/<id>_NNN.mp4`, redirect
  sang `chck0.vids69.com/remote_control.php?...` — **206 `video/mp4`, không cần Referer**.
  Nhưng player Android **không theo được redirect** này (log "no supported source")
  → **`streamproxy = true`** để Lampac fetch/serve qua `/proxy/`. `auto` = bản cao nhất.

## Verify (2026-12-04)

home 44/`tp=374` · pg2 44 (0 trùng) · sort rating/video_viewed OK · category
`bolshie-siski` 44/`tp=160` · search `milf` 32/`tp=98` · search `русские` 32/`tp=435` ·
vidosik `1080p,720p,480p,360p,240p,auto` · ffprobe 720p = **h264 1280×720** (1174 s) ·
ffmpeg decode 5 s bản 360p **rc=0** · genres 2 nhóm (Thể loại 6 chip / Liên quan 1) ·
rel 8/`tp=1` · menu 4 dòng / 0 CJK-Cyrillic · `popup.sh checkporno` **PASS** ·
`check.sh` 0 error.

Lưu ý `play.sh`: SMOKE có thể báo FAIL `rc=124` vì file 96–245 MB + redirect
`chck0.vids69.com` khởi động chậm vượt budget 30 s của tool; `ffmpeg` decode 5 s
trực tiếp thì **rc=0** → stream thật phát được.
