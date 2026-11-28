# Eporner

Раздел **Sisi**: источник **EPORNER** (`https://www.eporner.com`). Префикс маршрутов **`epr`**. **18+**.

## Интерфейс

**`IModuleLoaded`**, **`IModuleSisi`** — один канал **`eporner.com`**.

## Конфигурация

Секция в `init.conf`: **`Eporner`** (`SisiSettings`).

По умолчанию: **`httpversion = 2`**, **`displayindex = 17`**, **`rch_access` / `stream_access`** (`apk`, `cors`), **`rchstreamproxy = web`**, заданы **`headers_image`** под загрузку превью.

## HTTP

| Маршрут | Назначение |
|---------|------------|
| **`epr`** | Основная выдача. |
| **`epr/vidosik`** | Карточка видео. |

## Файлы

**`ModInit.cs`**, **`Controller.cs`**.

## 503 (2026-11-28) — TLS block + relay bị cloak

- `eporner.com` chặn TLS .NET từ IP máy; worker relay nhận trang chuyển hướng giả
  (XOR ra `https://www.eporner.com/`) ⇒ HTTP thuần không lấy được gì.
- Đã thêm `FetchTextAsync` (HTTP trước, sau đó `PlaywrightHttp.GetSpan` với Chromium của
  Lampac) và cho `StreamLinks` nhận delegate fetch dự phòng (trang detail + `xhr/video`).
- Verify: `/epr` 59 item, `/vidosik` 200 (`qualitys.480p/720p`) — **một số video** vẫn
  `stream_links` khi trang detail bị cloak (Chromium headless nhận trang rỗng), cache lỗi 20'
  giữ nguyên trạng thái đó; thử video khác hoặc chờ cache hết hạn.

## 2026-11-28 — đổi domain sang `jp.eporner.com`

- Việt Nam chặn `www.eporner.com`; mirror **`https://jp.eporner.com`** vào được bình thường
  (user chỉ ra). Đã đổi `host` trong `ModInit` + `Referer`/`Origin` của Controller và
  `host` trong `~/lampac-run/current.conf`.
- Vẫn giữ `FetchTextAsync` (HTTP → Playwright) làm lưới an toàn; relay **không** dùng.
