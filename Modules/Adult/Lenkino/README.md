# Lenkino (`/lenkino`)

Nguồn: `https://wes.lenkino.adult` — KVS tube (RU), HTML server-side, ~36–41 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/lenkino.yaml`
(yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/lenkino` | list `Mới nhất`, `?pg=N` |
| `/lenkino?sort=top-porno\|hot-porno` | sắp xếp toàn site (`Mới nhất` = mặc định) |
| `/lenkino?c=<slug>` | thể loại; thêm `&sort=top` (bản `-top`), `&pg=N` |
| `/lenkino?search=<q>` | tìm kiếm, `&pg=N` |
| `/lenkino?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/lenkino/menu` | Tìm kiếm · Sắp xếp (3) · Thể loại (động, **một** mục) |
| `/lenkino/genres?uri=` | Diễn viên · Thể loại · Liên quan (cache 360 s) |
| `/lenkino/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. Thể loại lấy từ danh sách tĩnh tiếng Việt (114 slug);
tên diễn viên Nga trong popup được chuyển sang dạng slug Latinh.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/`, page N: `/page/{N}` |
| sort | `/{sort}/page/{N}` (vd `/top-porno/page/1`) |
| category | `/<slug>/page/{N}` |
| catsort | `/<slug>-top/page/{N}` |
| search | `/search/{q}/page/{N}` (q nối `-`) |
| detail | `/<id>` (href card là `www.lenkino.adult/<id>`, vẫn tải được qua `wes.`) |

- `Pages()` đọc `<span class="pgn-num">1 / 2273</span>` → lấy số sau `/`.
- `/2257` là trang 18 U.S.C., **không** phải video → `DetailUrl` từ chối.

## Parse

- Card: `<div class="item">` → `<a href="https://www.lenkino.adult/<id>" class="len_pucl">`,
  `<div class="itm-tit">TÊN</div>`, `img[data-srcset]` (fallback `src`),
  `div.itm-dur` (vd `28:02`). Site **không in quality chữ** → `quality = null`.
- Detail: `div.vid-cat` (thể loại) + `div.vid-mdl` (diễn viên) → popup
  **Diễn viên + Thể loại**. Related trong `id="list_videos_related_videos"`.

## Stream (đo 2026-12-04)

- `video_url_text: '480p'` + `video_url: '…'`, `video_alt_url_text: '720p'`
  + `video_alt_url: '…'` → `qualitys = {480p, 720p, auto}` (`auto` = 720p).
- Tải trực tiếp **200 video/mp4, không cần Referer** ⇒ `streamproxy=false`, không cần Chromium.
- `play.sh` decode h264 854x480 OK (5s đầu/cuối).

## Verify (2026-12-04)

home 41/`tp=2273` · pg2 36 (12 card lặp do site tự lặp) · sort top-porno/hot-porno 36/`tp=2273`
(19 trùng giữa 2 thứ tự, site) · cat anal-porno 36/`tp=302` + pg2 36 (2 card lặp do site) ·
catsort anal-porno-top 36 · search milf 12/`tp=82` + pg2 12 (0 trùng) · uri rác → home
(không 500) · genres 3 nhóm (Diễn viên 2 · Thể loại 13 · Liên quan) · rel 12/`tp=1`, pg2 rỗng ·
menu 7 dòng / 114 thể loại / 0 CJK-Cyrillic · `popup.sh lenkino` **PASS** ·
`play.sh` **PHÁT ĐƯỢC** (h264 854x480, decode 5s đầu/cuối OK) · `check.sh` 0 error,
đã deploy + `nrestart`. `lenkino.yaml` → `enable:false`.
