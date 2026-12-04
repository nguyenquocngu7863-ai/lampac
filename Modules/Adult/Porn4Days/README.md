# Porn4Days (`/porn4days`)

Nguồn: `https://porn4days.pw` — tube (EN), HTML server-side, card
`div.card.video-card`. Module tự làm (nhóm A tĩnh), port từ
`Modules/NextHUB/sites/porn4days.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/porn4days` | Mới nhất (`/newest/page{N}/`) |
| `/porn4days?sort=popular` | `Phổ biến` (`/popullar/page{N}/` — tên thật trên site) |
| `/porn4days?c=<term>` | thể loại / hãng phim (`/search/page{N}/?s=<term>`) |
| `/porn4days?search=<q>` | tìm kiếm (`/search/page{N}/?s=<q>`) |
| `/porn4days?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/porn4days/menu` | Tìm kiếm · Sắp xếp · Thể loại · Hãng phim |
| `/porn4days/genres?uri=` | Diễn viên · Thẻ · Liên quan (cache 360 s) |
| `/porn4days/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. Đang tìm kiếm → menu chỉ còn "Tìm kiếm".
Đang ở thể loại/hãng phim → bỏ dòng "Sắp xếp".

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| newest | `/newest/page{N}/` |
| popular | `/popullar/page{N}/` |
| category / studio / search | `/search/page{N}/?s=<term>` (q nối `+`) |
| detail | `/video/<slug>` |

- Phân trang: `<ul class="pagination">` với `a.page-link` (số), trang cuối là
  `a.page-link` tới `/newest/page3312/`. `Pages()` lấy số lớn nhất trong block
  `.pagination` (đo: newest `3312`, popular `1561`, `?s=milf` `417`, `?s=Anal` `469`).
- Trang vượt cuối → 404; Controller trả **200 rỗng** (`count=0`) để client dừng.
- Trang có `<base href="/" />` nên href/img tương đối tính từ root
  (`../img3/x.jpg` → `/img3/x.jpg`, `video/<slug>` → `/video/<slug>`).

## Parse

- Card: `<div class='card video-card ...'>`
  → `a[href='video/<slug>']`, tiêu đề `a.theme-link`, `img[src]`,
  `video.hover-trailer[src]` (preview mp4), thời lượng `span.video-badge.right`
  (vd `32:37`), studio `span.video-badge.left`.
- Site **không in** nhãn chất lượng dạng chữ trên card → `quality = null`.
- Detail: JSON-LD `"contentUrl": "https://video.amateur4days.com/hls/local/<hash>/playlist.m3u8"`.
- Detail info: `Pornstars` (`search/?s=<Name>`), `Tags` (`search/?s=<Name>`). Parser cắt
  đúng ranh giới row (tới label `fw-bold">` kế tiếp) — nếu lấy cửa sổ cố định sẽ tràn
  sang khối `Tags` và chip category bị gắn nhầm nhóm **Diễn viên**. Related sau marker `Related Movies`.

## Stream (đo 2026-12-04)

- `contentUrl` là **m3u8 trực tiếp** trên `video.amateur4days.com`, segment tương đối
  (`segment_00000.ts`). Tải **200 không cần Referer** ⇒ `streamproxy = false`.
- (Một số video có thêm server Streamtape/Dood ở biến `SERVER3_URL`/`SERVER4_URL`,
  nhưng `contentUrl` luôn có → dùng m3u8 trực tiếp, không cần iframe.)
- `play.sh` decode h264 854x480 OK (5 s đầu/cuối).

## Verify (2026-12-04)

home 24/`tp=3312` · pg2 24/`tp=3312` (0 trùng) · popular 24/`tp=1561` + pg2 ·
category `Anal` 24/`tp=469` + pg2 · `Big Ass` 24/`tp=1995` · search milf 24/`tp=417`
+ pg2 (0 trùng) · sort rác → home · trang vượt cuối `pg=99999` → 200 rỗng ·
detail 1 video (time `32:37`, quality `null`) · vidosik `auto` (m3u8) · genres
3 nhóm (Diễn viên 3 · Thẻ 4 · Liên quan 1) · rel 8/`tp=1`, pg2 rỗng ·
uri rác → 503 (không 500) · menu 4 dòng / 0 CJK-Cyrillic · `popup.sh porn4days`
**PASS** · `play.sh` **PHÁT ĐƯỢC** (h264 854x480) · `check.sh` 0 error, đã deploy
+ `nrestart`. `porn4days.yaml` → `enable:false`.
