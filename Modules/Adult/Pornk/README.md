# Pornk (`/pornk`)

Nguồn: `https://ps.pornk.top` — tube (RU), HTML server-side, card `a.preview`.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/pornk.yaml`
(yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/pornk` | Mới nhất (`/latest-updates/`, page `/latest-updates/{N}/`) |
| `/pornk?sort=top-rated` | `Đánh giá cao` (`/top-rated/week/{N}/`) |
| `/pornk?sort=most-popular` | `Phổ biến` (`/most-popular/week/{N}/`) |
| `/pornk?c=<slug>` | thể loại (`/categories/{slug}/`, page `/categories/{slug}/{N}/`) |
| `/pornk?c=<slug>&sort=most-popular` | catsort → `/categories/{slug}/most-viewed/{N}/` (tên thật trên site) |
| `/pornk?c=<slug>&sort=top-rated` | `/categories/{slug}/top-rated/{N}/` |
| `/pornk?search=<q>` | `/search/{q}/{N}/` (q URL-encode, hỗ trợ Cyrillic) |
| `/pornk?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/pornk/menu` | Tìm kiếm · Sắp xếp · Thể loại |
| `/pornk/genres?uri=` | Thể loại · Liên quan (cache 360 s) |
| `/pornk/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. Chip thể loại trong popup được dịch sang
tiếng Việt (map slug → nhãn), slug lạ thì bỏ gạch (Latin), không để chữ Nga.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/latest-updates/` ; `/latest-updates/{N}/` |
| top-rated | `/top-rated/week/{N}/` |
| most-popular | `/most-popular/week/{N}/` |
| category | `/categories/{slug}/` ; `/categories/{slug}/{N}/` |
| catsort | `/categories/{slug}/most-viewed/{N}/` (most-popular), `/categories/{slug}/top-rated/{N}/` |
| search | `/search/{q}/{N}/` |
| detail | `/video/<id>` (không slash cuối) |

- Phân trang: `<div class="paginator">` với `<a ... class="paginator-next">`.
  Site **không in** `paginator-last` (chỉ next + các số). `Pages()` trả `pg+1`
  khi còn `paginator-next` `<a>`, ngược lại `pg`.
- Trang vượt cuối site trả fallback trang 1 (không 404) nên không thể phát hiện
  ranh giới; giữ hành vi `pg+1` như NoodleMagazine.

## Parse

- Card: `<a href="/video/<id>" class="preview">`
  → `<img src="/contents/videos_screenshots/...jpg" alt="TEN" class="preview-image">`
  (path **tương đối** → `Img()` ghép `SiteHost` trước khi đưa vào `/proxyimg/`; nếu để
  tương đối thì Core fetch URL tương đối → 404, ảnh hỏng),
  tiêu đề `span.preview-title > em`, thời lượng `span.preview-duration` (vd `17:43`),
  rating `span.preview-rating` (`80%`).
- Site **không in** nhãn chất lượng dạng chữ trên card → `quality = null`.
- Detail: Playerjs `'file': '[480p]/get_file/1/<hash>/..._480p.mp4,[720p]/get_file/1/<hash2>/..._720p.mp4'`
  → parse từng `[<q>]/get_file/...mp4` thành URL tuyệt đối.
- Detail info: `div.video-categories` (`/categories/<slug>/`). Không có
  pornstars/models/studios. Related sau marker `id="related_videos"`.

## Stream (đo 2026-12-04)

- `get_file/.../_480p.mp4` và `_720p.mp4` **302 → mp4 trực tiếp** trên CDN
  (`application/mp4`, vd 108 MB / 241 MB), tải **200 không cần Referer**.
- Vì vậy trả URL mp4 trực tiếp, `streamproxy = false`; `auto` = 720p.
- (480p và 720p có hash ký khác nhau trong danh sách `file`, không thay hash
  của nhau được.)
- `play.sh` decode h264 1280x720 OK (5 s đầu/cuối).

## Verify (2026-12-04)

home 24/`tp=2` · pg2 24/`tp=3` (0 trùng) · top-rated 24/`tp=2` ·
most-popular 24/`tp=2` + pg2 · category `krasotki` 24/`tp=2` + pg2 (0 trùng) ·
catsort `krasotki`+most-popular + top-rated OK · search `русские` 24 + pg2 ·
sort rác → home · slug rác → home · detail `/video/17585` (time `17:43`,
quality `null`) · vidosik `480p,720p,auto` (mp4) · genres 2 nhóm
(Thể loại 5 · Liên quan 1) · rel 12/`tp=1`, pg2 rỗng · uri rác → 503 ·
menu 3 dòng / 0 CJK-Cyrillic · `popup.sh pornk` **PASS** · `play.sh`
**PHÁT ĐƯỢC** (h264 1280x720) · `check.sh` 0 error, đã deploy + `nrestart`.
`pornk.yaml` → `enable:false`.

> **2026-12-04 (ảnh hỏng):** user báo "Pornk pass video nhưng lỗi ảnh". `picture` là path
> tương đối nên `/proxyimg/<hash>` trả **404** (Core fetch URL tương đối). Thêm `Img()` ghép
> `SiteHost` (`//` → `https:`, `/` → host + path) và dùng chung cho `picture` + `bookmark.image`;
> bump cache `pornk:*` → `pornk2:*` (list 10', view 30', info 360', rel 180') để bỏ entry cũ.
> Verify: ảnh gốc site 200 `image/jpeg` 28050 B · qua `/proxyimg/` **200 image/jpeg 320x180** ·
> vidosik 3/3 `720p,480p,auto` · `popup.sh pornk` **PASS** (2 nhóm/6 chip · rel 12/`tp=1`).
