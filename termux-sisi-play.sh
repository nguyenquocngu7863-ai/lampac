#!/data/data/com.termux/files/usr/bin/bash
# termux-sisi-play.sh <alias> [baseUrl] [outJson] — chạy termux-sisi-play.js trong môi trường Xvnc/Playwright.
set -uo pipefail
H=/data/data/com.termux/files/home
N=$H/lampac-native
JS="$H/lampac-clean/termux-sisi-play.js"
R=/data/data/com.termux/files/usr/var/lib/proot-distro/containers/ubuntu/rootfs
export DISPLAY=127.0.0.1:1
export LD_LIBRARY_PATH="$PREFIX/glibc/lib:$R/usr/lib/aarch64-linux-gnu:$R/lib/aarch64-linux-gnu"
export LD_PRELOAD="$N/libseccomp-shim.so"
export TMPDIR="$N/tmp" TMP="$N/tmp" TEMP="$N/tmp"
export FONTCONFIG_FILE="$N/fonts.conf"
export PLAYWRIGHT_BROWSERS_PATH="$R/root/.cache/ms-playwright"
export NODE_PATH="$H/lampac-run/.playwright/package"
export NETSPY_PW_PKG="$H/lampac-run/.playwright/package"
export NETSPY_CHROME="$N/chrome/chrome-run.sh"
if ! (exec 3<>/dev/tcp/127.0.0.1/6001) 2>/dev/null; then
  nohup Xvnc :1 -geometry 1280x900 -depth 24 -rfbport 5901 -SecurityTypes None -ac -AlwaysShared -listen tcp > "$N/tmp/probe/xvnc.log" 2>&1 &
  sleep 3
fi
exec "$N/node-bin/node" "$JS" "$@"
