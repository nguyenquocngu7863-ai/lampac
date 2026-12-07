---
name: lampac-cleanup
description: Dọn rác build .NET Lampac trên Termux sau dotnet build (bin/obj/.playwright nhân bản ~60G, dll rác trong lampac-run/module). Nạp khi df/du báo phình, sau build xong, hoặc trước git push.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: cleanup
---

# Lampac Cleanup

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


## 0. Đo trước, xoá sau

Chưa đo thì chưa xoá:

```bash
du -sh ~/lampac ~/lampac-clean ~/lampac-src ~/lampac-run 2>/dev/null
find ~/lampac-clean ~/lampac -type d -name ".playwright" 2>/dev/null | wc -l
echo -n "bin: "; find ~/lampac-clean ~/lampac -type d -name bin 2>/dev/null | xargs du -shc 2>/dev/null | tail -1
```

Mẫu bệnh đã gặp (10/2026): `home` 77G, `bin` ~60G, 81 thư mục
`.playwright` (~570M/cái: node darwin/linux/win không dùng trên Termux).

## 1. Được xoá / cấm xoá

| được xoá | lý do |
|---|---|
| `bin/`, `obj/` trong repo source | dotnet build lại được |
| `**/.playwright/` | node multi-OS, Termux không dùng |
| `~/lampac-run/module/<M>/{bin,obj,*.csproj,.playwright,playwright.ps1,*.dll,*.pdb,*.deps.json,*.runtimeconfig.json,*.staticwebassets.endpoints.json}` | rác build lọt vào runtime, app chỉ cần 4 file source (§3 skill `lampac-build`) |
| `~/tmp/upstream`, `~/tmp/backup-*` | scratch, coi nội dung trước |

| cấm xoá | lý do |
|---|---|
| `Modules/GStreamer/gst-libs/` (có `win-x86_64/bin` bên trong) | runtime portable, git-tracked (`!` trong `.gitignore`) |
| `Modules/GStreamer/{native,references,plugins}` | source build |
| `~/lampac-run/module/*/references/*.dll` (vd `GStreamer/references/Gst-1.0.dll`) | managed wrapper app load lúc khởi động — xoá là crash `FileNotFoundException` (đã dính 2026-10-11, app không lên) |
| `~/lampac-run/{init.conf,current.conf,Core.dll,Shared.dll}` | config + binary runtime đang chạy |
| `/data/data/com.termux/files/usr/bin/lampac` (script khởi động) | sửa thì giữ lệnh `nstop/nstart/nrestart/nstatus`, shebang Termux |
| `~/.nuget`, `~/.local`, `~/.opencode` | cache/toolchain, xoá là build lại từ đầu |
| `*.dll.bak`, `*.cs`, `manifest.json`, `README.md` | source + backup |
| `~/lampac/publish/` | hỏi user trước (stale hay đang dùng) |
| repo trùng (`lampac-src`, `lampac-native`) | hỏi user, không tự xoá repo |

## 2. Lệnh dọn

In danh sách trước (kiểm tra không có `gst-libs` lọt vào), rồi mới xoá:

```bash
# 2a. liệt kê — đọc kỹ, phải KHÔNG có dòng nào chứa gst-libs
find ~/lampac-clean ~/lampac ~/lampac-src \
  -type d -path "*/gst-libs/*" -prune -o \
  -type d \( -name bin -o -name obj -o -name ".playwright" \) -print 2>/dev/null

# 2b. xoá — cùng find, thêm -exec
find ~/lampac-clean ~/lampac ~/lampac-src \
  -type d -path "*/gst-libs/*" -prune -o \
  -type d \( -name bin -o -name obj -o -name ".playwright" \) -exec rm -rf {} + 2>/dev/null

# 2c. rác dll trong runtime (giữ .cs/.json manifest/.bak/README,
# NHUNG loai tru */references/* — dll wrapper app can de khoi dong)
find ~/lampac-run/module -path "*/references/*" -prune -o \
  \( -name bin -o -name obj -o -name ".playwright" \
  -o -name "*.csproj" -o -name "playwright.ps1" \
  -o -name "*.dll" -o -name "*.pdb" -o -name "*.deps.json" \
  -o -name "*.runtimeconfig.json" -o -name "*.staticwebassets.endpoints.json" \) \
  -print 2>/dev/null
# ^ chay -print truoc, doc ky: KHONG duoc co dong nao chua /references/.
# dung thi doi -print thanh -exec rm -rf {} + va chay lai.
```

`find -path "*/gst-libs/*" -prune` là bắt buộc: `gst-libs/win-x86_64/bin`
trùng tên `bin`, find thường sẽ nuốt luôn runtime GStreamer.

## 3. Verify

```bash
du -sh ~/lampac-clean ~/lampac 2>/dev/null
find ~/lampac-clean -type d -name ".playwright" 2>/dev/null | wc -l  # phải = 0
git status --short | head -20   # bin/obj/.playwright đã ignore → không hiện
dotnet build Shared/Shared.csproj -c Release --nologo 2>&1 | tail -3  # rebuild 1 project OK
```

Báo cáo: `du` trước/sau + số thư mục đã xoá + rebuild 1 project xanh.

## 4. Gắn vào quy trình build

Sau skill `lampac-build` §5 smoke test xanh → chạy §2 ở trên rồi mới §6
bàn giao. Không dọn giữa build (làm hỏng incremental compile).
