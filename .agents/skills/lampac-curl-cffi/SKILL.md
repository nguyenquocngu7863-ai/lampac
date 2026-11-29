---
name: lampac-curl-cffi
description: Chạy curl_cffi impersonate trực tiếp trên Termux để soi site chặn curl thường (Cloudflare, TLS fingerprint, 403). Chứa mẫu script Python GET/POST, chọn impersonate, xử lý SSL_connect closed, log ra file. Dùng khi jina khôngrender được và cần bypass TLS fingerprint của trình duyệt thật.
compatibility: opencode
metadata:
  project: lampac
---

# lampac-curl-cffi

Chạy `curl_cffi` (Python) trên Termux để soi site chặn `curl` thường.  
**Ưu tiên thứ tự khi soi site:** `jina` → `curl_cffi` → `eprobe` → (không dùng) `curl`.

## 1. Cài đặt

```bash
# Termux native python (khuyên dùng, nhẹ)
pkg install python
pip install curl_cffi

# Hoặc qua proot Ubuntu nếu native python gặp lỗi socket
proot-distro login ubuntu -- bash -lc 'pip install curl_cffi'
```

## 2. Mẫu script soi site (GET)

Lưu là `soi.py`:

```python
import sys
from curl_cffi import requests

url = sys.argv[1] if len(sys.argv) > 1 else "https://example.com"

s = requests.Session(impersonate="chrome124")
try:
    r = s.get(
        url,
        timeout=30,
        headers={
            "Accept": "text/html,application/xhtml+xml",
            "Accept-Language": "vi-VN,vi;q=0.9,en;q=0.8",
            "Referer": "https://www.google.com/",
        },
    )
    print(f"STATUS={r.status_code}")
    print(f"LEN={len(r.text)}")
    print(r.text[:5000])
except Exception as e:
    print(f"ERROR={type(e).__name__}: {e}", file=sys.stderr)
    sys.exit(1)
```

Chạy:

```bash
python soi.py "https://site-can-soi.com/phim"
```

## 3. POST (ví dụ login / search)

```python
import sys, json
from curl_cffi import requests

url = sys.argv[1]
data = {"username": "user", "password": "pass"}

s = requests.Session(impersonate="chrome124")
r = s.post(url, data=data, timeout=30, headers={
    "Content-Type": "application/x-www-form-urlencoded",
    "Referer": url,
    "Origin": "https://site-can-soi.com",
})
print(r.status_code)
print(r.text[:3000])
```

## 4. Chọn impersonate

| Giá trị | Dùng khi |
|---------|----------|
| `chrome124` | Mặc định, ổn nhất cho hầu hết site adult |
| `chrome110` | Site cũ, chỉ nhận Chrome cũ |
| `edge101` | Site chỉ cho Edge |
| `safari18` | Site chặn Chrome, cho Safari |

Nếu `impersonate="chrome124"` vẫn `SSL_connect: Connection closed abruptly`:
- Thử `impersonate="edge101"` hoặc `safari18`
- KHÔNG thêm header phụ (`UA`, `Accept`...) quá nhiều — curl_cffi đã gán TLS fingerprint khớp impersonate, header sai sẽ làm vỡ handshake

## 5. Proxy — KHÔNG còn proxy dùng chung

Proxy Oracle Singapore (168.107.66.134) **đã chết, đã bỏ khỏi skill**. Đừng gắn proxy này
vào request hay vào `init.conf` nữa.

Khi site chặn IP máy Termux (403/SSL-reset/503 hàng loạt):
1. Đổi `impersonate` (`edge101`, `safari18`) trước — nhiều site chỉ chặn TLS fingerprint.
2. Vẫn chặn → mở bằng Chrome thật (`x.sh`) và lấy dữ liệu qua trình duyệt.
3. Muốn có IP khác thì phải dựng proxy mới rồi ghi lại địa chỉ mới; không dùng IP cũ.

## 6. Log ra file để soi sau

```python
import datetime
log = open("/data/data/com.termux/files/usr/tmp/opencode/curl_cffi.log", "a", encoding="utf-8")
log.write(f"\n=== {datetime.datetime.now()} {url} ===\n")
log.write(f"STATUS={r.status_code} LEN={len(r.text)}\n")
log.write(r.text[:8000])
log.close()
```

## 7. Khi nào dùng curl_cffi so với jina / eprobe

| Công cụ | Dùng khi |
|---------|----------|
| `jina` | Soi nhanh, không muốn cài env, site không chặn Jina |
| `curl_cffi` | Site chặn curl thường / Cloudflare / TLS fingerprint, cần impersonate trình duyệt |
| `eprobe` | Đi hết chuỗi gateway → packer → probe master trong 1 lệnh (xem skill `lampac-adult-module` section 12) |
| `curl` (thường) | **CẤM** khi soi site thật, chỉ dùng cho localhost |

## 8. Lưu ý Termux

- `curl_cffi` cần `libcurl` — nếu báo `ImportError: libcurl.so.4` hãy cài `pkg install libcurl` rồi `pip install --force-reinstall curl_cffi`
- Tránh chạy cùng lúc nhiều session `impersonate` cao trên TermuxRAM < 2G
- Kết quả `curl_cffi` trả HTML đã render? **Không** — nó chỉ bypass TLS, không chạy JS. Cần JS thì dùng `jina` (X-With-Iframe) hoặc Playwright.
