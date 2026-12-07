---
name: lampac-auto
description: Chế độ AUTO — user bận, chỉ đưa tên site/link. Tự soi site, dựng/sửa module Lampac, tự test end-to-end bằng mọi tool có sẵn (curl, curl-cffi, curl-impersonate, Playwright, eprobe, jina), deploy, verify, commit + push khi xong. Dùng khi user nói "bận", "tự làm hết", "làm xong báo".
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: workflow-auto
---

# Lampac AUTO — pipeline làm module end-to-end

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

## LUẬT 60 GIÂY (chốt 2026-11-30)

Wifi giờ nhanh: **mọi test/verify/đo phải xong trong ≤ 60 giây**. Quá 60 s mà chưa ra kết
quả = **lỗi cần sửa**, không phải "chờ thêm": cấm `sleep 30/60`, cấm retry 3–10 lần, cấm
nâng timeout/ngân sách để "chắc ăn". Hết 60 s thì dừng, đổi đường đo, hoặc báo user test trực tiếp.


> User bận. Chỉ đưa tên site/link → agent tự làm hết → báo khi xong.
> Đối nghịch với `lampac-manual` (user rảnh, user test trên app).

## 0. Nạp skill theo thứ tự BẮT BUỘC

1. `lampac-adult-module` — quy trình + quy luật (mẫu `Javtiful`, menu 2 tầng, cache, deploy).
2. `jina-reader-direct` — soi web nhanh (key gắn sẵn trong skill).
3. `lampac-deobfuscate` — đọc lướt bảng tra F1–F17, biết player lạ thuộc họ nào trước khi code.

Không bỏ bước nào. Không đoán URL stream theo pattern (skill adult §1b).

## 1. Soi site (capture 1 lần → phân tích offline; jina → curl_cffi → localhost)

0. **Capture MỘT lần, lấy hết** (skill `lampac-decode-offline`):
   `capture_oneshot.py --host ... --detail ...` → home, page2, category + page2, tag, sort,
   detail, player **mọi server**, embed, JS. Sau đó đọc file; chỉ curl lại khi thiếu đúng 1 file.
1. **jina** (skill `jina-reader-direct`): home + 1 detail + search + tag.
   Lấy: card markup, phân trang, taxonomy nav, player (`#video[data-video-id]`, `.video-server`, `POST /api/player`, `source='...'`, `data-hash`, `pass_md5`...).
2. **curl_cffi** (`impersonate="chrome124"`, header tối thiểu UA + Referer):
   xác nhận điều jina làm phẳng mất (attribute, data-*, iframe src, JS `main.js`).
   Cấm `curl` thường ra site ngoài (ban IP) — chỉ `curl` localhost `:9118`.
3. **Kết luận player thuộc họ nào** (bảng F10 deobfuscate) hoặc player tự làm
   (POST JSON như SexVnMe `/api/player`) → ghi lại công thức nếu là host mới.

## 2. Viết module (mẫu `Javtiful`, đã làm thật ở SexVnMe/TangThon)

- `manifest.json` đầy đủ 7 field (`enable`, `dynamic`).
- `ModInit.cs`: `displayindex` trống (so `grep displayindex Modules/Adult/*/ModInit.cs`), `streamproxy=true`, headers stream/image.
- `Service.cs`: `Uri` (home/cat/search/tag + pg, chỉ gắn pg khi > 1, trailing slash),
  `Slugify` nếu search dạng slug, `Playlist` (lazy img `data-original`), `Pages`
  (parse `/trang/N` max, không có = 1), `VideoId` + `Servers`, `ParsePlayerJson`,
  `MenuHead` + `Menu` (2 tầng, §9c — mục root trần bấm chết), `HotTags`/taxonomy động.
- `Controller.cs`: `Index` (khóa pg search=1 nếu site không phân trang search,
  `menuTask` song song, cache key đủ search:c:pg, `total_pages`), `Vidosik`
  (chỉ liệt kê, không resolve), `Video` (resolve đúng 1 server + cache 10p +
  `VerifyLinkAsync` HEAD media).

## 3. Deploy + verify (shell ĐƯỢC PHÉP ở chế độ này)

```bash
mkdir -p ~/lampac-run/module/Adult/<Name> && cp ~/lampac-clean/Modules/Adult/<Name>/* ~/lampac-run/module/Adult/<Name>/
# RESTART — pkill xong PHẢI chạy lại ngay, không để app chết
pkill -f "Core\.dll" || true; sleep 3
nohup bash ~/lampac-native/run-lampac.sh > ~/lampac-native/lampac-native.log 2>&1 &
sleep 25
grep -a "loaded module: <Name>" ~/lampac-native/lampac-native.log | tail -n 2
export TMPDIR=/data/data/com.termux/files/usr/tmp/opencode
curl -s -m 30 "http://127.0.0.1:9118/<route>" -o $TMPDIR/m-home.json -w "http=%{http_code}\n"
curl -s -m 30 "http://127.0.0.1:9118/<route>?pg=2" -o $TMPDIR/m-pg2.json -w "http=%{http_code}\n"
curl -s -m 30 "http://127.0.0.1:9118/<route>?search=..." -o $TMPDIR/m-s.json -w "http=%{http_code}\n"
curl -s -m 60 "http://127.0.0.1:9118/<route>/vidosik?uri=..." | head -c 400
# PHÁT ĐƯỢC THẬT (quyết định, không phải 302/#EXTM3U):
U=$(curl -s "http://127.0.0.1:9118/<route>/vidosik?uri=..." | python3 -c "import sys,json;print(list(json.load(sys.stdin).values())[0])")
~/lampac-native/play.sh "$U"; echo "exit=$?"      # cần SMOKE = PASS, exit 0
```

Check: home/cat/search có item, `pg1 ∩ pg2 = 0`, menu đủ 2 tầng, vidosik 200,
**`play.sh` SMOKE = PASS (exit 0)**. `curl` 200 / playlist `#EXTM3U` chưa đủ — skill `lampac-smoke`.

## 4. Bàn giao

- Báo: home/cat/pg2/search count, menu, vidosik, video, playlist.
- Lỗi module rác cũ trong log (JavDirect/JacRed...) → nêu rõ không liên quan.
- Commit + push CHỈ khi user bảo (mặc định không tự push).
