# Analdin (`/analdin`)

Nguồn: `https://www.analdin.com` — KVS/Porntex tube (JAV/Âu), HTML server-side, 100 card/trang.
Module tự làm (nhóm B), port từ `Modules/NextHUB/sites/analdin.yaml` (yaml giữ lại, `enable:false`).

## Route

| route | ghi chú |
|---|---|
| `/analdin` | list `latest-updates`, `?pg=N`, `?c=<slug>`, `?search=<q>`, `?list=latest-updates\|top-rated\|most-popular` |
| `/analdin?rel=<uri>` | "Liên quan" — `total_pages: 1`, `pg>1` → rỗng |
| `/analdin/menu` | Tìm kiếm · Danh sách (3) · Thể loại (động, **một** mục) |
| `/analdin/genres?uri=` | Thể loại · Diễn viên · Thẻ · Liên quan (cache 360 s) |
| `/analdin/vidosik?uri=` | `{qualitys, qualitys_proxy, headers_stream, recomends}`; `related=true` → list `tp=1` |

Menu **tiếng Việt**, site **không có sort** → không dựng dòng "Sắp xếp".

## Cloudflare / stream (đo 2026-12-03)

- Trang list/detail: **luôn đi Chromium headful** trên `DISPLAY=127.0.0.1:1`
  (`Chromium.HeadlessOverride=false`). `httpHydra` (.NET) lúc site chặn TLS sẽ treo tới timeout
  15 s → cộng launch Chrome vượt timeout 30 s của Lampa, nên đã **bỏ hẳn nhánh httpHydra**.
  HTML chuẩn ~622 KB / 100 card; site đổi title `<strong>` → `<strong class="title">`.
- **Tối ưu navigation (quan trọng)**: `DOMContentLoaded` bị media/script treo >10 s → retry 3 lần
  = ~34 s (Lampa timeout). Đổi sang `Commit` + `WaitForSelector("div.item")` rồi `ContentAsync`.
  MỌI await đều bọc `WaitAsync` cứng (Goto 7 s · selector 4 s · Content 2 s, retry 2 lần) vì
  `ContentAsync` có thể treo vô hạn khi media bị đóng kết nối. Đo healthy: trang mới **~2,2 s**
  (pg18); khi bị chặn thì fail-fast **<30 s** thay vì treo.
- **KHÔNG warm Chrome nền**: chạy `CreateAsync` song song với request đầu sẽ tranh lock launch →
  request chờ vô hạn. Chỉ `Fetch` tự `CreateAsync` (retry `NewPageAsync` 2 lần). Cold lần đầu
  ~10–12 s (launch), vẫn < 30 s.
- **Cảnh báo throttle**: gọi dồn dập nhiều trang trong thời gian ngắn có thể bị site chặn IP —
  list trả 0 card/503 hoặc `get_file` treo/SSL closed (cả curl_cffi lẫn Chrome đều timeout).
  Không phải lỗi code; đợi vài phút, không spam retry.
- `get_file/...?v-acctoken` bị **CF challenge với HttpClient .NET (403)**, nhưng chuỗi redirect
  `www.analdin.com/get_file` → `vcdn.analdin.com` → `ip*.ahcdn.com` và **host cuối `ahcdn.com`
  tải được bằng client thường** (206 video/mp4).
  → `RedirectAsync()` mở Chromium, nghe **CDP `Network.requestWillBeSent`** để chụp URL
  `ahcdn.com` khi Chrome đi redirect (không tải body media). Trả link CDN trực tiếp. Cache
  `vidosik` 300 s. `ResolveStreamAsync` chỉ resolve **1 quality cao nhất** rồi map mọi quality
  (720/540/auto) về link đó — resolve cả 3 sẽ là 3 navigation, vượt 30 s của Lampa.
- Không dùng relay/CF worker.

## Verify (2026-12-03)

home 100 · tp 2821 · pg2/3/4/5 khác trang · search 100/tp69 · cat anal 100/tp69 ·
list top-rated 100/tp2810 · genres 4 nhóm/38 chip · rel 10/tp1 · menu 8 dòng 0 CJK/Cyrillic ·
uri rác/host lạ → rỗng (không 500) · `popup.sh analdin` **PASS** ·
`play.sh /analdin/vidosik?...` → `ahcdn.com` **PHÁT ĐƯỢC** (h264 720p, 206, decode 5 s đầu+cuối).
