---
name: lampac-debug
description: >-
  Cô lập và chữa lỗi module Lampac theo phương pháp đo-trước-sửa-sau: dựng tầng lỗi (mạng → TLS → status → nội dung → parse → route/cache → client), phân biệt lỗi site với lỗi code, dùng đúng bộ đo theo thứ tự jina → curl_cffi → localhost, và verify bằng bằng chứng chạy thật trước khi kết luận xong. Dùng khi module trả 0 item, 403/404/500, treo, parse rỗng, menu sai, hoặc sửa xong mà chưa chắc đã hết lỗi. Kiến thức site và công thức player nằm ở lampac-adult-module và lampac-deobfuscate.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: debug
---

# Lampac Debug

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


## Khi nào dùng

Skill này là **phương pháp**, không phải kiến thức site:

| tình huống | skill |
|---|---|
| dựng/sửa `Service`, `Controller`, menu, danh mục, build, deploy | `lampac-adult-module` |
| mổ packer / AES / payload / host player mới | `lampac-deobfuscate` |
| **đang có triệu chứng lỗi, không biết vì sao, hoặc sửa xong chưa chắc hết lỗi** | **cái này** |

Nạp skill này **khi** đã có triệu chứng. Không nạp lúc bắt đầu viết module mới.

## 0. Đo trước, sửa sau

Quy tắc duy nhất: **chưa có bằng chứng thì chưa sửa.**

Khi cần xem lại site trong lúc debug: **capture 1 lần** bằng
`capture_oneshot.py` (skill `lampac-decode-offline`) rồi đọc file — không curl lại
từng URL mỗi vòng sửa. Đo localhost (`:9118`) thì không giới hạn.

Mỗi vòng sửa, ghi trước 3 dòng:

1. **Triệu chứng** — quan sát được, có số lượng: `0 item`, `404`, `14.2s`,
   `24 card thô nhưng BuildItem null hết`. Không viết "module hỏng".
2. **Đo được** — lệnh đã chạy + trích **một dòng output thật**.
3. **Giả thuyết** — điều gì đang sai, và **lệnh nào sẽ bác bỏ nó**.

Sửa mà thiếu dòng 2 là đoán. Đoán tốn ~5 vòng mỗi lần.

## 1. Dựng tầng lỗi — dừng ở tầng đầu có bằng chứng

| tầng | hỏi | dấu hiệu hỏng | đo bằng |
|---|---|---|---|
| **T1** mạng máy dev | máy này có vào site không | jina cũng 403/timeout | `jina '<url>' \| head -30` |
| **T2** TLS / HTTP version | HTTP/2 treo tay bắt? | `time_appconnect=0`, ttfb = hết timeout | đo h1 vs h2 (mẫu ở `lampac-adult-module` §15d) |
| **T3** status + redirect | có 301 sang host mới? whitelist có chặn? | `301` + `location:` | đo header response, đọc `IsSiteHost` |
| **T4** nội dung response | markup còn đúng không | marker không có | `curl_cffi` in quanh marker |
| **T5** parse | có marker nhưng ra 0 item | `marker=1 list=0` | route debug tạm, log số card thô |
| **T6** route / menu / cache | tầng trên xanh, app vẫn sai | localhost OK, app sai | smoke `127.0.0.1:9118` + đọc `sisi.js` |
| **T7** client SISI | server OK, app không điều hướng | mục gốc thiếu `submenu` | `onSelect` trong `sisi.js` |
| **T7b** client parse JSON | `json = true` nhưng player báo "không tìm thấy video" | route `video` trả 302/m3u8 thay vì JSON | `curl -sL "<video>&json=true" \| python3 -c "import json,sys;json.load(sys.stdin)"` — FAIL ⇒ thiếu route JSON (`/vidosik`) |

**Đi từ T1 lên, dừng ngay tầng đầu tiên lệch.** Bỏ qua T1–T3 rồi đụng code là
nguyên nhân phổ biến nhất của vòng debug lãng phí.

Bẫy liên-tầng đã dính nhiều lần:

- **T3 xanh nhưng T5 rỗng** → thường do đổi host mà whitelist còn chặn host cũ
  (Tazzly: card đủ 24, `BuildItem` null hết).
- **T5 ra item nhưng T6 sai** → thường do **thiếu tham số**. PubJav bỏ qua param
  nếu thiếu; form `<select>` phải gửi đủ mọi tham số mới chạy (mục 15b).
- **Mọi tầng xanh mà app vẫn 0** → sang `lampac-deobfuscate`.

## 2. Một biến một lần

