# Menu SISI, bẫy menu/phân trang (§9b–9i)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.

## Mục lục

  - **9b. Công thức menu đầy đủ (đã làm: PubJav, MissAV, JavTsunami)** — L34
  - **9c. BẪY SISI: mục menu GỐC không `submenu` → bấm KHÔNG điều hướng (chết im)** — L74
  - **9d. BẪY SISI: phân trang dùng QUERY `?pg=N` — route dạng path sẽ LẶP nội dung** — L145
  - **9e. Menu `search_on` phải trỏ đúng root module, và cache key phải có `search`** — L177
  - **9f. `File` trong module bị shadow bởi `ControllerBase.File(byte[], string)`** — L196
  - **9g. CÔNG THỨC MENU SISI (dùng cho MỌI module, kể cả module mới)** — L204
    - **Trạng thái 26 module — audited 2026-10-06** — L444
  - **9h. BẪY: phân trang bằng JS (không có URL trang) + search endpoint ẩn trong input** — L523
  - **9i. CHUẨN HOÁ MENU + INFO LONG-PRESS (mẫu Av123/123av.com)** — L563
    - **1. Menu của module = ĐÚNG 2 TẦNG (không có tầng 3)** — L568
    - **2. Taxonomy lớn: chia lô 300 + cache đĩa** — L593
    - **3. Năm bẫy phân trang/cache đã trả giá** — L608
    - **4. Hợp đồng long-press: `GET /<route>/genres?uri=<uri detail>`** — L618
    - **5. Luật client (`SISI/plugins/sisi.js`) — phần dễ sai nhất** — L660
    - **6. Gợi ý "vô hạn" kiểu rec2 (chỉ khi site thật sự có)** — L682
    - **7. Bẫy tiêu đề dài → app hiện "Video <id>"** — L697
    - **8. Search bị site chặn theo UA + bẫy retry quá nhanh** — L707
    - **9. Mã phim nằm ở badge, không nằm trong title** — L721
    - **10. StreamHg (SHG): gateway hgcloud.to → player hanerix.com** — L729
    - **11. Lấy HẾT card info, phân loại theo PATH của link (mẫu MissAV, 2026-11-02)** — L741
    - **12. Prefix `dmNNN` của MissAV chết âm thầm → module 503** — L763
    - **13. "Phim liên quan" của MissAV = Recombee, không có API list** — L771
    - **14. Site user-generated (85po): chỉ có "Người đăng" + Tag** — L785
    - **15. Thứ tự ưu tiên module** — L809

---

### 9b. Công thức menu đầy đủ (đã làm: PubJav, MissAV, JavTsunami)

> ⚠️ **Phần dòng 1–2 của 3 module này KHÔNG dùng làm mẫu** — `PubJav` +
> `JavTsunami` chưa sửa, `MissAV` đã sửa (2026-10-06). **Chỉ tham khảo phần
> *lấy taxonomy*** ở dưới. Mẫu chuẩn cho menu = §9g, code thật ở
> `SupJav` / `MissAV` / `JavGuru` / `Eporner`.

Ba module này là mẫu chuẩn **về lấy taxonomy** — module khác cứ copy kiến trúc:

| module | submenu | lấy thế nào |
|---|---|---|
| PubJav | Thể loại 313 + Studio 312 | `/genres` + `/studios`, 1 trang mỗi loại |
| MissAV | Thể loại ~1100 + Hãng ~140 | genres hết 39 trang (p1 lấy số trang, còn lại song song) + makers 4 trang đầu |
| JavTsunami | Thể loại 93 + Tags 999 | `/categories` 4 trang song song + `/tags` 1 trang |

**Recipe 5 bước (copy được):**

1. **Dò trang taxonomy** (mục 9a): thử `genres studios tags makers actors
   labels series categories directors`. Ghi lại path nào 200 + số mục +
   có phân trang không. JavTsunami không có studio (chỉ categories/tags/
   actors) — đừng cố tìm cái không tồn tại, lấy cái site có.
2. **Parser neo container + dedupe theo key**: MissAV neo `text-nord13` +
   lọc href (class đó còn dùng cho link login); JavTsunami tag cloud phải
   strip `<style>` trước (lần đầu `tag-cloud-link` nằm trong CSS). Giữ
   nguyên URL đầy đủ của site (dm-URL MissAV, slug JavTsunami) — đừng
   chuẩn hoá mất thông tin.
3. **Phân trang**: p1 lấy số trang (`?page=N` max), trang 2..N song song.
   Makers/top-list thì cap vài trang đầu theo chốt với user.
4. **Menu 2 tầng + fallback + warm nền + `inmemory`** (code mẫu mục 15d-4):
   trả menu rút gọn/hardcode ngay, warm taxonomy ở background, `Set(...,
   cacheTime(720), true)`. File cache ghi được `List<ValueTuple>` nhưng
   đọc lại không được — đã dính 2 lần.
5. **Verify**: đếm submenu, bấm đầu/giữa/cuối mỗi loại (10 URL là đủ).
   Genre đuôi n=1 là thật, không phải lỗi. Ghi số mục đo được vào commit.

**Còn lại (menu sơ sài, rảnh làm tiếp):** HeoVl, JavGuru, JavHD, JavMoi,
Javtiful, Phe69, Po85, SexDep, Tazzly, TopGai, Viet69kz, Viet69z,
VietSexBlog, Vlxx, XNhau. Tube/cam quốc tế (PornHub, Xvideos, Xhamster,
Porntrex, Eporner, Spankbang, Chaturbate…) để sau cùng — khác bản chất.

### 9c. BẪY SISI: mục menu GỐC không `submenu` → bấm KHÔNG điều hướng (chết im)

Đây là lỗi **cấu trúc menu**, và nó làm chết *mọi* mục "Mới nhất" / "Hot" /
"Phim mới" đặt ở root của bất kỳ module nào.

Code: `~/lampac/SISI/plugins/sisi.js` → `sisiViewFilter(menu, object)`:

```js
onSelect: function onSelect(a) {
  if (a.submenu) { Lampa.Select.show({ items: a.submenu, onSelect(b){
      Lampa.Activity.push({ url: b.playlist_url, page: 1 }); } }); }
  else { sisiViewFilter(menu, object); }   // ← chỉ MỞ LẠI menu, KHÔNG push
}
```

⇒ Chỉ mục **có `submenu`** mới điều hướng tới `b.playlist_url`. Mục gốc
không `submenu` bấm vào chỉ mở lại bộ lọc → user thấy "bấm không ra gì",
hay nói "trống trơn" / "không qua trang".

**Công thức menu đúng cho SISI:**

```csharp
var root = new List<MenuItem>()
{
    new MenuItem { title = "Tìm kiếm", search_on = "search_on",
                   playlist_url = host + "/<module>" },   // search_on OK ở root
};
// Mọi mục điều hướng -> BẮT BUỘC nằm trong submenu
root.Add(new MenuItem { title = "Thể loại", playlist_url = "submenu", submenu = sub });
// sub = [ Mới nhất, Hot, ...cats ] / [ ...tags ]
```

`playlist_url = "submenu"` là giá trị bắt buộc của mục cha (app chỉ đọc
`a.submenu`, không đọc `playlist_url` của cha).

Chỉ `search_on` được để ở root — `sisiViewFilter` lọc nó ra
(`menu.filter(m => !m.search_on)`) rồi tự chèn mục "Tìm" vào đầu danh sách.

**Quét nhanh module nào đang dính lỗi này:**

```bash
grep -rn 'title = "Mới nhất"\|title = "Hot"\|title = "Phim mới"' ~/lampac/Modules/Adult/*/Service.cs
```

Mục nào nằm thẳng trong `root` là mục chết → gộp vào **một submenu nhóm**
(dòng 3+, ví dụ `Bảng xếp hạng`), **không** phải submenu "Sắp xếp" (§9g).

**Danh sách đã quét (2026-10-02) — module CÒ mục chết, chưa fix:**

