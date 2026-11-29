# KVS ("Kernel Video Sharing") tube — công thức + bẫy

Áp cho các site chạy engine KVS/Porntex: `javbangers.com` (theme javwhores), `porntrex`, `javwhores`,
`hclips`, `xcafe`, `anysex`, `pornhat`, `megatube`… Nhận dạng nhanh: card `class="video-item"`,
`<div id="list_videos_*">`, player `flashvars: {video_url: '…/get_file/…'}`, phân trang
`data-parameter="from:6011"`, ajax `/get_block`.

Đo đầy đủ trên **JavBangers** 2026-11-24 (module `Modules/Adult/JavBangers`). 8 bẫy dưới đây đều
là lỗi **thật đã dính**, kèm cách đo để không lặp lại.

---

## 1. Trang detail **404 nếu có `/` cuối** — và đừng kết luận "guest bị chặn"

```
/video/117657/japornxxx-31-jun-sakura-sex-cyborg-blowjob    → 200 (87.405 B)
/video/117657/japornxxx-31-jun-sakura-sex-cyborg-blowjob/   → 404
```

- Đây là bẫy tốn nhất của module JavBangers: luôn tự ghép `/video/<id>/<slug>/` → 404 → kết luận oan
  "site chặn guest, phải lấy stream từ `/embed/<id>`". Sai. Trang detail mở bình thường, **có đủ mọi thứ**
  (uploader, categories, related, cả 3 chất lượng) trong **1 request**.
- **LUẬT**: giữ **nguyên `href` của card** (`href="(https?://[^"/]+/video/(\d+)/[^"]*)"`), không tự dựng URL.
- Trước khi tuyên bố "bị chặn", thử **4 biến thể**: có `/`, không `/`, có `?` query, và `/embed/<id>`.
  Ghi lại status + size từng biến thể vào capture. 404 mà **không có** `Just a moment` / `cf-chl` thì
  gần như luôn là sai URL, không phải chặn.

## 2. Mọi metadata + stream nằm trong `flashvars` của detail

```html
<div class="block-user"><div class="username"><a href="…/members/8/"> tarpi </a></div>
flashvars: video_url: '…/117657.mp4'          video_url_text: '480p'
           video_alt_url: '…/117657_720p.mp4'  video_alt_url_text: '720p'  video_alt_url_hd: '1'
           video_alt_url2: '…/117657_1080p.mp4' video_alt_url2_text: '1080p' video_alt_url2_hd: '1'
           video_categories: 'Blowjob, Cumshot, Hardcore'
           video_tags: 'Japornxxx, -31, Jun, Sakura'
           video_models: ''
<div class="related-videos" id="list_videos_related_videos"> … 10 × div.video-item
```

⇒ **đừng parse link `/categories/` trên trang detail** (chỉ có ở nav) — lấy từ `video_categories` /
`video_models` rồi map qua index `/categories/` `/models/` (cache 12h). Xem §3 về chất lượng.

## 3. Chất lượng: 3 lớp `video_url` / `video_alt_url` / `video_alt_url2`

| flashvar | nhãn | file |
|---|---|---|
| `video_url` + `video_url_text` | 480p | `…/<id>.mp4` |
| `video_alt_url` + `_text` | 720p | `…/<id>_720p.mp4` |
| `video_alt_url2` + `_text` | **1080p** | `…/<id>_1080p.mp4` |

- **LUẬT**: `vidosik` trả **dict nhãn → route** (`{host}/<mod>/video.mp4?uri=…&q=<nhãn>`), sắp **cao → thấp**;
  route `video.mp4` khi **không có `q`** thì lấy **chất lượng cao nhất**. Chỉ trả 1 mức 480p = lỗi
  "bỏ hết phần chọn chất lượng" (user phản ứng ngay).
- Chỉ nhận URL chứa `/get_file/` — `video_alt_url*` ở một số video là **redirect về trang detail**, không phải file.
- Kiểm 1080p thật/giả: so `Content-Length` của `q=1080p` vs `q=720p` (chênh ~2× = thật) rồi `play.sh` xem codec.
  Đo được: video 412809 → **1920x1080 / 1.843.665.444 B**, 720p 936.340.126 B.
  Video 117657 → site khai 1080p nhưng **trả cùng file 720p** ⇒ lỗi site, không phải module.

## 3b. Sort của HOME chỉ sống trên `/`, KHÔNG sống trên `/latest-updates/`

Row "New Videos" (`#list_videos_most_recent_videos`, card đầu = 300MAAN 412813) **có** sort control
`#list_videos_most_recent_videos_sort_list`: Most Viewed / Top Rated / Longest / Most Commented / Most Favourited.
Nhưng `?sort_by=` chỉ ăn khi mở **`/`**:

| URL | sha (24 id) |
|---|---|
| `/` | `9627d496` |
| `/?sort_by=duration` | `58b905de` (1587:20 > 1504:38 > 740:35) |
| `/?sort_by=video_viewed` | `2633a39d` |
| `/?sort_by=rating` | `fd519a8e` |
| `/latest-updates/?sort_by=duration` | `9627d496` **y hệt base ⇒ no-op** |

- Phân trang home đã sort: **`/?sort_by=duration&from=02`** (đo tiếp 425:33 > 421:24 > 413:27).
  `/latest-updates/2/` **không** mang sort (pagination của nó chỉ đổi qua ajax `data-parameters`).
- **BẪY**: lấy `/latest-updates/` làm "home" (vì nó cùng nội dung!) rồi kết luận "home không sort được" —
  đây là lỗi thật đã dính, user phát hiện. Trước khi kết luận "no-op", phải thử **cả `/` và đường listing
  riêng** (`/latest-updates/`, `/top-rated/`, `/most-popular/`), vì mỗi đường là một block KVS khác nhau.

