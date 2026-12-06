# Cam4 (`/cam4`)

Nguồn: `https://vi.cam4.eu` — cam live (React/Apollo, GraphQL). Port từ
`Modules/NextHUB/sites/cam4.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/cam4` | list live; `?pg=N`, `?sort=trending\|mostViewers\|leastViewers\|youngest`, `?g=female\|male\|couple\|transgender\|all`, `?c=<slug>` |
| `/cam4?search=<q>` | tìm model (GraphQL `getLiveSearchResults`, 1 trang) |
| `/cam4/menu` | Tìm kiếm · Sắp xếp · Giới tính · 5 nhóm filter (cộng dồn) |
| `/cam4/genres?uri=` | Popup: Giới tính · **attribute thật của phòng** (Loại/Dân tộc/Dáng/Ngực/Tóc) · "Thêm vào model yêu thích" |
| `/cam4/fav?uri=<username>` | ghi model vào row **Model yêu thích** (`/sisi/models`), rồi 302 về `/cam4` |
| `/cam4/vidosik?uri=<username>` | `{qualitys}` — HLS master (`auto`), segment trả trực tiếp |

Menu **tiếng Việt**. Site **không có duration** → `time="LIVE"`; `quality` = số người xem.

## API (đo 2026-12-03)

- GraphQL: `POST {host}/graph?operation=<op>&ssr=false`, body JSON `{operationName, variables, query}`.
  `.NET HttpClient`/urllib qua được (không cần Chrome) — `vi.cam4.eu` 302 trang HTML về
  `www.cam4.eu` nhưng `/graph` trả trực tiếp.
- List: `query broadcasts($input: BroadcastsInput!)`, input
  `{cursor:{first:60,offset:(pg-1)*60}, filters:[slug], gender:<enum>, orderBy:"trending"}`.
  `gender`: `female|male|couple|transgender|all`; `orderBy`: `trending|mostViewers|leastViewers|youngest`.
  `total` → `total_pages = ceil(total/60)`.
- Search: `query getLiveSearchResults($term,$size,$cursor,$genderPreference)` →
  `search.live.items[]` (không có `viewers`, không cursor → 1 trang).
- Detail: cùng `broadcasts` với `input.users:["<username>"]` → `items[0].preview.src`
  là HLS master (`https://stackvaults-hls.xcdnpro.com/.../index.m3u8`).
- Bộ lọc hợp lệ: slug từ `BroadcastFilter` (femaleType, ethnicity, femaleBodyType,
  breastSize, hairColor). Tag kiểu `big-ass`/`masturbation` bị API bỏ qua → không dùng.
- Ảnh: `stackvaults-media.xcdnpro.com/...?validfrom&validto&hash` (URL đã ký sẵn trong JSON).

## Verify (2026-12-03)

- home 60/`tp` theo total · `?g=all` · `?c=teen` · `?sort=mostViewers` · search `milf`
- `?rel=` list 60/`tp=1` · `?rel=&pg=2` rỗng · uri rác → rỗng (không 500)
- `popup.sh cam4` PASS · `check.sh` 0 error

## Filter cộng dồn + sort cho tag (2026-12-06)

- `c=<slug1>|<slug2>|...` — nhiều filter cùng lúc, API nhận `filters:[...]` = **AND**
  (đo: teen 376, asian 61, teen+asian 31; mostViewers vẫn giữ 32).
- Menu: mỗi nhóm (Loại/Dân tộc/Dáng/Ngực/Tóc) bấm để bật/tắt `✓`, các slug khác giữ nguyên;
  "Tất cả" trong nhóm chỉ bỏ slug của nhóm đó; có "Bỏ lọc (N)".
- `sort` giữ nguyên khi chọn/bỏ filter (URL filter luôn kèm `sort=`), nên sort áp dụng
  trên đúng tập tag đang lọc.
- Popup `/cam4/genres`: chip Thể loại mở list với 1 filter; Giới tính giữ nguyên filter.

## Popup attribute thật (2026-12-06)

- Bỏ "Liên quan" (phòng Cam4 không có video liên quan) và bỏ chip "Model yêu thích"
  tự chế trong popup.
- Attribute lấy từ `GET /rest/v1.0/profile/<username>/info` (đo qua netspy; trang web
  dùng đúng endpoint này): `femaleType`, `ethnicity`, `femaleBodyType`, `breastSize`,
  `hairColor` → map sang filter slug thật (`teen`, `arab`, `petite-female-body`, …)
  rồi hiện chip bấm được. Attribute không map được (quốc gia/ngôn ngữ) thì không hiện.
- Danh mục/Loại vẫn lấy từ `BroadcastFilter` như cũ.

## Model yêu thích (thay bookmarks)

- Item list **không còn** `bookmark` → app không còn mục "thêm vào bookmarks".
- Popup có "Thêm vào model yêu thích" → `/cam4/fav?uri=` ghi thẳng vào bảng
  `bookmarks` của SISI (cùng cơ chế bookmarks, `site=cam4`, `time=LIVE`, có `model`),
  nên model hiện ở row **Model yêu thích** `/sisi/models`.
- Xoá: dùng endpoint bookmarks có sẵn (`/sisi/bookmark/remove?id=<uid>`).
