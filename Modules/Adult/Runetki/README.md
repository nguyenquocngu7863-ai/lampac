# Runetki

Раздел **Sisi**: источник **Runetki** (`https://rus.runetki5.com`). Префикс маршрутов **`runetki`**. **18+**.

## Интерфейс

**`IModuleLoaded`**, **`IModuleSisi`**.

## Регистрация канала (`Invoke`)

Канал **`runetki.com`** регистрируется только если включён HTTP-приоритет, **`rhub`**, Playwright, **`overridehost`** или **`overridehosts`** — иначе **`null`** (см. **`ModInit.Invoke`**).

## Конфигурация

Секция в `init.conf`: **`Runetki`** (`SisiSettings`).

По умолчанию: **`spider = false`**, **`httpversion = 2`**, **`displayindex = 23`**, **`rch_access = apk`**, **`stream_access = apk,cors,web`**, кастомные **`headers`** (`referer`, `x-requested-with`).

## HTTP

| Маршрут | Назначение |
|---------|------------|
| **`runetki`** | Основная выдача. |

## Файлы

**`ModInit.cs`**, **`Controller.cs`**.

## Chuẩn cam (2026-12-08)

- Card: `time = "LIVE"`, `quality = "LIVE"`, `model` + `bookmark(site = "runetki")`;
  video = `runetki/vidosik?uri=<user>~<esid>&id=<esid>&baba=<user>`.
- Stream: `/runetki/vidosik` dựng master `https://<esid>.bcvcdn.com/hls/stream_<user>/playlist.m3u8`
  → `OnResult` bọc proxy (`streamproxy = true`).
- Popup `/runetki/genres?uri=<user>~<esid>`:
  - **Giới tính**: Tất cả / Nữ / Cặp đôi / Nam / Chuyển giới.
  - **Thẻ của phòng**: tag thật từ `GET /get-member-chat-data?username=&withMiniProfile=1`
    (host `rus.runetki5.com`, fallback `rt.runetki5.com`), nhãn `TagVi` + slug EN.
  - **Liên quan**: "Phòng cùng thẻ" `?rel=<user>` plain:true (1 trang).
- Danh mục (dòng 2 menu): `?sort=<tab>/tags/<slug>` → `livetab=<tab>&tag=<slug>`.
  Site **không** hiểu `livetab=female/tags/<slug>` (trả nguyên tab) — đo 2026-12-08.
  Menu chỉ giữ slug có thật (chatting, dancing, masturbation, dildo-play, blowjob, ...);
  slug sai → site trả nguyên danh sách tab nên đã bỏ khỏi menu. Tab-aware:
  đang ở Nữ/Nam/Cặp đôi/Chuyển giới thì danh mục lọc trong chính tab đó.
- SISI plugin: thêm `runetki` vào danh sách site cam (nhãn "Thêm vào model yêu thích").
- Verify: `check.sh` 0 error · `popup.sh runetki` **PASS** · `splay runetki` **DECODE ĐƯỢC**.