| module | mục root không submenu (bấm không ra gì) |
|---|---|
| JavCt | "Mới nhất" |
| JavHD | "Mới nhất" |
| JavMoi | "Mới nhất" |
| JavTsunami | "Mới nhất" |
| JavGuru | ✅ **đã fix 2026-10-06** → `Thể loại > Tất cả (trang chủ)` |
| Javtiful | ✅ **fix 2026-10-17** — site đổi design system: `video-card` / `video-card__thumbnail` / `video-card__title`, thêm thẻ QC `video-card--partner`, kênh -> `directory-card` (chi tiết: README module) |
| VietSexBlog | "Phim mới" |

Đúng **mục 9c** (không có mục chết ở root, để nguyên): `Jable`, `Po85`,
`Porntrex`, `XNhau`.
> ⚠️ **Đúng 9c ≠ đúng 9g** — `Jable` và `XNhau` vẫn nằm trong **11 module chưa
> sửa** về mục 9g (dòng 2 không sort list đang mở). Xem bảng ở §9g.

Cách fix mỗi module (sửa lại 2026-10-06 — **cách cũ sai mục đích**):

- ~~gộp hết mục chết (Mới nhất / Hot / …) vào submenu "Sắp xếp" ở dòng 2~~
  ❌ **đừng làm vậy** — "Sắp xếp" không phải chỗ chứa list tổng, xem mục 9g.
- ✅ dòng 2 = **sort cho list đang mở**; mục chết (Mới nhất / Phổ biến) gộp vào
  **một nhóm dòng 3** riêng, ví dụ `Bảng xếp hạng`.

### 9d. BẪY SISI: phân trang dùng QUERY `?pg=N` — route dạng path sẽ LẶP nội dung

`sisi.js:713` (và `569` cho search):

```js
var u = this.account(Lampa.Utils.addUrlComponent(params.url, 'pg=' + (params.page || 1)));
```

App **luôn gắn `?pg=N` bằng query**, không đổi đường dẫn. Nếu module đặt
menu URL là path (`/mod/hot`) mà controller bỏ qua tham số `pg`, thì cuộn
xuống vẫn nhận trang 1 ⇒ **mọi trang trùng nội dung y hệt**.

⇒ **Menu phải dùng query `?c=<path>`** (giống JavCt, Jable):
`host + "/mod?c=hot"`, `host + "/mod?c=tags/big-tits"`.
Đừng dùng `/mod/hot`, `/mod/tags/x` cho menu SISI.

Nếu vẫn muốn hỗ trợ path thì controller **phải đọc `pg` từ query**:

```csharp
[Route("mod/p/{**rest}")]
async public Task<ActionResult> Path(string rest, int pg = 1) { /* đọc cả pg trong path lẫn query */ }
```

**Test chống lặp (bắt buộc, đừng chỉ test trang 1):**

```bash
for p in 1 2; do curl -s "http://127.0.0.1:9118/mod?c=hot&pg=$p" -o p$p.json; done
```

rồi so **phim đầu tiên** của trang 1 và trang 2 — phải khác. Trùng phim đầu
= đang lặp trang.

### 9e. Menu `search_on` phải trỏ đúng root module, và cache key phải có `search`

Mục `search_on` không được app dùng để điều hướng trực tiếp — app đọc
`search.playlist_url`, ghép `search=<encodeURIComponent(value)>` rồi push.
Phải trỏ về URL **không có query sẵn** (`/mod`); trỏ `/mod?c=xxx` sẽ ra
`/mod?c=xxx&search=...` và mọi lần tìm đều bị `c` cũ chi phối.

Nhớ đưa cả `search` và `c` vào `ipkey(...)` của `InvokeCacheResult`, nếu
không các biến thể sẽ đụng cache nhau.

**BẪY khoảng trắng trong search path** (JavCt, 2026-10-02): nhiều site dùng
`/search/<từ1>-<từ2>`, KHÔNG phải `%20` hay `+`. JavCt: `"Yui Hatano"` →
`/search/Yui%20Hatano` và `/search/Yui+Hatano` đều **404** (module trả 503
`playlists`), chỉ `/search/Yui-Hatano` mới 200 (canonical y vậy). Nếu dev
machine không vào trực tiếp được site (SSL fingerprint), thêm route debug tạm
trong module để `Http.Get(..., statusCodeOK:false)` thử nhiều dạng URL rồi đọc
`<title>`/`<h1>` để biết dạng nào ra kết quả — đừng đoán. Code chuẩn:
`search.Trim().Split(' ')` → `Uri.EscapeDataString` từng từ → `string.Join("-")`.

### 9f. `File` trong module bị shadow bởi `ControllerBase.File(byte[], string)`

Trong Controller, ghi `File.AppendAllText(...)` sẽ báo
`error CS0119`. Dùng `System.IO.File.AppendAllText(...)` (chỉ cần khi
debug bằng file, vì `Console.WriteLine` của module **không** vào
`~/lampac-native/lampac-native.log` — xem mục 14(e)).


### 9g. CÔNG THỨC MENU SISI (dùng cho MỌI module, kể cả module mới)

> ⚠️ **Phần SORT đã tách sang skill `lampac-sort`** (định nghĩa sort vs filter, quy trình
> đo `total` + sequence, hợp đồng dòng 2, ClampSort theo context, checklist, cases).
> Mục 9g dưới đây chỉ giữ phần MENU chung; viết/sửa dòng 2 thì mở `lampac-sort`.

> **CHUẨN MỚI, chốt 2026-10-06.** Bản cũ (dòng 2 = "mọi kiểu xếp hạng CỦA SITE"
> + mẫu `Sorts[] = (name, c, sort)` bám cứng `c`) **SAI MỤC ĐÍCH** và là nguyên
> nhân 14 module làm sai — bấm vào category nào nó cũng hiện list tổng của
> một category cố định, không sort gì cả. Đã retracted ở mục 9c (dòng ~1023).

**Dòng 2 = SẮP XẾP CHO LIST ĐANG MỞ** — giữ nguyên `c` / `search` / home của cái
đang xem, chỉ đổi `sort`. Vẫn **đúng 2 tầng** (sisi.js: item cấp 2 có `submenu`
bị đẩy thành `playlist_url == "submenu"` → màn hình trắng).

```
dòng 1   Tìm kiếm                    search_on (được phép ở root — app tự chèn mục "Tìm")
dòng 2   Sắp xếp: <sort hiện tại>     submenu: sort CỦA list này (giữ nguyên c/search)
dòng 3   Bảng xếp hạng               CHỈ NẾU site có list toàn cục (Mới nhất / Phổ biến / …)
dòng 4   Thể loại · Hãng phim · Tags   taxonomy (lấy động, cache 1 lần)
```

> ### ⚠️ LUẬT CỨNG — NGÔN NGỮ MENU (user chốt 2026-11-07)
>
> **Mọi `title` trong menu (và popup nhấn giữ) phải là TIẾNG VIỆT hoặc TIẾNG ANH.**
> Site nguồn Trung/Nhật/Nga/Hàn/Thái… thì **phải dịch** — không đẩy原文 lên menu.
>
> - Áp dụng cho: dòng 1/2/3/4, submenu, tên thể loại/tag/hãng/diễn viên nếu là chữ
>   Hán/Nga/… (tên diễn viên dạng Latin như `Yua Mikami` thì giữ nguyên).
> - Cách làm: bảng `Dictionary<string,string> Trans` + `Translate(name)` trong
>   `Service.cs`, gọi lúc dựng menu **và** ở `/genres` popup. Fallback tĩnh cũng
>   phải dịch sẵn (đừng để menu rơi về fallback lại ra chữ Trung).
> - Menu trộn ngôn ngữ (vd `Mới` + `Популярное`) là **SAI**, coi như lỗi phải sửa.
> - Quét kiểm tra: grep CJK `[一-鿿]`, Cyrillic `[А-Яа-я]`, Thái `[ก-๙]`,
>   Hàn `[ㄱ-ㅎㅏ-ㅣ]` trong `new("…")` / `title = …` của `Service.cs`/`Controller.cs`
>   (bỏ qua comment).


Năm quy tắc:

