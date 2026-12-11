# SunPorno

Tube HTML server-side (KVS, không cần Chrome). Host: `https://www.sunporno.com`,
alias SISI `sunporno`, `displayindex = 214`.

## Route

| route | việc |
|---|---|
| `/sunporno` | list (home/trending, sort, tag, search) + menu |
| `/sunporno/vidosik?uri=` | quality MP4 (acctoken hạn ngắn) + recommends |
| `/sunporno/genres?uri=` | popup long-press: nhóm "Thể loại" + "Liên quan" |
| `/sunporno?rel=<uri>` | list video liên quan (`total_pages: 1`, `pg=2` rỗng) |

`uri` = `/v/<id>/<slug>/` (lấy từ `bookmark.href` của card).

## URL / SORT / FILTER (đo 2026-12-11)

- **Home**: KHÔNG dùng `/` (trang landing chỉ có 9 item). Dùng `/trending/<pg>/` → 80 item/trang.
- **SORT** (mỗi kiểu 1 path riêng): `/trending/<pg>/`, `/top-rated/<pg>/`.
- **TAG**: `/tags/<slug>/<pg>/` — menu lấy 30 tag phổ biến từ khối `tags-cloud-box` của home.
- **SEARCH**: `/s/<slug>//` (không phải `/search/`; `/search/<q>/` 301 qua `/s/<q>/` rồi có thể
  301 tiếp sang `/tags/<q>/` nếu trùng tên tag). Site **không phân trang search** (41 item cố định)
  → `total_pages = 1`. Nếu `/s/<q>/` rỗng, controller thử thẳng `/tags/<q>/`.
- **PAGINATION**: đọc số lớn nhất của `/(trending|top-rated|tags/<slug>)/<n>/` trong pager.

## Card

`<a class="item" href=".../v/<id>/<slug>/" title="...">` (trang home bọc trong
`<div class="item">`) + `<div class="video-title">`, `<img src=".../320x180/1.jpg">`,
`<div class="duration">`. Parser quét anchor `/v/<id>/` trong khối `class="list-videos"`
để chấp cả 2 kiểu.

## Stream

KVS flashvars: `video_url` (480p), `video_alt_url` (720p — thường là `/?login`, **bỏ** nếu
không chứa `.mp4`).

**Referer là bẫy**: cùng một URL mp4

| Referer | kết quả |
|---|---|
| không có | 206 `video/mp4` |
| `https://www.sunporno.com/` | 206 |
| `http://127.0.0.1:9118/` (player Chrome) | **403** |

⇒ phải để Lampac tải hộ: `vidosik` trả qua `OnResult` (HostStreamProxy) và `headers_stream`
**không** gửi Referer. Trả `Json(new { qualitys })` sẽ khiến player Chrome 403 → `Format error`.

## Verify (2026-12-11)

- `/sunporno` 80 item, `total_pages=873`; `/sunporno?sort=top-rated` 80; `?c=tag:milf` 80;
  `?search=test` 41; `?search=milf` 80 (fallback tag); `?pg=2` khác trang 1.
- `vidosik` → `{480p: /proxy/...}`; ffprobe qua proxy: h264 480x240 + aac.
- Player: Chrome thật (`Lampa.Player.play`) decode được (readyState 4, currentTime 4.4 s)
  nhưng **cold start ~15–20 s** vì CDN origin chỉ ~300 KB/s. `splay` (chờ 10 s) vì thế báo
  FAIL — không phải lỗi module; `popup.sh sunporno` PASS (home 80, genres 2 nhóm/8 chip, rel 9).
