# Phân trang, trang chủ lặp, danh mục động (§9, 9a)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.

## Mục lục

  - **9. Phân trang, danh mục và "trang chủ lặp nội dung"** — L14
    - **Triệu chứng: mọi trang home trả cùng nội dung (lặp phim)** — L21
  - **9a. DANH MỤC (genre/studio/actor/…) — lấy TẤT CẢ từ trang site, TUYỆT ĐỐI không hardcode** — L155
    - **9a-0. Menu sổ (`<select>`, form GET) — taxonomy và sort chỉ hiện khi chọn** — L425
    - **9a-1. Mỗi "vũ trụ" nội dung có taxonomy RIÊNG — **đọc NHÃN của site, đừng đoán theo slug**** — L465

---

### 9. Phân trang, danh mục và "trang chủ lặp nội dung"

- Kiểm tra *thật* URL phân trang của site, không đoán. Với WordPress thường là `/page/N/`, nhưng nhiều theme DooPlay đặt phân trang dưới archive cha (ví dụ trang chủ là archive con, phân trang nằm ở `/<archive>/page/N/`).
- **Quy ước "không có trang 1"**: nhiều site chỉ hiển thị `/page/2/`, `/page/3/`…; trang 1 là URL gốc **không** gắn số. Site vẫn có thể *phục vụ* `/page/1/` nhưng đó không phải URL chuẩn. Vì vậy chỉ gắn `/page/N` khi `pg > 1`; tuyệt đối không sinh `/page/1/`.
- Trang chủ nhiều khi **là** trang đầu của một archive; suy ra từ link phân trang có sẵn trong HTML (`<div class="pagination">`) thay vì giả định.
- `total_pages` để `0` nghĩa là load vô hạn; nếu muốn load-more mượt, warm-up trang kế bằng `Task.Run` sau khi trả trang hiện tại.

#### Triệu chứng: mọi trang home trả cùng nội dung (lặp phim)

Có **hai nguyên nhân rất khác nhau**. Phải xác định nguyên nhân nào trước khi sửa.

**A. Lỗi parser — theme render thêm khối lặp ở mọi trang**

Theme DooPlay hay chèn:

- slider/carousel nổi bật ở **đầu trang** (`#slider-movies`, `.slider`, `.featured`, `#featured-titles`),
- sidebar "không kiểm duyệt" nổi bật ở **cuối trang** (`class="sidebar ..."`).

Cả hai khối đều dùng thẻ `<article>` giống hệt phần danh sách chính, nên parser "thấy" chúng và
ghép vào kết quả → **mọi trang đều chung một danh sách phim**.

Cách phát hiện và xử lý:

1. Đếm số `<article>` thô trong HTML và số phim sau khi parse. Nếu parse ra nhiều hơn
   danh sách thật → tìm khối lặp.
2. Tìm container của từng phim bị lặp, xem nó nằm trong wrapper nào (lùi lại vài thẻ cha):

```python
back = html[:index_of_article]
wrappers = re.findall(r'<(?:div|section|aside)[^>]*(?:id|class)="[^"]*"[^>]*>', back)[-3:]
```

3. Cắt HTML về **đúng vùng danh sách** trước khi parse. Nhiều theme có **hai layout khác nhau**
   (archive và danh mục), nên phải dự phòng cả hai:

```csharp
public static string ListHtml(string html)
{
    int start = html.IndexOf("id=\"archive-content\"", StringComparison.OrdinalIgnoreCase);
    if (start < 0)
        start = html.IndexOf("class=\"items full", StringComparison.OrdinalIgnoreCase);
    if (start < 0)
        return html;

    var tail = html[start..];
    foreach (var stop in new[] {
        "class=\"sidebar", "class=\"fixed-sidebar", "id=\"sidebar",
        "id=\"darkfooter", "<footer", "class=\"pagination", "id=\"comments" })
    {
        int at = tail.IndexOf(stop, StringComparison.OrdinalIgnoreCase);
        if (at > 0) { tail = tail[..at]; break; }
    }
    return tail;
}
```

4. **Xác nhận bằng đo, không bằng mắt**: gọi `?pg=1..6`, lấy tập slug từng trang, so sánh chéo
   từng cặp. Kết quả đúng là `0` phép giao ∩ giữa mọi cặp.