## 4. `total_pages` phải đọc link của **chính context**

```csharp
// SAI: quét chung "from:(\d+)" cả trang → member/8 ra 8447 (số của block khác)
// ĐÚNG: ưu tiên "/<c>/<N>/" của context đang mở, chỉ fallback về "from…:N"
```

- Trang KVS nhúng nhiều block (uploaded / favourites / related) nên có nhiều `from…:N`.
- Đo: `member/8` → link `/members/8/150/` (tp **150**), nhưng trong HTML có `from:8447` ⇒ parse ẩu ra 8447.
- Bảng context JavBangers: home `/latest-updates/` → 6011 · `/categories/blowjob/` → 4028/4039 ·
  `/models/yi-yuna/` → 2 · `/members/8/` → 150 · search → **1**.

## 5. Member page: mở được **không cần login**, nhưng phân trang là **AJAX**

- `/members/8/` → 200, 43.659 B (không login), 5 video/trang; **`/members/8/2/` → 404**.
- Chỉ trang 1 là URL thật ⇒ `pg > 1` ép về 1 và `total_pages: 1` (đừng trả `tp 150` rồi để app gọi
  trang 2 = lỗi `playlists`/503).
- Dùng member làm chip **"Người đăng"**: parse `div.block-user .username a[href=/members/<id>/]` → `?c=members/<id>`.
- Card ở list **không có** user (chỉ 2 link nav `/members/` = "Community") ⇒ chip user chỉ lấy từ detail.

## 6. Search: URL **không** phân trang

```
/search/?q=japan  → 200, 71 kết quả
/search/japan/2/  → 404        &page=2 → bị bỏ qua
?action=get_block&block_id=list_videos_videos_list_search_result&from_videos=N → y trang 1
```

⇒ `total_pages = 1`, `pg > 1` ép 1. Đừng hứa phân trang search.

## 7. Tag: **không có trang tag** ⇒ **không có nhóm Thẻ**

- `/tags/` → **502** (đo 2 lần), `/tags/<slug>/` → 404, sitemap không có `type=tags`.
- `video_tags` chỉ là chuỗi chữ ⇒ **không dựng được chip** (chip phải có URL list thật).
  Đừng bịa link `/tags/<slug>/` từ tên tag.
- Related thì **có thật**: `div.related-videos` inline (10 item) + `related_src: '/related_videos_html/<id>/'`
  ⇒ popup mục "Liên quan" dùng `plain:true` → `?rel=` (parser = `Playlist` của chính module, card cùng shape).

## 8. Card list có **2 link cho cùng 1 video** + `video-item` lặp ở nhiều block

- Mỗi `div.video-item` chứa 2 `<a>` (thumb + title) cùng video ⇒ nếu không dedupe theo id, list bị **nhân đôi**.
- Trang detail lại chứa `div.video-item` của *related* ⇒ khi parse related phải **cắt theo container**
  (`div.related-videos`) trước, không quét cả trang.
- Ảnh lazy: `img.cover.lazy-load[data-original]`; duration `div.durations` (`fa-clock-o`); views `div.viewsthumb`.

---

## Checklist trước khi bàn giao module KVS

- [ ] `/video/<id>/<slug>` **không** `/` cuối → 200 (ghi size), và có/không `/` khác nhau thế nào.
- [ ] Đủ **3 chất lượng** trong `vidosik` (`1080p/720p/480p`), `q` rỗng = cao nhất, `play.sh` từng mức.
- [ ] Sort: thử **cả `/`** (home thật) và `/latest-updates/` (listing) — KVS hay khác nhau; trang ≥2 của home
      đã sort dùng `&from=0N`.
- [ ] `total_pages` đo từ link `/<c>/<N>/` của **từng context** (home, category, model, member, search).
- [ ] Context nào không phân trang URL (member, search) → `tp 1` + `pg>1` ép 1.
- [ ] Chip chỉ dùng taxonomy **có URL list thật**; tag không có trang ⇒ bỏ nhóm.
- [ ] Dedupe card theo id; related cắt theo container.
- [ ] Popup: `Người đăng · Thể loại · Diễn viên · Liên quan` (thiếu "Người đăng" là thiếu sót nếu site có
      `div.block-user`).

---

## Bài học quy trình (rút từ chính module JavBangers — làm 1 module mà 3 lần user phải sửa)

1. **Đừng kết luận từ 1 URL sai.** 404/403 chỉ có nghĩa khi URL đúng. Thử biến thể (`/` cuối, query,
   `/embed`, mobile path) trước khi nói "site chặn guest".
2. **Đo bằng đầu ra cuối, không phải HTTP 200.** `vidosik` trả mấy mức? codec bao nhiêu? `play.sh` PASS?
   HTTP 200 + 480p vẫn là lỗi nếu site có 1080p.
3. **`grep` số liệu là bẫy.** `total_pages` đếm bằng `6049` cũng đúng chữ, sai nghĩa. Đếm theo **route thật /
   container thật**, không theo chuỗi xuất hiện.
4. **Không suy ra "site không có X" từ một lần fail.** Trước khi bỏ 1 nhóm popup (tag, user, related), thử
   ít nhất 2 đường (index, trang detail, sitemap) và ghi lại status + size từng đường.
5. **Viết bẫy vào README module NGAY khi phát hiện**, kèm status/size — lượt sau khỏi đo lại, và user thấy
   mình đã hiểu site chứ không đoán.
