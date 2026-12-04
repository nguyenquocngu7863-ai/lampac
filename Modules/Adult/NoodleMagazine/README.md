# NoodleMagazine (`/noodlemagazine`)

Nguồn: `https://hot.noodlemagazine.com` — tube (EN/RU), HTML server-side, ~24 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/noodlemagazine.yaml`
(yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/noodlemagazine` | list `Mới nhất`, `?pg=N` |
| `/noodlemagazine?sort=popular` | `Phổ biến` (`popular/week`), `&pg=N` |
| `/noodlemagazine?view=trending` | row trang chủ: `trending`, `explore`, `now`, `recent`, `day`, `week`, `month`; `&pg=N` |
| `/noodlemagazine?search=<q>` | tìm kiếm, `&pg=N` |
| `/noodlemagazine?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/noodlemagazine/menu` | Tìm kiếm · Danh sách (8) · Sắp xếp (2) · Thể loại (20 tag) |
| `/noodlemagazine/genres?uri=` | Thể loại (tag video) + Liên quan (cache 360 s) |
| `/noodlemagazine/vidosik?uri=` | `{qualitys, qualitys_proxy, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, 0 CJK/Cyrillic. Site không có trang danh mục (`/categories` 404) →
dòng **Thể loại** lấy 20 tag Latin in ở header/footer (`div.tags-wrapper a[href^=/video/]`),
bấm vào đi `?search=<tag>`. Trang tag/search có sort riêng qua `?sort=0|1|2`
(0 Mới nhất · 1 Thời lượng · 2 Liên quan) nên dòng Sắp xếp đổi theo ngữ cảnh search.
Dòng **Danh sách** lấy các row thật trên trang chủ (không phải sort): Mới nhất · Thịnh hành
(`/popular/trending`) · Khám phá (`/home?range=explore`) · Đang xem (`/now`) · Gần đây
(`range=recent`) · Hôm nay (`range=day`) · Tuần này (`range=week`) · Tháng này (`range=month`);
`view` **thắng** `sort` (trang range không nhận sort), view lạ → về home.

## URL thật (đo 2026-12-04)

| mục | URL |
|---|---|
| latest | `/`, page N: `/home?p={N}` |
| sort | `/popular/week?p={N}` |
| search | `/video/{q}?p={N}` (q nối `+`) |
| detail | `/watch/<id>` |

- Site dùng nút "Show more" (`div.more[data-page]`), không in tổng số trang.
  `?p=N` vẫn trả đúng trang N khi gọi GET. `Pages()` trả `pg + 1` khi còn nút "next"
  (infinite), và trang vượt cuối trả **200 rỗng** (`count=0`) để client dừng, không 503.
- Catalog home kết thúc khoảng `p≈417` (đo: `p=418` → 0 card).

## Parse

- Card: `<div class="item" data-video-title-base="TÊN">` → `a.item_link[href=/watch/<id>]`,
  `img[data-src]`, `div.i_img[data-trailer_url]`, `div.m_time` (vd `1:52:08`),
  `i.hd_mark` (badge `HD`).
- Detail: `window.playlist = {"sources":[{"file":"…","label":"720"}, …]}`; không in
  thể loại/diễn viên trong info → popup **Thể loại** lấy tag `/video/<slug>` trong khối
  `class="tags-wrapper"` (tag Latin, **lọc bỏ chip Cyrillic/CJK** theo luật menu Việt/Anh)
  + nhóm **Liên quan**.
- Related nằm sau marker `data-i18n="related_videos"`.

## Stream (đo 2026-12-04)

- `sources[]` có `label` `720/480/360/240` → `qualitys = {720p,480p,360p,240p,auto}`
  (`auto` = 720p). URL có escape `\u0026` → `&`.
- Tải trực tiếp **200 video/mp4, không cần Referer** ⇒ `streamproxy=false`, không cần Chromium.
- `play.sh` decode h264 1280x720 OK (5s đầu/cuối).

## Verify (2026-12-04)

home 24/`tp=2` · pg2 24/`tp=3` (0 trùng) · sort popular 24 + pg2 24 · search milf 24 +
pg2 24 (0 trùng) · search `anal compilation` 24 · search `asian` 24 · sort rác → home ·
trang vượt cuối `pg=99999` → 200 rỗng (không 500/503) · genres 2 nhóm (Thể loại 8 + Liên quan) ·
rel 23/`tp=1`, pg2 rỗng · uri rác → 503 (không 500) · menu 4 dòng / 0 CJK-Cyrillic ·
**view** (8): `trending` 24/`tp=2` · `explore` 48/`tp=2` · `now` 24/`tp=2` · `recent` 24/`tp=2` ·
`day` 24/`tp=2` · `week` 24/`tp=2` · `month` 24/`tp=2`; `trending&pg=2` 24/`tp=3` ·
`explore&pg=2` 48/`tp=3` (0 trùng với trending pg2) · `view=rac` → home · view **thắng** sort ·
menu theo view: `Danh sách: Thịnh hành` (sub 8) ·
`popup.sh noodlemagazine` **PASS** · `play.sh` **PHÁT ĐƯỢC** (h264 1280x720, decode 5s đầu/cuối OK) ·
`check.sh` 0 error, đã deploy + `nrestart`. `noodlemagazine.yaml` → `enable:false`.

> **2026-12-04 (popup fix):** genres cache cũ (`noodlemagazine:info:*`) lưu từ code chỉ có
> nhóm "Liên quan" → video đã xem trước đó vẫn trả 1 nhóm dù code mới có Thể loại. Bump key
> `noodlemagazine:info3:*` để bỏ entry cũ. Chip "Thể loại" đổi từ `meta keywords` (tiếng Nga)
> sang tag `/video/<slug>` trong `tags-wrapper` và lọc Cyrillic/CJK → `popup.sh` PASS.
