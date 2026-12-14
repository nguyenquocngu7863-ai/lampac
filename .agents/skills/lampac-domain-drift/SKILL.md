---
name: lampac-domain-drift
description: >-
  Chuẩn đoán và sửa module Lampac khi SITE ĐỔI DOMAIN (site cũ chết, TLS đóng,
  DNS trỏ về parking, hoặc parse 0 item trong khi code không đổi). Quy trình:
  chứng minh lỗi thuộc domain chứ không thuộc code, search tên site để tìm domain
  mới, rồi XÁC NHẬN bằng cách so cấu trúc HTML (selector/class/shape URL) của site
  mới với selector mà module đang parse — trùng thì mới đổi host, lệch thì KHÔNG
  đổi và báo sai domain. Dùng khi module trả 0 item / SSL_connect closed / 404
  toàn bộ dù code không sửa gì, hoặc khi cần health-check định kỳ nhiều module.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: domain
---

# Lampac Domain Drift

## Nguyên tắc duy nhất

**Domain mới chỉ được coi là đúng khi cấu trúc HTML của nó khớp với selector
mà module đang parse.** Search ra một cái tên giống không phải bằng chứng.

Sai lầm dễ mắc nhất: thấy domain chết → search → thấy tên tương tự → sửa
`init.host` → báo PASS. Làm vậy là đoán, và sẽ trả module về trạng thái "HTTP
200 nhưng 0 item" mà không ai biết vì sao.

## 0. Phân biệt 3 loại chết

Đo trước, bằng `curl_cffi` (`impersonate="chrome124"`), **không** dùng `curl` thường.

| triệu chứng | nghĩa là | có thuộc phạm vi skill này? |
|---|---|---|
| `SSLError` / `SSL_connect: Connection closed` / `Connection reset` | domain/TLS chết hoặc bị chặn | **CÓ** — nghi domain drift |
| `NXDOMAIN` / DNS fail | domain hết hạn hoặc đổi | **CÓ** |
| `HTTP 200` nhưng HTML là "Page Not Found" / parking / domain-for-sale | domain đã bị thả | **CÓ** |
| `HTTP 403` Cloudflare challenge | chặn bot, domain còn sống | KHÔNG — sang `lampac-debug` |
| `HTTP 200`, HTML đúng site, nhưng parse 0 item | code/selector sai | KHÔNG — sang `lampac-debug` |

Chỉ khi rơi vào 3 dòng đầu mới đi tiếp.

Ghi lại bằng chứng, một dòng thật:

```python
from curl_cffi import requests
try:
    r = requests.get(host, impersonate="chrome124", timeout=25)
    print(host, "->", r.status_code, "len", len(r.text),
          "| title:", (re.search(r"<title>([^<]*)</title>", r.text) or ["", "?"])[1])
except Exception as e:
    print(host, "-> FAIL", type(e).__name__, str(e)[:160])
```

## 1. Trích "dấu vân tay" của module TRƯỚC khi search

Đây là bước quyết định. Không có fingerprint thì bước 3 không có gì để so.

Từ `Modules/Adult/<Mod>/Service.cs`, ghi lại:

1. **Selector card** — chuỗi dùng để `Split`/`Regex` ra từng item.
   Ví dụ điển hình: `class="movie-item m-block"`, `class="item"`,
   `<div class="card">`, `data-xnpj-total`.
2. **Shape URL item** — regex href, ví dụ `/video/<số>/<slug>.html`,
   `/phim/<slug>-<id>/`, `?v=<id>`.
3. **Selector ảnh / thời lượng / ribbon** — `data-original`, `class="duration"`, `og:image`.
4. **Path danh mục** — `/the-loai/`, `/category/`, `/tags/`, `?page=` vs `/?from=`.
5. **Cơ chế phân trang** — `data-xnpj-total`, `class="pagination"`, JSON `?page=N`.

Ghi thành bảng, đây là "hợp đồng" để so.

## 2. Search tìm domain mới

Search theo **tên site**, không theo URL chết (URL chết sẽ trả về chính nó).

- Từ khóa: tên thương hiệu + từ khóa phim/thể loại, ví dụ `"<brand> jav vietsub"`,
  `"<brand> phim sex"`, `"<brand> official site"`.
