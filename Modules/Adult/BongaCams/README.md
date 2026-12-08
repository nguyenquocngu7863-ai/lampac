# BongaCams

Раздел **Sisi**: вебкам-платформа **BongaCams** (`https://ee.bongacams.com`). Префикс маршрутов **`bgs`**. **18+**.

## Интерфейс

**`IModuleLoaded`**, **`IModuleSisi`**.

## Регистрация канала (`Invoke`)

Канал **`bongacams.com`** появляется только при том же условии, что и у других «браузерных» источников: **`priorityBrowser == "http"`** или **`rhub`**, или Playwright активен, или задан **`overridehost` / `overridehosts`**. Иначе **`null`**.

## Конфигурация

Секция в `init.conf`: **`BongaCams`** (`SisiSettings`).

По умолчанию: **`spider = false`**, **`httpversion = 2`**, **`displayindex = 22`**, **`rch_access = apk`**, **`stream_access = apk,cors,web`**, заголовки **`referer`** и **`x-requested-with`**.

## HTTP

| Маршрут | Назначение |
|---------|------------|
| **`bgs`** | Основная выдача (см. **`Controller.cs`**). |

## Файлы

**`ModInit.cs`**, **`Controller.cs`**.

## Chuẩn cam (2026-12-08)

- Card: `time = "LIVE"`, `quality = "LIVE"`, `model` + `bookmark(site = "bgs")`;
  video = `bgs/vidosik?uri=<user>~<esid>&id=<esid>&baba=<user>` (giữ `id` để khỏi hỏi lại API room).
- Stream: `/bgs/vidosik` dựng thẳng master `https://<esid>.bcvcdn.com/hls/stream_<user>/playlist.m3u8`
  rồi trả `qualitys` — `OnResult` tự bọc `HostStreamProxy` vì `init.streamproxy = true`.
- Popup `/bgs/genres?uri=<user>~<esid>`:
  - **Giới tính**: Tất cả / Nữ / Cặp đôi / Nam / Chuyển giới.
  - **Thẻ của phòng**: tag thật từ `GET /get-member-chat-data?username=<user>&withMiniProfile=1`
    (`miniProfile.tags.tags[].link.url` → `/female/tags/<slug>`), nhãn VN có bảng `TagVi`, fallback slug EN.
  - **Liên quan**: "Phòng cùng thẻ" `?rel=<user>` plain:true — list theo thẻ đầu tiên, `total_pages = 1`.
  - Attribute hồ sơ (tuổi/ngực/mông/lông) **bỏ**: site không có link lọc theo attribute, dữ liệu chỉ là text localized.
- **Danh mục = 37 mục thật của web** (2026-12-08): lấy từ `headerCategories` trong
  `<script data-type="initialState">` của trang chủ (`code` + nhãn localized + `slug`);
  menu dùng **code** (`anal`, `babes`, `big-tits`, … `best-for-privates`) với nhãn VN.
  Lọc: `?sort=female/cat/<code>` → `tools/listing_v3.php?livetab=female&category=<code>`
  (đo: anal 603, babes 556, blonde 303, pregnant 3).
- Bẫy danh mục: mã không tồn tại (`japanese`, `korean`, `milf`, `bigtits`, `tattoo`…) **không
  báo lỗi** — site trả nguyên tab Nữ (~1296) ⇒ menu cũ trông "không giống web" dù vẫn có ảnh.
  `best-for-privates` cũng là no-op ngay trên web (`/parimad-privaatseteks` total = 1297) → giữ
  cho đồng bộ danh sách với web.
- Thẻ phòng (popup + `?rel=`) là **tag tự do**, không phải category → gửi `&tag=<slug>`
  (đo `tag=ass-fucking` 451), trước đây gửi `livetab=female/tags/<tag>` cũng thành tab Nữ.
- Bẫy: API `chat-data`/listing trả HTML age-wall nếu không có session → đi Playwright như list;
  cache room 6h; `chatting+dancing` là trang chỉ mục tag (0 card), không phải lọc AND.
- Verify 2026-12-08: `popup.sh bgs` **PASS** (rel tp=1, uri rác → rỗng), `splay bgs` **DECODE ĐƯỢC**.