**B. Trang chủ là feed gợi ý, không phải danh sách — `?page=N` bị bỏ qua**

Đây là nguyên nhân thứ hai, hay gặp ở site dùng engine gợi ý (Recombee/Algolia).
Trang chủ được ghép từ **nhiều row** và dữ liệu do JS gọi API bên thứ ba trả về
(`recombeeClient.send(...)`), nên:

- URL có `?page=N` bị **bỏ qua âm thầm** → mọi trang trả gần như cùng một tập phim, chỉ khác thứ tự.
- Nút "Tải thêm" trên site là handler `@click` gọi `loadMore()` phía client, **không** phải URL.

Dấu hiệu nhận biết:

```bash
grep -oE 'recombee|algolia|RecommendNextItems|RecommendItemsToUser' /tmp/h.html | sort | uniq -c
```

Cách xử lý đúng (kinh nghiệm từ MissAV):

1. **Đừng dùng trang chủ làm danh sách phân trang.** Tìm một row có phân trang thật và dùng nó làm
   home. Ở MissAV, home gồm các row `Đề xuất cho bạn` (Recombee), `Bản phát hành mới`,
   `Recent update`, `Không kiểm duyệt`, `Ngẫu nhiên`; chỉ row
   `https://missav.live/dm635/vi/release` có `?page=N` thật → đặt làm home.
2. **Row gợi ý đưa vào menu làm một mục riêng** (không phân trang được, nhưng người dùng vẫn
   thích xem). Ở MissAV: `Đề xuất cho bạn → https://missav.live/vi`.
3. **Đừng thử "Tải thêm" thay cho phân trang.** Đã thử: click 3 vòng nút "Tải thêm" → 72 → 168 mục
   nhưng vẫn chồng lấn nặng, vì engine gợi ý trả tập ngẫu nhiên ở mỗi lần, không phải cursor ổn định.

Sau khi đổi URL nguồn ở `Uri()`, **bắt buộc xoá cache cũ** — cache key (`missav::{c}:{pg}`)
không đổi nên vẫn trả kết quả cũ:

```bash
lampac nstop
rm -rf ~/lampac-run/cache/static ~/lampac-run/cache/fdb
lampac nstart
```

Kết quả MissAV sau khi sửa: 4 trang × 12 phim = 48 mục / **42 unique** (lặp nhẹ 2–4 mục ở biên do
site cập nhật bài mới giữa các lần tải), thay vì trước đó 268 mục / 136 unique.

**Cảnh báo chung:** đừng kết luận "lỗi cache" khi thấy trùng. Đo trước:

```python
S = {pg: slugs(pg) for pg in (1, 2, 3, 4)}
for i in S:
    for j in S:
        if i < j and set(S[i]) & set(S[j]):
            print(f'pg{i} ∩ pg{j} = {len(set(S[i]) & set(S[j]))}')
```

5. Khi trùng, **đừng vội kết luận danh mục hỏng.** Phân biệt hai tình huống (đã dính lần trước):

| Tình huống | Dấu hiệu | Kết luận |
|---|---|---|
| Lỗi parser (khối lặp) | **Mọi** cặp trang đều trùng nhau, và cả trang 1–2 lẫn 3–6 | Sửa `ListHtml` |
| Trang chủ là feed gợi ý | Trùng xấu ở **mọi** trang, tổng mục ≫ unique | Đổi home sang row có phân trang thật |
| Taxonomy lỗi phía site | Chỉ trang 1 của danh mục trùng home, nhưng `main p2 ∩ unc p1 ≈ 0` | Danh mục vẫn lọc đúng, giữ nguyên |

Chỉ bỏ danh mục khỏi menu khi **thật sự** không lọc, tức là so với *trang 2* của home mà vẫn trùng.

**D. List lặp PAGE (mỗi trang trả cùng nội dung) — test bằng overlap, không bằng mắt**

Lỗi hay gặp nhất của "list bị lặp" ở Javtiful (2026-11-02): `Uri()` có nhánh `search`
nhưng **quên `pg`** → `?q=x` cho mọi trang, mà cache key vẫn có `pg` nên **p2, p3… trả y
trang 1**; vuốt trang không ra phim mới.

Cách kiểm: mở **trang 2 của site** đọc URL phân trang thật (`/vi/search?q=x&page=2` —
`page` đứng **sau** `q`), rồi đo bằng id:

```python
S = {p: ids(p) for p in (1, 2, 3)}
for i in S:
    for j in S:
        if i < j: print(i, j, len(set(S[i]) & set(S[j])))
```

Đúng là **0** cho mọi cặp. Nhánh nào của `Uri()` cũng phải mang `pg` — thêm route mới thì
test luôn p1/p2/p3, đừng chỉ test p1.

**Đừng dedupe theo `title` để "chữa lặp".** Javtiful up 2 bản cho cùng phim (bản gốc +
`-reducing-mosaic`): 2 `href`/2 id, `title` giống nhau, nhưng **là 2 phim khác nhau và site
có badge chú thích** → user không tính là lặp. Dedupe kiểu đó sẽ mất phim thật (đã thử rồi
bỏ, 2026-11-02). Chỉ dedupe khi trùng **đúng một `href`** (site render khối lặp).

### 9a. DANH MỤC (genre/studio/actor/…) — lấy TẤT CẢ từ trang site, TUYỆT ĐỐI không hardcode

**Đây là lỗi lặp lại ở mọi module.** Từng xảy ra: viết menu bằng mảng genre
hardcode lấy từ **menu nav của trang chủ** → hóa ra site có trang taxonomy
riêng liệt kê **gấp 20 lần**, và user phải báo mới biết thiếu.

**Luật: danh mục phải fetch động từ trang `/genres` (hoặc tương tự). Hardcode
danh sách rút gọn chỉ được dùng làm FALLBACK khi mạng lỗi, không phải là bản
chính.**

Bước 1 — dò xem site có những loại danh mục nào (đừng đoán tên URL):

```bash
for P in genres studios actors directors labels series makers categories tags; do
  printf '  /%-12s ' "$P"
  curl -sL -m 20 -A "$UA" -o /tmp/p.html -w 'http=%{http_code} %{size_download}b ' "https://site/$P"
  grep -o '<title>[^<]*' /tmp/p.html | head -1
done
```

Kết quả PubJav (mẫu điển hình — 5 loại, cùng template, mỗi loại ~312 mục):

| trang | tiền tố path | số mục |
|---|---|---|
| `/genres` | `/genre/` | 315 |
| `/studios` | `/studio/` | 312 |
| `/actors` | `/actor/` | 312 |
| `/directors` | `/director/` | 312 |
| `/labels` | `/label/` | 312 |

Menu nav trang chủ chỉ có **16** genre — đó là lý do dễ sai.

Bước 2 — xác nhận danh sách nằm trong container nào và **không phân trang**
(nếu phân trang thì phải gộp nhiều trang):

```bash
# container + so muc
grep -o 'class="page_list"' /tmp/p.html | wc -l
grep -o 'class="pagination"' /tmp/p.html | wc -l      # 0 => het trong 1 trang
```

Bước 3 — **template HTML giống nhau cho mọi loại**, chỉ khác tiền tố:

```html
<div class="page_list">
  <div class="col-md-2 ..."><div class="list_content">
    <h3 class="list_title"><a href="/studio/madonna" title="MADONNA">Madonna</a>
  </div> <div class="count">(14368)</div></div>
```

`title` là tên đúng phải chấp — text hiển thị bị title-case hỏng
(`Fc2ppv` thay vì `FC2PPV`).

Bẫy phải xử lý cả 5:

1. **`href` không đồng nhất giữa các loại.** `/genres` ra URL **tuyệt đối**
   (`https://pubjav.com/genre/creampie`), `/studios` ra path **tương đối**
   (`/studio/madonna`). Regex phải bỏ phần đầu, chỉ giữ path sau tiền tố.
2. **Phải cắt container trước khi parse.** Menu điều hướng của site nằm trong
   `<body>` **trước** `page_list` và chứa chính các link `/genre/...`, `/studio/...`
   → parse cả trang sẽ ra số mục sai và lẫn tên menu.
3. **Không nhân đôi tiền tố.** Nếu regex đã giữ `genre/creampie` mà code lại
   ghép `prefix + slug` → `c=genre%2fgenre%2fcreampie`. Hoặc regex giữ slug
   trần, hoặc không ghép — đừng làm cả hai. **Luôn kiểm bằng cách đọc 3 URL menu
   đầu ra trước khi deploy.**