- Mục tiêu: lấy **2–5 ứng viên**, không tin ứng viên đầu tiên.
- Kênh phụ đáng tin hơn search: trang blog/danh bạ cập nhật domain của site
  (nhiều site Adult có trang "domain mới nhất"), profile mạng xã hội của site.
- Loại ngay ứng viên có title/parking/`domain for sale`.

**Không** kết luận gì ở bước này.

## 3. Xác nhận ứng viên bằng cách so cấu trúc

Với từng ứng viên, chạy probe và so với bảng ở bước 1:

```python
import re
from curl_cffi import requests
H = {"Referer": cand + "/"}
def probe(u):
    r = requests.get(u, impersonate="chrome124", timeout=25, headers=H)
    t = r.text
    return {
        "status": r.status_code,
        "title": (re.search(r"<title>([^<]*)</title>", t) or ["", "?"])[1],
        "cards": len(re.findall(r'class="movie-item m-block"', t)),   # <- selector của module
        "item_hrefs": re.findall(r'href="([^"]*\.html)"', t)[:3],     # <- shape URL của module
        "xnpj": re.findall(r'data-xnpj-total="(\d+)"', t)[:3],
        "pagination": "pagination" in t,
    }
```

Bảng kết luận:

| quan sát | kết luận |
|---|---|
| selector card > 0 **và** shape URL khớp | **ứng viên hợp lệ** → sang bước 4 |
| selector card = 0 nhưng title/ảnh/brand khớp | site đổi **theme** → KHÔNG đổi host, sang `lampac-debug` (parse) |
| title parking / 0 item / khác brand | loại, thử ứng viên sau |
| không ứng viên nào khớp | **báo user: không xác nhận được domain mới**, không sửa gì |

Không bao giờ "đổi thử rồi xem app có chạy không" — đó là đoán.

## 4. Đổi host và verify thật

Chỉ sau khi bước 3 PASS:

1. Sửa host trong `Modules/Adult/<Mod>/ModInit.cs` (hoặc `init.conf` nếu host nằm đó).
2. `~/lampac-native/csc/check.sh ~/lampac-clean/Modules/Adult/<Mod>` → 0 error.
3. `nreload <Mod>`.
4. Verify **cả 3 tầng**, không chỉ 200:
   - list: `curl 'http://127.0.0.1:9118/<alias>'` → có item, tên phim thật;
   - page 2: `?pg=2` → item **khác** trang 1;
   - stream: `bash ~/lampac-native/sisi-play.sh <alias>` → `rs` tăng.
5. Ghi lại domain cũ → mới + selector đã dùng để xác nhận.

## 5. Health-check hàng loạt (tuỳ chọn)

Khi cần quét nhiều module một lượt:

```
for each module:
    probe host bằng curl_cffi (bước 0)
    phân loại theo bảng bước 0
chỉ những module rơi vào "domain chết" mới đi bước 1–4
```

Không quét bằng `curl` thường (ra 000 giả), không quét song song quá 4
request ra cùng một site.

## Cạm bẫy đã gặp thật

- **Domain chết nhưng site còn sống ở domain khác cùng tên, cấu trúc khác hẳn**:
  title đúng brand nhưng class không khớp → đó là clone/parking. Loại.
- **`https://<domain>/the-loai/` trả 200 nhưng là trang lỗi 1.3 KB**: phần lớn
  site KVS trả trang "Page Not Found" với status 200. Luôn kiểm tra độ dài HTML
  và `<title>`, đừng tin status code.
- **Chỉ đổi `init.host` mà module còn hard-code domain trong header/Referer**
  → request vẫn 403/404. Grep domain cũ trong cả `Service.cs` và `Controller.cs`.
- **Ảnh poster trả 200 nhưng là ảnh placeholder của domain mới** → item vẫn render
  được nên tưởng PASS. Kiểm tra 1 URL ảnh thật bằng `curl_cffi` + content-type.
- **Domain mới chặn TLS với chrome124 nhưng cho chrome131/safari17_0** → thử
  impersonate khác TRƯỚC khi kết luận domain chết.
