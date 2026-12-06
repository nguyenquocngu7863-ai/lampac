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

## Verify (2026-12-06)

- `csc/check.sh` 0 error.
- `/sexphim?json=true` 24 item / 2408 pages.
- `vidosik` -> 1 quality `HLS` + 10 recomends.
- `splay sexphim`: readyState 4, duration 259 s, err null.
