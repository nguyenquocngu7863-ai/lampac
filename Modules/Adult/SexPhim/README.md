# SexPhim

Module Lampac cho `https://www.sexphim.blog` (WordPress, HTML server-side).

## Luu y ve host

- Host **phai co `www.`**: `https://sexphim.blog` tra 502 Bad gateway tu Cloudflare
  (do 2026-12-06), `https://www.sexphim.blog` tra 200.
- Anh poster van nam tren `https://sexphim.blog/...` (apex) va van 200 -> khong rewrite.

## Route

| route | mo ta |
|---|---|
| `GET /sexphim` | danh sach: `search`, `c=the-loai/<slug>` \| `quoc-gia/<slug>`, `pg`, `rel` |
| `GET /sexphim/genres?uri=` | popup: Quoc gia / The loai / The (tu khoa) / Lien quan |
| `GET /sexphim/vidosik?uri=` | qualitys (HLS) + recomends |
| `GET /sexphim/video.m3u8?uri=&q=` | 302 sang streamproxy (manifest da rewrite) |

## Cong thuc site

- list: `/danh-sach/phim-moi?page=N` (24 phim/trang, 2408 trang)
- the loai: `/the-loai/<slug>?page=N` — quoc gia: `/quoc-gia/<slug>?page=N`
- tu khoa: `/tu-khoa/<slug>?page=N`
- tim kiem: `/?search=<kw>` (khong co phan trang)
- detail: `/phim/<slug>`
- card: `<a class="m-block movie-item" href="/phim/..." title="...">` + `<img src="...">`
  (sidebar `list-top-movie-item-vn` cung chua chuoi "movie-item" -> phai doi ca token `m-block`)
- player: `<a class="server" data-type="m3u8" data-link="/storage/m3u8/<slug>/index.m3u8">`
  -> manifest tro thang CDN `p16-oec-sg.ibyteimg.com` (segment `.ts`, khong token).
- popup Quoc gia: lay tu JSON-LD `BreadcrumbList` (quet toan trang se lot menu footer 6 nuoc).

## Site co gi (do 2026-12-06)

- **Sort: KHONG co.** Khong co tham so `?sort=`/`?order=`; 4 tab `Hôm nay / Tuần / Tháng /
  Tất cả` (`data-sx-tab=d1|d7|d30|all`) la **filter thoi gian**, render san 4 pane, khong co
  URL rieng -> khong dua len menu, khong co dong "Sắp xếp" (dung luat: khong sort thi bo dong 2).
- **Tag: co** `/tu-khoa/<slug>` (24 phim/trang, co phan trang) nhung **khong co trang index**
  `/tu-khoa/` (404) nen khong dung duoc submenu "Thẻ"; tag chi lo ra o trang detail ->
  nam trong popup "Thẻ" (moi phim ~29 tag).
- **List toan cuc**: `/danh-sach/phim-moi` (2408 trang) va `/danh-sach/phim-le` (co item) ->
  len menu; `/danh-sach/phim-bo` tra 0 card (chi widget top tuan) -> khong len menu.
- **4 category rong** (site chi in widget top tuan): `the-loai/chau-au`, `the-loai/sexhd`,
  `the-loai/tap-the`, `the-loai/viet-nam-clip` -> da bo khoi menu.

## Verify (2026-12-06)

- `csc/check.sh` 0 error.
- `termux-module-test.sh sexphim --full`: PASS list/pagination/search/category/popup/vidosik/manifest + menu audit 35/35.
- `splay sexphim`: readyState 4, duration 259 s, err null.