4. **Site có mục rác chứa ký tự ẩn.** PubJav có `genre/milf﻿` (FEFF cuối) và
   `genre/﻿sexy-legs` (FEFF đầu) — 404 trên chính site. Bản cắt sạch
   (`/genre/milf`, `/genre/sexy-legs`) thì ra trang thật. Luôn strip
   `\uFEFF \u200B \u200C \u200D \u200E \u200F` khỏi slug và name, **vừa loại
   rác vừa khôi phục mục thật** (315 → 313 genre hữu ích, không phải mất 2).
5. **Tên chứa `:` / `|`** sẽ bị client SISI cắt cụt (xem dưới) → thay bằng `-`.

**Client SISI chỉ hỗ trợ submenu MỘT tầng** — đây là giới hạn cứng, đọc
`~/lampac-run/module/SISI/plugins/sisi.js`:

```js
if (a.submenu) {
  Lampa.Select.show({ title: a.title, items: a.submenu,
    onSelect: (b) => Lampa.Activity.push({ url: b.playlist_url, ... }) });
}
```

Mục cấp 2 có `submenu` riêng sẽ bị đẩy `playlist_url == "submenu"` → màn hình
trống. `processViewMenu` cũng chỉ format title của cấp 1 và 2.

**=> Quy tắc menu chuẩn của user: ĐÚNG 2 TẦNG.**

```
tầng 1:  tên nhóm      — "Thể loại", "Studio"
tầng 2:  toàn bộ mục   — mọi thể loại / studio tìm được trên site
bấm tầng 2 -> ra thẳng list phim, không qua màn hình trung gian nào
```

- **Được** chia nhóm theo chữ cái, **NHƯNG mỗi nhóm phải là một mục TẦNG 1**
  (`Hãng phim #–B`, `Hãng phim B–F`…), không phải `Hãng phim → A → MOODYZ`
  (3 tầng → hỏng). Xem `DirBuckets` ở phần dưới.
- **KHÔNG** bọc thêm một mục trung gian kiểu `Thể loại → Tất cả thể loại →
  Creampie` (3 tầng, mục giữa bị đẩy `playlist_url == "submenu"` → trống).
- Tên tầng 1 **để trần**, không gắn `(313)` — số mục không phải thứ user cần đọc.
  (Trừ hậu tố `(1/2)`, `(2/2)` khi một chữ cái bị cắt làm 2 chunk.)
- Mỗi loại danh mục là **một mục tầng 1 riêng** với một submenu phẳng
  (`Thể loại` / `Studio`), không gộp 627 mục làm một.
- **Ngưỡng 300 mục / submenu** (user chốt 2026-10-03): dưới ngưỡng thì để một
  submenu phẳng; vượt ngưỡng thì `DirBuckets` cắt chunk ≤ 300, mỗi chunk là
  một mục tầng 1.
- Mục tầng 1 không có submenu thì bấm thẳng ra list (`Mới nhất`, `Tìm kiếm`).
- Danh mục lọc không nằm trong trang taxonomy vẫn phải nhét **đầu** submenu tầng 2
  (PubJav: `Censored`/`Uncensored` không có trong `/genres`).