Sửa 2 thứ cùng lúc = không biết thứ nào có tác dụng, và không rollback được nửa.

Mỗi vòng: **1 giả thuyết → 1 lệnh đo → 1 sửa → 1 đo lại.**

Một vòng mà sửa 3 file là 3 vòng bị gộp. Tách ra.

## 3. Lỗi site hay lỗi code?

Chạy 3 bước này **trước khi** đụng vào module:

1. **Gọi URL đó ngoài module**, bằng bộ đo ở §4. Ngoài module cũng vậy → lỗi site.
2. **Đừng chọn filter/sort ngẫu nhiên.** Nhiều sort của site tự 404 (JavCt
   `sort=most-liked`) hoặc 404 cả khi bấm tay trên site. Bấm thử bằng tay trên
   site trước kể kết luận module hỏng.
3. **Vài slug danh mục 404 trên chính site** (JavGuru `studio/1pondo`,
   `tag/anal-sex`). Đây là lỗi site → **loại khỏi menu** và ghi lại, đừng sửa parser.

Kết luận **"lỗi site"** phải kèm lệnh + output. Không có bằng chứng thì mặc định
là **lỗi code của mình**.

### 3a. Site chập chờn = ĐƯỢC. "Lúc được lúc không" không phải lỗi

Site quốc tế chậm, kết nối hay bị cắt → một URL có thể lần này 200, lần sau
`Connection timed out`, `SSL_connect` hoặc 503. **Đây là bình thường**, không phải
triệu chứng của bug.

Quy tắc — **mỗi endpoint tối đa 3 lần đo, thôi**:

| lần đo | ra gì | xử lý |
|---|---|---|
| 1 | 200 + list đủ | **DỪNG.** Coi như được. Không đo lại. |
| 1 | fail | đo lại **tối đa 1 lần**, cách ~10s |
| 2 | 200 + list đủ | **DỪNG.** Coi như được. |
| 2 | vẫn fail | gọi **thẳng URL đó ra ngoài module** 1 lần (curl_cffi) |
| ngoài | cũng fail | **lỗi site/mạng** → ghi "site chập chờn", **xong.** |
| ngoài | OK nhưng trong vẫn fail | mới là **lỗi code** → quay lại §2 |

Cấm tuyệt đối:

- Cấm `sleep 40` rồi đo lại, cấm nghỉ nguội, cấm bắn lại 3–10 lần để "chắc ăn".
  Đó là đi đo lại, không phải đi sửa.
- Cấm thêm retry loop / tăng timeout / tăng budget **chỉ để biến 503 ở terminal
  thành 200**. Chứng minh link chạy được từ server là việc không bao giờ xong.
- Cấm báo user "chưa xong" vì một endpoint hiếm khi 503 trong khi list, sort,
  search, menu, poster đều 200.

Nhận nhanh: đo 10 URL mà 7 cái OK → **site chập chờn, code ổn**. Chỉ khi **cùng 1
URL hỏng 100% mà chính URL đó gọi ngoài module vẫn OK** mới là lỗi code.

**Nguyên nhân 99% = rate-limit / bị cắt kết nối.** Kéo lậu thì bị thế, phải chấp
nhận như một phần của bài toán. Không có chuyện "gọi bao nhiêu lần cũng 200".

Bằng chứng đã dính thật (VJAV, 2026-10): `?c=cat%2fbar&pg=2` localhost trả 503 ở
2.3s lặp lại → định ngủ 40s rồi đo tiếp, rồi định thêm retry. Đo thẳng URL bằng
`curl_cffi` → `Connection timed out` 3/3 → **lỗi mạng tới site**. Nghỉ 40s bắn lại
`?c=cat%2fasian&pg=2` → **200/60 ngay lần 1**. Mất cả tiếng đồng hồ cho 0 bug thật.

## 4. Bộ đo — đúng thứ tự, không tự dựng

Thứ tự bắt buộc (chi tiết và lý do ở `lampac-adult-module` §84–123):

1. `jina` (hoặc `nr`) — site có sống không, có render JS không.
2. `curl_cffi` — soi cấu trúc, attribute, header tối thiểu.
3. `curl` — **chỉ localhost `127.0.0.1:9118`**. Cấm `curl` thường ra site ngoài
   (ban IP → kết quả 403 là giả).

