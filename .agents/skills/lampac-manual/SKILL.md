---
name: lampac-manual
description: Chế độ RẢNH — user cùng làm, user test thực tế trên app. Viết code theo lý thuyết đã soi (~80% chắc là giao), test server-side tối thiểu (compile + smoke + parser), KHÔNG vòng vo chứng minh phát được. Dùng khi user nói "rảnh", "để tui test", hoặc mặc định khi không phải chế độ auto.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: workflow-manual
---

# Lampac MANUAL — user rảnh, user test trên app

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


> Đối nghịch với `lampac-auto`. Agent viết code chắc theo lý thuyết, user test thực tế.

## 0. Nạp skill theo thứ tự BẮT BUỘC

1. `lampac-adult-module` — quy trình + quy luật.
2. `jina-reader-direct` — soi web.
3. `lampac-deobfuscate` — đọc lướt bảng tra trước khi code player.

## 1. Soi site (capture 1 lần rồi offline; jina → curl_cffi, cấm curl ra ngoài)

- Capture 1 lần (`capture_oneshot.py` — skill `lampac-decode-offline`) lấy hết: home, page2,
  category + page2, tag, sort, detail, player mọi server, embed, JS → phân tích trên file.
- jina: home + detail + search + tag → card markup, phân trang, taxonomy, player.
- curl_cffi `chrome124` chỉ để xác nhận attribute jina làm phẳng mất.
- Kết luận họ player (bảng F10) hoặc tự làm → ghi công thức nếu host mới.

## 2. Viết module (~80% chắc là giao)

- Theo mẫu Javtiful: manifest 7 field, ModInit displayindex trống, Service
  (Uri/Playlist/Pages/VideoId/Servers/Menu 2 tầng §9c), Controller
  (Index + Vidosik liệt kê + Video resolve 1 server).
- Không đoán URL stream (§1b). Không hardcode taxonomy (§9a).

## 3. Test TỐI THIỂU (không vòng vo)

1. Copy sang runtime + **restart** (pkill xong PHẢI chạy lại ngay):
   ```bash
   pkill -f "Core\.dll" || true; sleep 3
   nohup bash ~/lampac-native/run-lampac.sh > ~/lampac-native/lampac-native.log 2>&1 &
   sleep 20
   curl -s http://127.0.0.1:9118/sisi | head -c 100
   ```
   → log có `loaded module: <Name>`, `error CS: 0`.
2. Smoke localhost `:9118` MỖI ENDPOINT TỐI ĐA 3 LẦN (skill debug §3a):
   home/cat/search có item, menu đủ 2 tầng, vidosik 200.
3. DỪNG. Không probe playback lặp, không `206 + #EXTM3U = phát được`
   (curl không mô phỏng được hls.js của app).

## 4. Giao user test

- Đưa lệnh deploy + URL test. User test trên app là quyết định.
- Thấy 503 mà `error CS: 0` → báo user test, đừng đào tiếp.
- "Lúc được lúc không" = ĐƯỢC (site chậm/rớt là bình thường).