> **⚠️ BẪY "menu chỉ có 2 dòng":** `MenuAsync()` **không được** trả menu rỗng
> `search + sort` rồi chạy nền fetch taxonomy (`Task.Run` + `hybridCache.Set`).
> App cache nguyên response menu của lần gọi đầu cho **cả phiên** → dù background
> xong sau 1s user vẫn chỉ thấy 2 dòng. Phải `await` fetch xong rồi trả menu thật.
> Fetch taxonomy 1 trang chỉ ~1–2s, chấp nhận được. (JavCt: 1479 hãng, lần đầu
> 2.5s, lần sau 0.03s nhờ cache — xem `JavCt/Controller.MenuAsync`.)
>
> Đừng cắt top N taxonomy để "cho nhẹ" (JavCt từng cắt 100/1479 → user tưởng
> thiếu). **Đặc biệt đừng cắt NGẪU NHIÊN** (`DirPick` Fisher-Yates take 40/992
> ở JavGuru): user hỏi "sao lấy có 40 z ní" và không hiểu quy tắc nào cả.
> Server trả hết được; chỉ khi **app cuộn đơ** mới tính chia, và chia phải
> giữ đúng 1 tầng submenu (nhiều mục tầng 1 kiểu `Hãng #–B`, `Hãng C–D`…).
>
> **Taxonomy > 300 mục → `DirBuckets`: gom theo KÝ TỰ ĐẦU rồi cắt chunk 300.**
> JavGuru: 992 hãng + 4669 studio + 540 tag = **6212 mục, 25 dòng menu**. Bốn
> điểm dễ sai đã xử lý (xem `JavGuru/Service.DirBuckets`):
> - Chunk cắt **giữa một chữ cái** (Studio M 459 mục → 2 chunk cùng `M`) phải
>   thêm hậu tố `(1/2)`, `(2/2)`, nếu không menu có hai dòng trùng tên.
> - `CharRank` phải xếp **tăng dần số** (0<1<…<9), không xếp tất cả số cùng
>   hạng — nếu không tên ra `Studio 9–7` theo thứ tự site.
> - Ký tự không phải A–Z (số, `#`, tiếng Nhật) gom vào nhãn `#`; client tách
>   subtitle bằng `:` nên ký tự lạ trong tên mục sẽ bị cắt.
> - Tag đã sort theo **số phim giảm dần** nên chia theo *thứ tự*, không theo
>   chữ cái: `Từ khóa phổ biến` (300) + `Từ khóa 301–540`.
>
> Vài slug trong danh mục site **tự 404** (JavGuru: `studio/1pondo`,
> `tag/anal-sex` — mẫu ngẫu nhiên 45 slug thì 0 chết, tỉ lệ rất thấp). Mục đó
> bấm ra lỗi là của site, không phải lỗi module.
>
> Đã áp dụng cho **JavCt** (51 thể loại + 1479 hãng = 1533 mục → 5 dòng
> `Hãng phim #–B / B–F / F–I / I–M / M–P`) — `JavCt/Service.DirBuckets` là bản
> sao của `JavGuru/Service.DirBuckets`, chỉ khác prefix URL (`/javct?c=`).
> Ở JavCt còn sửa thêm `cats.Take(300)` (cap thừa, hiện chỉ 51 mục) và bỏ
> `await MenuAsync()` tuần tự → `var menuTask = MenuAsync()` chạy song song,
> cold **15.9s → 1.05s**.
>
> **Jable (module mẫu) cũng dính đúng bẫy này** — `MenuAsync` chạy nền
> `Task.Run` rồi `return JableTo.Menu(host, null, null)` ⇒ lần đầu app chỉ thấy
> `Tìm kiếm · Sắp xếp`, phải restart mới có `Thể loại/Từ khoá`. Đã sửa theo
> mẫu **await + ngân sách thời gian + fallback TĨNH**:
> ```csharp
> static readonly SemaphoreSlim menuLock = new(1, 1);
> const int MenuFetchBudget = 10_000;
>
> if (!await menuLock.WaitAsync(3000))          // request khác đang giữ lock
>     return Fallback();                        // → fallback, không treo thêm
> try {
>     if (cache đã có) return cache;            // request trước vừa nạp xong
>     var build = BuildMenuAsync(host, memKey);
>     if (build != await Task.WhenAny(build, Task.Delay(MenuFetchBudget)))
>         return Fallback();                    // hết giờ: fallback, fetch
>     return await build;                       // chạy nền lần sau mới có
> } finally { menuLock.Release(); }
> ```
> `BuildMenuAsync` khởi tạo `cats/tags` bằng `JableTo.FallbackCats/FallbackTags`
> (bảng tĩnh 12 + 114 mục chép từ site) và **chỉ ghi đè khi fetch ra kết quả** →
> không bao giờ có nhánh trả list rỗng. Site chậm/rớt SSL thì user vẫn thấy menu
> đầy đủ ngay lần đầu. Nguyên tắc: **thiếu taxonomy chấp nhận được, thiếu hẳn
> dòng thì không** — luôn có bảng tĩnh dự phòng nếu fetch có thể chậm/lỗi.
>
> **⚠️ BẪY "khởi động rất lâu" — `MenuAsync` gọi shell `curl` trực tiếp, không
> qua hydra.** JavGuru: log ghi `JavGuru: curl (21316ms)` — một lần treo hết 21s,
> chỉ 1/3 trang ra được (`studios=0 tags=0` → mất 2 dòng menu), deadline 25s.
> Trong khi `Index` dùng `FetchHtmlAsync` (hydra trước, curl fallback) chỉ mất
> 300–900ms. Ba nguyên tắc:
> 1. **Taxonomy fetch phải đi qua `FetchHtmlAsync`** (hydra trước) chứ không gọi
>    thẳng `CurlGetRetry`/`CurlGetRetryBoth` — cùng site, cùng đường, chênh 20×.
> 2. **Deadline 25s là quá dài cho menu.** 12s + `Task.WhenAny(..., 8_000)`;
>    hết ngân sách thì trả menu tối thiểu, fetch chạy tiếp cho request sau.
> 3. **Cache danh mục ngắn hạn (60 phút) = mỗi giờ user lại chịu lần chờ dài.**
>    Danh mục `jav.guru` đổi theo ngày → `cacheTime(360)`; random chọn 40/992 hãng
>    không cần làm mới mỗi giờ.
>
> **⚠️ Menu fetch chạy SONG SONG với playlist, đừng await tuần tự.**
> `return PlaylistResult(cache, await MenuAsync())` sau `await InvokeCacheResult`
> ⇒ tổng thời gian là **TỔNG**. Sửa thành `var menuTask = MenuAsync();` ngay đầu
> `Index`, rồi `await menuTask` ở cuối ⇒ thời gian là **MAX**. JavGuru: cold
> 21s → **1.43s**, warm 4ms.
>
> **LU/LUC (`*.tnmr.org`, JavGuru/SupJav) — edge gate TLS fingerprint, KHÔNG phải
> rate-limit (kết luận cũ sai, đã sửa 2026-10-09): system curl + .NET 403,
> `curl_cffi` Chrome 200, IP/header sạch. Resolve server-side như thường,
> playback `Redirect` URL gốc cho app tự tải (y như web), không `HostStreamProxy`.
>
> **MissAV — taxonomy phải lấy bằng CHROME (Playwright), không phải `Http.Get`.**
> `missav.live` chặn TLS fingerprint: `Http.Get` (.NET) và cả `curl` binary đều
> `SSL_connect closed` (curl 000/35); chỉ real Chrome / curl_cffi (impersonate)
> qua được. Đã xác nhận: UA Android, `Accept`, `Referer` đều làm curl_cffi chết;
> UA desktop + KHÔNG header phụ thì curl_cffi được — nhưng module native phải
> dùng Playwright. Mẹo: reuse **một** browser, **tạo 4 tab tuần tự rồi cho
> `GotoAsync` chạy song song** (tạo tab đồng thời thì hỏng), và **giới hạn số
> trang** (MissAV: genres 8 trang ≈ 276 mục, makers 4 ≈ 143; toàn bộ `/vi/genres`
> tới 40 trang/1440 mục — không load hết được). Lần đầu ~13s, sau đó cache 12h
> ~0.01s. Xem `MissAV/Controller.TaxPagesHtmlAsync`; dùng chung `_pageFetchLock`
> với playlist.