```bash
# 1. jina
jina 'https://site/path' | head -40

# 2. curl_cffi — soi markup quanh marker
python -c "from curl_cffi import requests as rq
h=rq.get('https://site/path',impersonate='chrome124',timeout=30)
print(r.status_code,len(h.text)); i=h.text.find('marker')
print(h.text[i-200:i+400] if i>0 else 'KHONG THAY MARKER')"

# 3. eprobe — soi chuỗi player
~/lampac-native/node-bin/node ~/lampac-native/bin/embed-probe.js 'https://site/detail'

# 4. smoke Lampac — chỉ localhost
curl -s http://127.0.0.1:9118/<module> -o s.json -w '%{http_code}\n'
```

> **`eprobe` là alias trong `.bashrc`, KHÔNG chạy trong shell non-interactive** —
> đúng cách gọi của agent. Gõ `eprobe '<url>'` sẽ ra `command not found`.
> Luôn dùng **full path** như dòng 3 ở trên.

**Cấm tự dựng script test tạm.** Cần thống kê nhanh thì `python -c` nội tuyến, hoặc
`~/lampac-native/node-bin/node -e` cho JS, chạy xong là xoá — không để lại trong repo.

Fixture offline đặt ở `~/usr/tmp/opencode/`. Cần xem lại cấu trúc HTML site thì soi
fixture, đừng gọi lại site.

## 5. Verify — bằng chứng trước khi kết luận

Không nói "xong" / "đã sửa" nếu chưa chạy lệnh và **dán output thật** vào báo cáo.

```bash
# build
dotnet build Core/Core.csproj -c Debug --no-restore

# deploy
cp ~/lampac/Modules/Adult/<M>/*.cs ~/lampac-run/module/Adult/<M>/
lampac nstop
rm -rf ~/lampac-run/cache/static ~/lampac-run/cache/fdb
lampac nstart
sleep 45

# verify — error CS phải = 0
grep -acE 'error CS' ~/lampac-native/lampac-native.log
grep -a 'loaded module: <M>' ~/lampac-native/lampac-native.log | tail -1

# smoke từng endpoint
curl -s http://127.0.0.1:9118/<module> -o s.json -w '%{http_code}\n'

# phát được THẬT (không chỉ 200): khối SMOKE = ffprobe + ffmpeg decode 5s đầu/cuối
# (đọc kết quả + phân tầng khi FAIL: skill lampac-smoke)
~/lampac-native/play.sh 'http://127.0.0.1:9118/<mod>/video.m3u8?uri=...&q=...'; echo "exit=$?"
```

Báo cáo phải có **4 dòng**: lệnh đã chạy · output thật · so với trước · còn tồn đọng.

Lệnh bị môi trường chặn (503 khi render bằng Chrome, site 523) thì ghi rõ là **bị chặn**,
không diễn giải thành pass.

**Đạt là deploy xanh + 1 smoke mỗi endpoint → bàn giao** (tiêu chí ở `lampac-adult-module`
§11b). Không lặp thêm vòng test.

## 6. Sửa xong thì ghi lại đúng chỗ

Sự cố đáng nhớ **phải** để lại dấu vết:

| loại sự cố | ghi ở đâu |
|---|---|
| site đổi host, filter/sort lỗi, bẫy parser, bẫy cache | `lampac-adult-module` §15d + bảng nguyên nhân |
| công thức giải player, host mới | `lampac-deobfuscate` — mục F mới theo template cuối file |
| **bẫy quy trình / đo đạc**: đoán nhầm, đo sai tầng, tool không chạy | **chính file này** |

Không ghi thì lần sau phải đo lại từ đầu — đó là chi phí lớn nhất của công việc module.

## 7. Dấu hiệu đang debug sai

Dừng lại nếu thấy một trong các dấu hiệu này:

| thấy dấu hiệu | việc phải làm |
|---|---|
| Sửa code mà chưa gọi URL đó ngoài module | quay lại §3 |
| Sửa nhiều file trong một vòng | quay lại §2 |
| Đo bằng `curl` thường ra site ngoài | IP bị ban, 403 là giả → quay lại §4 |
| `eprobe: command not found` | dùng full path ở §4 |
| Test loop bằng Chrome render CSR rồi thấy 503 | lỗi môi trường/IP, không phải code → dừng test |
| Đo lại 1 endpoint quá 3 lần chỉ vì 1 lần 503 | site chập chờn = được → dừng, xem §3a |
| Muốn thêm retry/timeout/đo lại để "chắc chắn hơn" | đang đo lại chứ không sửa → dừng, xem §3a |
| Bắn 10 URL liên tục rồi kết luận "nhiều endpoint hỏng" | do mình hammer làm site cắt kết nối → dừng, xem §3a |
| Cố chứng minh link stream chạy được từ server | môi trường này chứng minh không nổi; player ~80% là đủ giao, **user test app mới là quyết định** |
| Cố tự dựng script test để "chắc chắn hơn" | cấm; dùng `python -c` nội tuyến hoặc fixture offline |
| Định sửa 2 module cùng lúc | tách từng module một, quay lại §2 |

