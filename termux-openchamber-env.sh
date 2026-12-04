#!/data/data/com.termux/files/usr/bin/bash
# oc-env-fix — vá môi trường Termux sau khi update OpenChamber (`npm i -g @openchamber/web`).
#
# Vì sao cần: bin `openchamber` là symlink vào build/bin/cli.js, shebang npm ghi là
# `#!/usr/bin/env node`. Termux KHÔNG có /usr → báo "bad interpreter". Mỗi lần npm
# install ghi đè cli.js nên phải vá lại.
#
# Chạy: oc-env-fix   (idempotent, exit 0 = env dùng được)
set -u

PKG="${PREFIX:-/data/data/com.termux/files/usr}/lib/node_modules/@openchamber/web"
CLI="$PKG/build/bin/cli.js"
ENV_BIN="${PREFIX:-/data/data/com.termux/files/usr}/bin/env"
rc=0

if [ ! -f "$CLI" ]; then
  echo "FAIL: không thấy $CLI (đã cài @openchamber/web chưa?)" >&2
  exit 2
fi

# 1. shebang
if head -1 "$CLI" | grep -qx '#!/usr/bin/env node'; then
  sed -i "1s|^#!/usr/bin/env node\$|#!$ENV_BIN node|" "$CLI"
  echo "fixed: shebang cli.js → #!$ENV_BIN node"
elif head -1 "$CLI" | grep -q "^#!$ENV_BIN node"; then
  echo "ok: shebang đã đúng"
else
  echo "WARN: shebang lạ: $(head -1 "$CLI")" >&2
  rc=1
fi

# 2. CLI chạy được
ver=$(openchamber --version 2>&1 | head -1)
case "$ver" in
  [0-9]*) echo "ok: openchamber $ver" ;;
  *) echo "FAIL: openchamber --version → $ver" >&2; rc=1 ;;
esac

# 3. module native mà OpenChamber cần (node-pty cho terminal panel)
if node -e "require('$PKG/node_modules/node-pty')" 2>/dev/null; then
  echo "ok: node-pty load"
else
  echo "FAIL: node-pty không load → terminal panel sẽ hỏng (cần build lại cho Android)" >&2
  rc=1
fi

# 4. bun-pty: npm chỉ ship .so glibc/musl. Trên Android, Bun dlopen → "library
#    libc.so.6 not found" (không có glibc) và OpenChamber fallback node-pty — mà
#    node-pty dưới Bun không giao data → terminal panel trắng. Vá bằng bản build
#    cho aarch64-linux-android (cache ở $NATIVE, rebuild được từ source kèm theo).
NATIVE="${XDG_DATA_HOME:-$HOME/.local/share}/openchamber/native"
BUNPTY="$PKG/node_modules/bun-pty/rust-pty/target/release"
so_is_android() {
  [ -f "$1" ] && ! strings "$1" 2>/dev/null | grep -q '^libc\.so\.6$'
}
if [ -d "$BUNPTY" ]; then
  if so_is_android "$BUNPTY/librust_pty_arm64.so"; then
    echo "ok: bun-pty .so là bản Android"
  elif [ -f "$NATIVE/librust_pty_arm64.so" ]; then
    [ -f "$BUNPTY/librust_pty_arm64.so.glibc.bak" ] || cp "$BUNPTY/librust_pty_arm64.so" "$BUNPTY/librust_pty_arm64.so.glibc.bak" 2>/dev/null
    cp "$NATIVE/librust_pty_arm64.so" "$BUNPTY/librust_pty_arm64.so"
    echo "fixed: bun-pty .so → bản Android (từ $NATIVE)"
  elif command -v cargo >/dev/null 2>&1 && [ -d "$NATIVE/bun-pty-src/rust-pty" ]; then
    if ( cd "$NATIVE/bun-pty-src/rust-pty" && cargo build --release >/dev/null 2>&1 ); then
      cp "$NATIVE/bun-pty-src/rust-pty/target/release/librust_pty.so" "$NATIVE/librust_pty_arm64.so"
      cp "$NATIVE/librust_pty_arm64.so" "$BUNPTY/librust_pty_arm64.so"
      echo "fixed: build + cài bun-pty .so Android"
    else
      echo "FAIL: cargo build bun-pty lỗi (xem $NATIVE/bun-pty-src/rust-pty)" >&2
      rc=1
    fi
  else
    echo "WARN: bun-pty vẫn là bản glibc → terminal panel sẽ trắng (thiếu $NATIVE/librust_pty_arm64.so)" >&2
    rc=1
  fi
  # spawn thật dưới Bun: có data trả về mới tính là dùng được
  if command -v bun >/dev/null 2>&1; then
    if ( cd "$PKG" && timeout 15 bun -e '
import {spawn} from "bun-pty";
const t = spawn("sh", ["-c", "echo bun_pty_probe"], {name:"xterm", cols:80, rows:24, cwd:process.env.HOME});
let out = "";
t.onData(d => out += d);
t.onExit(() => process.exit(out.includes("bun_pty_probe") ? 0 : 5));
setTimeout(() => process.exit(4), 8000);
' >/dev/null 2>&1 ); then
      echo "ok: bun-pty spawn + data dưới Bun"
    else
      echo "FAIL: bun-pty không trả data dưới Bun → terminal panel trắng" >&2
      rc=1
    fi
  fi
fi

# 5. ripgrep: package optional @vscode/ripgrep-android-arm64 không tồn tại trên npm,
#    nhưng server tự fallback sang `rg` trên PATH — chỉ cần rg có mặt.
if command -v rg >/dev/null 2>&1; then
  echo "ok: rg trên PATH ($(rg --version | head -1))"
else
  echo "WARN: không có rg trên PATH → file search trong UI sẽ trống (pkg install ripgrep)" >&2
  rc=1
fi

# 6. shared-service.js hardcode '/usr/bin/env' khi spawn service OpenCode; Termux
#    không có /usr → spawn ENOENT → "Failed to start OpenCode: Failed to start
#    server" (UI báo "OpenCode isn't answering"). Vá sang $PREFIX/bin/env; npm
#    update ghi đè file nên phải vá lại mỗi lần.
SHARED="$PKG/build/server/lib/opencode/shared-service.js"
if [ -f "$SHARED" ]; then
  if grep -q "command: \['/usr/bin/env'" "$SHARED"; then
    sed -i "s|command: \['/usr/bin/env'|command: [process.env.PREFIX ? path.join(process.env.PREFIX, 'bin', 'env') : '/usr/bin/env'|" "$SHARED"
    echo "fixed: shared-service.js → $ENV_BIN (Termux không có /usr/bin/env)"
  else
    echo "ok: shared-service.js đã trỏ env đúng"
  fi
else
  echo "WARN: không thấy $SHARED (bản OpenChamber này có thể đổi cấu trúc)" >&2
fi

echo
echo "xong (rc=$rc). Nhớ restart để chạy bản mới: openchamber restart"
exit "$rc"
