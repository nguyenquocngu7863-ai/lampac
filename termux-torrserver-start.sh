#!/data/data/com.termux/files/usr/bin/bash
# start-torrserver.sh — chạy TorrServer native (arm64) cho module /ts của Lampac.
# Không dùng proot: process cha (dotnet-host) mang LD_LIBRARY_PATH của glibc nên
# phải xoá biến này trước khi exec binary bionic.
set -uo pipefail

H="${HOME}"
[ -d "$H/lampac-run/data/ts" ] || H="/data/data/com.termux/files/home"
DIR="$H/lampac-run/data/ts"
PORT="${TS_PORT:-9085}"

BIN="$DIR/TorrServer-android-arm64"
[ -x "$BIN" ] || BIN="$DIR/TorrServer-linux.bin"
[ -x "$BIN" ] || { echo "TorrServer: không thấy binary trong $DIR"; exit 0; }

# đã chạy rồi thì thôi
if curl -s -m 2 -o /dev/null "http://127.0.0.1:$PORT/"; then
  echo "TorrServer: đã chạy (port $PORT)"
  exit 0
fi

pkill -f "TorrServer-(android-arm64|linux\.bin) --httpauth" 2>/dev/null || true
unset LD_LIBRARY_PATH LD_PRELOAD

nohup setsid "$BIN" --httpauth -p "$PORT" -d "$DIR" >> "$DIR/native.log" 2>&1 &

# chờ port mở (tối đa 10 s) để nrestart trả về là /ts dùng được ngay
for _ in $(seq 1 10); do
  curl -s -m 1 -o /dev/null "http://127.0.0.1:$PORT/" && break
  sleep 1
done
echo "TorrServer: start $BIN (port $PORT)"
