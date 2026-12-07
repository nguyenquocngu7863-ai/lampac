---
name: lampac-decode-offline
description: >-
  BẮT BUỘC nạp trước khi chạy bất kỳ request nào ra site thật (kể cả khi chỉ định curl 1 file). Quy
  trình OFFLINE-FIRST: lần đầu lấy MỘT LƯỢT hết dữ liệu cần (home, page2, category, tag, sort, detail,
  ajax player, embed, JS bundle) — trang JS/Cloudflare thì mở bằng Chrome headful trên X server
  (netspy.sh), rồi phân tích/giải mã hoàn toàn offline bằng script Node/Python; chỉ lấy lại đúng file
  còn thiếu. Dùng khi soi site mới (user đưa tên web/link), khi debug module trả 0 item, khi player
  obfuscate, hoặc khi định curl lần thứ 2. Kèm chế độ SIÊU TỐC cho site dễ nhằn (check.sh → copy
  runtime → restart → smoke, KHÔNG cần dotnet build). Dùng khi site chặn/throttle IP, khi player bị
  obfuscate (packer, base64, XOR, AES), hoặc khi muốn làm module nhanh mà không dội request.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: decode-offline
---

# Lampac — Offline-first & Siêu tốc

> Nguyên tắc gốc: **site là tài nguyên có hạn**. Mỗi request ra site phải "trả tiền" bằng
> thông tin mới. Thứ gì đã tải về thì phân tích offline, không tải lại.

## 0. LUẬT

1. **1 lần curl lấy hết**: trước khi viết dòng code nào, chạy `tools/capture_oneshot.py`
   (hoặc tương đương) để gom home, page2, category, category page2, tag, sort, detail,
   ajax player mọi server, embed, JS bundle, **sitemap + tag ẩn + menu sổ** →
  thư mục có `index.json` + `taxonomy.json`.
2. **Không curl lại thứ đã có trong file.** Đọc file bằng `grep`/script.
3. **Giải mã offline**: script Node/Python chạy trên file đã lưu, in `SUCCESS #EXTM3U`
   (hoặc `.mp4`) rồi mới mang công thức sang C#.
4. **Curl lại chỉ khi**: file thiếu field, cookie/token hết hạn, hoặc cần xác minh 1 giả
   thuyết cụ thể. Mỗi lần curl lại phải nói rõ "thiếu gì".
5. **Test ≤ 60 giây**: wifi nhanh, mọi lần chạy/verify quá 60 s = lỗi (treo) — dừng, sửa
   hoặc báo user; không `sleep` dài, không retry nhiều lần.
6. **Không build dotnet cho module mới.** Core tự compile từ source lúc start
   (`check.sh` → copy → restart). proot chỉ dùng khi sửa `Core/`, `Shared/`, `.csproj`.
7. **Strip `data:image/...;base64,...` trước khi in HTML/JSON ra output.** opencode v2 tự đổi
   chuỗi đó thành image part; placeholder lazy-load (`class="thumb lazy-load"`, `data-src`,
   `srcset`) thường **cụt** → provider trả `image_unscreenable` và **session chết vĩnh viễn**
   (ảnh hỏng replay mỗi lượt). Luôn lọc khi dump:
   `sed -E 's#data:image/[a-z+]+;base64,[A-Za-z0-9+/=]+#<IMG_STRIPPED>#g'`
   hoặc Python `re.sub(r'data:image/[a-z+]+;base64,[A-Za-z0-9+/=]*', '<IMG_STRIPPED>', html)`.
   Khi grep thẻ `<img>` chỉ lấy `src`/`data-src` URL http(s), đừng in nguyên thẻ.

## 1. Chế độ SIÊU TỐC (site dễ nhằn — HTML tĩnh, player lộ link)

Điều kiện: list/detail là HTML server-side, stream nằm sẵn trong `data-*`, `var links`,
`<source>`, hoặc 1 iframe không mã hoá.

