---
name: lampac-build
description: >-
  Build, deploy và smoke test module Lampac trên Termux: chế độ TỐC HÀNH (csc shim ~1.5 s → copy source sang runtime → restart → smoke, KHÔNG cần .NET SDK, KHÔNG proot) và proot Ubuntu chỉ khi sửa Core/Shared/csproj. Nạp khi module viết xong mà chưa deploy, agent báo "thiếu môi trường build" (máy KHÔNG có .NET SDK native — xem §3), hoặc SISI không thấy module mới.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: build-deploy-test
---

# Lampac Build / Deploy / Smoke Test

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


Quy trình chuẩn cho module mới. Chi tiết đầy đủ (mẫu code, checklist) nằm ở
`MODULE-GUIDE.md` trong repo — đọc file đó trước khi làm.

## 0. Xác định repo nguồn

- Nguồn DUY NHẤT: `/data/data/com.termux/files/home/lampac-clean` (nhánh `arena/...`).
  `~/lampac` là **symlink** trỏ về cùng thư mục đó — không có repo phụ, không cần đồng bộ ngược.
- Runtime app đang chạy: `/data/data/com.termux/files/home/lampac-run`.
- Trong proot: dùng đường dẫn tuyệt đối `/data/data/com.termux/files/home/lampac-clean`
  (đừng `cd ~/lampac` vì `~` trong proot là `/root`).

## 1. Tạo `.csproj` (thiếu là build không thấy project)

Copy mẫu `Modules/Adult/BongaCams/BongaCams.csproj`, đổi tên.

Có csproj rồi thì **đừng** chạy `dotnet build` trực tiếp trong Termux (không có
SDK, xem §3). Muốn biết MSBuild có thấy project hay không thì phải qua §3b.

## 2. Khai báo `NextGen.slnx`

Thêm `<Project Path="Modules/Adult/<Name>/<Name>.csproj" />` vào
`<Folder Name="/Modules/Adult/">`, giữ thứ tự ABC.

## 3. Build tới 0 error — CHẾ ĐỘ TỐC HÀNH (mặc định)

**Core tự compile module từ source lúc start** (Roslyn, đối chiếu `~/lampac-run/Shared.dll`).
⇒ Module **không cần** `dotnet build`, **không cần** proot, **không cần** `bin/obj`.

Áp dụng cho **mọi module mới**, kể cả site dễ nhằn (chế độ siêu tốc): capture 1 lần bằng
`skills/lampac-decode-offline/tools/capture_oneshot.py` → viết code → 5 bước dưới.
proot **không** nằm trong vòng lặp sửa–thử.

Vòng lặp 5 bước (~1.5 s check + ~20 s restart):

```bash
# 1. sửa .cs trong repo
# 2. check — ~1–2 s, tự ref Shared.dll của runtime + mọi dll trong runtimes/references
#    (Playwright, Bcl.AsyncInterfaces...) => module dùng thư viện ngoài không báo oan CS0234/CS0012
cd ~/lampac-clean && ~/lampac-native/csc/check.sh Modules/Adult/<Name>

# 3. copy 5 file (đúng 5, không copy bin/obj/csproj)
D=~/lampac-run/module/Adult/<Name>
cp Modules/Adult/<Name>/{Controller.cs,ModInit.cs,Service.cs,GlobalUsings.cs,manifest.json} "$D/"

# 4. restart (bắt buộc — pkill xong PHẢI start lại)
lampac-native stop  # hoặc: pkill -f "Core\.dll" || true; sleep 3
nohup bash ~/lampac-native/run-lampac.sh > ~/lampac-native/lampac-native.log 2>&1 &

# 5. verify
grep -nE "compilation error|loaded module: <Name>" ~/lampac-native/lampac-native.log | tail -5
curl -s -o /dev/null -w "%{http_code}\n" http://127.0.0.1:9118/
```

- Bước 2 fail ⇒ sửa tiếp, **chưa copy, chưa restart**.
- Bước 4 mà log có `compilation error: <Name>` ⇒ app **chết ngay** (`Unhandled exception`
  trong `Core.Startup.ConfigureServices`, port 9118 = 000) — phải sửa rồi restart lại.
- Đo thật 2026-10-24 (PhimSexVi): check 1.5 s · restart 20 s · 0 error.

### Môi trường: máy này KHÔNG có .NET SDK native

- `dotnet` Termux: `dotnet --list-sdks` **rỗng**, runtime chỉ `Microsoft.NETCore.App 9.0.20`,
  `dotnet --version` báo *"The application '--version' does not exist"* ⇒ `dotnet build`
  trả `No .NET SDKs were found`. **Đừng thử, đừng báo "thiếu môi trường".**
- SDK mượn `~/lampac-native/dotnet-host` (10.0.401): `--list-sdks` chạy khi
  `env -u LD_PRELOAD`, nhưng MSBuild chết tại `stat("/tmp/") == -1; ENOENT`
  (Android không có `/tmp`) ⇒ không build native được.

