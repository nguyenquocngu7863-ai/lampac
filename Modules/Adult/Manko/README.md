# Manko (manko.fun)

Module SISI cho Manko — site CSR (React) gọi JSON API riêng, host API do site tự khai
trong `window.ip2` ở `/home`.

## Route

| route | ý nghĩa |
|---|---|
| `/manko` | list (home / `?c=` thể loại-quốc gia / `?search=` / `?sort=` / `?pg=`) |
| `/manko/vidosik?uri=<detailUrl>` | resolve stream (HLS qua server) |
| `/manko/genres?uri=...` | popup chip thể loại + mục "Liên quan" |
| `/manko?rel=<uri>` | list video liên quan |

## API đã đo (offline, capture `~/lampac-native/tmp/capture/manko.fun/`)

```
home      GET https://manko.fun/home           -> window.ip2 = "<api host>" (vd healertanker.com)
list      GET https://<ip2>/swx/movie/search?page=<pg>&size=24&can_manko=true
          (+ most_popular=true | top_rated=true | genre=<x> | country=<x> | key=<kw>)
detail    GET https://<ip2>/swx/movie/detail/<objectId>
```

- `ip2` đổi theo thời gian (đo 2026-11-28: `alpharomeo.shop`); code đọc lại từ `/home`
  và có `ApiChain` fallback host cũ.
- Tham số lọc phải là **`can_manko=true`** — site đã đổi từ `can18=true`; giữ `can18`
  thì API trả `{"data":"1]C","total":0}` (list rỗng ⇒ 503 `playlists`).
- Verify 2026-11-28: `/manko` 24 item (tp 1334), `?pg=2` 200, `/vidosik` trả `Server 1` HLS.

## Card

`time` / `quality` lấy từ field API (`duration`, `quality`); thiếu thì `null`, **không bịa**.

## "Tiếp theo" trong player (`recomends`) — 2026-11-29
`vidosik` trả `{ qualitys, recomends }`; `recomends` dùng lại đúng khối related của popup `?rel=`
(cùng parser, cache riêng 20–60 phút) nên không thêm logic parse mới.
