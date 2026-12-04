# Vietmup Module

**Site**: https://vietmup.cc  
**Route**: `/vietmup`  
**Status**: ✅ Hoạt động (cập nhật 2026-12-04: domain `vietmup.lol` → `vietmup.cc`, site đổi giao diện)

## Cấu trúc

- `manifest.json` — module dynamic
- `ModInit.cs` — IModuleLoaded + IModuleSisi, SisiSettings
- `Service.cs` — `Uri()`, `Playlist()`, `Servers()`, `DramaManifest()`, `DramaEpisodes()`, `Categories()`, `Tags()`, `Chips()`, `PlaylistRelated()`, `PageKey()`, `StreamTicket()`, `SortSet()`, `Menu()`
- `Controller.cs` — `Index`, `Episodes`, `Vidosik`, `Video`, `Abyss`, `Genres` + `?rel=` + `BindStreamAsync()`
- `Abyss.cs` — resolve + giải mã 64 KB đầu của Abyss mp4

## Ngữ cảnh list (`?c=`)

| c | Trang site | Phân trang | Sort |
|---|---|---|---|
| (trống) | `/` | `?page=N` | 5 |
| `cat/<slug>` | `/category/<slug>` | `?page=N` | 4 |
| `tag/<slug>` | `/tag/<slug>` | `?page=N` | 4 |
| `films` | `/films` | `?page=N` (109 trang) | 5 |
| `drama` | `/drama` | **không** (trang tổng hợp theo tab) | 3 (`tab=`) |
| `drama/<slug>` | `/drama/<slug>` | — (trang series) | — |
| `search=<kw>` | `/search?q=` | **không** | — |

`drama/<slug>` → `Episodes()`: cắt các link `/drama/<slug>/ep-N`, trả mỗi tập 1 item phát được (`total_pages: 1`).

## Sort (dòng 2)

Đo 2026-11-25 — mỗi ngữ cảnh có bộ sort riêng; **sort lạ bị ClampSort về mặc định**:

- **home**: Nổi bật (`null`) · Mới nhất (`latest`) · Thịnh hành (`view_by_week`) · Xem nhiều (`view_count`) · Yêu thích (`like_count`)
- **category/tag**: Nổi bật (`score`) · Thịnh hành · Xem nhiều · Yêu thích
- **films**: Mới nhất · Thịnh hành · Xem nhiều · Đánh giá cao (`rating`) · Yêu thích
- **drama**: Mới cập nhật (`tab=latest`) · Đang hot (`tab=hot`) · Trọn bộ (`tab=finished`)
- **search / drama series**: site không có sort → **bỏ hẳn dòng 2**

Đã đo sequence khác nhau cho mọi sort hợp lệ (md5 danh sách tên), ví dụ home: def `0966624d` → latest `08ec1c19` → week `f33fa911` → view `61736853` → like `bcb094e0`.

## Menu

- Dòng 1: Tìm kiếm
- Dòng 2: `Sắp xếp: <đang mở>` (submenu theo ngữ cảnh; ẩn ở search/series)
- `Mọi người đang tìm`: 15 từ khoá **lấy động từ footer** (`/search?q=`), mỗi mục mở `?search=<kw>`, cache `vietmup:trends` 360 phút
- `Phim` → `?c=films`, `Phim ngắn` → `?c=drama`
- `Thể loại`: 59 mục lấy từ `/category` (home chỉ có 12), cache `vietmup:categories:v2` 360 phút
- `Thẻ`: **15 tag "Tags gợi ý" (footer) + 115 tag `/tag`** = 123 sau dedup, bỏ dấu nháy/`#`, cache `vietmup:tags:v2` / `vietmup:suggtags` 360–720 phút (sitemap có ~10.097 tag — không nhồi hết vào menu)

## Popup nhấn giữ (`/vietmup/genres?uri=`)

`{items:[], groups:[{title,items:[{title,url}]}]}`:

- `Thể loại` / `Thẻ`: chip `<a href="/category|/tag/...">` trong trang chi tiết (cắt trước "Có thể bạn cũng thích")
- `Liên quan`: 1 item `plain: true` → `?rel=<uri>`; `?rel=` trả 12 item, `total_pages: 1`, `pg>1` rỗng
- watch dùng khối "Có thể bạn cũng thích", films dùng khối "Phim liên quan"; drama ep không có khối related
- Cache RAM `_infoCache` 6 h; SSRF: chỉ nhận URL chứa `vietmup.cc`

## Player servers

Trang watch/films: `<button data-server-index data-server-type data-server-url>`. Module map:

| type | xử lý |
|---|---|
| `m3u8`, `hls` | HLS ticket `/api/stream?t=…` → **bind** (xem dưới) → `video.m3u8` qua proxy (Referer site) |
| `direct` | mp4 → `video.mp4` |
| `abyss` | `player.abyssplayer.com/<slug>` → `/vietmup/abyss.mp4` (Abyss.cs) |
| `embed` (Blogger `video.g?token=`) | token → batchexecute rpc `WcwnYd` → formats googlevideo (`Google 360p/720p`) → passthrough `BloggerStreamAsync` |
| `embed` khác (`emb.cd-vs.com`) | shell không player JS → bỏ |

### Bind ticket (2026-12-04)

