# AGENTS.md — lampac-clean

> File này hướng dẫn agent khi làm việc trong repo `lampac-clean`.

## Project

- **Name**: Lampac NextGen (ASP.NET Core, net10.0)
- **Working dir**: `/data/data/com.termux/files/home/lampac-clean`
- **Repo nguồn DUY NHẤT**: `~/lampac-clean` (nhánh `arena/...`). `~/lampac` là **symlink** trỏ về đây — hai đường dẫn là **cùng một thư mục**, không có "repo phụ", không có chuyện đồng bộ ngược.
- **Runtime app**: `~/lampac-run` (app đang chạy, port 9118)
- **Toolchain**: `~/lampac-native` (csc shim + dotnet-host + `run-lampac.sh`)

### Môi trường (chốt 2026-10-26)

| đường dẫn | vai trò | ghi chú |
|---|---|---|
| `~/lampac-clean` | repo source (git) | sửa code ở đây |
| `~/lampac` | symlink → `~/lampac-clean` | dùng trong skill/lệnh cũ vẫn chạy |
| `~/lampac-run` | runtime đang chạy | chỉ copy file nguồn vào `module/Adult/<Name>/` |
| `~/lampac-native` | csc shim, `check.sh`, log | build nhanh, không cần proot (source: repo `termux-check.sh`) |

Trong proot Ubuntu, đường dẫn là `/data/data/com.termux/files/home/lampac-clean`
(`~/lampac` cũng resolve được qua symlink). Không dùng `cd ~/lampac` **bên trong proot**
vì `~` ở đó là `/root`.

## Skills

Skill nằm ở **`~/.config/opencode/skills/<name>/SKILL.md`** (KHÔNG phải `.kilo/skills/` —
thư mục đó không tồn tại; đường dẫn cũ trong tài liệu này là sai). Danh sách thật lấy bằng
`ls ~/.config/opencode/skills/`. Skills của DSH được load bằng tool `skill`.

Nhóm lampac (làm module / build / debug / deploy):
- `lampac-adult-module` — **LÕI**: manifest, ModInit, Service, Controller, parser, phân trang, menu SISI 2 tầng, stream HLS/MP4, cache, route runtime. Đọc trước khi viết module mới
- `lampac-popup` — popup long-press: route `/<mod>/genres?uri=`, mục "Liên quan" `?rel=`, chip thể loại/diễn viên
- `lampac-sort` — chuẩn SORT (đổi thứ tự) vs FILTER (đổi tập), dòng 2 menu "Sắp xếp: …"
- `lampac-build` — build, deploy, smoke test (csc shim nhanh / proot khi đổi Core/Shared)
- `lampac-debug` — cô lập lỗi theo tầng mạng → TLS → status → parse → route → client
- `lampac-smoke` — verify PHÁT ĐƯỢC thật: `splay <alias>` đi đúng đường player của app (Chrome thật → `Lampa.Player.play` → đọc `readyState/currentTime/error`), `play.sh` là tầng server
- `lampac-deobfuscate` — giải mã player/embed: P.A.C.K.E.R, AES-128-CBC, DoodStream pass_md5, Turbo data-hash
- `lampac-decode-offline` — **BẮT BUỘC** trước khi bắn request ra site thật: OFFLINE-FIRST, lấy 1 lượt hết dữ liệu rồi phân tích offline
- `lampac-curl-cffi` — mẫu `curl_cffi` impersonate trên Termux (bypass Cloudflare/TLS fingerprint)
- `lampac-cleanup` — dọn rác build .NET (bin/obj/.playwright ~60G)
- `lampac-manual` — chế độ RẢNH: user cùng làm, user tự test trên app
- `lampac-auto` — chế độ AUTO: user bận, tự soi site → làm → test → deploy → commit

