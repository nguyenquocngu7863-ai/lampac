# Site CAM (live) — chuẩn làm module + row "Model yêu thích"

Áp dụng cho: Cam4, Stripchat, SinParty, Chaturbate… (module trong `Modules/Adult/`,
dữ liệu live, không có duration). Cam4 là module chuẩn (đo 2026-12-06).

## 1. Card cam

- `time = "LIVE"` **bắt buộc** (row Model yêu thích lọc đúng item cam bằng marker này).
- `quality` = số người xem (`"<n> đang xem"` / `"<n> watching"`), không bịa.
- `picture` = ảnh live thật (xem §2).
- `video` = `"<alias>/vidosik?uri=<username>"` (không phải URL trang).

## 2. Thumbnail live

- API list thường chỉ trả ảnh tĩnh (`previewUrlThumbSmall`, `profileImageURL`) → nhìn như avatar.
- Stripchat: khung live thật ở `https://img.doppiocdn.org/snapshot/<streamName>/<unix-ts>`
  (timestamp làm tròn phút). Host này **502 nếu request không có Referer** ⇒ phải proxy qua
  route module `GET /strip/img?id=<streamName>&fb=<thumb dự phòng>`:
  fetch server-side với `Referer: https://vi.stripchat.com/`, cache ~90 s, fallback thumb/avatar.
- Cam4: `profileImageURL` là ảnh thật, dùng trực tiếp.

## 3. Filter cộng dồn (AND) + sort

- Tham số `c = "slug1|slug2|..."`; parse bằng danh sách trắng (`SafeTag`/`FilterList`).
- **Đo trước khi tin API**: cùng nhóm filter có thể là OR, khác nhóm là AND.
  - Stripchat: `filterGroupTags=[["a","b"]]` = OR; `[["a"],["b"]]` = AND (đo: 1000 vs 8).
  - Cam4 GraphQL: `filters:["a","b"]` = AND (teen 376, asian 61, teen+asian 31).
  - SinParty: `f=<key>=<value>` lặp lại, AND giữa nhóm.
- Menu: mỗi mục bật/tắt `✓`, giữ các slug khác; "Tất cả" chỉ bỏ slug của nhóm; "Bỏ lọc (N)".
- Sort phải giữ filter trong URL (`sort=...&c=...`) và ngược lại — sort áp trên tập đang lọc.

## 4. Popup (`/genres`) — attribute THẬT của phòng

- Popup riêng cho cam, KHÔNG nhồi chip "Model yêu thích"/"Liên quan" tự chế.
- Cam4: attribute lấy từ `GET {host}/rest/v1.0/profile/<username>/info`
  (`femaleType`, `ethnicity`, `femaleBodyType`, `breastSize`, `hairColor`) → map sang
  **filter slug thật** rồi hiện chip bấm được:
  - `femaleType` → `teen|babe|milf|mature|...` (chỉ nhận slug có trong bộ lọc)
  - `ethnicity` → `arab|asian|black|indian|hispanic|interracial|white|native-american`
  - `femaleBodyType` → `<v>-female-body`; `breastSize` → `<v>-breasts`; `hairColor` → `<v>-hair`
  - Attribute không map được sang filter (quốc gia/ngôn ngữ/chiều cao) → KHÔNG hiện,
    tuyệt đối không gắn bừa.
- Chip "Thêm vào model yêu thích" trỏ `/{alias}/fav?uri=<username>`.

## 5. Row "Model yêu thích" (thay bookmarks)

- Item list cam **không set `bookmark`** (để app không còn "thêm vào bookmarks").
- Module tự ghi vào bảng `bookmarks` của SISI (`database/Sisi.sql`) qua
  `Microsoft.Data.Sqlite` — không cần tham chiếu type SISI:
  ```csharp
  using var conn = new SqliteConnection("Data Source=database/Sisi.sql;Cache=Shared;Default Timeout=10;Pooling=True");
  conn.Open();
  using var cmd = conn.CreateCommand();
  cmd.CommandText = "INSERT OR IGNORE INTO bookmarks (user, uid, created, json, name, model) VALUES ($u,$id,$c,$j,$n,$m)";
  ```
  - `user` = `md5(requestInfo.user_uid)` (+ `"_" + profile_id` nếu có)
  - `uid` = `md5("<site>:<pageUrl>")`; `json` = PlaylistItem (có `time="LIVE"`, `model`, `bookmark`)
- Row đọc: `GET /sisi/models` (`SISI/Controllers/ModelController.cs`) —
  `model != null && json LIKE '"time":"LIVE"'`; channel ở `SISI/SisiApi.cs`.
- Xoá: `GET /sisi/bookmark/remove?id=<uid>` (endpoint bookmarks có sẵn).
- Test end-to-end không cần đăng nhập thật (`ValidateIdentity=false`):
  ```sh
  curl -s -o /dev/null -w '%{http_code}\n' "http://127.0.0.1:9118/cam4/fav?uri=<user>&uid=test1"
  curl -s "http://127.0.0.1:9118/sisi/models?uid=test1"
  ```
  dọn: `curl "http://127.0.0.1:9118/sisi/bookmark/remove?uid=test1&id=$(md5)`

## 6. Site cam ≠ site tube

- Không có `duration`, không phân trang kiểu "trang N của list phim" nếu API dùng cursor.
- Phòng offline/private: vidosik trả lỗi mềm (`stream_links`), không 500.
- Không có "video liên quan" thật trong phòng (Cam4) → bỏ mục Liên quan nếu site không có.
