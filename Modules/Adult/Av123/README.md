# 123AV (123av.com)

Module SISI cho 123AV — HTML SSR + vài endpoint JSON (`rec2.123av.com`), stream HLS đi qua
route riêng của module. Site chặn TLS .NET và cả worker relay (origin trả `404 Not Found`
từ openresty) từ IP máy này; Chrome thật vẫn vào bình thường ⇒ list lấy bằng Chromium của
Lampac khi HTTP thất bại.

## Route

| route | ý nghĩa |
|---|---|
| `/av123` | list (home / `?c=` / `?search=` / `?sort=` / `?pg=`) |
| `/av123/vidosik?uri=/vi/v/<slug>` | resolve stream -> route hls của module |
| `/av123/hls.m3u8?u=&r=` | proxy HLS (rewrite playlist) |
| `/av123/seg?u=&r=` | proxy segment |
| `/av123/genres?uri=...` | popup chip + "Liên quan" |
| `/av123?rel=<uri>` | list video liên quan |

## Fetch (đo 2026-11-28)

```
HTTP    Http.BaseGet(123av.com)                 -> TLS reset => 0 byte
relay   https://<worker>/123av.com/...          -> 404 openresty
Chrome  x.sh headful                            -> 200, markup card__cover đầy đủ
```

- List: `FetchHtmlAsync` (HTTP, cửa sổ 30 s) → nếu null thì `FetchHtmlPwAsync`
  (`PlaywrightBrowser` + `ContentAsync`, chờ 3 s JS) trước khi báo lỗi.
- Detail/stream: giữ HTTP; CDN stream (`*.boldtruepath.site`, `icdn.123av.me`) vẫn tải được.
- Verify: `/av123` 12 item, `/vidosik` 200 (`qualitys.Auto` = route `av123/hls.m3u8`).

## Card

`time` / `quality` đọc từ markup card; thiếu thì `null`, **không bịa**.
