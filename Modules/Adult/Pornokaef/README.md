# Pornokaef

Tube Nga, **cùng họ template với `Pornobolt`** (Playerjs `player_container2`), chỉ khác skin và
đường dẫn stream (`/broadkast/`). Port tay cho Lampac NextGen — không qua NextHUB
(`sites/pornokaef.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://pornokaef.com` |
| Ảnh CDN | `https://kaefcdn.net/porno-kaef/...` |
| Stream | `/broadkast/<token>?exp&sig` → **302** CDN mp4 (206) |

## URL

| loại | dạng |
|---|---|
| home | `/` · trang N: `/{N}` |
| hay nhất | `/?po=top` · `/{N}/?po=top` |
| thể loại | `/<slug>/1` … `/<slug>/{N}` |
| tìm kiếm | `/videos/<q>/{N}` |
| detail | `/video/<slug>.html` |

`Pages()` đọc `class="pagination"` (home **303**, `russkie` 78, search 42). Sort chỉ ở top-level.

## Card

```html
<div class="video-container itemized is-wide">
  <a class="thumb" href="/video/<slug>.html">
    <div class="thumb-img">
      <img class="thumb-cover" src="https://kaefcdn.net/..." data-video="...mp4" alt="TÊN">
      <span class="ttime"><svg .../>21 мин</span>
    </div>
    <div class="thumb-title">TÊN</div>
  </a>
</div>
```

**48 card/trang**. Duration `21 мин` → đổi `21 phút`. `quality = null`. Item có `json = true`.

## Stream

1. `GET /video/<slug>.html`
2. `Playerjs({id:"player_container2", file:"/broadkast/<token>?exp=…&sig=…"})` → ghép `SiteHost`
3. **302** sang CDN → `206 video/mp4`

`streamproxy = true` (player Android không theo được redirect).

## Popup (long-press)

- **Thể loại**: block `<span class="v-tags-capt">Категории:</span>` + `a.cat-link href="/<slug>"`
  (dịch qua `CatsFallback` 47 mục, khớp menu; slug lạ fallback Title Case).
- **Liên quan**: `id="related_videos"` → `?rel=<uri>` với `plain: true`.

## Đo (2026-12-05)

| phép đo | kết quả |
|---|---|
| `/pornokaef` | 48 item · `tp=303` · 0.9 s |
| `?pg=2` / `?pg=5` | 48 item mỗi trang, khác trang 1 |
| `?sort=top` | 48 item, thứ tự khác |
| `?c=russkie` | 48 item · `tp=78` |
| `?search=milf` | 48 item · `tp=42` |
| `/vidosik` | `qualitys = auto` (qua `/proxy/`) · 24 recomends |
| `/genres` | 2 nhóm (Thể loại 12 chip · Liên quan 1) |
| `?rel=` | 24 item · `tp=1`; `rel&pg=2` rỗng |
| `popup.sh pornokaef` | **PASS** |
| `splay pornokaef` | **PLAYER DECODE DUOC** — `rs=4`, `err=null` (ảnh cảnh phim thật) |
| `check.sh` | 0 error |

Ghi chú vận hành: lần đầu `?pg=2` trả rỗng do cache 10 phút giữ kết quả của bản code còn dùng
điều kiện parse `media-obj` (copy từ Pornobolt). Sau khi sửa điều kiện sang `video-container`
và đổi khoá cache, trang 2 trả đúng 48 item.

`PLAYER DECODE DUOC` là mức agent tự đo. "Phát được" trên máy user vẫn cần user xác nhận.