Skill môi trường / công cụ:
- `termux-fish` — sửa config.fish, alias, theme, font slot, tmux (KHÔNG sửa nếu user chưa yêu cầu)
- `jina-reader-direct` — đọc URL → markdown qua `https://r.jina.ai`
- `karpathy-guidelines` — kỷ luật code: đơn giản, sửa tối thiểu, nêu giả định
- `opencode-tooling` — quy tắc gọi tool trong Code Mode (chặn lỗi tool ảo)

## Quy trình chuẩn khi làm module Adult

1. Đọc `MODULE-GUIDE.md` trước khi viết code
2. Tạo `.csproj` (nếu cần), khai báo `NextGen.slnx` — **chỉ để build/proot; runtime KHÔNG đọc** (Core tự compile `*.cs`, `manifest dynamic:true` là đủ; đo 2026-10-27: 32/56 module không csproj vẫn load)
3. Build tới 0 error — **không có SDK native**: check nhanh `~/lampac-native/csc/check.sh <module>` (tự ref mọi dll trong `~/lampac-run/runtimes/references`, ~1–2 s), build thật qua `proot-distro login ubuntu` khi đổi `Core/`/`Shared/`/`.csproj` (xem skill `lampac-build` §3)
4. Copy 4 file source sang `~/lampac-run/module/Adult/<Name>/` (KHÔNG copy bin/obj/csproj)
5. Restart app, kiểm tra log `loaded module: <Name>`
6. Smoke test 5 endpoint: home, category, search, page2, vidosik
7. Nạp skill `lampac-cleanup` và chạy §2 trước khi bàn giao

## LUẬT CỨNG

- **XONG VIỆC LÀ DỪNG** (chốt 2026-12-11, sau sự cố commit `3d0f9237`): khi task đã hoàn thành,
  trả lời kết quả ngắn rồi **dừng**. KHÔNG tự mở task khác, KHÔNG tự "quay lại" một việc cũ trong
  `todo.md`/memory/ngữ cảnh mà user không nhắc ở lượt này, KHÔNG tự sửa chỗ không được yêu cầu.
  Sự cố thật: user nói "commit di" → agent commit xong rồi tự tuyên bố *"Quay lại đúng việc:
  SunPorno proxy 302"* → user phải quát 2 lần. Provider free (FreePi/WorkBuddy) chèn nội dung
  chen ngang làm drift nặng hơn. Đổi việc CHỈ khi user nói rõ. Plugin `focus-anchor` nhắc luật
  này mỗi 6 lượt nếu đã đặt mục tiêu bằng tool `focus`.
- **Xong việc là ghi luôn, không đợi user nhắc**: mỗi task (sửa module, popup, đổi host, fix
  player…) kết thúc bằng (1) thêm dòng vào `todo.md` — làm gì, số đo/verify, commit; (2) tick
  `- [ ]` → `- [x]` mục tương ứng trong checklist; (3) cập nhật `README.md` của module nếu
  hành vi/host đổi; (4) `memory_remember` khi có quyết định/đổi domain. Câu "ghi todo chưa"
  nghĩa là bước này đã bị bỏ — coi việc ghi là một phần của "xong".
- KHÔNG dùng `curl` thường cho request ra site thật — dùng `curl_cffi` impersonate="chrome124"
- `curl` chỉ hợp lệ: `127.0.0.1`/`localhost`, đo hạ tầng, hoặc đã hết cách
- **NGÂN SÁCH THỜI GIAN VERIFY ≤ 60 GIÂY/LỆNH** (user chốt 2026-11-28, siết lại 2026-11-30:
  "wifi giờ có chậm đâu, nếu không được là lỗi rồi chứ đợi chi lâu"): **mọi** test/verify/đo
  phải xong trong **≤ 60 giây**. Quá 60 s không ra kết quả = **lỗi cần sửa**, KHÔNG phải
  "chờ thêm": cấm `sleep 30/60`, cấm retry 3–10 lần, cấm nâng timeout/ngân sách để "chắc ăn";
  dừng, đổi đường đo, hoặc **báo user test trực tiếp**. Restart dùng `lampac nrestart` (tự chờ
  `/sisi` 200). Luật này đã chép vào đầu các skill lampac (khối "LUẬT 60 GIÂY").
