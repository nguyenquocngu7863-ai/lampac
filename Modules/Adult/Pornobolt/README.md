# Pornobolt

Tube Nga (template riêng kiểu DLE, HTML server-side, UTF-8). Port tay cho Lampac NextGen, nhánh
"Site Nga mới", không qua NextHUB (`sites/pornobolt.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://ru.pornobolt.li` |
| Ảnh CDN | `https://pbcdn.tv/pornobolt-kartinki/...` |
| Stream | `/videofile/<token>?exp&sig` → **302** `cachestream.net/.../*.mp4` (206) |

## URL

| loại | dạng |
|---|---|
| home | `/` · trang N: `/{N}` |
| sắp xếp phổ biến | `/?sort=mv` · `/{N}?sort=mv` |
| thể loại | `/<slug>/1` … `/<slug>/{N}` (top-level, **không** `/categories/<slug>/`) |
| tìm kiếm | `/search/<q>/{N}` |
| detail | `/video/<slug>.html` |

`Pages()` đọc `class="pagination"` → link cuối (home **800**, `russkoe-porno` 115, search 72).
Sort chỉ có ở top-level; category/search ẩn dòng "Sắp xếp".

## Card

```html
<div class="media-obj widethumb">
  <a href="/video/<slug>.html">
    <div class="thumb-box">
      <img class="tumb-img" src="https://pbcdn.tv/..." data-video="...mp4" alt="TÊN">
      <span class="vid-info duration">15 мин</span>
    </div>
    <p class="video-title">TÊN</p>
  </a>
</div>
```

Trang listing in **42 card/trang**. Site không in nhãn chất lượng → `quality = null`. Duration
dạng `15 мин` → đổi thành `15 phút`. Item có `json = true`.

## Stream

1. `GET /video/<slug>.html`
2. `Playerjs({id:"player_container2", file:"/videofile/<token>?exp=…&sig=…"})` — URL tương đối
3. ghép `SiteHost` → **302** sang `https://cachestream.net/videos_ssd1/.../*.mp4` → `206 video/mp4`

`streamproxy = true`: player Android không theo được redirect 302, nên `qualitys` trả
`/proxy/...`. Chỉ hạ `false` sau khi user test app PASS và xác nhận không redirect.

## Popup (long-press)

- **Thể loại**: `href="/categories">Категории</a>:` rồi danh sách `a.cat-link href="/<slug>"`
  (dịch slug → nhãn Việt qua `CatsFallback` 30 mục, khớp menu; slug lạ fallback Title Case).
- **Liên quan**: khối `id="related_videos"` → `?rel=<uri>` với `plain: true`.

## Đo (2026-12-04)

| phép đo | kết quả |
|---|---|
| `/pornobolt` | 42 item · `tp=800` · 1.1 s |
| `?pg=2` | 42 item khác trang 1 |
| `?sort=mv` / `&pg=2` | 42 / 42 item, thứ tự khác |
| `?c=russkoe-porno` | 42 item · `tp=115` |
| `?search=milf` | 42 item · `tp=72` |
| `/vidosik` | `qualitys = auto` (qua `/proxy/`) · 24 recomends |
| `/genres` | 2 nhóm (Thể loại 5 chip · Liên quan 1) |
| `?rel=` | 24 item · `tp=1`; `rel&pg=2` rỗng |
| `popup.sh pornobolt` | **PASS** (2 nhóm / 6 chip) |
| `splay pornobolt` | **PLAYER DECODE DUOC** — `rs=4`, `t=5.3s`, `d=952`, `err=null` |
| `check.sh` | 0 error |

`PLAYER DECODE DUOC` là mức agent tự đo (player web, ảnh chụp là cảnh phim thật). "Phát được"
trên máy user vẫn cần user xác nhận.
