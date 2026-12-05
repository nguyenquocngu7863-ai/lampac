# Pornobriz

Tube Nga, HTML server-side, UTF-8. Port tay cho Lampac NextGen — không qua NextHUB
(`sites/pornobriz.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://pornobriz.com` |
| Ảnh | `/content/screen/...` (cùng host) |
| Stream | `video_full_hd|video_hd|video_hq|video_lq/<slug>.mp4` → **302** `s11.idcdn.top/...` |

## URL

| loại | dạng |
|---|---|
| home | `/` · trang N: `/page{N}/` |
| đánh giá cao | `/top/` · `/top/page{N}/` |
| phổ biến | `/best/` · `/best/page{N}/` |
| thể loại | `/<slug>/` · `/<slug>/page{N}/` |
| tìm kiếm | **POST** `/search/` body `query=<q>` (GET `/search/<q>/` trả 0 kết quả) |
| detail | `/video/<slug>/` |
| player | `/embed/<slug>/` |

⚠️ `/top/page1/` và `/best/page1/` bị site trả về trang chủ → trang 1 phải dùng `/top/`, `/best/`.
Search chỉ khớp từ khoá **tiếng Nga** (`блондинка` ra 29 item, `anal/milf` ra 0) và không có
phân trang (`total_pages = 1`).

## Card

```html
<div class="thumb_main">
  <a href="/video/<slug>/" rel="bookmark">
    <video data-preview="...">
    <img src="..." data-original="/content/screen/77/48988_11.jpg" alt="TÊN">
    <div class="t-hd">FULL HD</div><div class="duration">47:03</div>
    <div class="th-title">TÊN</div>
```

**42 card/trang**. `data-original` là path tương đối → ghép host. `t-hd` = `FULL HD` → `quality
= "1080p"`. Item có `json = true`.

## Stream

`/embed/<slug>/` chứa 4 thẻ:

```html
<source src=".../video_full_hd/<slug>.mp4" type="video/mp4" size="1080">
<source src=".../video_hd/<slug>.mp4"      type="video/mp4" size="720">
<source src=".../video_hq/<slug>.mp4"      type="video/mp4" size="480">
<source src=".../video_lq/<slug>.mp4"      type="video/mp4" size="240">
```

→ `qualitys = 1080p, 720p, 480p, 240p, auto` (auto = 1080p). Mỗi URL **302** sang `idcdn.top`
nên `streamproxy = true` (`qualitys` trả `/proxy/...`).

## Popup (long-press)

- **Thể loại**: `<div class="full-category">Категории:</div>` (block `Теги:` bị loại) → dịch slug
  qua `CatsFallback` 72 mục khớp menu.
- **Liên quan**: khối `floats clearfix related` → `?rel=<uri>` với `plain: true`.

## Đo (2026-12-05)

| phép đo | kết quả |
|---|---|
| `/pornobriz` | 42 item · `tp=342` · 1.1 s |
| `?pg=2` | 42 item khác trang 1 |
| `?sort=top` / `?sort=best` | 42 item, thứ tự khác hẳn home |
| `?c=asian` | 42 item · `tp=9` |
| `?search=блондинка` | 29 item · `tp=1` |
| `/vidosik` | `1080p, 720p, 480p, 240p, auto` · 9 recomends |
| `/genres` | 2 nhóm (Thể loại 10 chip · Liên quan 1) |
| `?rel=` | 9 item · `tp=1` |
| `popup.sh pornobriz` | **PASS** |
| `splay pornobriz` | **PLAYER DECODE DUOC** — `rs=4`, `err=null` (ảnh intro "Family Strokes") |
| `check.sh` | 0 error |

**User test app 2026-12-05: PHÁT ĐƯỢC ✅.**

`PLAYER DECODE DUOC` là mức agent tự đo. "Phát được" trên máy user vẫn cần user xác nhận.