Mẫu code:

```csharp
// strip ký tự ẩn do site dính vào slug/title
static readonly char[] Hidden = { '\uFEFF','\u200B','\u200C','\u200D','\u200E','\u200F' };

public static List<(string slug, string name)> Taxonomies(string html, string prefix)
{
    int start = html.IndexOf("class=\"page_list\"", StringComparison.Ordinal);
    if (start < 0) return new();
    int stop = html.IndexOf("class=\"pagination\"", start, StringComparison.Ordinal);
    var box = stop > start ? html[start..stop] : html[start..];

    var res = new List<(string, string)>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // [^"]*? bỏ phần đầu href (URL tuyệt đối lẫn path tương đối),
    // <slug> CHỈ giữ phần SAU prefix -> TaxonomyMenu ghép prefix 1 lần.
    var rx = "<h3 class=\"list_title\">\\s*<a href=\"[^\"]*?" +
             Regex.Escape(prefix) + "(?<slug>[^\"]+)\"\\s+title=\"(?<name>[^\"]*)\"";

    foreach (Match m in Regex.Matches(box, rx, RegexOptions.IgnoreCase))
    {
        string slug = Clean(WebUtility.HtmlDecode(m.Groups["slug"].Value));
        if (slug.Length == 0 || !seen.Add(slug)) continue;
        string name = Clean(WebUtility.HtmlDecode(m.Groups["name"].Value));
        res.Add((slug, name.Replace(':', '-').Replace('|', '-')));
    }
    return res;
}
```