1. **Row 2 phải mang theo context.** Link của mỗi entry =
   `root + ?c=<c hiện tại>&sort=<sort>` (hoặc `?search=…&sort=…`, hoặc `?sort=…`
   khi đang ở home). Bất kỳ entry nào làm mất `c`/`search` là **sai**.
2. **Title nói lên sort đang chọn**: `"Sắp xếp: " + SortLabel(sort)` — title
   cứng `Sắp xếp` làm user không biết đang sort kiểu gì.
3. **List toàn cục ≠ sort.** `Mới nhất` / `Phổ biến` / `Hot tuần` là **list**
   (1 URL riêng), không phải sort của list hiện tại → đưa xuống **một nhóm
   dòng 3** (ví dụ `Bảng xếp hạng`). Đừng nhét vào dòng 2.
4. **Site không có sort ở context đó → bỏ hẳn dòng 2.** Row 2 chết (bấm gì cũng
   không đổi) còn tệ hơn row 2 vắng. Đừng bịa sort, và **đừng nhét mục
   `Mặc định` vào cho có** — `SupJav` là mẫu đúng: `category/*` → ngày/lượt xem,
   `popular` → ngày/tuần/tháng, `?s=` → **không hiện dòng 2**.
   **Ẩn = bỏ hẳn mục, KHÔNG thay bằng mục khác** ("Video của người đăng",
   "Bỏ lọc", breadcrumb…). Dòng 2 chỉ tồn tại để sort cái đang hiện trên màn
   hình; hết sort thì dòng 2 biến mất, các mục khác tự dồn lên.
   ⚠️ **Ba context hay bị bỏ sót (trả giá 2026-11-02)** — cả ba là block TĨNH,
   site bỏ qua `?sort_by=` (list y nguyên, đã đo bằng cách so tên item):
   - **feed "Người đăng"** — 85po `/en/members/<id>/`, block `uploaded_videos`
     chỉ có pagination `from_videos`, **không có sort list** trong HTML.
   - **"Video liên quan"** — `?rel=` của 85po / MissAV / Av123 (block related
     của trang detail).
   - **row trang chủ** — XNhau `?sh=hot|hay|watching` (path `clip-sex-*` nuốt
     mất `?sort_by=`).
   → Menu các context này = dòng 1 + taxonomy, **không có dòng 2**.
5. **Sort phải whitelist + clamp** trước khi đưa vào **cả `Uri` lẫn cache key**:
   giá trị lạ (WP `post__in`, TurboVid `inval1d`…) có khi trả **list rỗng** →
   `PlaylistResult` `OnError` → 503.
6. **Whitelist sort là THEO CONTEXT, không phải theo site.** Cùng 1 giá trị có
   thể **sống ở list này, chết ở list kia** — `MissAV` đo 2026-10-06:
   `released_at` đổi list thật trên `dm301`/`dm539`/`search`, nhưng **chết
   hoàn toàn** trên home (`dm635/vi/release`, sequence y hệt cả trang 1 + 2)
   và trên 726 genre `/dmNN/en/genres/*`; còn `views` đổi list ở mọi context
   đã đo. → `SortsFor(search, c)` trả tập sort của context, `ClampSort` ép
   sort lạ/về sai chỗ thành `null`; **context chưa đo thì mặc định chỉ hiện
   sort đã đo được** (đừng bịa, đừng để entry chết lọt vào dòng 2).
   ⚠️ **So cả SEQUENCE, đừng chỉ so set**: `search` + `released_at` trả **cùng
   bộ 12 phim nhưng thứ tự khác** → so set sẽ phán sai là "chết".

**Tách head/base (bắt buộc khi taxonomy được cache):**

- **head** (dòng 1 + 2): phụ thuộc `search`/`sort`/`c` → dựng lại **mỗi request**
  (2 object, rất rẻ, KHÔNG cache).
- **base** (dòng 3+): taxonomy ~nghìn mục, **không phụ thuộc context** → cache
  đúng 1 lần. Cache key context-free (MissAV `ipkey("missav:menu")`).

**Nếu site cho sort khác nhau theo context** (SupJav: `category/*` → ngày/lượt
xem, `popular` → ngày/tuần/tháng, `?s=` → **không có sort thật** — đã đo trực
tiếp supjav.com `?s=ssis&sort=views|week` == `?s=ssis`, cả trang 2 cũng trùng,
trong khi control `/popular?sort=week` thì KHÁC; **MissAV**: `released_at` chỉ
sống trên `dm301`/`dm539`/`search`, chết trên home + 726 genre — xem quy tắc 6)
thì dùng `ClampSort(c)`
để (a) lọc submenu theo context và (b) ép sort về hợp lệ, tránh title lệch với
list thật. Context không sort được thì **bỏ hẳn dòng 2** (quy tắc 4).

**Mẫu code (copy được) — lấy từ SupJav / MissAV / JavGuru đã sửa:**

```csharp
// ---------- Service.cs ----------
public static readonly (string name, string sort)[] Sorts =
{
    ("Mới nhất",  ""),          // sort rỗng = mặc định của site
    ("Xem nhiều", "views"),
};

public static readonly string[] SortWhitelist = { "views", "week", "month" };

public static string NormalizeSort(string sort)
{
    if (string.IsNullOrWhiteSpace(sort)) return null;
    sort = sort.Trim().ToLowerInvariant();
    // sort lạ (WP post__in, TurboVid inval1d...) -> null, đừng để lọt vào Uri
    return Array.IndexOf(SortWhitelist, sort) >= 0 ? sort : null;
}

public static string SortLabel(string sort) =>
    string.IsNullOrEmpty(sort) ? "mới nhất"
    : sort == "views" ? "xem nhiều" : sort;

// Tap sort theo CONTEXT (SupJav/Javtiful): null = site khong sort duoc o day
public static (string name, string sort)[] SortsFor(string search, string c)
{
    if (!string.IsNullOrWhiteSpace(search)) return null;   // ?s= khong co sort
    if (string.IsNullOrWhiteSpace(c)) return null;
    if (c == "popular") return PopSorts;
    if (IsTaxonomy(c))  return TaxSorts;
    return null;
}

// Gop sort ve dung tap cua context TRUOC khi vao cache key
public static string ClampSort(string sort, string search, string c)
{
    var opts = SortsFor(search, c);
    if (opts == null) return null;
    sort = NormalizeSort(sort);
    if (string.IsNullOrEmpty(sort)) return null;
    foreach (var o in opts) if (o.sort == sort) return sort;
    return null;
}

// HEAD: phụ thuộc search/sort/c -> dựng lại mỗi request, KHÔNG cache
public static List<MenuItem> MenuHead(string host, string search, string sort, string c)
{
    string root = host + "/mod";
    string link(string s)
    {
        string q;
        if (!string.IsNullOrWhiteSpace(search)) q = "search=" + HttpUtility.UrlEncode(search);
        else if (!string.IsNullOrWhiteSpace(c)) q = "c=" + HttpUtility.UrlEncode(c);
        else q = "";                                   // đang ở home
        if (!string.IsNullOrEmpty(s)) q += (q.Length == 0 ? "" : "&") + "sort=" + s;
        return q.Length == 0 ? root : root + "?" + q;
    }
    var res = new List<MenuItem>
    {
        new() { title = "Tìm kiếm", search_on = "search_on", playlist_url = root }
    };

    // QUY TẮC 9g #4: context KHÔNG sort được -> KHÔNG hiện dòng 2
    // (row 2 chết còn tệ hơn row 2 vắng; đừng nhét "Mặc định" vào cho có).
    var opts = SortsFor(search, c);
    if (opts == null || opts.Length == 0) return res;

    var sub = new List<MenuItem>(opts.Length);
    foreach (var (name, s) in opts) sub.Add(new(name, link(s)));
    res.Add(new() { title = $"Sắp xếp: {SortLabel(sort)}",
                    playlist_url = "submenu", submenu = sub });
    return res;
}

// BASE: không phụ thuộc search/sort/c -> cache 1 lần
public static List<MenuItem> Menu(string host, cats, tags)
{
    var root = new List<MenuItem>();
    if (cats?.Count > 0) root.Add(new() { title = "Thể loại", playlist_url = "submenu", submenu = cats });
    if (tags?.Count > 0) root.Add(new() { title = "Từ khoá",  playlist_url = "submenu", submenu = tags });
    return root;
}
```

