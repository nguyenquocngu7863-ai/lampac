# Site CAM (live) — chuẩn Cam4

Áp dụng cho module cam trong `Modules/Adult/` (Cam4, Stripchat, SinParty, Chaturbate…).
Cam4 là bản chuẩn (chốt 2026-12-06, user test PASS popup + model yêu thích).

## 1. Card

- `time = "LIVE"` (bắt buộc — row Model yêu thích lọc theo marker này).
- `quality = "LIVE"` — **không** hiện lượt xem trên card (user chốt 2026-12-06).
- `picture` = ảnh live của phòng, không phải avatar/profile:
  - Cam4: GraphQL `preview { poster }` (URL snapshots có chữ ký, ví dụ
    `https://snapshots.xcdnpro.com/thumbnails/<user>?s=...`), fallback `profileImageURL`.
  - Stripchat: `img.doppiocdn.org/snapshot/<streamName>/<ts>` qua route proxy của module
    (host này 502 nếu thiếu Referer).
- `video = "<alias>/vidosik?uri=<username>"`.

## 2. Popup (`/genres`) — attribute THẬT của phòng (tuỳ site)

**Luật:** popup lấy tag/category **có sẵn của card/phòng**. Site có attribute thì lấy
(vd Cam4), site không có thì **bỏ hẳn nhóm đó** — không bịa, không tự map, không đổi nhãn.
Phần bắt buộc ở mọi site cam chỉ là **"Thêm vào model yêu thích"** (§4).


- Cam4: `GET {host}/rest/v1.0/profile/<username>/info` (trần, không cần auth).
- Hiện **tất cả** attribute có giá trị, nhãn lấy từ i18n thật của site
  (`static.cam4.com/web/v2/app/i18n/com.cam4/v2_i18n-*.json` → bảng `Cam4Labels`/`Cam4Geo`),
  **không** tự dịch/bịa, **không** lọc bỏ attribute nào.
- Tiêu đề mục trong popup = **đúng chữ attribute** (`Teen +18`, `skinny`, `blonde`, `France`,
  `English`…), KHÔNG thêm tiền tố nhóm (`Loại:`, `Dân tộc:`…) — user chốt.
- Mỗi attribute = 1 tag, bấm ra list tag đó: `/cam4?sort=trending&g=<gender>&c=<slug>`,
  giữ giới tính của model (`female|male|couple|transgender`); slug lấy thẳng từ giá trị attribute:
  - `femaleType` → `teen`, `milf`…; `ethnicity` → `arab/hispanic/white…`
  - `femaleBodyType` → `<v>-female-body`; `breastSize` → `<v>-breasts`; `hairColor` → `<v>-hair`
  - attribute khác: slug = chữ thường của nhãn (`lông`, `quốc gia`, `ngôn ngữ`, độ dài tóc)
- Bỏ các mục tự chế: không "Thể loại", không "Liên quan" (nếu site không có), không tên model.

## 3. Filter cộng dồn + sort

- `c="slug1|slug2|..."`; API nhận mảng = **AND** (Cam4 GraphQL `filters:[...]`,
  đo: teen 376, asian 61, teen+asian 31).
- Menu: bật/tắt `✓` từng slug, giữ slug khác; "Tất cả" chỉ bỏ nhóm đó; "Bỏ lọc (N)".
- Sort giữ nguyên khi lọc và ngược lại.

## 4. Model yêu thích (thay bookmarks, row riêng)

- Popup SISI (`SISI/plugins/sisi.js`): với item cam (`time === 'LIVE'` hoặc
  `bookmark.site` ∈ danh sách cam) hiện **"Thêm vào model yêu thích"** thay "Thêm vào dấu trang";
  **không** đổi nhãn cho 120 module khác; ẩn mục tên model (vô dụng khi bấm).
  - So khớp: `var isCam = card_data.time === 'LIVE' || /^(cam4|stripchat|sinparty|chu|bgs)$/.test(card_data.bookmark.site||'');`
  - Item attribute: `title: it.plain || isCam ? it.title : grp.title + ': ' + it.title`
  - Item không có url: `plainlabel: it.plain && !it.url` + `if (m.loading || m.plainlabel) return;`