- **"MODULE GỐC" = nhóm A + nhóm C, KHÔNG chỉ 14 module Adult**: nhóm A là 14 module Adult
  của upstream (`BongaCams`, `Chaturbate`, `Ebalovo`, `Eporner`, `HQporner`, `PornHub`,
  `Porntrex`, `Runetki`, `Spankbang`, `Tizam`, `Xhamster`, `Xnxx`, `Xvideos`, `XvideosRED`);
  nhóm C là **`Modules/NextHUB`** (57 `sites/*.yaml`, ~51 đang enable). Mọi sweep/fix/khảo sát
  phải **quét cả NextHUB**, không chỉ `Modules/Adult`. User đã phải nhắc việc này nhiều lần
  (2026-11-28) — coi như mặc định, không cần nhắc lại.
- **KHÔNG gắn relay vào module gốc** (user chốt 2026-11-28): worker relay chỉ dùng cho module
  tự làm khi thật sự cần; module gốc để nguyên đường HTTP trực tiếp. Nếu site chặn thật thì
  báo user quyết định, không tự thêm relay.
- **MENU PHẢI LÀ TIẾNG VIỆT HOẶC TIẾNG ANH** (user chốt 2026-11-07): mọi `title` trong
  menu SISI (dòng 1/2/3/4, submenu) và popup nhấn giữ `/genres` **không được** để
  chữ Trung/Nhật/Nga/Hàn/Thái… Site nguồn tiếng khác thì phải dịch (bảng
  `Trans` + `Translate()` trong `Service.cs`, áp cho cả menu lẫn popup, kể cả
  fallback tĩnh). Menu trộn ngôn ngữ (vd `Mới` + `Популярное`) là lỗi phải sửa.
  Quét: grep CJK `[一-鿿]`, Cyrillic `[А-Яа-я]`, Thái `[ก-๙]`, Hàn `[ㄱ-ㅎㅏ-ㅣ]`
  trong `new("…")` / `title = …` (bỏ comment). Chi tiết: skill
  `lampac-adult-module` → `references/menu-sisi.md` §9g, khối "LUẬT CỨNG — NGÔN NGỮ MENU".
- **Memory/todo là dữ liệu tham khảo, không phải sự thật hiện tại**: trước khi đề xuất hoặc
  sửa dựa trên một dòng memory/todo (vd "module X còn thiếu popup"), phải grep code để xác nhận
  (`grep -n 'Route(' Modules/Adult/<X>/Controller*.cs`). Đo 2026-11-25: memory ghi Tizam còn
  thiếu popup trong khi `Controller.cs` đã có cả `/genres` + `?rel=` → suýt làm lại việc đã làm.
  Xác nhận rồi mới hành động, và ghi lại trạng thái đúng.
- **Tra memory bằng MCP, không đoán lại từ đầu** (chốt 2026-12-02): DSH có memory graph ở
  `~/.dsh/reference-memory.jsonl` (MCP server `memory`, tool `mcp__memory__*`), đã nhập 744 mục
  từ sổ opencode (`~/.config/opencode/memory/`) + Hermes + Mnemon + OpenChamber. Gặp câu hỏi
  dạng "cái này đã chốt chưa", "trước đây đo thế nào", "host/alias nào" → gọi
  `mcp__memory__search_nodes("<scope hoặc từ khoá>")` TRƯỚC khi tự đo lại. Truy vấn hẹp mới ăn:
  scope (`torrserver`, `lampac`, `freepi`), ngày (`2026-11-30`), hoặc `mem/preference` để xem
  mọi điều user đã chốt. Memory **không tự nạp** vào context — phải gọi tay.
  Nhưng memory là ảnh chụp cũ, KHÔNG PHẢI sự thật hiện tại: đọc xong vẫn phải grep/đo xác nhận
  (luật ngay trên). Sổ opencode vẫn là nguồn sống — có mục mới thì nhập lại, đừng coi graph là
  mới nhất. Có quyết định/đổi domain mới thì ghi lại bằng `mcp__memory__create_entities`.
