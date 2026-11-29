# Cases — bằng chứng đo sort theo từng site

Ghi theo mẫu: **site · ngày · context · tham số · total trước/sau · thứ tự · kết luận**.
Thiếu bằng chứng = chưa được viết dòng 2.

## SexVietop (`sexvietop.com`) — 2026-11-11

Trang chủ (`/`), size 24/page, SSR thuần. Không có UI sort trong HTML/JS.

| context | tham số | total/set | id 5 đầu | kết luận |
|---|---|---|---|---|
| home `/` | (không) | 24 / 417 trang | (mới nhất) | baseline |
| home `/` | `?sort=views` | **y hệt** | y hệt | **bỏ qua (no-op)** |
| home `/` | `?sort_by=views` | y hệt | y hệt | bỏ qua |
| home `/` | `?order=views` | y hệt | y hệt | bỏ qua |
| home `/` | `?sort=-id` | y hệt | y hệt | bỏ qua |
| category `/the-loai/tu-quay` | (không) | 24 / 102 trang | A,B,C | baseline |
| category `/the-loai/tu-quay` | `?sort=views` | **24 khác biệt (0 trùng)**, stable, paginator `?sort=views&page=2` | X,Y,Z | **FILTER** (tập "xem nhiều", không phải reorder) |

**Kết luận: site KHÔNG có sort thật.** Dòng 2 menu bỏ hẳn (module `SexVietop` đã
comment bằng chứng trong `SxvtTo.Uri`). Bộ lọc "Xem nhiều" (`?sort=views` chỉ có ở
category) đặt ở dòng 3 (submenu của thể loại đang mở), không phải dòng 2. Search
đúng là path `/tim-kiem/<slug>` (slug hoá dấu); `?k=`/`?s=` đều trả 404.

## Manko (`manko.fun` / API `healertanker.com`) — 2026-11-06

Context `genre=Creampie` (baseline 98.739 phim), size 4–5:

| tham số | total | id (5 đầu) | kết luận |
|---|---|---|---|
| (không) | 98.739 | ABF-398, DLDSS-572, FAYS-018, IENF-465 | baseline (mới nhất) |
| `sort=-1` | 98.739 | y hệt | **bỏ qua** |
| `sort=rating` | 98.739 | y hệt | bỏ qua |
| `sort_by=rating` | 98.739 | y hệt | bỏ qua |
| `order=rating` | 98.739 | y hệt | bỏ qua |
| `order=-1` | 98.739 | y hệt | bỏ qua |
| `order_by=rather` | 98.739 | y hệt | bỏ qua |
| `most_viewed=true` | 98.739 | y hệt | bỏ qua |
| `most_popular=true` | **15.018** | ABF-398, DLDSS-572, IENF-465 | **FILTER** |
| `top_rated=true` | **7.477** | GVH-887, PPPE-449, START-617 | **FILTER** |
| `best=true` | **4.068** | SUJI-318, SUJI-319, PRED-898 | **FILTER** |

Context `keyword=ABF` (688): `most_popular` → 310, `top_rated` → 178,
`subtitle_link` → 209, `subtitle_link.VI` → 33 ⇒ đều là filter.

Context `country=MOODYZ` (7.385): `most_popular` → 1.769, `top_rated` → 1.562,
`subtitle_link` → 2.459 ⇒ filter.

**Kết luận: site KHÔNG có sort.** Dòng 2 bỏ hẳn; các listing mode nằm ở dòng 3
“Danh sách” (`new/popular/top_rated/subtitle/random/censored/uncensored`).
`video_duration` chỉ có ở `swx/movie/detail/<id>` (đơn vị phút), list API không trả
(đã thử `fields=/select=/include=/extend=video_duration`) ⇒ thumb không có badge thời lượng.

## Javtiful (`javtiful.com`) — đo 2026-10-06

- `/vn/videos|/vn/censored|/vn/uncensored|/vn/reducing-mosaic`: `popular`,
  `popular_today|week|month`, `most_viewed`, `most_liked` → **6/6 đổi list (SORT/filter
  theo site, dùng được ở dòng 2)**.
- `/vn/category/*`, `/vn/channel/*`, `/vn/javmost` → chỉ `popular` sống.
- `/vn/foryou` (home), `/vn/search?q=` → **không sort được** (trang 1 + 2 y hệt).
- Loại: `added_week`, `added_month` (trùng trang 1 & 2), `added_today` (**12/21
  category rỗng → 503**), `popular_week`/`most_viewed` khi nav global trỏ sang
  `/vn/videos?sort=...` (thành no-op khi append).

## MissAV (`missav.ws` / `dmNN`) — đo 2026-10-06

- `views`: đổi list ở **mọi** context đã đo.
- `released_at`: sống trên `dm301`/`dm539`/`search`; **chết** trên home
  (`dm635/vi/release`, sequence y hệt trang 1 + 2) và 726 genre `/dmNN/en/genres/*`.
