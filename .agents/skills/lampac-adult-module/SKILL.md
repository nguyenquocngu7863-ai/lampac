---
name: lampac-adult-module
description: Tạo, sửa, build, kiểm thử và triển khai module Adult động cho Lampac trong môi trường Termux, gồm manifest, ModInit, Service, Controller, parser HTML/JSON, phân trang, danh mục genre/studio lấy động, menu 2 tầng, site CSR bắt buộc dùng Chrome (Playwright), stream HLS/MP4, cache, proxy và runtime route. Dùng cho QUY TRÌNH làm module; phần giải mã player/embed (packer, AES, payload hex) nằm ở skill lampac-deobfuscate. Skill này là phần lõi (luật cứng, nguyên tắc, quy trình tóm tắt); chi tiết từng chủ đề nằm trong thư mục references, đọc theo bản đồ trong SKILL.md.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: adult-module
---

# Lampac Adult Module

## LUẬT 0 — SITE ĐÍCH (đứng trên mọi ví dụ trong tài liệu)

Site cần làm = **site được nêu trong tin nhắn người dùng** (hoặc site user xác nhận gần nhất).
Mọi tên site khác trong skill/AGENTS/references (`SupJav`, `Jable`, `7mmtv`, `MissAV`…) chỉ là
**ví dụ tham chiếu code** — TUYỆT ĐỐI không `site.sh get` / `x.sh` / `curl_cffi` ra các host đó khi
user đang hỏi site khác. Tài liệu nói "mẫu chuẩn `Javtiful`" mà user nêu `site-x.com` thì: đọc
file `Modules/Adult/Javtiful/*` **trong repo** để lấy cấu trúc, còn request chỉ được đi tới host của user.

`SupJav` (supjav.*) đang **PAUSED** — Cloudflare chặn toàn site: không probe, không test, không
"thử lại xem".

## LUẬT CỨNG: KHÔNG dùng `curl` thường (trừ khi hết cách)

Mặc định cho MỌI request ra site thật: **`curl_cffi`** `impersonate="chrome124"`.
`curl` thường chỉ hợp lệ khi: URL là `127.0.0.1`/`localhost`, đo hạ tầng thuần
(DNS / TCP / `ss` / proxy), hoặc **đã hết cách**.

```python
from curl_cffi import requests
s = requests.Session(impersonate="chrome124")
r = s.get(url, headers={"User-Agent": UA, "Referer": REF}, timeout=30)
```

Lý do (7mmtv.sx, 2026-10-17): `curl` thường trả `http=000 size=0`, HTML challenge
Cloudflare, hoặc treo tới timeout — trong khi `curl_cffi` bắn cùng URL trả HTTP 200.
`curl` fail **không** chứng minh site chặn IP, **không** chứng minh code sai.
Spam `curl` vào site còn bị siết (VH 7mmtv phải chờ nhả).

## LUẬT 1 — SORT / FILTER / PHÂN TRANG: LÀM ĐỦ NGAY LẦN ĐẦU (user chốt 2026-12-07)

User đã phải nhắc nhiều lần vì agent "quên" sort/filter tới lần sửa thứ 2-3. Từ nay, **trước khi
viết dòng code module đầu tiên**, phải trả lời được và ghi lại 4 câu (đo thật, không đoán):

1. **SORT có những kiểu gì, URL/param chính xác?** (vd `/girls`, `/girls/new`, `/girls/top-rated`,
   `?sort=`, `?order=`) — đo bằng 2 lần fetch khác nhau và so **thứ tự + total**, không tin tên mục.
2. **FILTER có những nhóm nào, mỗi mục ra URL/param nào?** Ưu tiên **quét panel filter của site**
   (`filter-module__sectionItem`, `a[href]` trong khối Filters) thay vì tự viết danh sách tĩnh.
   Nếu site có filter cộng dồn (AND/OR) phải đo cả hai chiều (`total` khác nhau mới tin).
3. **PHÂN TRANG của list gốc và của từng filter**: param thật (`?p=`, `?page=`, offset, load-more
   XHR). Tag page có phân trang được không? Nếu site trả 404 khi ghép `?p=` với tag thì **ghi rõ
   trong README là giới hạn site**, và KHÔNG để menu hứa trang 2 rỗng.
4. **Popup**: attribute/tag thật của item lấy từ đâu (JSON SSR, API, i18n) và link ra list nào.

Chỉ khi 4 câu trên có bằng chứng (URL + số đo) mới được viết module. Trong README phải có mục
"SORT / FILTER / PAGINATION" ghi đúng các URL và giới hạn đã đo. Thiếu mục này = module chưa xong.

### LUẬT 1b — CAPTURE KHÔNG SÓT + KHÔNG BỎ ROW FILTER NÀO (user chốt 2026-12-07)

- **Lần soi site đầu tiên phải vét SẠCH mọi row/section của UI**: mọi row chip/tag/filter/tab
  trên trang chủ + trang tag + trang detail đều phải xuất hiện trong bảng đo. Bằng chứng =
  request log của Chrome thật (`x.sh`) + soi bundle: mỗi row phải tìm ra API trả nó. Nếu không
  chắc còn thiếu → mở thêm 1 trang bất kỳ bằng Chrome và chụp lại request, KHÔNG được tự
  kết luận "đủ" từ 1 lần lướt.
- **Module cũng vậy**: giao module = đủ mọi row user nhìn thấy trên web. Player có thể lỗi
  vì agent không test trực tiếp được (chờ user test là chuyện bình thường) — nhưng **BỎ QUATA
  bất cứ row tag/filter nào là lỗi quy trình**, không phải "để lần sau". Bài học thực tế:
  BeeG lần đầu chỉ lấy row Hãng phim (tĩnh từ yaml) mà bỏ row Thể loại + cơ chế ghép tag
  `A+B` → user phải nhắc.
- Nếu 1 row là promo của service khác (vd stripchat embed trên beeg) thì phải **ghi rõ trong
  README** "cố tình không port vì X", không được bỏ im lặng.

## LUẬT 60 GIÂY (chốt 2026-11-30)

Wifi giờ nhanh: **mọi test/verify/đo phải xong trong ≤ 60 giây**. Quá 60 s mà chưa ra kết
quả = **lỗi cần sửa**, không phải "chờ thêm": cấm `sleep 30/60`, cấm retry 3–10 lần, cấm
nâng timeout/ngân sách để "chắc ăn". Hết 60 s thì dừng, đổi đường đo, hoặc báo user test trực tiếp.