```bash
# 0) 1 lần curl lấy hết (script in ra index.json)
cd $TMPDIR/opencode && mkdir -p sx_<site> && cd sx_<site>
python3 ~/.config/opencode/skills/lampac-decode-offline/tools/capture_oneshot.py \
  --host https://<site> --detail <url-detail> --out .

# 1) đọc offline: item, phân trang, menu, link stream
grep -o 'class="[^"]*item[^"]*"' home.html | head
grep -oE '(m3u8|\.mp4)[^"]*' *.html | head

# 2) viết module (Service.cs + Controller.cs + ModInit.cs + manifest.json)
# 3) check shim ~1-2 s — KHÔNG proot (tự ref Shared.dll runtime + runtimes/references)
cd ~/lampac-clean && ~/lampac-native/csc/check.sh Modules/Adult/<Name>

# 4) copy đúng file nguồn sang runtime (không bin/obj/csproj)
cp Modules/Adult/<Name>/{Controller.cs,ModInit.cs,Service.cs,GlobalUsings.cs,manifest.json} \
   ~/lampac-run/module/Adult/<Name>/

# 5) restart + verify
pkill -f "Core\.dll" || true; sleep 3
nohup bash ~/lampac-native/run-lampac.sh > ~/lampac-native/lampac-native.log 2>&1 &
sleep 20; grep -aE "compilation error|loaded module: <Name>" ~/lampac-native/lampac-native.log | tail -3

# 6) smoke 5 endpoint (xem skill lampac-build §5)
```

Chu kỳ sửa–thử: **~25 s/lần** (check 1.5 s + restart 20 s). Không có bước build nào khác.

## 2. Lần curl đầu tiên — lấy gì

| Nhóm | Cần lấy | Vì sao |
|---|---|---|
| List | `/` (home), trang 2 của home | phát hiện home lặp nội dung, biết công thức phân trang thật |
| Category | 1 category + trang 2 của nó | công thức `/<cat>/page/N/` vs `?paged=N` |
| Tag/studio | 1 tag + 1 studio | phân trang taxonomy có thể khác list |
| Sort | 1 biến thể sort (nếu site có) | nhiều site chỉ ăn sort ở context gốc, chết ở category |
| Search | `/search/<q>/` hoặc `?s=` (1 lần, so sánh) | biết search thật/giả, có pagenavi lạc không |
| Detail | 1 trang detail | `post-id`, server list, iframe, token |
| Player | POST/GET player cho **mọi server** (1..3) | server nào sống, khác nhau thế nào |
| Embed | HTML của từng embed host | `serverPlDataMap`, `sources`, config player |
| JS | file JS của player/embed (nếu có) | giải mã offline: packer, AES, key |
| Sitemap | `/sitemap.xml` (+ sitemap con loại taxonomy) | tag/studio **ẩn**, không có link ở menu |
| Menu sổ | `<select name=...>`, `data-taxonomy` trong home/detail | option value = tag ẩn / filter |
| API ẩn | endpoint AJAX/`/api/` lộ trong JS theme | filter, load-more, list thể loại |

`capture_oneshot.py` **v2** làm sẵn chuỗi trên, có sleep 1.5 s giữa request, retry 2,
ngân sách request (`--max-requests`, mặc định 45) và dừng ngay khi gặp 403/challenge.

```bash
python3 tools/capture_oneshot.py --host https://site.tld \
  --detail https://site.tld/<slug>/ --search "abc" \
  --cookie "k=v; k2=v2" --netspy ~/lampac-native/tmp/netspy.json --out .
```

Đầu ra:

| file | nội dung |
|---|---|
| `index.json` | danh sách file + url + status + size + `requests_used` |
| `taxonomy.json` | `categories`, `tags`, `studios`, `other`, `hidden`, `menu` (nav/footer), `filters`, `api`, `sort`, `sitemaps`, `js`, `streams`, `notes` |
| `*.html` / `sitemap*.xml` / `site-js` | body thô để phân tích offline |

