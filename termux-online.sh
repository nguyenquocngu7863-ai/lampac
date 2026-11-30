#!/data/data/com.termux/files/usr/bin/bash
# online.sh — verify một module Online qua app Lampac (events → checksearch → search → detail → link).
# Không đo stream: dùng play.sh với URL trả về.
exec python3 "$(dirname "$(readlink -f "$0")")/online.py" "$@"
