# Spankbang

Раздел **Sisi**: источник **SpankBang** (`https://ru.spankbang.com`). Префикс маршрутов **`sbg`**. **18+**.

## Интерфейс

**`IModuleLoaded`**, **`IModuleSisi`**.

## Регистрация канала (`Invoke`)

Канал **`spankbang.com`** добавляется только при условии HTTP/`rhub`/Playwright/**`overridehost(s)`** — см. **`ModInit.Invoke`** (аналогично Chaturbate/BongaCams).

## Конфигурация

Секция в `init.conf`: **`Spankbang`** (`SisiSettings`).

По умолчанию: **`httpversion = 2`**, **`displayindex = 16`**, **`rch_access`** и **`stream_access`** включают **`apk`**, **`cors`**, **`web`**.

## HTTP

| Маршрут | Назначение |
|---------|------------|
| **`sbg`** | Основная выдача (`pg`, `search`, `sort`, `path` — страницы актёра/канала/тега). |
| **`sbg?rel=<uri>`** | «Похожие видео»: `total_pages: 1`, `pg > 1` → пустой список (кэш общий с `vidosik`). |
| **`sbg/genres?uri=`** | Чипы для popup: `Диễn viên` / `Kênh` / `Thẻ` + `Liên quan` (`plain: true` → `?rel=`). |
| **`sbg/vidosik`** | Карточка видео (`qualitys`, `recomends`; `related=true` — старый путь, оставлен для совместимости). |

## Файлы

**`ModInit.cs`**, **`Controller.cs`**.

## 503 (2026-11-28) — Cloudflare chặn toàn site (PAUSED)

- `spankbang.com`, `www.`, `ru.` đều trả challenge `Just a moment...`; Chrome thật
  (x.sh headful 16 s) cũng chỉ nhận challenge, relay cũng 403 ⇒ không có đường lấy list.
- 2026-11-28 (thử theo gợi ý user): mirror **`jp.spankbang.com`** cũng bị **Cloudflare
  managed challenge** — curl_cffi `403 cf-mitigated: challenge`, Chrome headful 20 s vẫn
  dừng ở `Just a moment...`. Đây là challenge chứ không phải chặn khu vực ⇒ không có mirror
  nào cứu được, giữ PAUSED.
- 2026-11-28 (đo tiếp): Chrome headful 50 s trên `www.spankbang.com` trả **docHtml rỗng**
  (`title = www.spankbang.com`), `/api/videos/new/0`, `/new/1/`, `m.spankbang.com` đều
  **timeout 12 s**; các lần trước là `403 cf-mitigated: challenge`. Đường mạng tới host này
  không ổn định từ máy ⇒ không có cách server-side nào lấy được list.
- Đã tắt trong `~/lampac-run/init.conf` (`"Spankbang": { "enable": false }`) để app không
  hiện module trả 503. Bật lại khi Cloudflare nhả.
