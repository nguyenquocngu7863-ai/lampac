#!/data/data/com.termux/files/usr/bin/sh
# termux-oc-update.sh — update opencode v2 (ban glibc arm64) + tu patch lai
# footer memory, gop 1 lenh.
#
# Vi sao can: (1) binary official la glibc, Termux phai chay qua loader
# ($PREFIX/glibc/lib/ld-linux-aarch64.so.1); (2) plugin opencode-self-improvement
# bi opencode tai lai vao ~/.cache/opencode/npm/... moi lan update => patch an
# badge footer (append: ".hidden") bi ghi de. Script nay lam ca hai.
#
# Dung:
#   oc-update                 # ban moi nhat tren GitHub
#   oc-update 2.4.5           # dung version cu the
#   oc-update --patch         # chi patch lai footer (khong update)
#   oc-update --check         # xem dang o ban nao + footer dang SHOW/HIDDEN
#
# Sau khi xong phai MO LAI opencode (TUI plugin chi nap luc khoi dong).
set -eu

P="${PREFIX:-/data/data/com.termux/files/usr}"
LD="$P/glibc/lib/ld-linux-aarch64.so.1"
L="$P/libexec/opencode-v2"
BIN="$L/opencode"
PATCH="$HOME/bin/oc-mem-footer"
TMP="${TMPDIR:-$P/tmp}"

run_bin() { unset LD_PRELOAD LD_LIBRARY_PATH; "$LD" --library-path "$P/glibc/lib" "$1" --version 2>/dev/null | tail -1; }
cur_ver() { run_bin "$BIN" | sed 's/.*v//'; }

MODE=update
VER=""
case "${1-}" in
  --patch) MODE=patch ;;
  --check) MODE=check ;;
  -h|--help) sed -n '4,16p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
  "") ;;
  *) VER="$1" ;;
esac

if [ "$MODE" = check ]; then
  echo "opencode: $(run_bin "$BIN")"
  [ -x "$PATCH" ] && "$PATCH" --check || echo "oc-mem-footer: KHONG CO (~/bin/oc-mem-footer)"
  exit 0
fi

if [ "$MODE" = patch ]; then
  "$PATCH"
  exit $?
fi

# ---- 1. chon version ------------------------------------------------------
if [ -z "$VER" ]; then
  VER=$(timeout 40 curl -fsSL "https://api.github.com/repos/anomalyco/opencode/releases?per_page=5" \
    | python3 -c 'import json,sys; rs=json.load(sys.stdin); print(next(r["tag_name"] for r in rs if r["tag_name"].startswith("v2.")).lstrip("v"))')
fi
[ -n "$VER" ] || { echo "oc-update: khong xac dinh duoc version" >&2; exit 2; }

NOW=$(cur_ver || true)
[ -n "$NOW" ] || NOW="none"
if [ "$NOW" = "$VER" ]; then
  echo "oc-update: da o v$VER — chi patch lai footer."
  "$PATCH"
  echo "oc-update: mo lai opencode de nap lai plugin."
  exit 0
fi

# ---- 2. tai + kiem tra ----------------------------------------------------
URL="https://github.com/anomalyco/opencode/releases/download/v$VER/opencode-linux-arm64.tar.gz"
TGZ="$TMP/oc-$VER.tar.gz"
DIR="$TMP/oc-$VER"
echo "oc-update: v$NOW -> v$VER, dang tai..."
rm -rf "$DIR"; mkdir -p "$DIR"
timeout 300 curl -fL --progress-bar -o "$TGZ" "$URL" || { echo "oc-update: tai that bai: $URL" >&2; exit 3; }
tar xzf "$TGZ" -C "$DIR" || { echo "oc-update: giai nen that bai" >&2; exit 3; }
[ -f "$DIR/opencode" ] || { echo "oc-update: tarball khong co file opencode" >&2; exit 3; }
chmod 755 "$DIR/opencode"
GOT=$(run_bin "$DIR/opencode" | sed 's/.*v//')
[ "$GOT" = "$VER" ] || { echo "oc-update: binary bao v$GOT, khong phai v$VER" >&2; exit 3; }

# ---- 3. backup + cai ------------------------------------------------------
[ -f "$L/opencode-$NOW.bak" ] || cp -p "$BIN" "$L/opencode-$NOW.bak"
cp "$DIR/opencode" "$L/opencode.new"
chmod 755 "$L/opencode.new"
mv "$L/opencode.new" "$BIN"
echo "oc-update: da cai $(run_bin "$BIN")  (backup: opencode-$NOW.bak)"

# ---- 4. patch footer memory ----------------------------------------------
if [ -x "$PATCH" ]; then
  "$PATCH" || echo "oc-update: CANH BAO patch footer that bai (xem thong bao tren) — memory van chay, chi con badge" >&2
else
  echo "oc-update: CANH BAO ~/bin/oc-mem-footer khong ton tai — footer se hien lai badge mem" >&2
fi

# ---- 5. don rac -----------------------------------------------------------
rm -rf "$DIR" "$TGZ"

echo "oc-update: xong. Mo lai opencode (TUI plugin chi nap luc khoi dong)."