Site mới **không** cho phát thẳng ticket trong HTML: trang chỉ cấp `/api/stream?t=<ticket>`,
player `app.js` trade ticket tại `POST /api/p/<data-pk>` (body `t=<ticket>`,
`Content-Type: application/x-www-form-urlencoded`) để nhận URL ký theo IP người xem.
Ticket chưa trade trả **403 `Link expired`** (kể cả vừa lấy từ trang).

```
<html … data-pk="fe1e78f53f">
  → POST https://vietmup.cc/api/p/fe1e78f53f   body t=<ticket>
  → {"u":"/api/stream?t=<token đã bind>"}   → ghép SiteHost nếu là path tương đối
```

Module bind ngay trong `ResolveLinksAsync` (sau khi fetch trang detail/tập) cho mọi link
`/api/stream?t=`, cache resolve 5 phút (`vietmup:view:v5`). Lỗi trade → giữ URL gốc
(hành vi cũ), không làm fail resolve.

**Blogger (2026-11-28, công thức F14 bên `Mbbg`)** — trang `video.g` chỉ mang MÃ; URL
googlevideo nhúng sẵn trong trang **đã chết** (403 mọi client). Đường đúng:

```
video.g?token=<TOKEN>
  → POST https://www.blogger.com/_/BloggerVideoPlayerUi/data/batchexecute?rpcids=WcwnYd&source-path=%2Fvideo.g&hl=en-US&rt=c
    body f.req=[[["WcwnYd","[\"<TOKEN>\",null,0]",null,"generic"]]]&   (X-Same-Domain: 1)
  → XSSI ")]}'" + <len> + [["wrb.fr","WcwnYd","<json string>"]]
  → inner [1,null,[[url,[itag]],…]]  (itag 18 = 360p, 22 = 720p)
```

Bẫy đã đo:

- Response có **nhiều giá trị JSON nối tiếp** → `JsonDocument.Parse` fail (formats rỗng); phải
  `Utf8JsonReader` + `ParseValue` (đọc 1 giá trị), nếu không sẽ ra 0 quality.
- URL googlevideo **cần `User-Agent`** (thiếu UA → 403 text/plain 0B) và cần `Range` để có 206;
  `/proxy/` của Lampac bị 403 ở host này → stream thẳng bằng `HttpClient` (`BloggerStreamAsync`),
  chuyển tiếp `Range` + `Content-Range` để app tua được.
- URL gắn IP và **chết sau ~15 phút** (đo: URL 18 phút tuổi → 403, URL vừa cấp → 206) →
  cache resolve của vidosik hạ còn **5 phút** (giống `Mbbg`).


Trang tập phim ngắn: `data-manifest-url` (HLS) / `data-direct-url` (mp4) trên `div[data-drama-player]`.

`vidosik` trả URL có đuôi đúng loại: `.m3u8` để sisi.js bật hls.js, `.mp4` cho Abyss/direct.

### Nguồn chết phía site (đo 2026-11-25, cập nhật 2026-12-04)

- **(2026-12-04)** Server 1 (`type=hls`) của watch: bind OK nhưng upstream trả **404 `Upstream error`**;
  đã có ticket đúng nên lỗi phía nguồn, không phải module.
- **(2026-12-04)** Films: 2 server `Google` + `VIP` đều là `type=m3u8`/ticket (không còn Blogger).
  `VIP` phát được (h264 1920x1080). nhãn `Google` chỉ là tên cũ.
- (2026-11-25) Server `hls` cũ trỏ `server1.streamcap.store` (segment `.html`) → CF 403 mọi client;
  server `Google` cũ trỏ `lh3.googleusercontent.com` → segment trả `image/png` (nguồn rác).

Vì vậy khi test nên chọn `Vip` (m3u8), `Abyss`, hoặc server phim `VIP`.

## Smoke (2026-12-04, domain + giao diện mới)

- home 25 · pg2 25 khác trang 1 · cat/tag 25 · films 30 · drama 39 · search 25 `tp=1` · series 16 tập `tp=1` — poster 100%
- popup: 3 nhóm / 3 chip · `?rel=` 12 item
- `play.sh`: **PASS** Vip HLS (h264 480x854, 1689 s) · **PASS** drama ep-1 HLS (312 s) · **PASS** films VIP (h264 1920x1080, 5832 s) · Abyss mp4 206 OK
- `check.sh` 0 error · menu 0 CJK/Cyrillic

## Bài học test

Response SISI trả `"count"` + `"list"`, KHÔNG phải `"items"`:

```python
d = r.json()
count, items = d.get("count", 0), d.get("list", [])
```

Đọc `items` → luôn 0, kết luận oan "module lỗi".

## Card list — time/quality null (đo 2026-11-28)

Site không in thời lượng/chất lượng trên card list (0 badge duration/quality trên card) ⇒
`time`/`quality` để `null` là đúng, không bịa hằng số.

Poster (2026-12-04): site mới dùng CDN `a248.akamai-sg.me` (path `/thumbnails/`, `/films/thumbnails/`,
`/drama/<studio>/<id>/cover.jpg`) thay `cdnN.vietmup.lol` → regex lấy `src` ảnh tổng quát
(`https://…/<file>.(jpg|jpeg|png|webp)`), không hardcode host.