## 8. Hai bẫy môi trường Termux đã dính thật

### 8a. `/tmp` không tồn tại → Playwright không launch được

Triệu chứng: mọi module cần Chrome trả **503 sau 15–25s** (không phải 404, không phải
lỗi compile). Trong log:

```
Chromium: ENOENT: no such file or directory, mkdtemp '/tmp/playwright-artifacts-XXXX'
```

Node `os.tmpdir()` rơi về `/tmp` khi `TMPDIR` rỗng, mà **Android không có `/tmp`**,
và `/` là read-only nên **không tạo được**. Driver Playwright mkdtemp ngay bước đầu →
Chrome chưa kịp chạy đã chết → `Status = disabled` → mọi request sau đó timeout.

Cách tái hiện nhanh để chắc chắn:

```bash
env -u TMPDIR ~/lampac-native/node-bin/node -e \
  'require("fs").mkdtempSync("/tmp/z-")'   # ENOENT — trùng đúng lỗi log
```

Sửa: export `TMPDIR` trong **`~/lampac-native/run-lampac.sh`** (không sửa `Shared/`,
không sửa module):

```bash
export TMPDIR="$NATIVE/tmp"; export TMP="$TMPDIR"; export TEMP="$TMPDIR"
mkdir -p "$TMPDIR"
```

> Lý do nó **lúc chạy lúc không**: Termux app set sẵn `TMPDIR` cho terminal nên start
> từ terminal thì Chrome lên. Start từ shell của agent / cron / boot thì không có →
> hỏng. Pin trong launcher để không phụ thuộc cách khởi động.

Dấu hiệu nhận ra: **lần launch đầu OK, các lần relaunch sau hỏng** (`TryRelaunchAsync`).
Cũng dễ bị nhầm là "Chrome chết vì hết RAM" — kiểm tra `TMPDIR` trước đã.

### 8b. Tiến trình giữ cổng 9118 mà không kill được

`lampac nstop` và `lampac stop` đều báo "not running", `pkill` không trúng,
`/proc/net/tcp` báo `Permission denied`, `lsof`/`fuser` không đọc được — nhưng
`curl 127.0.0.1:9118` vẫn 200.

Nguyên nhân: tiến trình thuộc **Android app khác** (app đã xoá nhưng process native
còn sống, hoặc app khác UID). Các app Android **dùng chung network namespace** nên
vẫn gọi được qua `127.0.0.1`, nhưng Termux **không thấy process đó** trong `/proc`
và không `pkill` được.

Hệ quả: `lampac nstart` sẽ **compile xong rồi chết** ở bước bind, log in ra
`Failed to bind to address http://0.0.0.0:9118: address already in use` — nhìn
log dễ tưởng server mới đã lên. Thực tế **đang test instance cũ**.

Cách xử lý: **khởi động lại máy**. Đừng cố `pkill` — sẽ mất nhiều vòng mà không được.
Sau khi reboot, kiểm tra `curl 127.0.0.1:9118/lampainit.js` phải **từ chối kết nối**
thì mới `nstart`. Log cũ đã bị truncate giữa chừng nên nội dung trộn hai instance —
đừng tin log trước khi dọn sạch rồi `nstart` một lần.

### 8c. Firefox/Camoufox chạy native → bị seccomp của Android kill

Triệu chứng: tiến trình chết **`Bad system call` (SIGSYS), exit 159**, không in gì
trước đó. **Chrome ở cùng máy vẫn chạy bình thường** — chớ vội kết luận máy hỏng.

Nguyên nhân: kernel Android đang ở `Seccomp: 2`, kill syscall mà Firefox gọi.
`LD_PRELOAD=libseccomp-shim.so` **không cứu được** (không phải syscall qua libc).

Bằng chứng đo thật:

```text
camoufox --version (native, có shim)   -> Bad system call, exit 159
camoufox --version (native, không shim) -> Bad system call, exit 159
camoufox --version (qua proot-distro)   -> Camoufox 150.0.2-beta.25, exit 0   ✅
chrome  --version (đối chứng)          -> Google Chrome 154.0.8037.57, exit 0 ✅
```

**Cách chạy đúng** — wrapper `proot-distro`:

```bash
exec $PREFIX/bin/proot-distro login ubuntu -- /day/duong/den/camoufox "$@"
```

