---
name: lampac-sort
description: >-
  Chuẩn SORT cho module Lampac — phân biệt SORT (đổi THỨ TỰ của đúng danh sách đang hiển thị)
  với FILTER/listing (đổi TẬP phim), cách ĐO để chứng minh (total + sequence), hợp đồng dòng 2
  menu "Sắp xếp: <đang mở>", ClampSort theo từng context, cache key, và luật "site không có sort
  thì BỎ HẲN dòng 2". Dùng khi được yêu cầu "thêm sort", "sắp xếp", sửa menu 2 tầng, hoặc khi
  nghi một mục sort là no-op / filter đội lốt sort.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: adult-module
---

# Lampac Sort — đổi THỨ TỰ, không phải đổi DANH SÁCH

> Câu gốc của user, in đậm trong đầu: **“sort là sort cái thứ đang hiển thị trên màn
> hình”**. Không phải “mượn tạm mấy chế độ listing của site rồi gọi là sort”.
>
> Luật ăn theo: **site không có sort thì KHÔNG LÀM — không làm còn hơn làm sai.**
> Dòng 2 chết (bấm không đổi gì) tệ hơn dòng 2 vắng.

Skill này là nguồn DUY NHẤT cho sort. `lampac-adult-module` §9g chỉ giữ phần menu
chung; mọi thứ về sort đọc ở đây.

---

## LUẬT 0 — Phân loại bằng SỐ PHẦN TỬ (`total`), không bằng cảm giác

Đo trên **cùng một context** (cùng `c`/`search`/trang), so 3 thứ: `total`,
**danh sách id**, **thứ tự id**.

| quan sát | bản chất | đặt ở đâu |
|---|---|---|
| `total` **KHÔNG đổi**, thứ tự id **đổi** | **SORT thật** | **dòng 2 `Sắp xếp: <đang mở>`** |
| `total` **đổi** (hoặc list rỗng hẳn) | **FILTER / LISTING** (site chọn tập khác) | **dòng 3 — nhóm “Danh sách”** |
| `total` + id + thứ tự **y hệt** | tham số **bị API bỏ qua** (site nuốt im lặng) | **không có sort ở context đó → bỏ dòng 2** |

Hệ quả hay bị làm sai nhất: `most_popular` / `top_rated` / `best` / `Phổ biến` /
`Top đánh giá` / `Vietsub` **thường là FILTER**, không phải sort. Nhìn tên thì
tưởng sort; cứ đo `total` là lộ.

**Đọc lại đúng tên nhãn:** `subtitle_link=true` = *có phụ đề* (bất kỳ ngôn ngữ),
KHÔNG phải “Vietsub”. Nhãn phải khớp hành vi đo được, không được hứa hơn.

---

## LUẬT 1 — Hợp đồng dòng 2

```
dòng 1  Tìm kiếm                  search_on → root module (không query)
dòng 2  Sắp xếp: <sort đang mở>   submenu = sort CỦA LIST NÀY (giữ nguyên c/search)
dòng 3  Danh sách / Bảng xếp hạng  list toàn cục (Mới nhất · Phổ biến · ...) — KHÔNG phải sort
dòng 4  Thể loại · Hãng · Tags     taxonomy (cache 1 lần, không phụ thuộc context)
```

1. **Mỗi entry dòng 2 phải mang theo context**: `root?c=<c>&sort=<s>`,
   `root?search=<q>&sort=<s>`, hoặc `root?sort=<s>` khi ở home.
   Mất `c`/`search` = **sai** (bấm vào category nào cũng ra 1 list cố định).
2. **Title nói rõ đang sort gì**: `"Sắp xếp: " + SortLabel(sort)`. Title cứng
   `"Sắp xếp"` là thiếu.
3. **Đổi sort → về trang 1** (đừng mang `pg` cũ vào link sort).
4. **Đổi sang list khác thì sort về mặc định của list đó** (do `ClampSort` quyết
   định); không bê sort cũ sang context mới.
5. **Vẫn đúng 2 tầng**: item cấp 2 mà có `submenu` con sẽ trở thành
   `playlist_url == "submenu"` → màn hình trắng.

---

## LUẬT 2 — Whitelist + clamp THEO CONTEXT, trước cả cache key

- `SortWhitelist` toàn cục (chống `?sort=post__in`, `?sort=inval1d` → list rỗng → 503).
- `SortsFor(search, c)` trả **tập sort sống ở context này**; `ClampSort(sort, search, c)`
  ép giá trị lạ/về sai chỗ thành mặc định của context.
- **Clamp TRƯỚC khi lập cache key**, nếu không `?sort=popular_week` ở context no-op
  sẽ sinh entry cache mới với nội dung y hệt trang không sort (rác + lệch nhãn).
- Sort nào ở context đó trả **list rỗng** (site “hết dữ liệu” cho mode đó) → **loại
  khỏi whitelist**, đừng để nó thành 503.
- Context **chưa đo** thì chỉ hiện sort **đã đo là chạy**; không bịa entry.

---

## LUẬT 3 — Bắt buộc ĐO trước khi viết dòng 2 (4 bước)

