#!/data/data/com.termux/files/usr/bin/sh
# termux-oc-mem-footer.sh — an footer badge "● mem …/…c · cache …%" cua plugin
# opencode-self-improvement, nhung GIU NGUYEN memory (store, tools, panel /memory).
#
# Vi sao phai patch file cua plugin: plugin khong co option tat badge; no dang ky
# 2 slot `prompt.footer.status` + `home.footer.status`. Doi ten slot sang mot
# slot khong ton tai (".hidden") => host khong render, phan con lai cua plugin
# (hook, tool, /memory panel) van chay binh thuong.
#
# PATCH BI MAT SAU MOI LAN UPDATE PLUGIN: opencode tai lai plugin vao
# ~/.cache/opencode/npm/opencode-self-improvement@latest/<ts>/node_modules/...
# => chay lai script nay (idempotent), roi mo lai opencode (TUI plugin chi nap
# luc khoi dong).
#
# Dung: oc-mem-footer            # ap patch
#       oc-mem-footer --check    # chi bao trang thai, exit 1 neu con badge
set -eu

MODE="${1-}"

targets() {
  # Moi ban cache (co the co nhieu <ts>) + ban loose trong <config>/plugins
  for f in "$HOME"/.cache/opencode/npm/opencode-self-improvement@latest/*/node_modules/opencode-self-improvement/src/adapters/opencode/tui/panel.tsx \
           "$HOME"/.config/opencode/plugins/opencode-self-improvement/src/adapters/opencode/tui/panel.tsx; do
    if [ -f "$f" ]; then printf '%s\n' "$f"; fi
  done
}

list=$(targets)
if [ -z "$list" ]; then
  echo "oc-mem-footer: khong tim thay panel.tsx cua opencode-self-improvement" >&2
  echo "  (plugin chua cai? xem ~/.cache/opencode/npm/)" >&2
  exit 2
fi

rc=0
for f in $list; do
  case "$MODE" in
    --check)
      if grep -q 'append: "\(prompt\|home\)\.footer\.status"' "$f"; then
        echo "SHOW  $f"
        rc=1
      else
        echo "HIDDEN $f"
      fi
      ;;
    *)
      # Chinh xac 2 dong, giu nguyen phan con lai cua file.
      sed -i 's/append: "prompt\.footer\.status"/append: ".hidden"/; s/append: "home\.footer\.status"/append: ".hidden"/' "$f"
      if grep -q 'append: "\(prompt\|home\)\.footer\.status"' "$f"; then
        echo "FAIL  $f (con slot footer)" >&2
        rc=1
      else
        echo "HIDDEN $f"
      fi
      ;;
  esac
done

if [ "$MODE" != "--check" ]; then
  echo "oc-mem-footer: xong — mo lai opencode de TUI nap lai plugin."
fi
exit $rc