- `search` + `released_at` = **cùng set 12 phim, khác thứ tự** ⇒ phải so sequence.

## SupJav (`supjav.com`) — PAUSED, chỉ ghi lại phép đo cũ

- `category/*`: `sort=views|week|month` đổi list.
- `popular`: `sort=day|week|month` đổi list.
- `?s=ssis&sort=views|week` == `?s=ssis` (cả trang 2) ⇒ **search không có dòng 2**.

## Block tĩnh — luôn bỏ qua `?sort_by=` (đo 2026-11-02)

| context | site | quan sát |
|---|---|---|
| feed người đăng | 85po `/en/members/<id>/` | block `uploaded_videos` không có sort trong HTML |
| **`?rel=` Video liên quan** | 85po · MissAV · Av123 | query sort bị bỏ qua |
| row trang chủ | XNhau `?sh=hot|hay|watching` | path `clip-sex-*` nuốt `?sort_by=` |

⇒ menu của các context này = dòng 1 + taxonomy, **không dòng 2**.

## Eporner (`www.eporner.com`) — đo 2026-11-06

URL sort KHÁC nhau theo từng context (không dùng chung 1 form):

| context | form URL | sort sống | ghi chú đo |
|---|---|---|---|
| home (`/`) | `/<sort>/`, trang: `/<pg>/<sort>/` | `most-viewed`, `top-rated`, `longest`, `shortest` | h1 đổi: "Most Viewed / Top Rated / Longest / Shortest Porn Videos" |
| category (`?c=`) | `/cat/<slug>/SORT-<sort>/<pg>/` | `top-weekly`, `most-viewed`, `top-rated`, `longest` | `SORT-shortest` bị bỏ qua (h1 vẫn "Blowjob Porn Videos"); `SORT-top-monthly` cũng no-op |
| tag (`?t=`) | `/tag/<slug>/<pg>/<sort>/` (pg TRƯỚC sort) | `top-weekly`, `most-viewed`, `top-rated`, `longest`, `shortest` | `top-monthly` no-op (h1 giữ nguyên) |
| search (`/search/<q>/`) | — | **không** | "threesome ni jacky": 20 kết quả → `/search/<q>/most-viewed/` còn **1** ⇒ sort biến thành filter ⇒ bỏ dòng 2 |
| `?rel=` | — | **không** | block `relateddiv` tĩnh của trang detail |

Bằng chứng: cat blowjob `n=63` cả trước/sau sort, h1 đổi, sequence đổi; page 2 giữ sort
(`/cat/blowjob/SORT-most-viewed/2/`). Ứng viên sai: `SORT-shortest` (cat),
`top-monthly` (cat+tag), mọi sort ở search. Lưu ý `/cat/<slug>/most-viewed/` KHÔNG phải
sort (thiếu prefix `SORT-`) — trang trả về vẫn là "Most recent".

## JavBangers (`www.javbangers.com`, KVS) — đo 2026-11-24

Sort đo bằng sha1 sequence id (HTML **không** có `total`), mỗi context một base:

| context | base | `duration` | `video_viewed` / `rating` | kết luận |
|---|---|---|---|---|
| **home `/`** (row *New Videos*) | `9627d496` | `58b905de` (1587:20 > 1504:38 > 740:35) | `2633a39d` / rating `fd519a8e` | **sort thật → dòng 2** |
| `/latest-updates/` (listing "Latest", cùng nội dung) | `f08c292c` | `f08c292c` y hệt | y hệt | **no-op → không dòng 2** |
| `/members/13/` | `0c741a14` | `0c741a14` | — | **no-op → không dòng 2** |
| `/categories/creampie/` | `4b5a2d07` | `73f82883` (740:35 > 506:56 > 482:09 > 458:12, trang 2 tiếp 305:34 > 303:58) | views giảm dần thật (566 131 > 293 693 > 247 065) | **sort thật** |
| `/models/yi-yuna/` | `9fb20b0b` | `2edcf9a6` (29:14 > 22:39 > 19:38) | — | **sort thật** |
| `/search/?q=japan` | `535ab69b` | `8a32933d` | — | **sort thật** (nhưng search chỉ 1 trang) |

⇒ Whitelist `""` / `video_viewed` / `rating` / `duration`; dòng 2 hiện ở **home `/`** · category · model · search
(không ở member, không ở `/latest-updates/`).
**Bẫy**: home KVS và `/latest-updates/` cùng nội dung nhưng khác sort — đo nhầm đường là kết luận sai.
Trang ≥2 của home đã sort: `/?sort_by=<s>&from=0N` (không phải `/latest-updates/N/`).
Bẫy: sort phải áp **sau** `ClampSort` và nằm trong cache key (`javbangers:v2:`), nếu không app cache
nhầm danh sách của sort khác.
