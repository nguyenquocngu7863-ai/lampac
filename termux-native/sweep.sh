#!/data/data/com.termux/files/usr/bin/bash
# sweep.sh <url> [mode=1|cum] [giây]
# Vét HẾT control của một trang bằng Chrome THẬT (headful Xvnc), gồm cả mục đang ẩn:
# mở các menu gập trước, rồi bấm từng tab/chip/filter và ghi LẠI request phát sinh
# + số item trước/sau. Ra: <outdir>/netspy.json.sweep.json (đọc được bằng sdbg/jq).
#
#   mode=1   (mặc định) mỗi control test riêng: bấm → đo → bấm lại/goBack (không cộng dồn)
#   mode=cum  tick CỘNG DỒN: giữ nguyên từng lựa chọn (filter nhiều tầng của web lớn)
#
# env: NETSPY_SWEEP_MAX (40 control)  NETSPY_SWEEP_WAIT (1500ms)
#      NETSPY_SWEEP_PANEL (css, giới hạn vùng quét)  NETSPY_SWEEP_BUDGET (240000ms)
set -uo pipefail
URL="${1:-}"; MODE="${2:-1}"
if [ -z "$URL" ]; then
  echo "dùng: sweep.sh <url> [1|cum] [giây]" >&2
  exit 2
fi
case "$MODE" in 1|cum) ;; *) echo "mode phải là 1 hoặc cum" >&2; exit 2 ;; esac
HOST=$(printf '%s' "$URL" | sed -E 's#^[A-Za-z]+://##; s#[/:?&#].*##')
[ -n "$HOST" ] || HOST=unknown
OUTDIR="$HOME/lampac-native/tmp/capture/$HOST"
mkdir -p "$OUTDIR"
export NETSPY_SWEEP="$MODE"
export NETSPY_DUMP_HTML=1
export NETSPY_OUT="$OUTDIR/netspy.json"
echo "[sweep] mode=$MODE  $URL" >&2
echo "[sweep] ra: $OUTDIR/netspy.json.sweep.json (+ .html, .api.json, .d/)" >&2
exec "$HOME/lampac-native/netspy.sh" "$URL" "${3:-12}"