Controller — **cache 12h + deadline**, vì 2 trang ~280KB:

```csharp
async Task<List<MenuItem>> MenuAsync()
{
    if (hybridCache.TryGetValue(ipkey("mod:menu"), out List<MenuItem> hit) && hit?.Count > 0)
        return hit;

    var warm = Task.WhenAll(
        TaxonomiesAsync("genres", "genre/"),
        TaxonomiesAsync("studios", "studio/"));
    try { await warm.WaitAsync(TimeSpan.FromSeconds(7)); } catch { }

    var menu = ModTo.Menu(host,
        warm.IsCompletedSuccessfully ? warm.Result[0] : null,
        warm.IsCompletedSuccessfully ? warm.Result[1] : null);

    if (warm.IsCompletedSuccessfully) hybridCache.Set(ipkey("mod:menu"), menu, cacheTime(720));
    return menu;
}
```

Trả menu kèm **mọi** response `/<route>` (`PlaylistResult(cache, menu)`), cache
12h nên chỉ dựng 1 lần: cold ~2s, warm ~0.01s. Chỉ cache khi có ít nhất một
danh sách thật, không thì menu fallback 16 dòng sẽ đóng băng và mất 299 mục.

**Ngưỡng đủ:** site có bao nhiêu loại danh mục thì lấy hết (genre + studio +
actor + director + label…). Đừng dừng ở genre vì "user chỉ hỏi genre" — nhưng cũng
đừng nhét cả 5 loại vào menu nếu tổng > 1000 mục (JSON menu phình to, mỗi lần
lật trang đều mang theo): khi đó hỏi user chọn loại nào, hoặc chỉ đưa 2 loại
chính lên menu cấp 1 và phần còn lại để sau.

#### 9a-0. Menu sổ (`<select>`, form GET) — taxonomy và sort chỉ hiện khi chọn

Nhiều site **giấu phần lớn category/tag trong `<select>`** của thanh filter, không đưa lên nav.
Bỏ qua là menu thiếu đúng những mục user hay dùng nhất.

```bash
# 1. Liệt kê select + name
grep -o '<select[^>]*name="[^"]*"' home.html

# 2. Bóc option của từng select (value + nhãn)
python3 - <<'PY'
import re, html
s = open("home.html", encoding="utf-8", errors="ignore").read()
for sel in re.findall(r"<select[^>]*>.*?</select>", s, re.S):
    name = re.search(r'name="([^"]+)"', sel)
    print("==", name.group(1) if name else "?")
    for v, t in re.findall(r'<option[^>]*value="([^"]*)"[^>]*>(.*?)</option>', sel, re.S):
        t = html.unescape(re.sub(r"<[^>]+>", "", t)).strip()
        if v: print(f"  {v}\t{t}")
PY
```

Luật khi dùng:

- `<option value="">Tất cả</option>` → bỏ, không phải mục menu.
- `value` có thể là **slug**, **id số**, hoặc **query thô** (`genre=12&quality=hd`) — gửi lại
  nguyên văn, đừng tự ghép path.
- Form GET nhiều `<select>`: phải gửi **đủ** tham số, thiếu 1 cái là filter im lặng không chạy
  (xem `gotchas-site-notes.md` §15b).
- Menu sổ **sort**: mỗi `<option>` là 1 sort → đưa vào dòng 2 menu, nhưng phải kiểm ở từng
  context (xem 9g): `home` / `category` / `tag` / `search` có thể ăn khác nhau.
- Taxonomy trong `<select>` thường **không phân trang** → lấy 1 lần, cache 6–12h.

Bảng cần ghi lại khi khảo sát (để khỏi đoán lúc viết code):

| context | sort thử | tập slug đổi? | kết luận |
|---|---|---|---|
| `/` | `?sort=views` | có | dùng |
| `/category/x/` | `?sort=views` | không | ẩn dòng 2 ở context này |

#### 9a-1. Mỗi "vũ trụ" nội dung có taxonomy RIÊNG — **đọc NHÃN của site, đừng đoán theo slug**