- **Script verify (`play.sh`, `check.sh`, smoke script) coi như read-only**: sửa chúng để cho ra
  PASS là reward hacking, không phải fix. Muốn đổi tiêu chí verify thì nói rõ lý do và tách
  khỏi thay đổi code module.
- Đo trước, xoá sau: luôn `du -sh` trước khi dọn rác
- Không tự xoá repo trùng (`lampac-src`, `lampac-native`) — hỏi user
- Không tự xoá `~/lampac/publish/` — hỏi user

## Xem ảnh (vision) — đo 2026-11-22, đã verify

User gửi ảnh (đường dẫn, hoặc ảnh dán từ clipboard nằm ở `/sdcard/DCIM/Screenshots/…`)
→ đọc bằng `~/bin/vsee`, **đừng** dùng 3 đường sau (đều chết):

- `modlens_read_image` → provider `claude-cli` fail: "claude native binary not installed";
  `agy` (antigravity) không có; `pi` không nằm trong danh sách provider của modlens
- `read_image` (tool DSH) → model đang chạy không khai báo image input
- `pi -p @file` → `@` chỉ nhận text, ảnh **không** được attach (model trả "No image was attached")

Cách chạy thật (base64 → gateway OpenAI-compatible):

```sh
vsee <đường-dẫn-ảnh> [prompt] [--model M] [--backend coarena|nvidia|kilo|zen]
# vd: vsee /sdcard/DCIM/Screenshots/Screenshot_2026-11-22-10-09-34-194_io.github.dsh_app.jpg
```

- Chuỗi backend (`~/bin/vision_backends.py`, đo lại 2026-11-30): **coarena → nvidia → zen → kilo**
- `coarena` (mặc định, tốt nhất): `https://coarena.ai/api/v1/chat/completions`,
  model `gemini-3-8-flash`, key `~/.config/opencode/coarena.key` (free tier; model khác
  ăn 402 "not part of the free tier"). Đọc chữ Việt chuẩn, ~3–10 s/ảnh.
- `nvidia`: `https://integrate.api.nvidia.com/v1/chat/completions`,
  model `nvidia/nemotron-3.5-super-vl-120b-a12b`, key `~/.config/opencode/nvidia.key`
  (key mới 2026-11-30, user cấp). Nhanh nhưng **hay sai dấu tiếng Việt** → chỉ là dự phòng.
- `zen` cần `~/.config/opencode/zen.key` (không có); `kilo` key chết 401 → nhánh cuối, đừng tin.
- **FreePi (`api.freepi.ai`) KHÔNG dùng được cho vision**: mọi ảnh trả `403
  image_input_not_allowed` ("image input is not available for this account") — giới hạn tài
  khoản, không phải lỗi key/model/kích thước. Text thì vẫn OK. Đừng thử lại lần nữa.
- Chỉ dùng model có vision thật (list: `~/.pi/agent/models.json`, `~/.free-pi/agent/models-store.json`).
- Source: `~/bin/vsee` + `~/bin/vision_backends.py` (docstring ghi lý do + lịch sử).

## Commands

- `~/lampac-native/csc/check.sh <module-dir>` — check compile native ~1–2 s, không bin/obj.
  Tự ref ref-pack net10.0 + `Shared.dll` của runtime + mọi `*.dll` trong
  `~/lampac-run/runtimes/references` (Playwright, Bcl.AsyncInterfaces…) nên module dùng
  thư viện ngoài không báo oan CS0234/CS0012. Exit 0 = sạch, 1 = có `error CS` (in ra
  dòng lỗi), 2 = thiếu môi trường. Thêm ref riêng: `REFS_EXTRA=dir1:dir2`.
  Source of truth: repo `termux-check.sh` → deploy `cp ~/lampac-clean/termux-check.sh ~/lampac-native/csc/check.sh`