```csharp
// ---------- Controller.cs ----------
async public Task<ActionResult> Index(string search, string c, int pg = 1, string sort = null)
{
    ...
    sort = ModTo.NormalizeSort(sort);      // TRƯỚC khi vào cache key

    var menuTask = MenuAsync(search, sort, c);
    var cache = await InvokeCacheResult(ipkey($"mod:{search}:{c}:{sort}:{pg}"), ...);
}

async Task<List<MenuItem>> MenuAsync(string search, string sort, string c)
{
    var menu = ModTo.MenuHead(host, search, sort, c);   // dòng 1 + 2
    var baseGroups = await MenuBaseAsync();             // dòng 3+, cache 1 lần
    if (baseGroups?.Count > 0) menu.AddRange(baseGroups);
    return menu;
}
```

**Cũng phải sửa `Uri()` cho sort đi tới MỌI nhánh.** Hai lỗi thường gặp
(đã dính ở JavGuru + MissAV): `return` trước đoạn ghép sort (⇒ **search mất
sort**), và chỉ ghép trong nhánh `c` (⇒ **home mất sort**). Ghép `?sort=` /
`?orderby=` **sau** đường dẫn phân trang.

**Danh sách kiểu sort — soi web, đừng bịa.** Mỗi site khác nhau:

| site | cách sort |
|---|---|
| jable.tv | path `/latest-updates/`, `/new-release/`, `/hot/` + query **`?sort_by=video_viewed{,_today,_week,_month}`** (4 tab AJAX) |
| site chỉ có query | `?sort=latest-updates`, `?sort=most-popular` (xem Po85 / Porntrex / XNhau) |

**Cách đo sort (không cần đoán) — và PHẢI đo theo từng context:**

```python
# 1. lấy data-parameters của tab sort: sort_by:video_viewed_week
# 2. thử dạng query trên thẳng URL rồi so set phim có đổi không:
#    /hot/?sort_by=video_viewed_today   vs   /hot/
# 3. LẶP LẠI cho MỌI context: / , /category/X/ , /tag/X/ , /studio/X/ , /?s=
#    một giá trị có thể ăn ở đây mà chết ở kia.
```

- Kết quả **phải so TOÀN BỘ danh sách (set + THỨ TỰ), không so phim đầu** —
  2 sort khác nhau có thể trùng phim đầu nhưng khác phần đuôi; 2 sort trùng
  **sequence** mới là no-op.
  ⚠️ **Chỉ so set sẽ phán sai**: `MissAV` `search` + `released_at` trả **cùng
  12 phim nhưng đảo thứ tự** → set giống hệt mà sort VẪN có tác dụng (đo
  2026-10-06, control `search=ssis` vs `search=SSIS` = YÊN nên không phải churn).
- **3–4 giá trị phân biệt là đủ.** SupJav 3 giá trị, MissAV thử **46** chỉ ra
  được 2, JavGuru thử 17 ra 3 (`post__in` trả list rỗng → 503 nếu không whitelist).
- **Fetch site trực tiếp bị chặn** (Cloudflare, SSL-reset như `missav.live`) →
  **đo qua chính module**: `Uri` đã ghép sort sẵn, gọi
  `http://127.0.0.1:<port>/<mod>?c=<url>&sort=<giatri>&pg=1` rồi so `list` —
  đúng 100% tool của Lampac, không cần proxy mới.
- **Trang `sort` đổi list nhưng ĐỔI LUÔN category filter** = site bỏ lọc →
  row 2 vô nghĩa cho context đó (cần kiểm: `pageA?sort=x` ∩ `pageB?sort=x`
  = 0 thì còn tôn trọng filter; = hết là không).

**Phân trang + sort phải ghép đúng thứ tự**: `?sort_by=` đặt SAU đường dẫn
có phân trang → `/hot/2/?sort_by=video_viewed_week` (không phải
`/hot/?sort_by=...&page=2`, web bỏ qua `page`).

**Sort 2 tầng (sort + period) — bài học JavHDToday 2026-10-07.** Ngoài sort
1 chiều, nhiều site có dropdown THỨ 2 là khoảng thời gian (today/yesterday/
week/month/year) áp dụng TRÊN sort đang chọn: `<base>/<sort>/<period>/`
(vd `big-tits/popular/today/`). Menu SISI thể hiện bằng **dòng 2b "Thời gian"**
(kiểu PubJav dòng 2b "Năm"): `WithPeriod` giữ sort, chỉ đổi period.

Ba điểm dễ sai:
1. **Period chỉ sống khi đã có sort.** Trang base chưa chọn sort KHÔNG có
   link period nào (HTML `/big-tits/` không chứa `/today/`...) → `PeriodsFor`
   trả null khi sort rỗng; period đứng một mình thì bỏ.
2. **Tách `c` từ phải sang** (`SplitPath`): bóc period trước, rồi sort, còn
   lại là base. `BasePath` cũ chỉ bóc 1 segment sẽ nhầm period thành base
   (`big-tits/watched/today` → base `big-tits/watched` → URL chết).
3. **URL trang 2 đọc từ pagination HTML của chính site**, đừng đoán:
   base `/<slug>/recent/<N>/`, sort `/<slug>/<sort>/<N>/`,
   period `/<slug>/<sort>/<period>/<N>/`. Code từng đoán
   `/<slug>/<sort>/recent/<N>/` → sai.

**Checklist audit sort cho MỌI module tự làm (4 câu hỏi, đo live từng cái):**
1. Home có sort không? (có → dòng 2 ở home; không → ẩn như JavCt home)
2. Genre/category có sort không? (sort có tôn trọng filter? `pageA?sort=x ∩
   pageB?sort=x = 0` thì còn lọc; = hết là site bỏ lọc → row 2 vô nghĩa)
3. Maker/studio/actor/search có sort không? (SupJav search không sort thật;
   JavHDToday search `?s=&o=` có sort thật)
4. Sort 1 chiều hay 2 tầng? (trang sort có dropdown thời gian/năm/... thứ 2
   không → có thì thêm dòng 2b `WithPeriod`, kiểu PubJav "Năm" / JavHDToday
   "Thời gian")

**Chỉ lấy những gì site thật sự có** — jable có `/models/` (214 trang) nhưng
mỗi model lại 404 (`/models/diana/` → 404) nên bỏ, đừng dựng menu hỏng.

#### Trạng thái 26 module — audited 2026-10-06

