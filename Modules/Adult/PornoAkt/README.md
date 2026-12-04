# PornoAkt

Tube Nga (DLE — DataLife Engine, HTML server-side, UTF-8). Port tay cho Lampac NextGen, nhánh
"Site Nga mới", không qua NextHUB (`sites/pornoakt.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://a.pornoakt.club` |
| Stream | `https://a.pornoakt.club/uploads/files/.../xxx.mp4` (cùng host, 206, **không redirect**) |

## URL

| loại | dạng |
|---|---|
| home | `/` · trang N: `/page/{N}/` |
| thể loại | `/<slug>/` · trang N: `/<slug>/page/{N}/` |
| tìm kiếm | `/index.php?do=search&subaction=search&search_start={(pg-1)*25}&full_search=0&result_from=25&story={q}` |
| detail | `/<id>-<slug>.html` |

Site **không có sort** → không có dòng "Sắp xếp".

`Pages()` đọc `class="navigation"` (link `/page/N/`); search DLE không in link phân trang trong
HTML tĩnh mà dùng `list_submit(N)` — parser vẫn bắt được cả hai dạng.

## Card

```html
<article class="shortstory cf">
  <a href="https://a.pornoakt.club/6366-slug.html" class="short_post post_img">
    <img id="6366" src="/uploads/posts/2026-11/xxx.jpg">
    <div class="video_time">55:41</div>
  </a>
  <div class="short_post_content">
    <h2 class="short_title"><a href="..." title="TÊN">TÊN</a></h2>
```

Ảnh là path tương đối (`/uploads/...`) → ghép `SiteHost`. Site không in nhãn chất lượng →
`quality = null`. Item có `json = true` (thiếu cờ này plugin sisi play thẳng URL `/vidosik`
như file media → "no supported source").

## Stream

1. `GET /<id>-<slug>.html`.
2. `<li data-type="m4v" data-url="https://a.pornoakt.club/uploads/files/...mp4">`.
3. `206 video/mp4` (h264 720×480), **không 30x**.

`streamproxy = true` (luật mặc định 2026-12-04): `qualitys` trả `/proxy/...`; chỉ hạ `false`
sau khi user test app thấy phát được và xác nhận URL không redirect.

## Popup (long-press)

- **Thể loại**: các `<a href="/<slug>/">` sau nhãn `Категория:` trong khối `info-col1` (site
  in nhiều thể loại cách nhau bằng `/`), dịch slug → nhãn Việt qua `CatsFallback` (26 mục, khớp
  menu); slug lạ fallback Title Case.
- **Liên quan**: khối `class="cf related_news_block"` → `?rel=<uri>` với `plain: true`.

## Đo (2026-12-04)

| phép đo | kết quả |
|---|---|
| `/pornoakt` | 24 item · `tp=246` · 1.9 s |
| `?pg=2` | 24 item khác trang 1 |
| `?c=anal` | 24 item · `tp=35` |
| `?c=anal&pg=2` | 24 item khác trang 1 |
| `?search=milf` | 24 item · `tp=2` |
| `?search=milf&pg=2` | 8 item |
| `/vidosik` | `qualitys = auto` (qua `/proxy/`) · 20 recomends |
| `/genres` | 2 nhóm (Thể loại 3 chip · Liên quan 1) |
| `?rel=` | 20 item · `tp=1`; `rel&pg=2` rỗng |
| `popup.sh pornoakt` | **PASS** (2 nhóm / 4 chip) |
| `splay pornoakt` | **PLAYER DECODE DUOC** — `rs=4`, `t=2.4s`, `d=3341`, `err=null` |
| `check.sh` | 0 error |

`PLAYER DECODE DUOC` là mức agent tự đo (player web, ảnh chụp là đoạn disclaimer mở đầu của
phim). "Phát được" trên máy user vẫn cần user xác nhận.
