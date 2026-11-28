# Xhamster

Раздел **Sisi**: источник **xHamster** (`https://ru.xhamster.com`). Префикс маршрутов **`xmr`**. **18+**.

## Интерфейс

**`IModuleLoaded`**, **`IModuleSisi`**.

## Каналы (`Invoke`)

- Всегда: **`xhamster.com`** → **`xmr`**.
- При **`args.lgbt`**: добавляются **`xmrgay`** и **`xmrtrans`** (**`xmrgay`**, **`xmrsml`** в коде префиксов).

## Конфигурация

Секция в `init.conf`: **`Xhamster`** (`SisiSettings`).

По умолчанию: **`httpversion = 2`**, **`displayindex = 13`**, **`rch_access` / `stream_access`** (`apk`, `cors`, `web`), **`headers_image`** для превью.

## HTTP

| Маршрут | Назначение |
|---------|------------|
| **`xmr`**, **`xmrgay`**, **`xmrsml`** | Списки и разделы. |
| **`xmr/vidosik`** | Карточка видео. |

## Файлы

**`ModInit.cs`**, **`Controller.cs`**.

## 2026-11-28 — dùng mirror `vi.xhstream.com`

- VN chặn `xhamster.com`; mirror **`https://vi.xhstream.com`** vào bình thường, **không cần relay**.
  (user chỉ ra).
- Markup giống hệt bản gốc: list vẫn đọc `window.initials` → `layoutPage.videoThumbProps`;
  trang detail có sẵn `rel="preload" href="…m3u8"` nên `StreamLinks` chạy như cũ.
- Đã đổi `host` trong `ModInit` + `~/lampac-run/current.conf`; gỡ toàn bộ relay của module.
- Localhost đo được: `/xmr` 200 · 46 item; `/xmr/vidosik` 200 (`qualitys.auto` = m3u8 trực tiếp,
  trước đó là `503 stream_links`). Tiêu đề card là tiếng Việt do mirror `vi.`.