- `splay <alias> [out.png]` — verify **phát được** bằng chính player của app: mở link SISI trong
  Chrome thật (Xvnc), lấy `qualitys` từ `/<alias>/vidosik?json=true`, gọi `Lampa.Player.play`,
  đọc `<video>` (`readyState`/`currentTime`/`duration`/`error`), chụp ảnh player. In
  `PLAYER DECODE DUOC` / `FAIL`, exit 0/1. Đây là mức cao nhất agent tự đo; **"phát được" trên
  máy user vẫn cần user xác nhận**. Không thay được `play.sh` khi cần khoanh tầng server.
  Source of truth: repo `termux-sisi-play.js` + `termux-sisi-play.sh` → deploy
  `cp ~/lampac-clean/termux-sisi-play.{js,sh} ~/lampac-native/` (đổi tên `sisi-play.{js,sh}`)
  + shim `ln -sf ~/lampac-native/sisi-play.sh ~/bin/splay`.
- `~/lampac-native/popup.sh <module|alias>` — verify popup của **đúng một site** qua app
  127.0.0.1 (user chốt 2026-11-26: **không quét hàng loạt**, không có `--all`): `/<alias>/genres?uri=`
  (groups/chip hợp lệ), ngôn ngữ menu, `?rel=` (list + `plain:true` ở chip related), `?rel=&pg=2`
  rỗng, SSRF uri rác. Kết luận PASS/WARN/FAIL + exit 1 nếu FAIL. Không đo stream (việc của
  `play.sh`). Chẩn đoán kèm: chips rỗng với uri tuyệt đối nhưng OK với path-only → lỗi host mirror.
  Source of truth: repo `termux-popup.py` + `termux-popup.sh` → deploy
  `cp ~/lampac-clean/termux-popup.{py,sh} ~/lampac-native/` (đổi tên thành `popup.py`/`popup.sh`).
- `~/lampac-native/online.sh <module|alias>` — verify module **online** qua app (một module/lần):
  lấy balanser từ `/lite/events` (gộp movie+serial+ngôn ngữ), đo `checksearch` (probe Lampa,
  >10 s = FAIL), search theo title, detail (kinopoisk/imdb), rồi mở link đầu. Phân biệt đúng
  3 trường hợp dễ nhầm: `503 title-only` mà detail vẫn mở được → WARN (không phải hỏng);
  module `spider-only` (503 + `results`/`IModuleOnlineSpider`) → note, không FAIL; module
  `enable=false` trong `current.conf` → SKIP. Không đo stream (dùng `play.sh`).
  Source of truth: repo `termux-online.py` + `termux-online.sh` → deploy
  `cp ~/lampac-clean/termux-online.{py,sh} ~/lampac-native/` + shim `ln -sf ~/lampac-native/online.sh ~/bin/online`.
  Quét cả bộ (song song, không dùng `--all`): `online --list | awk '{print $2}' | xargs -P8 -I{} sh -c 'ONLINE_BUDGET=18 ONLINE_REQ_TIMEOUT=7 timeout 28 online {} 2>&1 | head -1'`.
