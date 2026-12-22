# SexPorno — sexporno.pics

Module SISI cho tube RU (HTML server-side, UTF-8), port từ `Modules/NextHUB/sites/sexporno.yaml` (yaml `enable: false`).

## URL thật (đo 2026-12-21)

| mục | URL |
|---|---|
| list mới nhất | `/new/` — trang N: `/new/{N}/` (24 card/trang, `total_pages` max ~7) |
| list hay nhất | `/best/` — trang N: `/best/{N}/` (tập phim khác `/new/`) |
| category | `/<slug>/` (popular mặc định) — trang N: `/<slug>/{N}/`; mới: `/<slug>/new/` (pg N: `/<slug>/new/{N}/`) |
| search | `/search/?q=<q>` (1 trang) |
| detail | `/ex/<id>-<ts>.html` (host `sexporno.pics` redirect → mirror `sexporno6.site`/`sexpornoN.site`) |

- **SORT** (đo: `/new/` vs `/best/` khác thứ tự + khác tập phim; trong category `/anal/` vs `/anal/new/` khác thứ tự):
  - Home: `new` = `/new/`, `best` = `/best/`
  - Category: `new` = `/<slug>/new/`, mặc định (popular) = `/<slug>/`
- **Card**: `<div class="thumb-list__item">` → `<a class="video-thumb__container" href="/ex/...">`, `<img src/alt>`, `icon-clock` → `22:01`, badge `em.thumb-overlay.is-hd` → `quality="hd"` (site in badge HD).
- **Phân trang**: `ul.pagination` — đọc max số trang từ link `/{N}/` trong khối `pagination` (7). Trang vượt cuối site trả 200 rỗng / lặp.
- **Taxonomy**: `/categories/` 51 mục (tên Nga) → bảng Việt hoá `CatsFallback` (51 mục, 0 Cyrillic). Popup detail: `a.thumb-tags__tag` (title Nga → `CatTitle`; tag lạ bỏ gạch Latin) + `Смотри еще:` → related (12 card).
- **Stream**: detail `<video class="video-element" src="https://vc.pckcdn.net/video/.../orig.mp4">` — **`vc.pckcdn.net` 302 → `s8/s9.pckcdn.net/...mp4`**. Module **resolve 302** (Range 0-0, client `AllowAutoRedirect=false`) → URL CDN cuối; **`streamproxy=true`** → player app nhận `/proxy/<hash>.mp4` (URL CDN trực tiếp trong Chrome splay hay báo `Format error`).
  - `qualitys = {auto: <cdn-url>}`.
- **Detail mirror**: `sexporno.pics/ex/...` 200 nhưng redirect sang `sexporno6.site`; `DetailUrl` chấp nhận host `sexporno*.pics|site`.

## Verify (2026-12-21)

- `check.sh` 0 error · `nreload SexPorno` 19–21 s · `/sisi` có `/sexporno` (idx 69), 0 trùng.
- home **24 item / tp 7** · `?pg=2` 24 (0 trùng) · `?sort=best` 24 · `?c=anal` 24 · `?c=anal&sort=new` 24 · `?search=milf` 24 / tp 1.
- co card `quality=hd`, `time=22:01`, `bookmark{site,href,image}`.
- `vidosik` `{auto: https://s8.pckcdn.net/...}` → `/proxy/...mp4` · genres 2 nhóm (`Thể loại` 5 chip, `Liên quan` 1) · rel 12 / tp 1.
- menu 3 dòng / 52 subitem / **0 ký tự CJK-Cyrillic**.
- `splay sexporno` **PLAYER DECODE DUOC** (`rs=4`, `t=7.6s`, `d=3516`, `err=null`) — qua `/proxy/`.