`--netspy <file>`: merge URL mà Chrome đã bắt (XHR/fetch ẩn không có trong HTML) vào
`taxonomy.json` → phần "site giấu gì" do Chrome lo, phần "lấy body" do curl_cffi lo.

## 3. Giải mã offline (bắt buộc trước khi sửa C#)

```bash
# liệt kê mọi chuỗi nghi ngờ trong file đã lưu
grep -oE '(base64|atob|eval\(function|XOR|decrypt|serverPlDataMap|sources|file:)[^,;]{0,80}' *.html *.js | head -30

# chạy probe: thử lần lượt raw → base64 → base64+xor → packer → rot13
env -u LD_PRELOAD -u LD_LIBRARY_PATH ~/lampac-native/node-bin/node \
  ~/.config/opencode/skills/lampac-decode-offline/tools/decode_probe.js --dir .
```

`decode_probe.js` in ra:

```
[chain] base64+xor(0x5A) => #EXTM3U  segments=46
--- 8 dòng đầu ---
#EXTM3U
...
SUCCESS #EXTM3U
```

Chỉ khi thấy `SUCCESS` mới chép công thức sang `Service.cs` (ví dụ `DecodePl()`,
`EmbedFromPlayer()`), rồi làm bước 4.

Khi cần giải mã JS (packer/AES):
- Lưu nguyên file JS, chạy `node -e` offline trên file đó (không gọi lại site).
- Packer `eval(function(p,a,c,k,e,d))` → thay `eval` bằng `console.log` trong bản copy,
  hoặc dùng `tools/unpack_packer.js`.
- AES/CryptoJS: tìm `key`/`iv` trong bundle, giải bằng `crypto` của Node trên payload đã lưu.

## 4. Đưa công thức sang C# — 1 lần build

```bash
# check shim (không bin/obj, ~1-2 s; tự ref runtime references — khỏi thêm ref tay)
cd ~/lampac-clean && ~/lampac-native/csc/check.sh Modules/Adult/<Name>

# deploy + restart + verify (KHÔNG cần dotnet build)
cp Modules/Adult/<Name>/{Controller.cs,ModInit.cs,Service.cs,GlobalUsings.cs,manifest.json} \
   ~/lampac-run/module/Adult/<Name>/
pkill -f "Core\.dll" || true; sleep 3
nohup bash ~/lampac-native/run-lampac.sh > ~/lampac-native/lampac-native.log 2>&1 &
sleep 20; grep -aE "compilation error|loaded module: <Name>" ~/lampac-native/lampac-native.log | tail -3
```

proot build **chỉ** khi: sửa `Core/`/`Shared/`, thêm/xoá `.csproj`, đổi `NextGen.slnx`,
hoặc cần chắc chắn MSBuild thấy project.

## 5. So sánh

| Cách cũ (curl mò) | Offline-first |
|---|---|
| 20–40 request trước khi hiểu site | 8–15 request, 1 lần, có `index.json` |
| Build dotnet 5–10 lần | check shim + restart, 0 build |
| Bị throttle/ban IP giữa lúc debug | Site chỉ thấy 1 đợt request ngắn |
| Không tái lập được lỗi | File thô còn nguyên, chạy lại script là ra |

## 6. Lưu ý

- Sample để ở `$TMPDIR/opencode/<site>_sample/`, **không commit** vào repo.
- Không log HTML/URL đầy đủ chứa query nhạy cảm (`AGENTS.md` §9f).
- Gặp 403/challenge ở lần capture: **dừng**, không spam. Thử `jina-reader-direct`,
  `curl_cffi` impersonate khác, hoặc hỏi user — rồi mới capture tiếp.
- Site nào `curl_cffi` vẫn fail: capture bằng Chrome/Playwright **1 lần**, lưu
  `page.content()` + `har`/network log, rồi phân tích offline như trên.