> **Trước khi gọi site lần 2:** nếu stream bị mã hoá/obfuscate, nạp skill `lampac-decode-offline`.
> Lưu response thô ĐÚNG 1 lần → giải mã bằng script offline → chỉ build C# khi script in `SUCCESS #EXTM3U`.
> Không thêm `Console.WriteLine` vào module để dò logic giải mã.

## Mục lục

- **⚡ CHỌN CHẾ ĐỘ TRƯỚC KHI LÀM (cập nhật 2026-10-26)** — L88
- **⭐ MODULE MẪU CHUẨN = `Javtiful` (đọc file này trước khi viết module mới)** — L107
- **Nguyên tắc bắt buộc** — L172
  - **1b. Đừng đoán path CDN — phải lấy m3u8 từ trang player thật** — L244
  - **1c. Đừng kết luận "file này là rác" từ `file` / vài byte đầu** — L258
  - **1d. Sửa client-side trong Lampa (rẻ hơn server-side, sống qua update)** — L287
  - **1e. Khi bị chặn / URL stream bị mã hoá → load skill `lampac-deobfuscate`** — L357
- **ĐỊNH NGHĨA "MODULE HOÀN CHỈNH" (checklist 5 mục)** — L372
- **Quy trình triển khai (tóm tắt)** — L391
- **SexTb — bẫy đã gặp (2026-10-31)** — L441
- **Bản đồ tài liệu tham chiếu** — L472

---

## Khi nào dùng

Skill này là **quy trình làm module**: dựng cấu trúc, `manifest`/`ModInit`/`Service`/
`Controller`, parser HTML/JSON, phân trang, danh mục, menu, cache, build, deploy,
kiểm thử và bàn giao. Dùng khi được yêu cầu tạo hoặc bảo trì một module trong
`Modules/Adult/`, đặc biệt module dynamic có route danh sách, tìm kiếm, phân trang,
API player, iframe hoặc stream HLS/MP4.

**Skill anh em** — dùng song song, không thay thế:

| việc | skill |
|---|---|
| dựng/sửa `manifest`, `ModInit`, `Service`, `Controller` | **cái này** |
| menu 2 tầng, danh mục, phân trang, cache, deploy, log | **cái này** |
| mổ P.A.C.K.E.R / AES / payload hex / `pass_md5` / `data-hash` | **`lampac-deobfuscate`** |
| ghi lại công thức của host mới vừa giải được | **`lampac-deobfuscate`** |
| **module đang lỗi: 0 item, 403/404, treo, parse rỗng, menu sai** | **`lampac-debug`** |
| **cần chứng minh "đã sửa xong", phân biệt lỗi site với lỗi code** | **`lampac-debug`** |
| **popup / long-press / chip thể loại, diễn viên / "video liên quan"** | **`lampac-popup`** |
| **sort / dòng 2 "Sắp xếp" / phân biệt sort với filter-listing** | **`lampac-sort`** |

Nạp `lampac-debug` **khi đã có triệu chứng lỗi**, không phải lúc bắt đầu viết module.

Gặp server/host lạ ở bất kỳ mục nào → nạp thêm skill kia để lấy công thức, rồi
quay lại đây để viết `ResolveAsync` + `Rank` + chuỗi dự phòng.

## ⚡ CHỌN CHẾ ĐỘ TRƯỚC KHI LÀM (cập nhật 2026-10-26)

| Chế độ | Khi nào | Đường đi | 1 vòng |
|---|---|---|---|
| **SIÊU TỐC** — mặc định cho site dễ nhằn | HTML server-side, list/detail regex được, stream lộ trong `data-*`, `<source>`, `var links`, 1 iframe không mã hoá | capture 1 lần → viết code → `check.sh` → copy runtime → restart → smoke. **KHÔNG `dotnet build`, KHÔNG proot** | ~25 s |
| **OFFLINE-FIRST** — site khó/chặn | Cloudflare, CSR/SPA, player obfuscate (packer/AES/XOR), site throttle IP | capture 1 lần (mọi server + JS) → giải mã offline bằng script → thấy `SUCCESS #EXTM3U` → mới port sang C# | ~1–3 phút, 0 request thừa |

Luật chung cho **cả hai** chế độ: **lần curl đầu tiên lấy HẾT** — home, trang 2 home,
category + trang 2 của nó, tag/studio, sort (nếu có), search, detail, player **mọi server**,
embed, JS bundle. Chạy sẵn:

```bash
python3 ~/.config/opencode/skills/lampac-decode-offline/tools/capture_oneshot.py \
  --host https://<site> --detail <url-detail> --out $TMPDIR/opencode/<site>_sample
```

Sau đó **mọi bước đọc file** (`grep`, `index.json`, script giải mã). Chỉ curl lại khi biết
chính xác thiếu gì. Chi tiết + tool: skill **`lampac-decode-offline`**.

## ⭐ MODULE MẪU CHUẨN = `Javtiful` (đọc file này trước khi viết module mới)

> **Chốt 2026-10-30 — đổi mẫu chuẩn từ `SupJav` → `Javtiful`.** Lý do: Javtiful là khuôn
> **static-parse** thuần (`httpHydra` + regex, **không Playwright, không hook global**) — đúng
> hình mẫu cho đa số site mới; menu 2 tầng lấy động từ `/vn/channels` (13 trang, fetch song song
> rồi gom trùng tên, cache 6h); player lazy-resolve có **ticket dùng 1 lần + `renewTicket`** (mẫu
> cho player kiểu 2026); cache key đủ khoá `search:c:sort:pg` sau `ClampSort`.
>
> Hai thứ Javtiful **chưa** có — lấy từ `SupJav` nhưng **chỉ đọc code, không request site**
> (SupJav đang PAUSED, Cloudflare chặn toàn site): `total_pages` cho infinite scroll
> (`Pages()` + `PlaylistResult(..., total_pages)`) và `RaceGetAsync` (hydra + `Http.Get` chạy đua,
> dùng khi site cần Cloudflare race).

Khi tạo module Adult mới, **copy cấu trúc `Javtiful`**, đừng bắt đầu từ module cũ:

| file | nội dung chuẩn cần theo |
|---|---|
| `~/lampac/Modules/Adult/Javtiful/manifest.json` | manifest dynamic (tối thiểu `enable` + `dynamic`; đủ 7 field càng tốt) |
| `~/lampac/Modules/Adult/Javtiful/ModInit.cs` | `IModuleLoaded` + `IModuleSisi`, `SisiSettings`, `updateConf()` |
| `~/lampac/Modules/Adult/Javtiful/Service.cs` | `Uri()` (search/category/sort/pg đúng thứ tự), `ClampSort(sort, search, c)` + `SortWhitelist`, **`MenuHead` + `Menu` (base)**, `Playlist()` (regex card → item), `ChannelList`/`ChannelPages`, `Playback`/`RenewTicket` |
| `~/lampac/Modules/Adult/Javtiful/Controller.cs` | `Index(search,c,sort,pg)` → clamp → `MenuAsync`+`MenuBaseAsync` → `InvokeCacheResult` (khoá `search:c:sort:pg`) → `PlaylistResult`; `/vidosik` chỉ liệt kê link, `/video` resolve đúng 1 link rồi `HostStreamProxy` (§11c2, §13) |

> **CHUẨN PLAYER ĐA SERVER (nhiều server/link) = `SupJav` 2026-10-07 (lazy-resolve)** — chỉ đọc code,
> không request: `/vidosik` resolve tuần tự từng server (VAS 15+15s, VOE 8s, gateway 25s) mất ~11s →
> popup 0.34s (mới) / 0.04s (cache), play 2–4s. Chi tiết §11c2.

**Biến thể — lấy thêm gì ở module khác:**

| mục | lấy ở đâu |
|---|---|
| Menu §9g **đơn giản nhất** (không cần clamp) | `Eporner` — `Menu(host, search, sort, c)` + key `Eporner_menu_{host}_{sort}_{c}` |
| Site **CSR** (list render bằng Chrome) | `MissAV` — `PageFetchAsync` + `PlaywrightBrowser` + `MissAVTaxCache` |
| Taxonomy khổng lồ + phân trang | `MissAV` (~1100 mục, `MenuBaseAsync`), `Jable` (`Categories()/Tags()`) |
| Fetch race + retry | `Jable` `GetPageAsync`/`RaceGetAsync` (⚠️ phần `Menu()` của nó chưa chuẩn) |
| Module **gọn nhất** (2 route, không `video.m3u8`, site tự host HLS) | `Sexgenz2` — `Index` + `/vidosik` trả `StreamItem.qualitys`; xem §5b |

Checklist format (copy nguyên xi):

1. **Menu đúng công thức 9g** — dòng 1 `Tìm kiếm` (`search_on`), dòng 2
   **`Sắp xếp: <sort hiện tại>` = sort CHO LIST ĐANG MỞ** (giữ nguyên `c`/
   `search`, chỉ đổi `sort`), dòng 3 nhóm list toàn cục (nếu có),
   từ dòng 4 taxonomy (tags/genre/category).
   **Không có mục root nào không `submenu`** — bấm sẽ chết (mục 9c).
   Mục root duy nhất được phép: `Tìm kiếm` (`search_on`); mọi mục điều hướng
   (kể cả "Mới nhất"/"Phim mới") phải nằm trong một submenu nhóm.
   → **Sort: đọc skill `lampac-sort`** — phải ĐO (`total` + sequence) trước khi
   viết dòng 2; `total` đổi = filter (xuống dòng 3), tham số bị bỏ qua = site
   không có sort ⇒ **bỏ hẳn dòng 2** (không làm còn hơn làm sai).
2. **Menu URL dùng query `?c=<path>`** (+`&sort=` nếu site có sort) — không dùng
   path, không ghép `?pg=` vào sẵn (mục 9d).
3. **`search_on` trỏ về `/<module>` trần** (không kèm query), và cache key của
   `InvokeCacheResult` phải chứa đủ `search`, `c`, `sort`, `pg` (mục 9e).
4. **Trailing slash bắt buộc** ở URL site: thiếu `/` cuối ⇒ **404**, không phải bị chặn.
5. **Header tối thiểu khi fetch site** — thêm `Accept`/`Sec-Fetch-*` thì bị đóng SSL.
   Bắt đầu từ `User-Agent` + `Accept-Language` + `Referer` rồi thêm dần nếu cần.
6. **Site chận theo tần suất** — `GetPageAsync()` deadline ~20s, mỗi vòng delay
   1200ms, `RaceGetAsync` chạy song song httpHydra + `Http.Get` (xem SupJav/Jable).
7. **0 kết quả trả success + list rỗng**, không `Fail` (trả "There is no data here."
   là chuyện bình thường). Chỉ `Fail` khi fetch thật sự hỏng.
   ⚠️ riêng `PlaylistResult` thì **list rỗng = 503** → trang hỏng phải trả
   `e.Success(empty)` đúng như SupJav làm khi `search` hoặc `pg > 1`.
8. **Taxonomy lấy từ trang index site** (`/categories/`, `/tags/`), không hardcode,
   **cap ~130 mục** — ⚠️ SAI, đã bỏ: user chốt **lấy hết rồi chia nhỏ ≤ 300/submenu**
   (mục 9a). Cache 720 phút, có fallback tĩnh + ngân sách thời gian.
9. **ĐO từng mục menu trước khi giao** (đừng chỉ test trang 1): chạy
   `~/lampac-clean/termux-menu-audit.sh <alias>` — script duyệt **toàn bộ** menu
   (đệ quy submenu), in `status / số item / tên item đầu` từng mục, kiểm cả
   chống lặp trang 1 vs 2, exit 1 nếu có mục rỗng/lỗi. Mục 0 item/503 ⇒ **bỏ khỏi
   menu** (site có thể trả trang rỗng cho category không có phim). SexPhim 2026-12-06:
   38 mục khai báo, 4 mục rỗng (site chỉ in widget "top phim tuần"), 1 mục trùng tên
   `the-loai/phim-sex-trung-quoc` vs `quoc-gia/trung-quoc` → còn 34 mục PASS.
   Gói đầy đủ trước khi giao: `termux-module-test.sh <alias> --full`
   (list · pagination · search · category · popup · vidosik · manifest · menu audit),
   sau đó mới `sisi-play.sh <alias>` cho player thật.
10. **Sort hay filter?** Trước khi thêm dòng "Sắp xếp": tab kiểu `Hôm nay/Tuần/Tháng/Tất cả`
    (`data-sx-tab=d1|d7|d30`) là **filter**, không có URL riêng ⇒ không lên menu; site không có
    tham số `sort/order` ⇒ **bỏ hẳn dòng 2** (đừng bịa sort). Tag không có trang index
    (`/tu-khoa/` 404) ⇒ không dựng submenu "Thẻ", để tag trong popup chip.