### proot chỉ dùng khi sửa `Core/` hoặc `Shared/` (hoặc cần kiểm `.csproj`)

```bash
proot-distro login ubuntu -- bash -lc 'cd /data/data/com.termux/files/home/lampac && \
  DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet build Modules/Adult/<Name>/<Name>.csproj \
  -c Release --nologo -v q 2>&1 | tail -12'
```

- Build đẻ `bin/` ~**579 MB mỗi project** → dọn ngay (skill `lampac-cleanup` §2).
- Lỗi hay gặp khi compile module:
  - thiếu using ⇒ CS0246 `BaseSisiController` / `MenuItem` / `Staticache`
    (`global using Shared; Shared.Attributes; Shared.Models.SISI.Base;`)
  - sai tên field model SISI ⇒ CS0117: `PlaylistItem` = `name`/`video`/`picture`/`time`,
    `MenuItem` = `title`/`playlist_url`/`submenu` (lowercase hết)
  - `SisiSettings.Load(...)` **không tồn tại** → dùng
    `ModuleInvoke.Init("Name", new SisiSettings("Name", site) { ... })`
  - `httpHydra.GetSpan(...)` **không có** tham số `timeoutSec`
  - `PlaylistItem.video` phải là **route tương đối** (`"<plugin>/vidosik?uri=" + UrlEncode(trang-chi-tiet)`).
    Nếu để URL tuyệt đối của site, `BaseSisiController` sẽ bọc qua `HostStreamProxy`
    → `/proxy/<hash>` trả **HTML**, player báo *"Failed to load because no supported
    source was found"* (mà curl endpoint m3u8 vẫn 200 — dễ tưởng đã xong).
  - Thiếu `json = true` → player coi `video` là media trực tiếp thay vì gọi plugin
    để nhận `{"HLS": ...}` — cùng lỗi *"no supported source was found"*.
  - Host embed có thể là **album ảnh PNG** (segment .png, ~4 MB):
    kiểm tra 100% segment là ảnh rồi trả `stream_links` — tránh user mở app tưởng play được.

## 4. Deploy sang runtime (không deploy = SISI không thấy)

Copy đúng 5 file, KHÔNG copy `bin/` `obj/` `*.csproj` (csproj chỉ để khai slnx):

```bash
mkdir -p ~/lampac-run/module/Adult/<Name>/
cp Modules/Adult/<Name>/{Controller.cs,ModInit.cs,Service.cs,GlobalUsings.cs,manifest.json} \
   ~/lampac-run/module/Adult/<Name>/
rm -rf ~/lampac-run/module/Adult/<Name>/{bin,obj,*.csproj}
```

Restart app (`lampac-native stop` → `nohup bash ~/lampac-native/run-lampac.sh ... &`),
kiểm tra log có `loaded module: <Name>` và **không** có `compilation error`.

## 5. Smoke test (bắt buộc)

```bash
B=http://127.0.0.1:9118
curl -s -m 60 "$B/<route>"                                   # home: 20 items?
curl -s -m 60 "$B/<route>/p/category/<slug>"                # category: first-item khác home?
curl -s -m 60 "$B/<route>?search=<kw>"                      # search: ra item chứa kw?
curl -s -m 60 "$B/<route>?pg=2"                             # page2: first-item khác trang 1?
curl -s -m 90 "$B/<route>/vidosik?uri=<proxy-url>"          # stream: 200, không 503?
```

- 2 category ra cùng first-item = bug path (trỏ nhầm home).
- Route/param tuỳ site — vd `phimsexvi`: `?c=category/<slug>`, `?search=<kw>`, `?pg=2`,
  `/phimsexvi/vidosik?uri=`, `/phimsexvi/video.m3u8?uri=`.
- `503 stream_links` = `ExtractStreamUrls()` chưa lấy được URL phát → soi trang
  detail thật (qua skill `jina-reader-direct`, không dội curl vào site đang chặn IP).
- Mỗi endpoint đo tối đa 3 lần, cách nhau vài giây (site rate-limit → `000`).

**Riêng stream: `curl` 200 KHÔNG đủ.** Verify "phát được thật" bằng `~/lampac-native/play.sh '<route>'`
(tự chạy khối SMOKE: ffprobe codec + ffmpeg decode 5s đầu/cuối + segment qua `/proxy/` + AES key).
Cần `SMOKE = PASS` (hoặc ghi rõ WARN) mới bàn giao — chi tiết ở skill **`lampac-smoke`**.

## 6. Dọn rác sau build/test (bắt buộc — đã dính phình 90GB)

Nạp skill `lampac-cleanup` và chạy §2 sau khi smoke test xanh, trước bàn giao.
Không dọn giữa build (hỏng incremental compile).

## 7. Bàn giao

Dán: output build `0 Error(s)`, bảng đo site, kết quả smoke test 5 endpoint,
`git status --short` + `git diff --stat`, `du` trước/sau dọn rác.
