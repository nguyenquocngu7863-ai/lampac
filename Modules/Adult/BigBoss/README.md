# BigBoss (`/bigboss`)

Nguồn: `https://bigboss.video` — KVS/Porntex tube (Nga), HTML server-side, ~44 card/trang.
Module tự làm (nhóm A tĩnh), port từ `Modules/NextHUB/sites/bigboss.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/bigboss` | list `latest`, `?pg=N`, `?c=<slug>`, `?search=<q>`, `?list=latest\|popular` |
| `/bigboss?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/bigboss/menu` | Tìm kiếm · Danh sách (2) · Thể loại (động, **một** mục) |
| `/bigboss/genres?uri=` | Thể loại · Liên quan (cache 360 s) |
| `/bigboss/vidosik?uri=` | `{qualitys, qualitys_proxy, headers_stream, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, site **không có sort** → không dựng dòng "Sắp xếp".

## URL thật (đo 2026-12-03, KHÁC yaml cũ)

| mục | URL |
|---|---|
| latest | `/latest/`, page N: `/latest/page-{N}.html` (`tp=744`) |
| popular | `/videos/popular.html`, page N: `/videos/popular_page-{N}.html` (`tp=744`) |
| category | `/{slug}.html`, page N: `/category/{slug}_page-{N}.html` (`anal` `tp=147`, `hairy` `tp=744`) |
| search | `/search/{q}/page/{N}/` |

yaml ghi `latest/{page}/` và `category/{cat}_page-{page}.html` là **sai** cho trang 1 → đã dùng
đúng pattern trên. Slug thể loại thật lấy từ nav `./<slug>.html` trong `div.main__filters`
(yaml lệch: `aziatki`→`azians`, `hentai`→`hentay`, `boooobs`→`bigtits`, `orgia`→`group`…).

## Parse

- Card: `div.main__ct-item` → `a.video-unit[href="./video/<id>/"]`, `img.thumb[data-src|src]`,
  title `div.video-unit__caption`, badge `div.video-unit__label` (vd `HD`) → `quality`.
  **Site không in duration** → `time=null` (cấm bịa).
- Thể loại: `div.video__content-categories-gr` (nhóm "Категории:"), link `https://bigboss.video/<slug>.html`.
- Liên quan: `#related-videos-list` (cùng card parser).

## Stream (đo 2026-12-03)

- Detail có `var file = "[HD 720p]./common/getvideo/video.mp4?q=720&... or ...,[SD 360p]..."`.
  Parser đọc `var file`, regex `\[(<label>)\]\.?/?((?:common/getvideo/)[^,\s"']+)` → quality `720p`/`360p`.
  **Lưu ý:** sau `]` có `./` — regex cũ thiếu `\.?/ ?` nên trượt hết quality (gây 503 `stream_links`).
- `getvideo` 302 → `cdn*.vids69.com`, CDN cần Referer/Origin trang site → `streamproxy=true` +
  `headers_stream` Referer/Origin để Lampac proxy theo. HTTP thường (.NET) theo redirect được (206).
- `ResolveStreamAsync` giữ nguyên link `getvideo` (proxy tự follow 302); không cần Chromium.

## Verify (2026-12-03)

home 44/`tp=744` · pg2 44 khác trang · `?list=popular` 44/`tp=744` · cat anal 44/`tp=147` ·
search milf 48/`tp=1` · genres 2 nhóm/4 chip · rel 8/`tp=1` · menu 0 CJK/Cyrillic ·
uri rác/host lạ → rỗng (không 500) · `popup.sh bigboss` **PASS** ·
`play.sh` → cdn*.vids69.com **PHÁT ĐƯỢC** (h264 1280x720, 206 video/mp4 257 MB, decode 5 s đầu+cuối) ·
`check.sh` 0 error.