- Thêm: module tự ghi DB (`Microsoft.Data.Sqlite`), không cần type SISI:
  ```csharp
  using var conn = new SqliteConnection("Data Source=database/Sisi.sql;Cache=Shared;Default Timeout=10;Pooling=True");
  conn.Open();
  var cmd = conn.CreateCommand();
  cmd.CommandText = "INSERT OR IGNORE INTO bookmarks (user, uid, created, json, name, model) VALUES ($u,$id,$c,$j,$n,$m)";
  ```
  `user = md5(user_uid [+ "_" + profile_id])`, `uid = md5("<site>:<pageUrl>")`,
  `json` = PlaylistItem (`time=LIVE`, có `model` + `bookmark`), ảnh = poster.
- Row: `GET /sisi/models` (`SISI/Controllers/ModelController.cs`) — lọc
  `model != null && json LIKE '"time":"LIVE"'` (loại tube: PornHub/Xvideos cũng set model).
  Channel: `SISI/SisiApi.cs` → `new("Model yêu thích", $"{host}/sisi/models", 2)`.
- Ảnh trong row: `bookmark.image` có thể là đường dẫn local `bookmarks/img/...`
  ⇒ phải trả **URL đầy đủ** `$"{host}/{image}"`, nếu `http...` thì qua `HostImgProxy`.
- Xoá: `GET /sisi/bookmark/remove?id=<uid>`.

## 5. Bẫy đã đo

- Cam4: `filters` bỏ qua slug sai (trả toàn bộ list) — phải kiểm bằng `total` trước khi tin
  (vd `skinny` 796 = không lọc, `skinny-female-body` 196 = thật).
- Cam4 attribute enum có chữ HOA (`TEEN`, `SKINNY`) → so sánh `OrdinalIgnoreCase`.
- Bảng nhãn i18n chia sẻ cho countries/languages; đừng tự viết lại tên nước.
- `/sisi.js` được `Staticache(20 phút)` + `cache/static/*.js`: sửa plugin xong phải xoá file
  cache cũ (grep nội dung mới) rồi restart, nếu không app vẫn nhận bản cũ.
- Danh sách nước/languages i18n khoảng 1000 entry; đặt ở file riêng (`Geo.cs`), khai báo
  trong `manifest.json` `tree` — thiếu khai báo là module compile fail và **Core không start**.
- Test end-to-end không cần login: `?uid=test1` được `RequestInfo.getuid` nhận khi
  `ValidateIdentity=false`; nhớ xoá bookmark test sau khi kiểm.
- **URL card phải có dạng `<route>/vidosik?uri=<user>`** (route alias của `potok` cũng được):
  `Api.genres` trong `sisi.js` regex `/([^\/?]+)\/(?:vidosik|potok)\?(?:[^#]*&)?uri=/` —
  card để `?baba=` hoặc route khác thì popup **chỉ còn mục yêu thích**, không gọi genres.
- Nhét `~<id>` vào `uri` (`uri=user~12345`) để popup không phụ thuộc cache list; module tách
  lấy id. **Nhưng vẫn phải giữ `&id=<id>`** cho route stream — thiếu id là server đi hỏi API
  room (nhiều site trả 404) → `stream_links`/không phát được.
- Tag ghép kiểu Stripchat `mixedTags` (`ethnicityAsian-ageMilf`) **là của riêng phòng** (đo 2
  phòng khác nhau) → giữ được; link lọc phải là AND (`?c=a|b`).
- Popup gọi trong app mới có dữ liệu site chặn TLS (rch đi qua client): đừng kết luận module
  hỏng chỉ vì curl localhost trả thiếu nhóm.

## Checklist BẮT BUỘC trước khi code site cam (2026-12-07)

Đo và ghi lại, mỗi mục kèm URL thật + số đo, rồi mới viết module:

- [ ] **Sort**: liệt kê hết (path hoặc param). Đo bằng cách so thứ tự 3 item đầu + `totalCount`
      giữa các biến thể. Không tin tên mục ("Mới" có thể là path `/new` chứ không phải `?sort=new`).