**Mỗi lần đo ≤ 60 giây** (wifi nhanh): hết 60 s chưa ra `total` + sequence = lỗi, dừng đo
lại nhiều lần; đổi tham số/đường đo hoặc báo user.
Bước 0 — **đọc JS bundle của site** để lấy ứng viên (`sort`, `order`, `order_by`,
`direction`, `sort_by`, tab/listing mode). Bundle có chữ `sort` **không** chứng minh
site có sort (rất nhiều match là CSS `transition-duration`, `sort()` của JS).

Bước 1 — chốt baseline: fetch context với **không** tham số, lưu `total` + id.

Bước 2 — với mỗi ứng viên, fetch lại **cùng context** rồi so:

```bash
# site.sh get = curl_cffi, có cache + ngân sách request. Thiếu file thì --force.
~/lampac-native/site.sh get 'https://API/search?page=1&size=5&can18=true&genre=Creampie&sort=rating'
~/lampac-native/site.sh get 'https://API/search?page=1&size=5&can18=true&genre=Creampie'   # baseline
```

```python
# so 2 file đã lưu (JSON): in total + id + sha1 thứ tự. Khác sha1 mà total bằng nhau
# => đổi thứ tự = SORT thật. Total khác => FILTER. Giống hệt cả 3 => tham số bị bỏ qua.
import json, hashlib
def show(label, f, pick=lambda d: [i.get('title') for i in d]):
    d = json.load(open(f))
    ids = pick(d)
    print(f"{label:26s} total={d.get('total')} sha={hashlib.sha1(json.dumps(ids).encode()).hexdigest()[:8]} {ids[:5]}")
```

Site HTML (không có `total`): so **thứ tự href card** (5–10 card đầu) + đếm số card/trang;
“set giống nhưng thứ tự khác” vẫn là sort thật — **so cả SEQUENCE, đừng chỉ so set**.

Bước 3 — **lặp cho MỌI context**: home, từng category/genre, tag, studio/maker,
`?search=`, **trang 2**, và các block tĩnh (feed người đăng, **`?rel=`**, row trang chủ).
Một giá trị có thể ăn ở đây mà chết ở kia.

Bước 4 — chỉ giữ những cái là **SORT thật** ⇒ mới có dòng 2. Ứng viên là FILTER ⇒
xuống dòng 3. Không còn ứng viên nào ⇒ **không có dòng 2**, viết comment bằng chứng
ngay trong code.

---

## LUẬT 4 — Khi nào KHÔNG có dòng 2 (bỏ hẳn, không thay bằng mục khác)

- Site **không có** tham số thứ tự (mọi ứng viên bị bỏ qua / đều là filter).
- Context đó không sort được: `?search=` bị site bỏ qua, **`?rel=` (Video liên quan)**,
  feed tác giả, row trang chủ dựng bằng path.
- Đã đo mà sort chỉ trả **list rỗng** ở context đó.

**Ẩn = bỏ hẳn entry.** Không thay bằng “Mặc định”, “Bỏ lọc”, “Video của người đăng”,
breadcrumb. Hết sort thì dòng 2 biến mất, các nhóm dưới tự dồn lên. Menu các context
này = dòng 1 + taxonomy.

---

## LUẬT 5 — Tách head/base + cache key

- **head** (dòng 1 + 2): phụ thuộc `search`/`c`/`sort` → dựng lại **mỗi request**, rẻ,
  **không cache**.
- **base** (dòng 3+): taxonomy, không phụ thuộc context → cache **1 lần**.
- **Cache key của list phải chứa đủ `search` + `c` + `sort` + `pg`** (thêm prefix phiên
  bản khi đổi ngữ nghĩa, ví dụ `mod:v2:...`).

---

## Mẫu code (rút gọn, copy được)

```csharp
// ---------- Service.cs ----------
// Sort cua module nay: DA DO la doi THU TU (ghi ro context + ngay do).
public static readonly (string id, string name)[] Sorts =
{
    ("",      "Mới nhất"),     // "" = mặc định của site
    ("views", "Xem nhiều"),
};

public static string NormalizeSort(string sort)
{
    if (string.IsNullOrWhiteSpace(sort)) return "";
    sort = sort.Trim().ToLowerInvariant();
    foreach (var s in Sorts) if (s.id == sort) return sort;
    return null;                       // sort lạ -> null, đừng để lọt vào Uri
}

// context nao sort duoc cai gi (chua do thi dung tap da do, dung bia)
public static (string id, string name)[] SortsFor(string search, string c)
{
    if (!string.IsNullOrWhiteSpace(search)) return new[] { Sorts[0] };   // ?s= : site bo qua sort
    return Sorts;
}

public static string ClampSort(string sort, string search, string c)
{
    var ok = SortsFor(search, c);
    string n = NormalizeSort(sort);
    if (n != null)
        foreach (var s in ok) if (s.id == n) return n;
    return ok.Length > 0 ? ok[0].id : "";     // mặc định của context
}

public static string SortLabel(string sort)
{
    foreach (var s in Sorts) if (s.id == (sort ?? "")) return s.name;
    return "Mới nhất";
}

// Uri: ap sort SAU CUNG, giu nguyen c/search dang mo
public static string Uri(string host, string search, string c, int pg, string sort)
{
    string suffix = string.IsNullOrEmpty(sort) ? "" : "&sort=" + sort;   // "" = khong gui
    if (!string.IsNullOrWhiteSpace(search)) return host + "/search?q=" + ... + suffix;
    ...
}
```

