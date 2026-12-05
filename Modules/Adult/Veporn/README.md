# Veporn

Next.js tube (`veporn.com`), HTML server-side (SSR đủ card), UTF-8. Port tay cho Lampac NextGen —
không qua NextHUB (`sites/veporn.yaml` đã `enable: false`).

## Host

| | | |
|---|---|---|
| Site | `https://veporn.com` |
| Ảnh | `/uploads/thumbnails/...` (catalog) · `/uploads/wp-thumbnails/...` (related) |
| Stream | JSON-LD `"contentUrl":"https://cdn.veporn.com/videos/...mp4"` → **206 trực tiếp**, không 302 |

## URL

| loại | dạng |
|---|---|
| home | `/videos` |
| thể loại | `/category/{cat}` |
| tìm kiếm | `/search?q={q}` |
| detail | `/{slug}-{id}` · related sidebar `/{slug}` (không id) |

⚠️ Site **không phân trang** và **không có sort**: mỗi trang trả đúng 1 batch 24 item
(server bỏ qua `?page=`; client dùng infinite loading). Vì vậy `total_pages = 1` và menu
không có dòng "Sắp xếp".

## Card

```html
<a class="group block" href="/hot-and-extinguished-with-cum-128867">
  <img alt="TÊN" src="/uploads/thumbnails/...jpg">
  ...
  <h3>TÊN</h3>
</a>
```

Vì marker nằm ngay trên thẻ `<a>`, hàng sau khi split mất `<a` → regex href chỉ dùng `href="..."`.

## Related (sidebar detail)

```html
<h3>Related Videos</h3>
<a class="flex gap-3 group ..." href="/three-seconds-to-fully-naked">
  <img alt="TÊN" src="/uploads/wp-thumbnails/...jpg">
  <span ...>38:01</span>
  <h4>TÊN</h4>
</a>
```

10 item; href **không có** hậu tố `-<id>` → `VideoPath` chấp nhận cả hai dạng.

## Stream

```json
{"@type":"VideoObject", ..., "contentUrl":"https://cdn.veporn.com/videos/hqporner/<slug>.mp4"}
```

URL CDN trả `206 video/mp4` trực tiếp (không cần Referer, không 302). Vẫn để `streamproxy = true`
theo mặc định an toàn của repo.

## Route

| route | việc |
|---|---|
| `GET /veporn?search=&c=` | list; không sort, `total_pages = 1` |
| `GET /veporn/vidosik?uri=/<slug>` | `qualitys.auto` + `recomends` (sidebar Related) |
| `GET /veporn/genres?uri=...` | popup: Thể loại (chip động từ link `/category/` của detail) + Liên quan |
| `GET /veporn?rel=<uri>` | list "Liên quan" (`pg>1` trả rỗng) |
| `GET /veporn/menu` | menu 2 mục: Tìm kiếm · Thể loại (62 tag, nhãn tiếng Anh) |

## Verify (2026-12-05)

- `check.sh` 0 error · deploy + `nrestart` · `loaded module: Veporn`
- home 24 · `c=milf` 24 · `search=milf` 24 · `pg=2` 24 (site bỏ qua page) · `total_pages=1`
- `vidosik` qualitys `auto` (URL `/proxy/...` → 206), `recomends` 10
- `genres` 2 nhóm / 6 chip · `?rel=` 10 item, `rel&pg=2` rỗng · SSRF uri rác → 0 nhóm
- menu 0 CJK / 0 Cyrillic · `popup.sh veporn` **PASS**
- `splay veporn`: `rs=4`, `t=9.5s`, `d=533` → **PLAYER DECODE DUOC** (chưa phải user xác nhận)

Bug đã sửa: regex href có tiền tố `<a[^>]+` không khớp vì marker `class="group block"` nằm trên
chính thẻ `<a>` (hàng split bắt đầu sau marker) → list rỗng; bỏ tiền tố `<a`.