- [ ] **Filter**: quét **panel Filters của site** (camsoda: `filter-module__sectionItem`, ~80 mục,
      9 nhóm) → menu SISI dựng từ đây, không tự bịa danh sách tĩnh.
- [ ] **Pagination**: param thật của list (`camsoda` = `?p=`, `chaturbate` = `offset`, stripchat =
      `offset`). Kiểm từng loại list: list gốc, list theo tag, list theo filter — có loại nào
      **không** phân trang được (camsoda tag: `?p=2` → 404) thì ghi rõ giới hạn + đừng hứa trang 2.
- [ ] **Popup**: tag/attribute thật của phòng (JSON SSR / API `/tags` / i18n) + link ra list.
- [ ] README có mục "SORT / FILTER / PAGINATION" đúng như đo.

Bài học 2026-12-07: agent làm CamSoda bằng list tĩnh 55 tag, bỏ sót panel Filters 9 nhóm và
sai param phân trang (`?page=` thay vì `?p=`) → user phải nhắc 2 lần. Không lặp lại.

## Họ BongaCams (BongaCams / Runetki) — tag & danh mục (đo 2026-12-09)

Cùng API `tools/listing_v3.php` + `bcvcdn` + `get-member-chat-data`, nhưng **category khác tag**:

| Loại | Param đúng | Ghi chú |
|---|---|---|
| Tab giới tính | `livetab=all\|female\|male\|couples\|transsexual\|new` | `new` = mới lên sóng |
| **Danh mục (BongaCams)** | `livetab=female&category=<code>` | code lấy từ `headerCategories` của trang chủ (37 mục) |
| **Danh mục/thẻ (Runetki)** | `livetab=<tab>&tag=<slug>` | slug lấy từ miniProfile |

**Bẫy 1 — `livetab` gộp path:** gửi `livetab=female/tags/masturbation` → site **không báo lỗi**,
trả nguyên danh sách tab (mọi "danh mục" ra cùng list). Phải tách thành `livetab=female&tag=masturbation`.

**Bẫy 2 — slug sai cũng không báo lỗi:** `&tag=<slug-không-tồn-tại>` → 200 + trả nguyên tab.
Xác thực bằng `total_count` so với baseline của tab đó (bằng nhau = slug bị bỏ qua):

```sh
# baseline
curl_cffi GET "$HOST/tools/listing_v3.php?livetab=female&offset=0&limit=1"        # vd 1314
curl_cffi GET "$HOST/tools/listing_v3.php?livetab=female&tag=masturbation&offset=0&limit=1"  # 1001 -> OK
curl_cffi GET "$HOST/tools/listing_v3.php?livetab=female&tag=milf&offset=0&limit=1"          # 1316 -> slug sai
```

**Bẫy 3 — `/female/tags/<x>` không phải listing phòng:** đó là trang **index thẻ theo chữ cái**
(`data-url="/api/get-tags-data?livetab=female&letter=<x>"`, ~128 KB, 0 card). Trang thẻ **thật**
(vd `/female/tags/masturbation/`, ~328 KB) có `script#listingConfiguration` JSON:
`{"initData":{"livetab":"female","tag":"masturbation","tagTitles":…}}` → đọc đây để lấy cặp param
đúng và nhãn localized, không đoán.

**Nguồn slug thật cho menu:** `GET /get-member-chat-data?username=<u>&withMiniProfile=1` →
`result.miniProfile.tags.tags[].link.url` = `/female/tags/<slug>`; gom từ 5–10 phòng live rồi
xác thực bằng `total_count` trước khi đưa vào menu. Slug bịa (`japanese`, `milf`, `bigtits`,
`tattoo`, `toys`, `outdoor`…) → no-op, đừng đưa vào.

**Tab-aware:** đang ở `male/couples/transsexual` thì category phải lọc trong chính tab đó
(`?sort=<tab>/tags/<slug>` → `livetab=<tab>&tag=<slug>`); tag cùng slug hoạt động cho mọi tab
(đo: `male&tag=chatting` = 11625, `all&tag=chatting` = 1123).
