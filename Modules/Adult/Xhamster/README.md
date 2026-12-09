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
| **`xmr`**, **`xmrgay`**, **`xmrsml`** | Списки и разделы (`?rel=<uri>` — похожие видео). |
| **`xmr/vidosik`** | Карточка видео. |
| **`xmr/genres`** (+`xmrgay/`, `xmrsml/`) | Popup long-press: chip thể loại/diễn viên/kênh/thẻ + «Liên quan» (`?rel=`). |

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

## 2026-12-09 — popup (long-press) + «Liên quan»

- Chip lấy từ JSON `window.initials` → `videoTagsComponent.tags` (regex HTML cũ cần 300 ký tự
  nên trượt: avatar markup dài hơn). Loại chip theo cờ thật: `isChannel`→Kênh,
  `isPornstar|isCreator`→Diễn viên, `isCategory`→Thể loại, `isTag`→Thẻ.
- URL chip đi qua route module `/{plugin}?c=<slug>&kind=<kind>`; `Service.ChipUri` dựng
  `/creators|/channels|/categories|/tags/<slug>?page=N` (đo: creator chỉ nhận `?page=`,
  `/creators/x/2` = 404; cat/tag/channel nhận cả hai).
- «Liên quan» lấy `relatedVideosComponent.videoTabInitialData.videoListProps.videoThumbProps`
  (11 item), loại chính nó; `?rel=` trả `total_pages:1`, `pg=2` rỗng.
- Route `/genres` có cho cả 3 plugin. `check.sh` 0 error · `popup.sh xmr` **PASS**
  (3 nhóm/20 chip, rel 11/tp=1) · `xmrgay` 4+1/thẻ, `xmrsml` 8+1+22 chip.

## 2026-12-09 — sửa nhiễm chéo section (cookie `_cfg`)

- Triệu chứng: `/xmr` trả video **shemale**, `/xmr?pg=2` trả lại đúng trang 1.
- Nguyên nhân: xhstream nhớ "section" trong cookie `_cfg`; sau khi mở `/shemale`,
  **mọi** request tiếp theo (kể cả `/xmr`) đều trả nội dung shemale.
  `HttpClient` dùng chung (`http2Client` đăng ký static) giữ `CookieContainer`
  nên cookie bị dùng lại giữa các route.
- Fix: `FetchTextAsync` truyền `CookieContainer` riêng cho mỗi request, kèm cookie mốc
  `xmr_iso=1` vì `FriendlyHttp.MessageClient` chỉ dùng container riêng khi `Count > 0`
  (rỗng thì rơi về `HttpClientFactory` dùng chung cookie).
- Đo: `/xmr` vs `/xmrsml` = **0 trùng** (46/47 item), `pg=1..4` **0 trùng** giữa các trang,
  `popup.sh xmr` PASS.
