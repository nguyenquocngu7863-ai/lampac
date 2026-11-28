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

## 503 (2026-11-28) — TLS block + stream do JS sinh

- Index: `xhamster.com` chặn TLS .NET từ IP máy ⇒ list đi qua worker relay
  (`XNHAU_RELAY`, env riêng `XHAMSTER_RELAY`). Verify `/xmr` 46 item.
- **`/xmr/vidosik` vẫn 503**: trang detail qua relay bị origin trả `503` (nginx), còn
  link `m3u8` chỉ xuất hiện sau khi JS chạy. `PlaywrightHttp` dùng `view-source:` nên
  không có link; đã thử `PlaywrightBrowser` + `ContentAsync` (chờ 3 s) vẫn rỗng ⇒ tạm
  chưa resolve được stream. List + popup chạy bình thường.
