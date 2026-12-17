# AGENTS.md — lampac-clean

Lampac NextGen (ASP.NET Core, net10.0): module Adult cho Lampa. Trả lời tiếng Việt, ngắn, đi thẳng việc.

## Đường dẫn

| | |
|---|---|
| repo (sửa code ở đây) | `~/lampac-clean` — `~/lampac` là symlink cùng thư mục |
| runtime (đang chạy, port 9118) | `~/lampac-run` — chỉ copy `*.cs` + `manifest.json` vào `module/Adult/<Name>/` |
| toolchain | `~/lampac-native` — csc shim, `check.sh`, `splay`, `popup.sh`, `online.sh`, `sdbg` |

## Vòng làm việc

1. Nạp skill trước khi code: `lampac-adult-module` (module mới/sửa sâu), `lampac-build` (build+deploy), `lampac-debug` (khoanh tầng lỗi), `lampac-smoke` (verify phát được).
2. Sửa trong repo → `~/lampac-native/csc/check.sh ~/lampac-clean/Modules/Adult/<Module>` (nhận **đường dẫn thư mục**, 1–2 s, phải 0 error). Đổi `Core/`, `Shared/`, `.csproj` thì build thật qua proot: `proot-distro login ubuntu -- bash -lc 'cd ~/lampac-clean && dotnet build Modules/Adult/<Name>/<Name>.csproj -c Release --nologo'`.
3. Deploy: `nreload <Module>` — alias fish gọi `bash ~/lampac-clean/termux-lampac-cli.sh nreload <Module>` (copy → restart → chờ `/sisi` 200). Không có binary `nreload` riêng. Verify: `splay <alias>`, `popup.sh <module>`, `online.sh <module>`.
4. Xong: nói ngắn đã đổi gì + số đo thật. Ghi `todo.md` / tài liệu chỉ khi được yêu cầu.

## Luật

- Menu SISI và popup: chỉ tiếng Việt hoặc tiếng Anh — không CJK, Cyrillic, Thái, Hàn.
- Request ra site thật phải qua `curl_cffi` impersonate `chrome124`; `curl` thường chỉ cho `127.0.0.1`/`localhost`.
- Không sửa script verify (`play.sh`, `check.sh`, `popup.py`, `online.py`, `splay`) để cho ra PASS — đó là reward hacking, không phải fix.
- Không xoá repo/thư mục ngoài phạm vi, không đụng `publish/`, không commit/push khi chưa được yêu cầu. Đo `du -sh` trước khi dọn rác.
- Một lệnh verify quá ~60 s coi là tín hiệu sai đường: đổi cách đo hoặc báo user, không retry mù và không nâng timeout.
- "Module gốc" = 14 module Adult upstream + `Modules/NextHUB` (`sites/*.yaml`). Khảo sát/fix phải quét cả hai.
- Không gắn relay vào module gốc; cần thì báo user quyết.
- Memory/todo là ảnh chụp cũ: trước khi sửa theo một dòng memory, grep code xác nhận lại.

## Tài liệu khác

- Chi tiết command, lịch sử quyết định, ghi chú vision: `docs/agent-notes.md`.
- Hướng dẫn viết module: `MODULE-GUIDE.md`.
- Danh sách skill: harness tự nạp, không cần liệt kê ở đây.

## Git

- Xong việc (code / fix / khảo sát có thay đổi): ghi 1 dòng vào `todo.md` (bảng Log tiến độ) rồi **commit + push** nhánh đang làm lên remote `github` (`git push github <branch>`). Push sai vẫn revert lại được — không nhất thiết chờ user dặn.
- Chỉ stage phần mình vừa làm (+ `todo.md`); không `git add -A` để khỏi ôm thay đổi dở dang của session khác.

## Build Core/Shared

- **Phải chạy trong tmux** (pane mới), không chạy trực tiếp từ tool bash của maki — maki nằm trong proot nên
  `proot-distro login ubuntu` bị chặn (nested proot), gọi thẳng proot cũng chết. Ví dụ:
  `tmux new-window -t main -n build-core 'bash -lc "cd ~/lampac-clean && proot-distro login ubuntu -- bash -lc \"cd ~/lampac-clean && dotnet build Core/Core.csproj -c Release --nologo 2>&1 | tail -20; echo EXIT=\\\$?\"; sleep 30"'`
  → chờ ~30s → `tmux capture-pane -t main:build-core -p | grep -v '^$' | tail`. Sau đó thay
  `~/lampac-run/Core.dll` (backup bản cũ) rồi `termux-lampac-cli.sh nrestart`.
- Source proot build lấy ở rootfs: `.../ubuntu/rootfs/root/lampac-clean` — sửa Core/Shared xong phải copy
  phần đã sửa (Core/Shared + Directory.Packages.props) vào đó trước khi build.
