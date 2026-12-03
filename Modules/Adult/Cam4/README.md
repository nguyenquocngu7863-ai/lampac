# Cam4 (`/cam4`)

Nguồn: `https://vi.cam4.eu` — cam live (React/Apollo, GraphQL). Port từ
`Modules/NextHUB/sites/cam4.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/cam4` | list live; `?pg=N`, `?sort=trending\|mostViewers\|leastViewers\|youngest`, `?g=female\|male\|couple\|transgender\|all`, `?c=<slug>` |
| `/cam4?search=<q>` | tìm model (GraphQL `getLiveSearchResults`, 1 trang) |
| `/cam4?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/cam4/menu` | Tìm kiếm · Sắp xếp · Giới tính · 5 nhóm thể loại |
| `/cam4/genres?uri=` | Popup: Giới tính · Thể loại (tag khớp filter) · Liên quan (`plain:true`) |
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
