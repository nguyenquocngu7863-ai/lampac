#!/data/data/com.termux/files/usr/bin/bash
# termux-module-test.sh <alias> [--full]
# Test module SISI end-to-end phía server: list, search, category, chống lặp trang,
# popup /genres, vidosik (qualitys), manifest (bắt đầu #EXTM3U).
# --full: chạy thêm termux-menu-audit.sh (duyệt toàn bộ menu).
# Player thật vẫn phải test bằng sisi-play.sh — script này KHÔNG thay thế bước đó.
set -uo pipefail
ALIAS="${1:?usage: termux-module-test.sh <alias> [--full]}"
FULL="${2:-}"
BASE="${LAMPAC:-http://127.0.0.1:9118}"
UA="apk"
T="${TMPDIR:-/data/data/com.termux/files/usr/tmp}/mtest-$ALIAS"
rm -rf "$T"; mkdir -p "$T"
FAIL=0
ok(){ printf 'PASS  %-28s %s\n' "$1" "$2"; }
bad(){ printf 'FAIL  %-28s %s\n' "$1" "$2"; FAIL=$((FAIL+1)); }

get(){ curl -s -m 15 -H "User-Agent: $UA" -o "$1" -w '%{http_code}' "$2"; }

# 1. list trang 1
code=$(get "$T/p1.json" "$BASE/$ALIAS?json=true")
n=$(python3 -c "import json;print(len(json.load(open('$T/p1.json')).get('list') or []))" 2>/dev/null || echo 0)
tp=$(python3 -c "import json;print(json.load(open('$T/p1.json')).get('total_pages') or 0)" 2>/dev/null || echo 0)
[ "$code" = 200 ] && [ "$n" -gt 0 ] && ok "list" "$n item, total_pages=$tp" || bad "list" "http=$code items=$n"

# url detail của item đầu (lấy từ tham số uri trong route vidosik)
DETAIL=$(python3 - "$T/p1.json" <<'PY' 2>/dev/null
import json,sys,urllib.parse as u
d=json.load(open(sys.argv[1]))
v=(d.get('list') or [{}])[0].get('video') or ''
q=u.parse_qs(u.urlparse(v).query).get('uri') or ['']
print(u.unquote(q[0]))
PY
)

# 2. chống lặp trang (pg=2 phải khác item đầu trang 1)
code=$(get "$T/p2.json" "$BASE/$ALIAS?pg=2&json=true")
a=$(python3 -c "import json;l=json.load(open('$T/p1.json')).get('list') or [{}];print(l[0].get('name','')[:40])" 2>/dev/null)
b=$(python3 -c "import json;l=json.load(open('$T/p2.json')).get('list') or [{}];print(l[0].get('name','')[:40])" 2>/dev/null)
[ "$code" = 200 ] && [ -n "$b" ] && [ "$a" != "$b" ] && ok "pagination" "pg1≠pg2" || bad "pagination" "http=$code | $a == $b"

# 3. search
code=$(get "$T/s.json" "$BASE/$ALIAS?search=sex&json=true")
n=$(python3 -c "import json;print(len(json.load(open('$T/s.json')).get('list') or []))" 2>/dev/null || echo 0)
[ "$code" = 200 ] && ok "search" "$n item" || bad "search" "http=$code"

# 4. category đầu tiên trong menu (?c=...)
CU=$(python3 - "$BASE/$ALIAS?json=true" <<'PY' 2>/dev/null
import json,sys,urllib.request
try:
    d=json.load(urllib.request.urlopen(sys.argv[1]))
    for it in d.get('menu') or []:
        for s in it.get('submenu') or []:
            u=s.get('playlist_url') or ''
            if '?c=' in u: print(u); raise SystemExit
except Exception: pass
PY
)
if [ -n "$CU" ]; then
  case "$CU" in *\?*) sep='&';; *) sep='?';; esac
  code=$(get "$T/c.json" "${CU}${sep}json=true")
  n=$(python3 -c "import json;print(len(json.load(open('$T/c.json')).get('list') or []))" 2>/dev/null || echo 0)
  [ "$code" = 200 ] && [ "$n" -gt 0 ] && ok "category" "$n item — ${CU##*c=}" || bad "category" "http=$code items=$n"
else bad "category" "menu không có ?c="; fi

# 5. popup /genres
if [ -n "$DETAIL" ]; then
  ENC=$(python3 -c "import urllib.parse,sys;print(urllib.parse.quote(sys.argv[1],safe=''))" "$DETAIL")
  code=$(get "$T/g.json" "$BASE/$ALIAS/genres?uri=$ENC")
  g=$(python3 -c "import json;print(len(json.load(open('$T/g.json')).get('groups') or []))" 2>/dev/null || echo 0)
  [ "$code" = 200 ] && [ "$g" -gt 0 ] && ok "popup genres" "$g nhóm" || bad "popup genres" "http=$code groups=$g"
else bad "popup genres" "không lấy được uri detail"; fi

# 6. vidosik
Q=""
if [ -n "$DETAIL" ]; then
  ENC=$(python3 -c "import urllib.parse,sys;print(urllib.parse.quote(sys.argv[1],safe=''))" "$DETAIL")
  code=$(get "$T/v.json" "$BASE/$ALIAS/vidosik?uri=$ENC&json=true")
  Q=$(python3 -c "import json;q=json.load(open('$T/v.json')).get('qualitys') or {};print((list(q.values()) or [''])[0])" 2>/dev/null)
  qn=$(python3 -c "import json;print(len(json.load(open('$T/v.json')).get('qualitys') or {}))" 2>/dev/null || echo 0)
  [ "$code" = 200 ] && [ "$qn" -gt 0 ] && ok "vidosik" "$qn quality" || bad "vidosik" "http=$code quality=$qn"
else bad "vidosik" "không có uri"; fi

# 7. manifest: 302 -> proxy -> #EXTM3U
if [ -n "$Q" ]; then
  code=$(curl -sL -m 20 -H "User-Agent: $UA" -o "$T/m.m3u8" -w '%{http_code}' "$Q")
  head -c 7 "$T/m.m3u8" | grep -q '#EXTM3U' && ok "manifest" "http=$code #EXTM3U" || bad "manifest" "http=$code $(head -c 40 "$T/m.m3u8" | tr -d '\n')"
else bad "manifest" "không có quality"; fi

# 8. full: audit menu
if [ "$FULL" = "--full" ]; then
  if bash "$(dirname "$0")/termux-menu-audit.sh" "$ALIAS" > "$T/audit.txt" 2>&1; then
    ok "menu audit" "$(grep -m1 'RESULT' "$T/audit.txt")"
  else
    bad "menu audit" "$(grep -m1 'RESULT' "$T/audit.txt")"
  fi
fi

echo "---"
[ "$FAIL" -eq 0 ] && { echo "RESULT: PASS ($ALIAS)"; exit 0; }
echo "RESULT: FAIL ($FAIL mục)"; exit 1