- **Không** gọi `proot -r <rootfs> ...` trực tiếp → `the loader was not found or
  doesn't work`, vì binary đã `patchelf` interpreter sang đường glibc của Termux,
  đường đó không tồn tại bên trong rootfs.
- `proot-distro login ubuntu -- <lenh>` ra output **sạch** (không motd) → an toàn
  cho Playwright nói chuyện qua stdin/stdout.
- Binary gốc trỏ `/lib/ld-linux-aarch64.so.1` (không có trên Termux) → bắt buộc
  `patchelf --set-interpreter $PREFIX/glibc/bin/ld.so` trước.

**Bản Camoufox phải khớp phiên bản Playwright.** Lampac đang dùng
`Microsoft.Playwright/1.61.0`:

| Camoufox | Playwright | kết quả |
|---|---|---|
| 150.0.2-beta.25 | 1.61 | ✅ launch, ❌ `newPage` → `Protocol error (Browser.setDefaultViewport)` |
| **≥ v152.0.4-beta.30** | 1.61 | release note ghi rõ **"+ Playwright 1.61 support"** |

Issue `daijro/camoufox#653` đúng triệu chứng: *"Playwright 1.61.0 breaks browser
launch: Protocol error (Browser..."* → lỗi version, không phải cấu hình.
**Launch thành công chưa phải đã xong** — phải `newPage()` + `setContent()` được
thì mới gọi là chạy.

### 8d. Wrapper shebang bionic → `CANNOT LINK EXECUTABLE ... libc.so bad ELF magic`

Triệu chứng trong log (Playwright tự in ra, chớ bỏ qua):

```text
Firefox: Failed to launch the browser process.
<launching> .../camoufox-run.sh -no-remote -headless -profile ... -juggler-pipe
[pid=NNNN][err] CANNOT LINK EXECUTABLE "/data/.../usr/bin/bash":
  "/data/.../usr/glibc/lib/libc.so" has bad ELF magic: 2f2a2047
```

`2f2a2047` = `/* G` — đó là **script linker** của glibc, không phải ELF. Nó xảy ra
vì **process mẹ (Lampac) truyền `LD_LIBRARY_PATH` chứa `.../glibc/lib` xuống mọi
con** (kể cả con của Playwright). Dùng shebang **bionic** (`.../usr/bin/bash`)
thì nó nhặt nhầm glibc `libc.so` → chết ngay ở dòng shebang, chưa kịp chạy gì.

Cách sửa (đúng kiểu `chrome-run.sh`):

```bash
#!/data/data/com.termux/files/usr/glibc/bin/bash   # PHẢI là glibc bash
unset LD_PRELOAD LD_LIBRARY_PATH                    # script con là bionic
exec ... "$@"
```

`unset` là bắt buộc vì `proot-distro`, `grep`, `python`… đều là binary bionic và
sẽ dính cùng lỗi nếu giữ `LD_LIBRARY_PATH`.

## 9. Bẫy "site CSR → phải Playwright" (XHeoVL, 2026-10-27)

Comment cũ `// CSR site (AlpineJS), cần Playwright render` sống 1 ngày không ai đo lại.
Đo thật: HTML thô đã có đủ card (`vb-card__title` 18 home / 7–18 category),
marker Alpine (`x-data`/`x-for`/`x-init`) = **0** ⇒ site SSR, Playwright là thừa.

Hệ quả — **workaround tự sinh bug**: Playwright đọc DOM *sau JS*, trên một số trang
category DOM trả href slug bị **cắt đúng 44 ký tự** trong khi server trả 61 ⇒ detail 404
⇒ `503 {"msg":"stream_links"}`, chỉ category fail còn trang chủ phát bình thường.
Biến thể cụt tự hết sau ~30 phút ⇒ rất dễ kết luận nhầm "site chập chờn" (§3a).

Luật:
- "CSR hay SSR?" **chỉ** trả lời bằng `curl_cffi` raw + grep marker card.
  `jina` / Chrome / Playwright đều render JS nên **xoá mất khác biệt cần đo**.
- Có JS (Alpine/ArtPlayer) ≠ nội dung do JS sinh. Phép thử: HTML thô có card không.
- Slug/href lạ: so **HTML thô vs DOM**. Khác nhau ⇒ tin raw, đừng tin DOM.
- Độ dài slug cắt **đúng 44** là dấu hiệu nhận dạng của biến thể DOM này.
- Vẫn phòng site đổi: HTTP-first + Playwright fallback, không đặt cược một chiều.