| # | module | trạng thái |
|---|---|---|
| 1 | **Eporner** | ✅ **mẫu menu §9g đơn giản nhất** (không cần clamp) — `Menu(host, search, sort, c)` + key `Eporner_menu_{host}_{sort}_{c}` |
| 2 | Ebalovo | ✅ đúng |
| 3 | HQporner | ✅ đúng |
| 4 | Po85 | ✅ **đã sửa + verify live 2026-10-08** (sort KVS `?sort_by=` THAT cả 6 (post_date/video_viewed/rating/duration/most_commented/most_favourited) trên home/genre/tag/search; MenuHead "Sắp xếp: \<cur\>" giữ context + mục mặc định (Trang chủ/Liên quan); sort cũ (latest-updates/top-rated/most-popular/4k) GIỮ NGUYÊN path riêng vì `/top-rated/` ≠ `/?sort_by=rating`, do live; menu: Thể loại = 6 vùng `/categories/` + Tags = 27 mục curated (2711 tag `/tags/` toàn tiếng Trung + không count → không lên menu nổi, đã thử buckets rồi back) ; ✅ **fix 2026-10-17**: locale `/en/`, link `/en/v/{id}.html`, phân trang path `/{pg}/`, tag/category `/en/tags|categories/`, player bỏ `flashvars` → `var x={video_url,video_alt_url}` + `?v-acctoken=` (KVS 15.8.3) |
| 5 | PornHub | ✅ đúng |
| 6 | Porntrex | ✅ đúng |
| 7 | **SupJav** | ✅ đúng — **đã sửa 2026-10-06** (head/base, `ClampSort` theo context, `Bảng xếp hạng`) |
| 8 | Xhamster | ✅ đúng |
| 9 | Xvideos | ✅ đúng |
| 10 | XvideosRED | ✅ đúng |
| 11 | Mbbg | ✅ site không có sort → dòng 2 vắng là **đúng** |
| 12 | SexVietDam | ✅ site không có sort → dòng 2 vắng là **đúng** |
| 13 | **MissAV** | ✅ **đã sửa 2026-10-06** (head/base; `Uri` ghép sort cho cả search + home; **`SortsFor` theo context** — home·genre·hãng chỉ [Mặc định, Xem nhiều], `search`·dm301·dm539 mới có `Ngày phát hành`; `ClampSort` trước cache key) |
| 14 | **JavGuru** | ✅ **đã sửa 2026-10-06** (head/base; `Uri` ghép sort cho search; whitelist chặn `post__in`) |
| 15 | Jable | ✅ **đã sửa 2026-10-06** (`0859a189`; context sorts, home/search ẩn dòng 2, hot 3 sort, taxonomy 4 sort, sửa `Slugs()`) |
| 16 | JavCt | ✅ **đã sửa + verify live 2026-10-06** (qua proxy `geo`; head/base; home 4 sort, `amateur`/`uncensored`/`censored` 3 sort, genre/studio/search **không hiện dòng 2**; sửa `UriSort` đá home về `/amateur`) + **lazy player 2026-10-09** (popup `~10s → 0.5s`; `/vidosik` chỉ liệt kê 13 server + `/video` resolve đúng 1 server; server mới **F4 = f4s.top/f4stream** (`embed /e/id` → `data-api /api/play` → JSON `{url:/v/token,type:hls,expires_in:300}` → master m3u8, cache pack 4p; do live + verify 302); **DD chết site-wide** (`We are updating`, cả phim mới lẫn cũ → cho xuống cuối list, nút thật F4/FL/US/PM lên trước) |
| 17 | JavHDToday | ✅ **đã sửa + verify live 2026-10-07** (`4caf027d` parser JSON + retry; `5714ca27` sort genre thật — dropdown 8 sort theo PATH, home browse_videos, search o=; dòng 2 home 8/genre 8/search 6; **sort 2 tầng** — dòng 2b "Thời gian" today/yesterday/week/month/year + `SplitPath` tách phải-sang + URL trang 2 đọc từ pagination HTML site) + **maker/search 2026-10-08** (site default = recent, `o=recent` chuẩn hoá về rỗng; `relevance` là thứ tự riêng; `discussed/downloaded` site bỏ qua; chỉ `o=popular/rated` mới có sort con `t=` → dòng 2b search; KHÔNG thêm lọc duration/categories — user chốt chỉ 1 dropdown sort) |
| 18 | JavMoi | ❌ chưa sửa |
| 19 | JavTsunami | ✅ **đã sửa + verify live 2026-10-08** (sort `?filter=` THAT cả 4 (latest/most-viewed/longest/random) trên home/genre/tag/search — base home/genre/tag = latest, base search = relevance; MenuHead "Sắp xếp: <cur>" mọi context + base Thể loại (93) + Tags top 100 theo count `aria-label`; `SplitFilter`/`WithFilter`, phân trang `/page/N` + `/<base>/page/N`; bẫy: mirror parse tag `tag/tag/` hỏng + skip `tag/` nuốt hết) |
| 20 | **Javtiful** | ✅ **đã sửa 2026-10-06** (head/base; `SortsFor(c)` theo context — 4 list toàn cục 7 sort, `category/*`·`channel/*`·`javmost` 2 sort, home·search **không hiện dòng 2**; 2 mục không phải sort → nhóm dòng 3 `Danh sách khác`) |
| 21 | Vjav | ❌ chưa sửa |
| 22 | XNhau | ✅ **đã sửa + verify live 2026-10-08** (sort KVS `?sort_by=` THAT cả 6 (post_date/video_viewed/rating/duration/most_commented/most_favourited) trên home/genre/tag/search — base list = Mới nhất, base search = Liên quan; MenuHead "Sắp xếp: \<cur\>" giữ context + "Trang chủ" reset; legacy `?sort=clip-sex-moi\|hot\|hay` map về sort_by; trang tag `/tags/<slug>/` có sort nhưng 14634 tag không lên menu) |
| 23 | ClipHotVN | ❌ chưa sửa |
| 24 | PubJav | ✅ **đã sửa 2026-10-07** (`6ae8f6d0` + `5714ca27`; sort THẬT cả genre/studio — form GET đủ 4 query; dòng 2 Sắp xếp + 2b Năm; lazy-resolve `ba4106e4`) |
| 25 | Spankbang | ❌ chưa sửa |
| 26 | SexTb | ✅ **đã sửa + verify live 2026-10-06** (qua proxy `geo`; vá bug `Uri` nuốt query; head/base; genre/studio 8 sort, home/search **không hiện dòng 2**; `ClampSort` trước cache key) |
| 28 | **JavSub** | ✅ **module MỚI 2026-10-09** (`javsub.blog`, blog Việt theme sex4a: list `.item` + `a[href=/phim-sex/]`, phân trang `?page=N`, search `/search?k=`; **KHÔNG sort** (do live: home/nav/footer/detail không control sort nào → không dòng 2); taxonomy `/?view=the-loai` 42 mục sort count desc (bỏ Livestream 0 phim → menu 41) + Tag 2 mục nav (site không có trang tag index, `?view=tag` = home); **lazy player**: detail 2 nút Server 1/2 (`data-source` player JW); Server 1 = streamforester (`POST .../videos/<id>/config?d=` → sources, POST 404 từ server thì fallback Chrome mở embed thật); Server 2 = vcast alias (sources inline sẵn trong `videoData`, khỏi POST); cả 2 verify 302 + master `#EXTM3U` thật) |

| 27 | **dujav** | ✅ **module MỚI 2026-10-06** (`d.dujav.com`: fetch thường 200, 1 regex `data-video-id`; `SortsFor` — home/category/actor 6 mục, `popular` 3 mục, search ẩn dòng 2; taxonomy Thể loại 499 (đủ, chia bucket) + Danh sách + Kiểm duyệt; **KHÔNG nhóm Diễn viên** — site 38k, lấy vài chục vừa thiếu vừa khó chịu. **Player 2 backend đều phát OK**: `uncenxcdn` (m3u8 trực tiếp) + `helvid` (chuỗi play page upload18 → cookie `u18ps` → Referer u18, kèm cả 2 vào master + segment qua proxy). 3 bug đã fix: regex loose ăn cắp URL helvid / cookie cache phải dạng `Dictionary` (string trần miss) / stream helvid bắt buộc qua proxy cùng egress (app direct `manifestLoadError`, Chrome headless không qua CF) |

> **BLACKLIST (đừng đụng vào — user chốt 2026-10-06):**
> `JavDock`, `JavXXX` — player mã hóa, đã từng bỏ vì không giải được.
> Bài học từ `dujav` (cùng họ player nhưng bản không mã hóa chạy ngon):
> với họ player này thì **player không phải vấn đề, vấn đề là web** — gặp lại
> chỉ soi phía web (cách site nhả token/API), đừng mặc định bó tay ở player.
> Nguyên tắc 2026-10-06 (đúc từ `dujav`/`helvid`): **ngoại trừ mã hóa nặng/DRM
> (decoder không tồn tại phía client), không có stream nào là không lấy được
> bằng request thường** — lần đúng chuỗi session (trang play trung gian →
> cookie → Referer đúng) là xong, đừng vội kết luận "chặn" khi mới thử thiếu
> chuỗi.

> **Cảnh báo:** §9b vẫn ghi `PubJav / MissAV / JavTsunami` là "mẫu chuẩn" —
> **chỉ copy phần lấy taxonomy** từ đó; phần dòng 1–2 của menu luôn theo §9g,
> code thật xem ở `Javtiful` (mẫu chuẩn) / `SupJav` (chỉ đọc code — site PAUSED) /
> `Eporner` / `MissAV` / `JavGuru`.
> Còn **11 module chưa sửa** (bảng trên).



**Lý do không test thêm — môi trường curl ≠ môi trường app:**

curl trên máy Termux đi theo một đường mạng, một TLS stack, một IP; app Lampa
trên điện thoại đi đường khác. Với CDN nhạy cảm (turbovidhls, cdn-centaurus,
`*.tnmr.org`) cùng một URL có thể:

- curl chạy `000`/`200` xen kẽ trong khi app chạy mượt (hoặc ngược lại),
- 200 ở shell nhưng app timeout vì DNS/MTU/buffer khác nhau,
- app lỗi ở bước hls.js mà curl không có bước đó để lộ.

Nên **sau khi đạt tiêu chí trên, dừng lại và giao user test trên app** — đó là
môi trường quyết định. Mồi thêm vòng curl không tăng độ tin cậy, chỉ tốn thời
gian và dễ dẫn tới sửa nhầm code đang đúng.

**Ngoại lệ — chưa được giao khi:**

- Route nào của home/search/category chưa xác nhận ra item.
- Phân trang lặp phim giữa các trang (chưa qua kiểm tra `pg ∩ pg = 0`).
- Module chưa `loaded module:` trong log sau restart.
- Có `error CS`, exception trong log, hoặc `503` liên tục ở `/vidosik`.

**Phần còn lại (server 2/3 chưa làm) thì ghi rõ trong bàn giao**, để user quyết
định có làm tiếp hay không. Đừng tự ý làm nốt rồi báo "xong hết".

---

### 9h. BẪY: phân trang bằng JS (không có URL trang) + search endpoint ẩn trong input

**Triệu chứng**: home trả 32 card, nút trang là `<span class="pagination-number"
data-page="2">` hoặc `<a href="#">`, URL **không** có `?page=` → dựng trang 2 theo
URL là bất khả thi; menu xong bấm "trang 2" chỉ lặp nội dung.

**Cách tìm (2 request)**: mở JS của page (`/static/js/pages/*.js`, hoặc bundle
`main.js`) rồi grep `fetch(`, `?page=`, `per_page`:

```bash
grep -oE "fetch\([^)]{0,120}|/api/[A-Za-z0-9_/?=&.-]{2,60}" index.js
# -> fetch('/api/video/latest?page=' + page + '&per_page=32'
```

Gọi thử API đó; nếu trả JSON thì **dùng thẳng JSON, khỏi parse HTML**:
`{page, per_page, total, total_pages, videos:[{id,title,url,cover,resolution,duration_fmt,...}]}`.
`total_pages` dùng để clamp `pg` (vượt là site trả rỗng).

**Đừng suy ra "site chỉ có 1 trang"**: home Sotuka là JS-API, nhưng
`/phim-sex-moi`, `/phim-sex-tag/<slug>`, `/phim-sex-tim-kiem` lại `?page=N` thật →
**2 parser trong 1 module** (JSON cho home, HTML cho phần còn lại) là bình thường.

**Search endpoint**: đừng đoán `/search?q=` (trả 404). Đọc từ input trong HTML:

```html
<input class="search-input" data-search-type="video"
       data-search-url="https://sotuka.com/phim-sex-tim-kiem">
```

→ `<path>?q=<từ khoá>&page=N`. Sai tên tham số → site trả **400** (không phải 404,
nên đừng kết luận "site không có search"). Đo 1 lần 4 biến thể `q`/`keyword`/`s`/`search`
kèm `số card` (`class="video-card"`) thay vì đoán từng cái.

| dạng phân trang | dấu hiệu trong HTML | lấy trang N |
|---|---|---|
| query | `<a href="...?page=2">` | `?page=N` |
| path | `/page/2/`, `/{N}/` | ghép path (xem §9d) |
| **JS + API** | `data-page`, `data-total`, href `#` | `GET /api/...?page=N` (JSON) |


### 9i. CHUẨN HOÁ MENU + INFO LONG-PRESS (mẫu Av123/123av.com)

> Áp dụng cho mọi module mới. Mẫu thật: `Modules/Adult/Av123/{Service,Controller,ModInit}.cs`
> + `SISI/plugins/sisi.js`. Đo 2026-11-01.
> Hợp đồng JSON của popup (`{items, groups}`, `plain`, `play`, thứ tự nhóm, cache, anti-pattern)
> nằm ở skill **`lampac-popup`** — đọc trước khi viết route `/genres`.

#### 1. Menu của module = ĐÚNG 2 TẦNG (không có tầng 3)

> Đừng lẫn với **menu long-press `/genres`**: cái đó **chỉ 1 tầng** — xem §4.

SISI chỉ serialize **một** cấp `submenu`; client `Lampac.Select` cũng chỉ đi được 1 cấp.
Đừng thiết kế 3 tầng rồi hỏi "sao bấm không ra".

Thứ tự dòng chuẩn (16 dòng cho 123av):

| dòng | nội dung | ghi chú |
|---|---|---|
| 1 | `Tìm kiếm` | `search_on = "search_on"`, `playlist_url = host + "/<route>"` |
| 2 | `Sắp xếp: <label>` | **tất cả** sort của site, mỗi sort 1 dòng con; giữ nguyên `c`/`search` hiện tại |
| 3+ | nhóm nav site (`Mới & Hot`, `Trending`, `Types`, `Amateur`, `Uncensored`…) | mỗi nhóm 1 submenu |
| cuối | `Thể loại 1-300`, `Thể loại 301-504`, `Hãng 1-300`… | chia lô, xem mục 2 |

Luật:
- **Nhãn lô ghi khoảng, không ghi số thứ tự**: `Thể loại 1-300` ✅, `Thể loại 1` ❌.
  Công thức: `title + " " + (i*chunk+1) + "-" + (i*chunk+part.Count)`; nếu chỉ 1 lô thì
  `title + " 1-" + list.Count`.
- Dòng 2 phải phản ánh sort **đang mở** (`"Sắp xếp: " + SortLabel(sort)`), và URL của
  từng sort phải mang theo `c` + `search` đang có — không thì bấm sort là mất ngữ cảnh.
- Trang "cố định" (`/en/hot`, `/en/new`) **không** được tự gắn `sort=` vào URL:
  `string q = string.IsNullOrWhiteSpace(sort) ? "?page=" + pg : "?sort=" + sort + "&page=" + pg;`

#### 2. Taxonomy lớn: chia lô 300 + cache đĩa

123av có 504 thể loại và 1.905 hãng (32 trang `a.mcard`) — không được nhét hết vào
1 submenu, cũng không được crawl lại mỗi lần mở menu.

    const int chunk = 300;   // 1 submenu tối đa 300 dòng
    for (int i = 0; i < total; i++) { ... }

- **Sắp theo số phim giảm dần** trước khi chia lô → lô đầu là phần user cần nhất.
- Cache RAM + **cache đĩa** (`taxo.json` ngay trong thư mục module, TTL 720 phút).
  Restart app không phải crawl lại.
- Crawl warm chạy trong `ModInit.Loaded()` bằng `try { XxxController.WarmTaxo(); } catch { }`
  (không chặn startup), và **dùng semaphore riêng** với đường phục vụ user
  (`_warmGate` ≠ `_netGate`) — gộp chung là crawl 32 trang làm nghẽn request user → 503.

#### 3. Năm bẫy phân trang/cache đã trả giá

| bẫy | dấu hiệu | cách chữa |
|---|---|---|
| `&amp;page=` | `Pages()` luôn trả 1, `total_pages` = 1 | regex `(?:[?&]|&amp;)page=(\d+)`; ưu tiên đọc `pager__total` (`/ 5000`) |
| `InvokeCacheResult` cache cả `e.Fail` | sửa code xong vẫn 503 suốt TTL | tăng version key (`av123:v1:` → `av123:v2:`) sau mỗi lần sửa |
| warm làm nghẽn net | 503 ngẫu nhiên lúc mới start | tách 2 semaphore (mục 2) |
| `Staticache` chặn đuôi file | route `/av123/video.m3u8` trả 503 dù code đúng | đổi tên route không có đuôi media: `/av123/hls?u=&r=` |
| CDN xoay host + đòi Referer | segment 403, host đổi liên tục | truyền `r=` (origin **trang embed**) qua cả `/hls` và `/seg`; đừng hard-code host |

#### 4. Hợp đồng long-press: `GET /<route>/genres?uri=<uri detail>`

Server trả đúng 1 dạng:

    { "items": [], "groups": [ { "title": "Diễn viên", "items": [ { "title": "…", "url": "…" } ] }, … ] }

**Menu long-press chỉ có MỘT tầng.** Client trải phẳng hết `groups[].items[]` thành các dòng
của cùng một popup, bấm dòng nào là `Activity.push(url)` → ra thẳng list video (không submenu):

    // SISI/plugins/sisi.js — menu$2()/build()
    genres.forEach(function(grp) {
      (grp.items || []).forEach(function(it) {
        cm.push({ title: it.plain ? it.title : grp.title + ': ' + it.title,
                  genre: it.url, ... });
      });
    });
    // Api.genres(): json.groups || [{ title: 'Thể loại', items: json.items }]

Luật:
- **`items` để `[]`.** Nó chỉ là fallback khi không có `groups`; đã có `groups` thì client
  bỏ qua. Av123 từng nhét thể loại vào `items` (di sản) — đã bỏ 2026-11-02.
- Item là `{ title, url }` — **`url`**, không phải `uri`; phải bấm ra list của chính module
  (`?c=` thể loại, `?t=` tag, `?search=`…).
- **Liệt kê HẾT**: chi tiết có bao nhiêu thể loại + tag thì ra bấy nhiêu dòng — không cắt,
  không whitelist kind. Kind đọc từ link của site (`/en/<kind>/<slug>`, `/the-loai/`, `/tags/`);
  site thêm loại mới là tự có, chỉ map nhãn cho đẹp, kind lạ thì `char.ToUpper(kind[0]) + kind[1..]`.
- Thứ tự nhóm: `Diễn viên` → `Hãng` → `Series` → `Thể loại` → `Tag` → `Liên quan`; nhóm rỗng
  thì bỏ hẳn, không gửi mảng rỗng.
- Nhãn dòng = `grp.title + ": " + it.title` ⇒ `title` nhóm phải ngắn (`Thể loại`, `Tag`).
- `plain: true` chỉ cho dòng đặc biệt không muốn prefix: `Video liên quan` (`?rel=`),
  `Có thể bạn thích` (`?rec=`).
- Site thành viên tự đăng bài (XNhau) ⇒ thêm nhóm **`Người đăng`** (tên uploader, bấm ra
  `?search=member:<slug>`). Site có studio/actress thì không cần nhóm này.
- Parse info: Av123 `<div class="watch__info-row">` + `<a class="chip" href="/en/<kind>/<slug>">`;
  XNhau `.info-content` (`/the-loai/`, `/tags/`); JAVSnap `<table class="info-table">`.
- **Đổi shape object cache thì bump key**: `xnhau:info:` → `xnhau:info2:`; `hybridCache` giữ
  object cũ trên đĩa, thêm field mới mà không bump là field `null`/mất nhóm (đã dính 2026-11-02).

Đã chuẩn hoá theo luật này (2026-11-02): `Av123` (bỏ whitelist 5 kind + `items` → `[]`),
`JAVSnap` (regex info bỏ whitelist kind, không quét cả trang khi thiếu `info-table`),
`XNhau` (thêm `Tag`, thêm `Người đăng`). `JavHDToday` giữ nguyên (Info chỉ sinh genre/tag).

**Thêm link popup xong thì test luôn list đích** — popup đúng mà list đích lặp page thì user
vẫn báo lỗi. Bẫy đã dính ở `Javtiful` (2026-11-02): nhánh `search` của `Uri()` quên `pg` nên
trang 2, 3… trả y trang 1 (đo p1∩p2∩p3 phải = 0). Chi tiết: `categories-genres.md` §9 mục D.
Lưu ý: bản gốc + bản `-reducing-mosaic` là **2 phim khác nhau** (site có badge) — không dedupe.

#### 5. Luật client (`SISI/plugins/sisi.js`) — phần dễ sai nhất

- **Mỗi item BẮT BUỘC có `bookmark`** (`site`, `href`, `image`). `menu$2` mở đầu bằng
  `if (!card_data.bookmark) return;` → thiếu là nhấn giữ **không ra "Trình đơn"** mà rơi vào
  menu "Hành động" của plugin khác (online mod). Triệu chứng: "nhấn giữ cỡ nào cũng ra popup
  của mod khác". Đã dính ở JavSnap (2026-11-01), sửa bằng 1 khối `bookmark = new Bookmark { ... }`
  trong hàm parse list. Sau khi thêm field mới vào item, **bump version cache key** (`v4` → `v5`),
  không thì cache cũ vẫn trả item thiếu field.
- **Hiện `Lampac.Select.show` NGAY, đồng bộ**, rồi fetch genres; có dữ liệu thì
  `if (document.body.classList.contains('selectbox--open')) show(items, false)` để
  **vẽ lại chính popup đó**. Không await trước khi show: plugin khác (online mod) cũng
  bind `hover:long`, ai gọi `show` trước thì thắng → await = popup "Hành động" chen vào.
- URL API phải là `Defined.localhost.replace('/sisi','') + '/' + module + '/genres?uri=' + encodeURIComponent(uri)`.
  Đi qua tiền tố `/sisi` là 404.
- `onFocus` prefetch `Api.genres(element, function(){})` để lần nhấn giữ đầu tiên có sẵn cache.
- Cache theo `uri` (~6 h), fallback `groups` → `items`.
- **Chống load-more vô hạn**: list 12 video chỉ có 1 trang, server trả
  `{count:0,total_pages:1,list:[]}`; client phải `if ((params.page||1) > 1 && !json.list.length) params.page = 0;`
  — thiếu dòng này Category gọi `onNext` mãi.
- Sửa `sisi.js` xong **phải xoá cache tĩnh**: `grep -rl 'menu\$2' ~/lampac-run/cache/static | xargs rm`
  rồi `nrestart`, không thì app vẫn chạy bản cũ.

#### 6. Gợi ý "vô hạn" kiểu rec2 (chỉ khi site thật sự có)

123av: `POST /items/<code>/items` → `{recomm_id, items}`, trang sau
`POST /next/items/<recomm_id>`. Chữ ký:

    hash = 0; foreach (char c in key + timestamp + ua) hash = (hash << 5) - hash + c;
    signature = ((uint)hash).ToString("x");
    url = base + path + "?timestamp=" + ts + "&signature=" + signature;

Body **phải** là `new StringContent(json, Encoding.UTF8, "application/json")` —
gửi string trần là `x-www-form-urlencoded`, server trả rỗng.
Cảnh báo: gợi ý của site có thể **không liên quan** video đang xem (nó là feed riêng) —
đừng bán nó như "video liên quan", tách 2 dòng: `Video liên quan` (aside của trang detail,
đúng ngữ cảnh) và `Có thể bạn thích` (rec2, feed vô hạn).

#### 7. Bẫy tiêu đề dài → app hiện "Video <id>"

Regex kiểu `title="([^"]{3,300})"` trượt với phim có tiêu đề >300 ký tự (SIRO-5779 trên
javhdz dài ~450), code rơi vào fallback `"Video " + id` → card hiện **Video 375605**.
Đừng nới cố định một con số khác — dùng `([^"]{3,2000})` rồi **cắt hiển thị**:

    if (name.Length > 150) name = name.Substring(0, 147) + "...";

Nhớ cắt cả khi parse list **và** list related (cùng parser thì tự được).

#### 8. Search bị site chặn theo UA + bẫy retry quá nhanh

javsnap.com: cùng URL `/en/search/<kw>`, **UA desktop (Windows) trả rỗng**, UA Android trả
đủ trang kết quả (~528KB). Cách chữa: request search dùng UA mobile **kèm** `Accept` +
`Accept-Language` (thiếu 2 header này cũng rỗng).

    FetchHtmlAsync(url, marker: "data-movie-item",
        ua: isSearch ? JAVSnapTo.MobileUA : null);

Bẫy phụ: vòng retry `Task.Delay(300)` liên tục trên path search bị site coi là bot →
khoá **cả site** (list + search) vài phút, trong khi Chrome vẫn vào bình thường. Dùng
`800ms` và TTL cache ngắn (2 phút) cho search, vì `InvokeCacheResult` **cache cả `e.Fail`**
→ một lần bị chặn là search chết 10 phút.

#### 9. Mã phim nằm ở badge, không nằm trong title

Card javsnap có `<div class="item__hash"><a ...><span class="code">fns-272</span></a></div>`.
Title KHÔNG chứa mã → người dùng tìm theo mã mà không thấy. Ghép mã vào đầu tên:

    string code = Code(block);   // "FNS-272"
    string name = string.IsNullOrEmpty(code) ? title : code + " " + title;

#### 10. StreamHg (SHG): gateway hgcloud.to → player hanerix.com

Chuỗi: `hgcloud.to/e/<id>` (shell 819 byte "Loading..." + `/main.js` obfuscate) →
player thật ở **`hanerix.com/e/<id>`** → trang P.A.C.K.E.R, giải ra:

    var links={"hls4":"/stream/...","hls3":"https://<hash>.gardeningessentials.cyou/...",
               "hls2":"https://<hash>.cdn-centaurus.com/hls2/.../master.m3u8?t=..."}
    jwplayer(...).setup({ sources:[{ file: links.hls4||links.h3||links.hls2 }] })

Ưu tiên `hls2` (absolute + token), rồi `hls3`, cuối cùng `hls4` (relative → ghép origin).
Referer khi tải manifest/segment = `https://hanerix.com/`.

#### 11. Lấy HẾT card info, phân loại theo PATH của link (mẫu MissAV, 2026-11-02)

Đừng chỉ lấy `genre`. Card info thường có 5–7 loại link; lấy hết rồi mới chia nhóm:

    // trang detail MissAV: moi dong la
    // <div class="text-secondary"><span>Nhãn:</span>
    //   <a href="https://missav.live/<lang|dmNNN>/<kind>/<slug>">Tên</a>, ...
    // </div>
    foreach (Match row in InfoRowRx.Matches(html))          // div.text-secondary
      foreach (Match m in InfoLinkRx.Matches(row.Groups[1].Value))
        kind = InfoKind(url);   // actresses|genres|makers|directors|labels|series|tags

**Phân loại theo path, KHÔNG theo nhãn** — nhãn là tiếng Việt/Anh/Nhật tuỳ `/vi|/en|/ja`,
path thì cố định. `InfoKind()` tách path, dò segment khớp bảng kind (bỏ qua `dmNNN` và mã ngôn ngữ).

Bảng nhãn hiển thị: `actresses→Diễn viên`, `genres→Thể loại`, `makers→Nhà sản xuất`,
`directors→Đạo diễn`, `labels→Nhãn`, `series→Series`, `tags→Tag`.

Link genre của MissAV có **prefix `dmNNN`** và cả **path lồng nhau**
(`/dm81/vi/genres/Phụ nữ đã lập gia đình/Bà nội trợ`) → popup phải dùng `c=<full url>`,
`Uri()` chỉ được cắt query, **không** cắt path.

#### 12. Prefix `dmNNN` của MissAV chết âm thầm → module 503

Home MissAV dùng `ReleaseUrl = https://missav.live/dm635/vi/release`; `dm635` là prefix
cache-busting cũ, site trả **trang search rỗng** (200, tiles = 0) ⇒ `Playlist` rỗng ⇒ 503,
trong khi `/vi/release` trần vẫn 200 + 12 tile (site tự 301 sang prefix đúng).
Bài học: **đừng hard-code prefix `dmNNN`**; dùng path trần, và khi module 503 mà Chrome
vẫn xem được thì so URL của module với URL lấy từ nav của site trước khi nghi parser.

#### 13. "Phim liên quan" của MissAV = Recombee, không có API list

Trang detail chỉ có `window.placeHolderRelatedItems = [{},…]`, tile thật do Recombee
(`client-rapi-missav.recombee.com`, POST `batch` kèm `frontend_sign`) chèn vào DOM sau khi load.
Không gọi thẳng API được (phải ký HMAC bằng public token trong app.js) → **render bằng
Playwright rồi đọc `.thumbnail.group`**, mở qua route riêng:

    GET /missav?rel=<uri detail>   -> RelatedListAsync(): PageFetchAsync -> Playlist(tiles)
    GET /missav/genres?uri=...     -> thêm group "Phim liên quan" trỏ tới ?rel=...

Tile gợi ý **không có title trong DOM**: `img alt` rỗng, `innerText` chỉ là badge
("Không kiểm duyệt") + thời lượng → tách thời lượng, tên = mã phim (`code`, viết hoa).
Đừng cố lấy title từ `alt` — nó rỗng, tên sẽ thành "Không kiểm duyệt".

#### 14. Site user-generated (85po): chỉ có "Người đăng" + Tag

85po (KVS) là site thành viên tự đăng: card info **không có** diễn viên / thể loại / nhà sản xuất
(`video_categories`, `video_models` rỗng — kiểm 2 video 2026-11-02). Cái có thật:

| thứ | markup | dùng làm gì |
|---|---|---|
| Người đăng | `<a class="item-button second" href=".../members/81699/">` + `<span class="text">morpeko</span>` | `?m=81699` → feed `/en/members/81699/` |
| Tag | `<a class="tags-link">Japan</a>` — **không có href** | `?search=Japan` (search theo text) |
| Thời lượng / views / ngày | `<i class="icon-playlist/visibility/calendar"></i><span class="text">` | chỉ đọc |
| Đánh giá | `<span class="voters">92% (139 votes)</span>` | chỉ đọc |

**Đừng đưa dòng "chỉ để đọc" vào `groups`**: client SISI rơi vào nhánh `else` →
`Api.bookmark(...)` (sisi.js `onSelect`) ⇒ người dùng bấm vào "15:31" lại **toggle bookmark**.
Chỉ phát ra item có `url` (hoặc `play`/`model`/`related`).

Phân trang feed member = AJAX `from_videos`:

    /en/members/<id>/?mode=async&format=json&function=get_block
        &block_id=list_videos_uploaded_videos&from_videos=<pg>

Video liên quan của 85po nằm ngay trong HTML detail (`list_videos_related_videos`) → dùng
`?rel=<uri>` như XNhau, không cần Playwright.

**Menu 85po — hai context ẩn dòng 2** (2026-11-02): feed `?m=` và `?rel=` đều là block tĩnh
(`uploaded_videos` / `related_videos`) nên **không có sort thật** → menu chỉ còn
`Tìm kiếm · Thể loại · Tags`. Trước đó menu dựng bằng `Menu(host, null, null, null, null)` nên vẫn
hiện "Sắp xếp: Trang chủ" và mọi link sort nhảy về home — đúng lỗi user báo.

**Phân trang: `total_pages` phải parse, không được để 0.** KVS ghi số trang trong
`data-parameters` của block pagination: list thường `from:N`, feed member `from_videos:N`
(đều là **số trang**, không phải offset — `from_videos:9` = trang 9, "Last" cũng trỏ số trang).
`Po85To.Pages(span)` quét `data-parameters="[^"]*from(?:_videos)?:[0-9]+"` lấy max.
Trang AJAX (search, feed member từ trang 2) chỉ trả fragment **không có pagination** → trả
`pg + 1` để client còn load tiếp.

#### 15. Thứ tự ưu tiên module

`displayindex` **nhỏ hơn = nằm trên** trong danh sách app.
Đo 2026-11-01: JavHDToday 2, JavGuru 3, JavSub 4, Jable 5, JavMoi 6, **Av123 1**.
Module mới nhiều phim + menu đầy đủ thì đẩy lên đầu, đừng để 50.
