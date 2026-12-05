# Pornve

Tube Nga (KVS theme `pornve`), HTML server-side, UTF-8. Port tay cho Lampac NextGen —
không qua NextHUB (`sites/pornve.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://pornve.com` |
| Ảnh | `https://cdn.pornve.com/contents/videos_screenshots/...` (lấy từ `data-webp`) |
| Stream | `/get_file/48/.../<id>.mp4/?v-acctoken=...` → **302** `ve216.pornve.com/remote_control.php?file=...` |

## URL

| loại | dạng |
|---|---|
| home (mới nhất) | `/latest-updates/{pg}/` |
| hay nhất | `/top-rated/all_time/{pg}/` |
| phổ biến | `/most-popular/all_time/{pg}/` |
| thể loại | `/tags/{slug}/` · trang N: `/tags/{slug}/by/latest/{N}/` |
| tìm kiếm | `/search/{q}/{pg}/` |
| diễn viên | `/members/{id}/` · trang N: `/members/{id}/{N}/` |
| detail | `/video/{id}/{slug}/` |

⚠️ Sort **bắt buộc** có `all_time`: `/top-rated/` trần là bộ lọc khác (ít trang, item khác);
`/top-rated/1/` và `/top-rated/all_time/1/` cho cùng kết quả nhưng chỉ bản `all_time` khớp
link phân trang của site. `latest-updates` thì ngược lại — **không** có `all_time`.

## Card

```html
<div class="thumb item ">
  <a href="https://pornve.com/video/144899/<slug>/" title="TÊN">
    <div class="img-holder">
      <img src="..." data-webp="..." alt="TÊN" data-preview="...">
      <div class="item-bottom"><div class="time">15:32</div></div>
    </div>
    <div class="title">TÊN</div>
```

## Stream

`detail` có 2 biến JS:

```js
video_url      = '...144899.mp4/?v-acctoken=...';       video_url_text     = '480p';
video_alt_url  = '...144899_720p.mp4/?v-acctoken=...';  video_alt_url_text = '720p';
```

Cả hai **302** sang `remote_control.php` ⇒ `streamproxy = true` (Lampac fetch/serve qua
`/proxy/`). `auto` = 720p nếu có.

## Route

| route | việc |
|---|---|
| `GET /pornve?search=&c=&sort=&m=&pg=` | list; `sort` ∈ `latest-updates`/`top-rated`/`most-popular`; `m` = member id |
| `GET /pornve/vidosik?uri=/video/<id>/<slug>/` | `qualitys` + `recomends` (Related Videos) |
| `GET /pornve/genres?uri=...` | popup: Diễn viên (`/members/<id>/`) + Liên quan |
| `GET /pornve?rel=<uri>` | list "Liên quan" (`pg>1` trả rỗng) |
| `GET /pornve/menu` | menu 3 mục: Tìm kiếm · Sắp xếp · Thể loại (18 tag) |

## Verify (2026-12-05)

- `check.sh` 0 error · deploy + `nrestart` · `loaded module: Pornve`
- home 20/`tp=16353` · pg2 20 (0 trùng) · `top-rated` pg1..3 20/`tp=16354` (0 trùng giữa trang)
- `most-popular` pg1..3 20/`tp=16354` (0 trùng) · `c=milf` pg1/pg2 20/`tp=1645` (0 trùng)
- `search=milf` 20/`tp=300`, pg2 20 (0 trùng) · `m=63372` 2/`tp=1`
- `vidosik` qualitys `720p`+`480p` (URL `/proxy/...`), `recomends` 12
- `genres` 2 nhóm / 2 chip · `?rel=` 12 item, `rel&pg=2` rỗng · uri rác → `{items:[],groups:[]}`
- menu 0 CJK / 0 Cyrillic · `popup.sh pornve` **PASS**
- `splay pornve`: `rs=4`, `t=7.1s`, `d=932` → **PLAYER DECODE DUOC** (chưa phải user xác nhận)
