#!/data/data/com.termux/files/usr/bin/bash
# netspy.sh <url> [giây] — mở bằng Chrome headful, ghi mọi request ra JSON
#   NETSPY_CLICK="css1||css2"        bấm theo selector rồi chụp tiếp (sort/filter)
#   NETSPY_CLICK_TEXT="Sắp xếp||Bộ lọc"  bấm theo chữ trên trang
#   NETSPY_BODY_MAX / NETSPY_TOTAL_MAX  giới hạn body lưu ra *.d/
set -uo pipefail
H="${HOME}"
[ -f "$H/lampac-run/init.conf" ] || H="/data/data/com.termux/files/home"
N="${H}/lampac-native"
R=/data/data/com.termux/files/usr/var/lib/proot-distro/containers/ubuntu/rootfs
up() { (exec 3<>/dev/tcp/127.0.0.1/6001) 2>/dev/null; }
if ! up; then
  nohup Xvnc :1 -geometry 1280x900 -depth 24 -rfbport 5901 -SecurityTypes None -ac \
        -AlwaysShared -listen tcp > "${N}/tmp/probe/xvnc.log" 2>&1 &
  for i in $(seq 1 20); do up && break; sleep 1; done
fi
export DISPLAY=127.0.0.1:1
export LD_LIBRARY_PATH="$PREFIX/glibc/lib:$R/usr/lib/aarch64-linux-gnu:$R/lib/aarch64-linux-gnu"
export LD_PRELOAD="${N}/libseccomp-shim.so"
export TMPDIR="${N}/tmp"; export TMP="$TMPDIR"; export TEMP="$TMPDIR"
export FONTCONFIG_FILE="${N}/fonts.conf"
export PLAYWRIGHT_BROWSERS_PATH="$R/root/.cache/ms-playwright"
export NODE_PATH="${H}/lampac-run/.playwright/package"
# HOME có thể bị harness đổi -> chỉ rõ cho netspy.js (nó đọc process.env.HOME)
export NETSPY_PW_PKG="${H}/lampac-run/.playwright/package"
export NETSPY_CHROME="${N}/chrome/chrome-run.sh"
export NETSPY_PROFILE="${N}/netspy-profile"
exec "${N}/node-bin/node" "${N}/netspy.js" "$@"
