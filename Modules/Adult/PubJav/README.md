# PubJav (pubjav.com)

Module SISI cho PubJav — site SSR, card lấy từ markup trang chủ / thể loại / tìm kiếm.
Site chặn TLS của .NET **và** curl_cffi từ IP máy này; worker relay cũng bị chặn
(Cloudflare `error code: 1107`), nhưng Chrome thật vào bình thường ⇒ dùng Chromium của
Lampac (Playwright, headless) làm đường fetch cuối.

## Route

| route | ý nghĩa |
|---|---|
| `/pubjav` | list (home / `?c=` / `?search=` / `?pg=`) |
| `/pubjav/vidosik?uri=<detailUrl>` | resolve stream (server-side) |
| `/pubjav/video.m3u8?uri=` · `/pubjav/video.mp4?uri=` | proxy stream qua Lampac |
| `/pubjav/genres?uri=<detailUrl>` | popup chip thể loại + "Liên quan" |
| `/pubjav?rel=<detailUrl>` | list video liên quan |

## Fetch (đo 2026-11-28)

```
HTTP   httpHydra + Http.Get  -> TLS reset (BoringSSL SSL_connect) => 0 byte
relay  https://<worker>/pubjav.com/  -> HTTP 403 "error code: 1107"
Chrome x.sh headful           -> 200, trang đầy đủ (không challenge)
```

`GetPageAsync` chạy vòng HTTP 14 s, hết giờ thì gọi
`PlaywrightHttp.GetSpan(init.plugin, init.cors(...), ...)` (Chromium headless, `view-source`).
HTML trả về là SSR nên parser đọc được ngay, không cần chờ JS.

- Verify: `/pubjav` 24 item (2.7 s lần đầu), `/vidosik` 200 (`qualitys.F4` = route HLS).

## Card

`time` / `quality` đọc từ markup card như các module JAV khác; thiếu thì `null`, **không bịa**.