```csharp
// ---------- Controller.cs ----------
sort = ModTo.ClampSort(sort, search, c);                 // clamp TRUOC cache key
var cache = await InvokeCacheResult(ipkey($"mod:v2:{search}:{c}:{sort}:{pg}"), 10, ...);

// dong 2 (head) — dung lai moi request, giu context
string link(string s)
{
    string q = !string.IsNullOrWhiteSpace(search) ? "search=" + HttpUtility.UrlEncode(search)
             : !string.IsNullOrWhiteSpace(c)      ? "c=" + HttpUtility.UrlEncode(c) : "";
    q = (q.Length == 0 ? "" : q + "&") + "sort=" + s;
    return root + "?" + q;
}
res.Add(new MenuItem() {
    title = "Sắp xếp: " + ModTo.SortLabel(sort),
    playlist_url = "submenu",
    submenu = ModTo.SortsFor(search, c).Select(s => new MenuItem(s.name, link(s.id))).ToList()
});
```

Nếu context **không** có sort: `MenuHead` chỉ trả dòng 1 (và một comment nêu bằng
chứng đã đo).

---

## Checklist giao hàng (dòng 2)

- [ ] Mỗi entry dòng 2: **đổi thứ tự mà KHÔNG đổi `total`** ở đúng context đang mở
      (đo 2 lần: trước/sau, ghi cả sequence chứ không chỉ set).
- [ ] Entry dòng 2 **không nuốt** `c`/`search` (mở devtools/curl xem URL thật).
- [ ] Title `Sắp xếp: <label>` khớp sort đang mở.
- [ ] Đổi sort → về **trang 1**; pagination vẫn ra trang 2 khác trang 1.
- [ ] Cache key có `search` + `c` + `sort` + `pg`.
- [ ] Mọi context (home · genre · maker · search · trang 2 · **rel**): 200, list khác
      nhau thật, **không 503**.
- [ ] Site/context không có sort → **không có dòng 2** + comment bằng chứng.
- [ ] Đã tick bằng chứng vào todo/`references/cases.md` (để lần sau khỏi đo lại).

---

## Bẫy đã trả giá

1. **Manko 2026-11-06 — filter đội lốt sort (bài học chính).** Lấy
   `most_popular / top_rated / subtitle_link` làm “sort”. Đo trên `genre=Creampie`
   (98.739 phim): `most_popular` → 15.018, `top_rated` → 7.477, `best` → 4.068 =
   **đổi tập phim**, không phải đổi thứ tự. Còn `sort=`, `sort=-1`, `sort=rating`,
   `sort_by=`, `order=`, `order=-1`, `order_by=`, `most_viewed=true` → API **bỏ qua
   im lặng** (total + id y hệt). Kết luận: **site không có sort → bỏ dòng 2**, trả
   các listing mode về dòng 3 “Danh sách”.
2. **Javtiful — sort theo context.** `popular_week` ở `/vn/category/*` là **no-op**
   (bấm không đổi); `added_today` làm **12/21 category rỗng** → 503. `SortsFor` +
   `ClampSort` sinh ra từ đây.
3. **MissAV — sort sống/chết theo context.** `released_at` đổi list trên
   `dm301`/`dm539`/`search` nhưng **chết hoàn toàn** trên home (`dm635/vi/release`)
   và 726 genre `/dmNN/en/genres/*`; `views` thì sống mọi nơi.
   `search` + `released_at` trả **cùng set nhưng khác thứ tự** → so set là phán sai.
4. **SupJav — `?s=` không sort được.** `?s=ssis&sort=views|week` == `?s=ssis`
   (cả trang 2 trùng) trong khi control `/popular?sort=week` thì khác ⇒ search context
   **không có dòng 2**.
5. **Block tĩnh luôn bị bỏ sót** (85po feed người đăng, `?rel=` của 85po/MissAV/Av123,
   row trang chủ XNhau `?sh=hot`) — site bỏ qua `?sort_by=` ⇒ context này = dòng 1 + taxonomy.
6. **Nhãn hứa quá hành vi**: `subtitle_link=true` ≠ “Vietsub” (nó là *có phụ đề bất
   kỳ*). Nhãn sai làm user tưởng sort sai.
7. **Sort lạ lọt vào Uri/cache key** (WP `post__in`, TurboVid `inval1d`) → list rỗng →
   `PlaylistResult` → 503. Clamp trước, đừng tin query param.

---

## Bằng chứng theo module

Bảng đo chi tiết (context × tham số × total × kết luận) nằm ở `references/cases.md`.
Gặp site mới: **đo rồi ghi thêm một dòng vào đó** trước khi đóng module —
đây là thứ chặn việc đo lại từ đầu ở lần sau.