10. **Một site có thể có 2 template card khác nhau** cho list: SexPhim dùng
    `a.m-block.movie-item` ở home/`phim-moi` nhưng category khác lại in
    `a.list-top-movie-link` (ul#list-top-film-week) ⇒ parser phải thử layout 1,
    rỗng mới fallback layout 2. Kiểm bằng: card primary đếm được = 0 nhưng trang
    200 ⇒ soi class card thật, đừng kết luận site hỏng.
9. **Debug module** bằng ghi file (`System.IO.File.AppendAllText`, vì `File` bị
   shadow) — `Console.WriteLine` không vào `~/lampac-native/lampac-native.log` (mục 14e, 9f).

## Nguyên tắc bắt buộc

- Xác định đúng repo nguồn trước khi sửa. Thông thường nguồn là `/data/data/com.termux/files/home/lampac`, runtime là `/data/data/com.termux/files/home/lampac-run`.
- Đọc `git status --short` và `git diff` trước khi thay đổi. Không `reset`, `checkout`, `clean`, ghi đè file dirty hoặc xóa backup của người dùng.
- **MODULE MỚI PHẢI XẾP ĐÚNG NHÓM ADMIN PANEL** (thêm/bớt/xoá module nào cũng phải làm
  luôn, không để rơi vào nhóm `Khác`/`other`):
  - `Modules/AdminPanel/ConfigSectionGroups.cs` → `Catalog` là nguồn duy nhất của nhóm
    AdminPanel (`GET /adminpanel/api/groups`). Module mới phải được thêm key vào
    `GroupSpec.Keys` của đúng nhóm theo thư mục:
    `OnlineVN` → `src-vn`, `OnlineENG` → `src-eng`, `OnlineRUS` → `src-rus`,
    `OnlineUKR` → `src-ukr`, `OnlineGEO` → `src-geo`, `OnlineAnime` → `src-anime`,
    `OnlinePaid` → `src-paid`, `Adult` → `src-adult`, `NextHUB` site YAML → tự động
    `src-adult-nexthub` (không cần khai báo).
  - Key phải đúng **tên folder module** (vd `ColeHub`, `VidFast`, `Lift`) — khớp
    case-insensitive với tên trong `current.conf` (`Build()` đã map
    `byLower`, nhưng tên trong catalog nên viết đúng như folder).
  - Module không thuộc nhóm nguồn thì xếp vào nhóm chức năng phù hợp: service cục bộ
    (`DLNA`, `TorrServer`, `gst`, `DevFetch`…) → `modules`; hệ thống
    (`DynamicModule`, `lowMemoryMode`) → `runtime`; mạng/proxy → `network`;
    bảo mật → `security`; log → `diagnostics`; UI → `app`/`client`.
  - Sau khi sửa: `check.sh Modules/AdminPanel` phải 0 error → copy
    `ConfigSectionGroups.cs` vào `~/lampac-run/module/AdminPanel/` → `nrestart` →
    `curl -s -H "Cookie: accspasswd=$(cat ~/lampac-run/passwd)"
    http://127.0.0.1:9118/adminpanel/api/groups` và xác nhận nhóm `other` không có
    key module mới nào (hoặc rỗng hẳn).
  - Nếu thêm một nhóm mới (thay vì gộp vào nhóm sẵn có), thêm cả `GroupSpec` trong
    `Catalog` và nhớ rằng `ConfigSectionGroups.CatalogRootKeys` tự suy từ `Catalog`.
  - Lỗi đã gặp: danh sách Adult liệt kê tay 27 mục cũ → 115 module Adult thật rơi
    vào `Khác`; `src-eng` thiếu `Astra/ColeHub/VidFast/VidNest`; `src-rus` thiếu
    `Lift/LordFilm/NinePeso`; `DynamicModule/lowMemoryMode/DevFetch` không nhóm nào.
  - Tuyệt đối không sửa `ConfigSectionGroups` để giấu bước này bằng cách cho mọi
    key vào nhóm mặc định — phải gán đúng nhóm.
- Không sửa file runtime như nguồn chính; triển khai bằng cơ chế sync/deploy hiện có sau khi build và kiểm thử.
- Không commit, amend, push hoặc tạo secret. Không ghi token, cookie, tài khoản hoặc dữ liệu riêng tư vào source, log, fixture.
- Không thêm code hoặc thay đổi `gst.hdr_to_sdr` nếu không được yêu cầu.
- Giữ namespace, tên route và tên module đồng nhất; chữ thường cho URL, PascalCase cho class.
- **THUMBNAIL CHỈ CÓ 3 TRƯỜNG CHỮ: `name` · `time` · `quality`.** Cả 3 phải
  lấy **từ markup của site**; web không in thì để `null` — **cấm bịa** hằng số/nhãn tự
  nghĩ (`"HD"`, `"N/A"`, `"PHIM MỚI"`). Ngược lại **cấm bỏ sót**: site in badge trên card
  list mà regex không bắt là lỗi. Suy ra từ dữ liệu site (giây→`mm:ss`, class `is-4k`→`4K`,
  cờ `isUHD`→`HD`) là hợp lệ. Không có slot thứ 4 (country/năm/lượt xem) — muốn hiện thì
  phải hi sinh 1 slot và nói rõ với user. Chi tiết + checklist: `references/card-thumbnail.md`.
- **`time` — thứ tự: ① duration site in → ② không có thì MỘT nhãn site in trên card
  (nhãn đầu tiên, vd `ribbon` "Không Che") → ③ không có cả hai thì `null`.
  MỘT giá trị, KHÔNG nối nhiều nhãn.** Badge `.card__quality` chỉ chịu ~1 dòng:
  nối `" · "` tràn poster, nối bằng xuống dòng **vô dụng** (`h.innerText` +
  không có `white-space: pre*` ⇒ gộp thành dấu cách — đã test bằng Chrome thật).
  Nhãn thứ 2 trở đi bỏ vì đã có ở chip/popup `/genres` — đây không phải "bỏ sót".
- Ưu tiên mã đơn giản, null-safe và không nuôi exception; không nuôi response lỗi hoặc HTML rỗng.
- **PLAYER PHẢI MỞ NGAY, LOAD SAU.** `/vidosik` chỉ liệt kê server (1 request
  trang detail + cache), **không resolve/probe**. Resolve nằm trong `/video`
  của đúng server user bấm. Và đuôi URL trả về chính là engine player chọn:
  `.m3u8` = hls.js, `.mp4` = video/ExoPlayer — tách route theo đuôi, chọn đuôi
  theo label server chứ không theo kết quả resolve. Chi tiết:
  `references/servers-players.md` §11c2 (mục 6–7) + `workflow-steps.md` §5.
- **SERVER NGHI HỎNG: 3 HƯỚNG RỒI ẨN.** Site nhiều server thì mỗi server chỉ
  được thử tối đa 3 hướng (header → relay trong module → redirect ra client);
  vẫn hỏng thì ẩn khỏi `/vidosik`, ghi chú lý do, và **chốt module với server
  đã PASS** — đừng đốt thời gian bisect từng header. Có 1 server phát được là
  module xong. Chi tiết: `references/servers-players.md` §11c (đầu mục).
- Nếu site/API thay đổi, lưu fixture đã lọc dữ liệu nhạy cảm chỉ khi thật sự cần và chỉ trong thư mục test thích hợp.
- **Cấm test bậy: không chạy hàng loạt curl/python "kiểm thử playback" thay cho suy luận.**
  curl chỉ chứng minh được HTTP 200/206, không mô phỏng được hls.js của app —
  test thừa chạy tới sáng cũng không ra lỗi app gặp. Quy trình đúng: suy luận từ
  code + bằng chứng (log app, source Lampac, response thật) → viết code → deploy
  → user test trực tiếp trên Lampac. Chi tiết ở mục 11.
- **Cấm dựng script test tạm bừa bãi (đặc biệt Python) — phải hỏi user trước.**
  Đừng tự viết `*.py` để cào/ghép chuỗi request khi chưa được cho phép. Hỏi trước khi dựng.
- **THỨ TỰ ƯU TIÊN BẮT BUỘC khi soi site: `nr`/jina → `curl_cffi` → (không có) `curl`.**
  `curl` thường bị site **ban IP** — đã dính nhiều lần (`http=000`, SSL closed,
  403) trong khi `curl_cffi impersonate="chrome124"` trả 200 ngay. Không bao giờ
  thử `curl` trước rồi mới chuyển, đừng `curl -A "$UA"` để "thử xem sao".
  1. `nr <url>` / `jina <url> [text|html]` — soi nội dung, có JS, site CSR.
  2. `curl_cffi` — soi cấu trúc HTML, attribute, header tối thiểu.
  3. `curl` — **chỉ localhost** `127.0.0.1:9118` để smoke Lampac. Không đụng site ngoài.
- **CẤM `curl` thường khi soi site. Chỉ dùng `curl_cffi` (python) hoặc `nr`/jina.**
  Đã dính nhiều lần: `curl` trả `http=000` / SSL closed / `403` trong khi
  `curl_cffi impersonate="chrome124"` trả `200` ngay (javxxx.me, en.jable.tv).
  Thói quen cầm `curl -A "$UA"` là lỗi lặp lại — **đừng thử curl trước rồi mới
  chuyển**. Cài sẵn: `from curl_cffi import requests as rq; rq.get(url, impersonate="chrome124", timeout=30, headers={...})`.
  Mẹo: `curl_cffi` cũng có lúc `SSL_connect: Connection closed abruptly` khi thêm
  header thừa (`Sec-Fetch-*`) hoặc dính rate-limit → **bỏ header thừa, retry 3–5 lần,
  sleep tăng dần**. Không phải site chặn IP.
  Còn `curl` thì chỉ dùng cho **localhost** (`127.0.0.1:9118`) để smoke test Lampac.
- **Ưu tiên fetch qua jina (skill `jina-reader-direct`) thay vì tự dựng crawler.**
  Key gắn sẵn trong skill `jina-reader-direct`
  (`Authorization: Bearer jina_...`), curl thẳng `https://r.jina.ai/<URL>`.
  Helper `jina <url> [text|html]` (định nghĩa trong `~/.bashrc`) → in markdown ra stdout.
  Jina render JS được → dùng để soi site có player JS, curl_cffi dùng để soi
  cấu trúc HTML/thuộc tính (markdown của jina làm phẳng mất attribute).

  ```bash
  jina "https://site/page"          # markdown (mặc định)
  jina "https://site/page" text     # text thuần
  jina "https://site/page" html     # raw html
  ```

  Soi **cấu trúc HTML / attribute** thì dùng `curl_cffi`, **không** dùng `curl`
  (markdown của jina làm phẳng mất attribute).

### 1b. Đừng đoán path CDN — phải lấy m3u8 từ trang player thật

Bài học từ JavGuru: URL m3u8 **không** suy ra được từ id trên URL player.

- `/t/6ab6dfae3d2c8` (id trên URL) → m3u8 thật là `data3/**6ab6cef31bf74**/6ab6cef31bf74.m3u8`.
  **Hai id khác nhau hoàn toàn.**
- Nên pattern đoán `cdn.turboviplay.com/data{N}/{id}/{id}.m3u8` với id từ `/t/` là **sai 100%**,
  probe `data1..6` trượt hết rồi tôi kết luậm nhầm "video đã bị upstream xoá" — trong khi
  video vẫn xem được bình thường trên web.
- Đường đúng: `ur=` → 302 → trang player → đọc thuộc tính `data-hash="<master.m3u8>"`.

Quy tắc chung: mọi khi cần URL stream, đọc từ trang player/API thật; không dựng URL
theo pattern phỏng đoán rồi dùng kết quả 404 để kết luận về video.

### 1c. Đừng kết luận "file này là rác" từ `file` / vài byte đầu

Bài học từ JavGuru — mất nhiều vòng đoán sai vì chỉ nhìn 4 byte đầu.

Segment HLS của một số CDN có dạng **`[PNG ~941 byte][MPEG-TS thật]`**: CDN gắn tiền tố
ảnh vào đầu mỗi segment để chặn tải bằng trình dịch. Hệ quả:

- `file` báo `PNG image data, 500 x 500`, `Content-Type: image/png`, magic `89 50 4E 47`
  → tưởng segment là ảnh, kết luận "CDN móc ảnh decoy". **Sai.**
- Đo thật bằng thuật toán dò TS: `TS_offset=941`, sau khi cắt còn 2447 gói TS hợp lệ.

```js
// quét 5 byte 0x47 cách nhau 188 (packet MPEG-TS)
function findTsOffset(bytes) {
  const PACKET = 188, PACKETS = 5;
  if (!bytes || bytes.length < PACKET * PACKETS) return -1;
  const limit = Math.min(bytes.length - PACKET * PACKETS, 16 * 1024);
  for (let o = 0; o <= limit; o++) {
    let ok = true;
    for (let p = 0; p < PACKETS; p++) if (bytes[o + p * PACKET] !== 0x47) { ok = false; break; }
    if (ok) return o;
  }
  return -1;
}
```

**Luật:** file nhị phân lạ (TS, MP4, fMP4) mà `file`/magic khác mong đợi thì **phải dò cấu
trúc thật** trước khi kết luận. `file` chỉ đọc header, không biết phần còn lại là gì.

### 1d. Sửa client-side trong Lampa (rẻ hơn server-side, sống qua update)

`Hls.DefaultConfig.loader` là điểm móc chuẩn của hls.js: Lampa gọi `new Hls({...})` mà
**không** truyền `loader`, và hls.js merge `Object.assign(Hls.DefaultConfig, userConfig)`.
Thay `DefaultConfig.loader` bằng subclass là áp cho **mọi** instance (kể cả `createParser`)
mà **không cần sửa `app.min.js`**.

**Chỗ cắm đúng — `Modules/LampaWeb/plugins/lampainit.js`:**

| đường dẫn | vai trò |
|---|---|
| `wwwroot/lampa-main/app.min.js` | player Lampa — **đừng sửa**, `LampaCron` tự ghi đè khi md5 lệch |
| `wwwroot/lampa-main/vender/hls/hls.js` | hls.js, Lampa nạp **động** → `window.Hls` có thể chưa có lúc `lampainit.js` chạy |
| `index.html` → `<script src="/lampainit.js">` | nạp **sau cùng** |
| `Modules/LampaWeb/plugins/lampainit.js` | **file source trong repo** → sống qua `LampaCron` auto-update |

Vì hls.js nạp động, phải hook **cả hai** đường:

```js
var current = window.Hls;                       // đã có sẵn thì patch luôn
Object.defineProperty(window, 'Hls', {          // gán sau thì setter bắt
  configurable: true,
  get: function () { return current; },
  set: function (v) { current = v; patch(v); }
});
patch(current);
```

UMD của hls.js kết thúc bằng `(globalThis||self).Hls = i()` — plain assignment nên setter bắt được.

**Deploy:** copy vào `~/lampac-run/module/LampaWeb/plugins/lampainit.js` → `lampac nstop` →
`lampac nstart` → xác nhận bằng `curl -s http://127.0.0.1:9118/lampainit.js | grep <marker>`.
Phải kiểm tra **bản phục vụ**, không chỉ file trên đĩa.

**Trap: bấm Back → màn hình xanh `Cannot read properties of null (reading 'length')`.**
Không phải lỗi module. `Lampa.Line` (khối "Bộ mở rộng"/extensions) có `destroy()`:
`Arrays.destroy(this.items); this.scroll.destroy(); this.html.remove(); this.items = null;`
nhưng **không gỡ** controller `extensions_line` khỏi `Lampa.Controller`. Khối bị dựng lại/đổi
activity → bấm Back → `Controller.toggle('extensions_line')` → `toggle()` đọc
`this.items.length` của `null` → nổ. Đọc stack theo **line thật** trong `app.min.js`:
`Activity.back` → `Controller.back` → `active.onBack` (`Controller.toggle(controller)`) →
`Controller.toggle` → `Line.toggle` → `collectionFocus(this.items.length …)`.
Guard trong `lampainit.js`: bọc `Lampa.Controller.toggle`, chỉ bắt TypeError khớp
`/reading 'length'/` rồi `origToggle.call(this,'content')`; cài bằng `setInterval` 250ms vì
`Lampa.Controller` chưa tồn tại lúc file chạy.

**Trap: plugin client im lặng — `Lampa.Request` KHÔNG phải điểm móc.**
`Request` của Lampa gán method lên **từng instance** (`this.get = function…`, `this["native"] = …`),
không có gì trên prototype; component nội bộ lại tạo `new Request()` bằng biến module-scoped →
thay `Lampa.Request` bằng Proxy **không** bắt được request của Lampa (plugin chạy nhưng không
bao giờ kích hoạt). Móc đúng: `$.ajax` — mọi request đi qua
`Request.quiet/silent/get/native` → `go()` → `request()` → `$.ajax(data)`; app native thì
`AndroidJS.httpReq`. Ví dụ đang dùng: `Modules/LampaWeb/plugins/aioeppick.js` (popup "Chọn nguồn"
cho tập AIOStreams). Nếu hook nhiều tầng thì dedup bằng cờ trên chính object JSON.

**Deploy `lampainit.js` có cache:** `GET /lampainit.js` trả bản **ghép**
(`lampainit.js` + `lampainit-invc.js`) và giữ cache trong RAM — sửa file rồi `curl` vẫn thấy
bản cũ (530 dòng) dù `cmp` runtime khớp. Phải `pkill Core.dll` + `rm -rf cache/static cache/fdb`
rồi start lại, sau đó `curl` kiểm tra marker **và** `size_download`.

**Khi nào chọn client thay vì server:**

| | client (patch loader) | server (tự phục vụ + cắt) |
|---|---|---|
| băng thông | không đổi | **mọi segment đi qua Lampac** |
| phạm vi | player Lampa của instance này | mọi client |
| độ phức tạp | ~40 dòng JS | thêm route playlist/segment + Range + cache |

Chọn client trước. Chỉ tự phục vụ ở server khi client không phải Lampa.

### 1e. Khi bị chặn / URL stream bị mã hoá → load skill `lampac-deobfuscate`

Gặp bức tường (403/429/seg hỏng, player không lộ link, payload mã hoá) thì **dừng
đoán** và nạp skill `lampac-deobfuscate` — ở đó có:

- Bảng tra nhanh dấu hiệu → công thức (P.A.C.K.E.R, `pass_md5`, `data-hash`,
  AES-128-CBC hex, POST `/api/s`, gateway đảo token, `FIRST.playlist`).
- 10 công thức đã đo kèm code C# và bẫy.
- `eprobe` để đi hết chuỗi gateway → packer → probe master trong 1 lệnh.

Hai điều nhớ: **hỏi user xem có sẵn bookmarklet/JS nào chạy được không** (nguồn đối
chiếu đắt giá nhất — nó đã chạy được thứ bạn đang tìm), và **tuyệt đối không dựng
URL stream theo pattern phỏng đoán** (mục 1b).


## ĐỊNH NGHĨA "MODULE HOÀN CHỈNH" (chốt 2026-11-23)

Chỉ đánh dấu `[x]` trong `todo.md` / báo "xong" khi **đủ cả 5 mục**, mỗi mục kèm bằng chứng
chạy thật. Thiếu mục nào cũng là chưa xong — kể cả khi `check.sh` OK.

| # | Hạng mục | Bằng chứng bắt buộc |
|---|---|---|
| 1 | **List** | home trả item + `?pg=2` trả item **khác trang 1** |
| 2 | **Genre / category / tag** | menu có taxonomy vét được (gồm cả mục chỉ có trong `<select>`/dropdown); mỗi chip mở ra list **có item** |
| 3 | **Sort** (nếu site có) | bảng sort đo ở **từng context**: home · category · tag · search. Site không có sort → ghi rõ "site không có sort" vào README, đừng bỏ lặng |
| 4 | **Popup long-press** | `/<mod>/genres?uri=` → `{items, groups}` có nhóm thể loại/thẻ (nhóm rỗng bị bỏ) + "Liên quan"; `?rel=` trả list, `total_pages: 1`, `pg=2` **rỗng**; `uri` rác + host lạ → shape rỗng HTTP 200 (không 500) |
| 5 | **Check play** | `splay <alias>` → `PLAYER DECODE DUOC` (player app gọi `Lampa.Player.play`, exit 0) — đây mới là mức "app phát"; `play.sh` `[OK]` + segment 206 chỉ là tầng server. Chốt cuối vẫn cần user xác nhận. Probe FAIL mà byte thật vẫn giải mã được → chứng minh bằng `ffprobe` trên segment rồi ghi rõ "false-negative do `/proxy/<hash>` không đuôi file" (xem `scraper-parser-verification`) |

Bẫy thường gặp khi tự đánh giá "xong":
- list 0 item mà tưởng site chết → kiểm tra regex có neo host không (site phát link sang mirror);
- popup trả 3 nhóm nhưng 1 nhóm rỗng → consumer render header trống;
- `pg=2` của `?rel=` trả lại đúng 10 item trang 1 → app cuộn vô hạn;
- `play.sh` FAIL do đuôi segment → **không** refactor stream path đang chạy được.

## Quy trình triển khai (tóm tắt)

Chi tiết từng bước ở `references/workflow-steps.md`. Mọi request ra site thật dùng `curl_cffi` (xem LUẬT CỨNG).

- **Bước 1 — Khảo sát + VÉT SẠCH taxonomy** (đừng bỏ, đây là chỗ thiếu nhiều nhất):
  - category/studio/actor/director/label/series **và tag** — lấy từ trang taxonomy riêng,
    **cộng thêm mọi mục chỉ xuất hiện trong menu sổ** (`<select>`, form GET nhiều field,
    dropdown filter). Menu nav chỉ là phần nổi; `<select>` thường chứa 20–50 mục không có ở nav.
  - **sort phải phân tích ở MỖI thành phần**: home, từng category, từng tag, search, trang 2.
    Một `sort_by=` ăn ở `/` có thể chết ở `/tag/x/` — thử trên từng context rồi ghi bảng.
  - Xem `references/categories-genres.md` (§9a, 9a-0 menu sổ) và `references/menu-sisi.md` (§9g sort).
- **Bước 2–5:** Cấu trúc module → `manifest` + `ModInit` → `Service` (parser) → `Controller`.
- **Bước 5b — Popup long-press**: route `/<mod>/genres?uri=`, shape `{items, groups}`,
  chip thể loại/diễn viên/thẻ + "Video liên quan". **Nạp skill `lampac-popup`** trước khi viết,
  đừng tự nghĩ ra shape. Nhóm **rỗng phải bị bỏ** (site thường in `Diễn viên:` không có link);
  `?rel=` phải có `total_pages: 1` và `pg=2` trả rỗng, nếu không app cuộn vô hạn.
- **Bước 6 — check nhanh trước khi deploy** (~2 s, không proot):

```bash
~/lampac-native/csc/check.sh ~/lampac-clean/Modules/Adult/<Module>
```
(tự ref ref-pack net10.0 + `Shared.dll` runtime + mọi dll trong `~/lampac-run/runtimes/references`;
không cần `env -u LD_PRELOAD` hay thêm ref tay; `SHARED_DLL=` / `REFS_EXTRA=dir1:dir2` khi cần)

- **Bước 7 — Build + deploy**: build chuẩn (kiểm tra csproj) qua proot Ubuntu, copy 4 file nguồn
  (`manifest.json`, `ModInit.cs`, `Service.cs`, `Controller.cs`) sang runtime, restart, đọc log.
  Lệnh đầy đủ: skill `lampac-build` hoặc `references/workflow-steps.md` (§6).
- **Bước 8 — Test phim bằng `play.sh`** (bắt buộc, trước khi báo xong):

```bash
~/lampac-native/play.sh 'http://127.0.0.1:9118/<mod>/video.m3u8?uri=<uri detail>'
```
Route **KHÔNG có tiền tố `/lite`** (`/lite/<mod>` → 404, đo 2026-11-23). Đúng là `/<mod>`
và `/<mod>/genres`, `/<mod>/vidosik`, `/<mod>/video.m3u8`.

`[OK ]` + segment 206 mới là "stream bóc ra phát được"; **vẫn phải bấm trên app** để chốt
(hls.js/ABR không mô phỏng được). Không quét N phim — 1 phim/1 nguồn là đủ.

**Probe FAIL — kiểm tra 2 nguyên nhân theo đúng thứ tự, đừng vội kết luận stream hỏng:**

1. **Thiếu `curl_cffi` (hay gặp nhất).** `play.sh` / `site.sh` gọi `python3` trần; nếu PATH đặt
   venv nào đó lên trước thì chúng chết với `ModuleNotFoundError: No module named 'curl_cffi'`
   và in ra "thiếu curl_cffi" hoặc status 0 vô nghĩa. Kiểm tra:
   ```bash
   python3 -c "import curl_cffi; print(curl_cffi.__version__)"   # phải in số version
   which -a python3                                             # xem ai đứng đầu
   ```
   Chạy lại bằng `PATH=/data/data/com.termux/files/usr/bin:$PATH bash ~/lampac-native/play.sh ...`.
2. **Chỉ khi (1) đã sạch mà vẫn FAIL** mới nghi stream. Segment đi qua `/proxy/<hash>` **không
   đuôi file** không cản `play.sh` (nó tự tải segment), nhưng **`ffprobe` thẳng vào URL playlist**
   thì bị `not in allowed_segment_extensions`. Muốn đo byte thật:
   ```bash
   curl -sL "$M3U8" | grep -v '^#' | head -1          # URL segment qua /proxy/
   curl -s '<segment>' -o seg.bin && xxd -l 4 seg.bin  # 0x47 = TS sync
   ffprobe -v error -show_entries stream=codec_name,width,height -of default=noprint_wrappers=1 seg.bin
   ```
   Ra `h264 + aac` là stream sống → **không** dựng relay `.ts`, không refactor path đang chạy.
   Chi tiết: skill `scraper-parser-verification`.
- `check.sh` OK chỉ chứng minh biên dịch được, không chứng minh logic đúng. Test với dữ liệu thật trước khi bàn giao (`references/testing-delivery.md`).

## SexTb — bẫy đã gặp (2026-10-31)

Triệu chứng gốc: app báo `manifestLoadTimeout` (10 s) cho cả 5 server F4/SW/DD/FL/US.

1. `/ajax/player` bắt buộc **cookie phiên của trang detail** + header
   `Authorization: Basic b64(_token:_socket)`. Thiếu cookie → `403 {"code":"E_TOK_MISS"}`;
   có cookie nhưng thiếu Authorization → `403 {"code":"E_XHR"}`. Vì vậy GET page và POST phải
   nằm trong CÙNG một session/CookieContainer — `.NET Http.Post` gọi riêng luôn 403 → `0b`.
2. `player_enc` giải mã XOR bằng `__pk` của **chính page vừa GET** (không phải `next_pk`).
   `next_pt`/`next_pk` chỉ dùng cho lần bấm server kế tiếp → phải chain tuần tự như JS.
3. Cloudflare chặn TLS fingerprint của `curl_cffi` khi bị gọi dồn: sau ~20–30 request là
   timeout 12 s / `SSL_connect closed` cho MỌI domain mirror, trong khi Chrome thật vẫn vào
   bình thường (`x.sh` lấy được title + trang detail) ⇒ ban tạm theo fingerprint, không phải
   mạng, không phải code. Tự hết sau ~10–15 phút. **Retry 3 lần × 12 s chỉ làm ban lâu hơn.**
4. Chống ban: gom 1 GET + n POST (cả 5 server) trong 1 session; cache embed 30 phút; prewarm
   ngay khi mở trang phim (`/vidosik`); cache cả kết quả lỗi 60 s; single-flight để 5 request
   song song không mở 5 session.
5. Ngân sách thời gian của app: manifest phải trả trong **< 10 s**. Mỗi lần spawn python ~0.6 s
   ⇒ gộp cả chuỗi request vào 1 script (F4: embed → data-api → `api?ab=0` → `/v/` → master)
   thay vì gọi nhiều lần từ C#. `HttpClient` tới các host này hay treo đúng 10 s rồi mới
   fallback → luôn thử `curl_cffi` trước.
6. CDN F4 (`*.f4scdn.com`) trả **403 nginx** nếu thiếu `Origin: https://f4scdn.com` — cả lúc
   lấy master lẫn lúc proxy stream cho app.
7. StreamHg/vibuxer: `hls3` (`*.site`/`*.shop`/`*.cyou`) trả "Website Access Blocked" theo IP,
   `hls2` (cdn-centaurus) vẫn 200 → phải probe lần lượt, **không lấy `masters[0]`**.
8. UPN: API không còn trả `cfNative`, chỉ còn `hlsVideoTiktok` (path tương đối) → thiếu fallback là 503.
9. `curl_cffi` + header `User-Agent` tự thêm = handshake reset/timeout. Impersonate đã set UA,
   đừng chèn thêm.
10. Lỗi quy trình đã mắc: chỉ test localhost đúng lúc site còn cho qua rồi kết luận "phát được".
    Phải đo lại sau vài phút (hoặc đo lúc đang bị chặn) trước khi báo xong.

## Bản đồ tài liệu tham chiếu

Các file nằm trong `references/` cùng thư mục với SKILL.md này. Chỉ đọc file khớp việc đang làm.

| Việc đang làm | Đọc file |
|---|---|
| Dựng module từ đầu: khảo sát, cấu trúc, manifest/ModInit, Service, Controller, build/check chi tiết | `references/workflow-steps.md` |
| Site SPA/CSR, cần Playwright/Chrome, lo nặng RAM | `references/spa-chrome.md` |
| Cần biết **module nào đang dùng Playwright**, API `PlaywrightBrowser`/`PlaywrightHttp`/`Chromium`, config `chromium`, mẫu bắt m3u8/blob + CDP, bẫy `page == null`/`keepopen` | `references/playwright-chrome.md` |
| HLS/TS có token hết hạn, bị Cloudflare chặn, proxy segment | `references/player-hls-token.md` |
| Trang chủ lặp phim, phân trang, danh mục genre/studio lấy động | `references/categories-genres.md` |
| Menu 2 tầng SISI, **menu long-press `/genres` (1 tầng: liệt kê hết thể loại + tag)**, mục menu chết im, `?pg=N`, `search_on`, `File` bị shadow | `references/menu-sisi.md` |
| **Card thumbnail: luật 3 trường `name`/`time`/`quality`, không bịa – không bỏ sót, checklist kiểm với site, client nào vẽ `time`** | `references/card-thumbnail.md` |
| **Popup long-press: hợp đồng JSON `{items, groups}`, `plain`/`play`, cache, anti-pattern** | skill **`lampac-popup`** |
| Kiểm thử runtime, quy tắc test, khi nào được coi là đủ bàn giao | `references/testing-delivery.md` |
| Player nhiều server, lazy-resolve, `eprobe`/MediaProbe, thứ tự `/vidosik`, đuôi URL mp4/m3u8 | `references/servers-players.md` |
| `httpHeaders(init)` NULL, proxy 302, WordPress search, form `<select>`, ghi chú site, đợt fix | `references/gotchas-site-notes.md` |
| Đọc tài liệu local/GitHub/git song song, viết README module | `references/reading-docs.md` |
| Site chạy engine **KVS/Porntex** (javbangers, porntrex, hclips, javwhores…): bẫy detail 404 vì `/` cuối, 3 lớp chất lượng `video_url`/`video_alt_url`/`video_alt_url2`, member page AJAX, `total_pages` theo context, search/tag không phân trang, card 2 link | `references/kvs-tube.md` |
| Site **cam live** (chuẩn Cam4): card `time/quality=LIVE` không lượt xem, ảnh live (`preview.poster` / snapshot Stripchat), popup chỉ hiện **attribute thật nếu card/phòng có** (không bịa), mỗi tag bấm ra list theo giới tính, filter cộng dồn + sort, **bắt buộc** row **Model yêu thích** `/sisi/models` + nhãn "Thêm vào model yêu thích" trong plugin SISI | `references/cam-site.md` |