- `sdbg <ls|find|extract|diff|unpack|audit>` — soi capture **ĐÃ LƯU**, offline, **không** bắn
  request (cặp với `site.sh`/`x.sh`: hai cái kia lấy dữ liệu, cái này đọc lại):
  `ls [host]` (host/file/status) · `find <regex> [--host H] [--type js] [--ctx N]` ·
  `extract <file|--host H>` (gom m3u8/mp4, field player, iframe embed, path API, tham số token,
  blob base64 đáng ngờ, cờ packer) · `diff <a> <b>` (chuẩn hoá hex/số/timestamp rồi unified diff) ·
  `unpack <file>` (P.A.C.K.E.R → `~/lampac-native/tmp/unpacked/<stem>.unpacked.js`) ·
  `audit [--host H]` (4xx/5xx, 0 byte, dấu Cloudflare, JSON hỏng).
  Thay cho việc gõ tay grep/base64/python mỗi lần. Source of truth: repo `termux-native/sdbg.py` +
  `termux-native/sdbg.sh` → deploy `cp ~/lampac-clean/termux-native/sdbg.{py,sh} ~/lampac-native/`
  + shim `ln -sf ~/lampac-native/sdbg.sh ~/bin/sdbg`.
- **OpenChamber (harness) — update** (đo 2026-11-26): `npm i -g @openchamber/web@<ver>` rồi
  **bắt buộc** chạy `~/bin/oc-env-fix` — vá shebang `#!/usr/bin/env node` → `$PREFIX/bin/env node`
  vì Termux không có `/usr` (không vá thì bin `openchamber` chết "bad interpreter"); script kiểm
  luôn `--version`, `node-pty` (terminal panel) và `rg` trên PATH. Sau update phải
  `openchamber restart` mới chạy bản mới (tiến trình cũ vẫn giữ code cũ trong RAM).
  Boot test không đụng bản đang chạy: `OPENCHAMBER_DATA_DIR=$TMPDIR/oc-test openchamber serve
  --port 3111 --foreground` → đo được HTTP 200 sau 6 s (2.8.0). Gói optional
  `@vscode/ripgrep-android-arm64` không có trên npm nhưng vô hại — server fallback sang `rg` PATH.
  Source of truth: repo `termux-openchamber-env.sh` → deploy `cp ~/lampac-clean/termux-openchamber-env.sh ~/bin/oc-env-fix`.
- `proot-distro login ubuntu -- bash -lc 'cd ~/lampac && dotnet build Modules/Adult/<Name>/<Name>.csproj -c Release --nologo'` — build thật (~23 s)
- `dotnet build ...` trực tiếp trong Termux — **KHÔNG dùng**: máy không có SDK (`dotnet --list-sdks` rỗng)
- `nstop` / `nstart` / `nrestart` / `nstatus` — điều khiển app (script `/data/data/com.termux/files/usr/bin/lampac`).
  Từ 2026-11-28 script **tự chờ sẵn sàng** (poll `/sisi` tới khi 200, in tiến độ, trả về ngay):
  **KHÔNG dùng `sleep 40/60` thủ công nữa**. Tùy biến: `LAMPAC_READY_PATH=/vietmup`,
  `LAMPAC_READY_TIMEOUT=150`.
- `~/*/start-torrserver.sh` — **TorrServer native arm64** (MatriX.152) trên port 9085, chạy KHÔNG
  proot: `termux-torrserver-start.sh` → `~/lampac-native/start-torrserver.sh`, tự `unset LD_LIBRARY_PATH
  LD_PRELOAD` (biến glibc từ `dotnet-host` làm linker bionic chết). `lampac nstart/nrestart` gọi script
  này sau `/sisi` 200; `nstop` kill luôn. Auth **tắt** (`--httpauth` đã bỏ). Client đi qua proxy của module: `http://127.0.0.1:9118/ts`.
  Verify: `curl -o /dev/null -w '%{http_code}' http://127.0.0.1:9118/ts` = 200.
- `nwait [giây]` — chỉ chờ app sẵn sàng (không restart).
- `nreload <Module>` — alias fish → `bash ~/lampac-clean/termux-lampac-cli.sh nreload <Module>`: copy `*.cs` (+`manifest.json`) từ repo sang `~/lampac-run/module/Adult/<Module>`
  rồi restart + chờ sẵn sàng, gộp đúng chuỗi "copy → restart → sleep" cũ.
- `git status --short` — kiểm tra thay đổi