Gặp ở **7mmtv.sx (SevenMM), 2026-10-17**. Site không có một trang genre chung: nó có **nhiều vũ trụ**
nội dung (`censored_*`, `uncensored_*`, `amateurjav_*`, `reducing-mosaic_*`…) và **mỗi vũ trụ có
taxonomy + id riêng**. Prefix trong URL `{prefix}_category/{id}/{name}/{pg}.html` **quyết định vũ trụ
nội dung**, không phải cái id.

**Luật: nhãn nhóm phải lấy từ CHÍNH nav của site**, đừng suy từ slug. Đã dính: slug
`amateurjav_categorylist` bị đoán là "Uncensored" → menu "Thể loại Uncen" trả **toàn phim có mosaic**,
vì nav site ghi nó là **"Amateur Genre"** (amateur Nhật vẫn mosaic). Sai một chữ, sai cả menu.

- **Không dedup / không dùng chung id giữa các vũ trụ.** Cùng tên genre nhưng id khác nhau
  (7mmtv: censored `Chubby`=133 vs uncensored `Chubby`=480) → lấy id vũ trụ này dùng sang vũ trụ
  khác là sai hoặc 404.
- **Cách kiểm chứng rẻ nhất:** href item trong list nói rõ vũ trụ —
  `/en/{censored|uncensored|amateurjav|reducing-mosaic}_content/…`. **Đếm theo kind**, đừng tin
  "thấy khác nhau" bằng mắt (lần đầu tôi chỉ so tên phim đầu bảng rồi tưởng đúng).
- **Vũ trụ có thể KHÔNG có trang index taxonomy.** Ở 7mmtv `uncensored_categorylist` trả **200 nhưng
  0 genre** (16.7 KB, chỉ có nav); `amateur`, `reducing-mosaic`, `clive`, `klive` y hệt; không sitemap.
  ⇒ Khi đó **harvest từ pill/tag trên trang detail** của chính vũ trụ đó.
- Mỗi vũ trụ là **một mục TẦNG 1 riêng**, submenu phẳng, tên để trần (đúng §9, ngưỡng 300 mục).

**Harvest taxonomy khi site không có trang index** (theo ngân sách, đừng dội site):

1. Gom **pool** link detail từ vài trang list của vũ trụ (`{prefix}_list/all/{pg}.html`) rồi cache lại.
2. Đọc từng detail, nhặt cặp `{prefix}_category/{id}/{name}` — **cho phép khoảng trắng trong tên**:
   dùng `[^/'"]+`, **đừng** dùng `\S` ("big breasts", "fair skin" có space → regex cấm `\s` mất nửa list).
3. **Ngân sách ~25 s / 3 luồng / trần ~200 mục mỗi lần build**, kết quả **cộng dồn** vào cache dài hạn
   (7 ngày) → vài lần build là đủ, không dội một lần. Ghi log số đo để theo dõi.
4. **Link detail trên trang list là href TUYỆT ĐỐI** (`https://<host>/en/…_content/…`), không phải
   `/en/…` tương đối. Regex chỉ nhận path tương đối → pool rỗng → menu **im lặng biến mất** (đã dính,
   không exception, không log). Dùng `href="(?:https?://[^"/]+)?(/en/…)"`.
5. **URL genre thiếu `{id}` là trang fallback**: mọi slug rác đều 200, cùng title ⇒ luôn gửi `{id}/{name}`.
6. **Đừng kết luận từ 1 mẫu.** Lấy 1 phim detail thấy khối Genre rỗng rồi kết luận "vũ trụ này không có
   genre" — sai: phim thuộc studio thì có, phim FC2 thì không. Lấy mẫu nhiều phim rồi mới nói.

**Bẫy khác:**

1. **Đi tìm "trang taxonomy gốc" rồi dedup theo tên.** Không có trang đó thì đừng dedup chéo; dedup
   theo tên chỉ ra con số trùng vô nghĩa rồi tưởng mình làm mất dữ liệu.
2. **Gộp các vũ trụ thành 1 list cho gọn menu.** Sai về nghĩa — user lọc theo vũ trụ.
3. **Bỏ mục khi link trả 0/lỗi.** Đo thật rồi giữ nguyên trong menu, ghi số đo vào README module
   (ví dụ đã gặp: mục có checkbox trên trang genre nhưng site tự trả 404 cho mọi dạng URL).

Số mục / URL / id / ngoại lệ 404 của 7mmtv: `Modules/Adult/SevenMM/README.md`.
