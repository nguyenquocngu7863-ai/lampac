#!/data/data/com.termux/files/usr/bin/bash
# termux-menu-audit.sh <alias> — audit TOÀN BỘ mục menu SISI trước khi giao module.
# Mỗi mục: HTTP status, số item, tên item đầu. Mục 0 item / lỗi => FAIL (exit 1).
# Chống lặp trang: so item đầu trang 1 vs trang 2 của root module.
set -uo pipefail
ALIAS="${1:?usage: termux-menu-audit.sh <alias>}"
BASE="${LAMPAC:-http://127.0.0.1:9118}"
UA="apk"
TMPDIR_M="${TMPDIR:-/data/data/com.termux/files/usr/tmp}/menu-audit-$ALIAS"
rm -rf "$TMPDIR_M"; mkdir -p "$TMPDIR_M"

curl -s -m 15 -H "User-Agent: $UA" "$BASE/$ALIAS?json=true" -o "$TMPDIR_M/menu.json" || {
  echo "FAIL: không lấy được menu /$ALIAS"; exit 1; }

python3 - "$TMPDIR_M/menu.json" "$TMPDIR_M/urls.txt" <<'PY'
import json,sys
d=json.load(open(sys.argv[1]))
out=open(sys.argv[2],'w')
def walk(items,depth=1):
    for it in items:
        u=it.get('playlist_url')
        if u and u!='submenu':
            out.write(f"{depth}\t{it.get('title','')}\t{u}\n")
        if it.get('submenu'):
            walk(it['submenu'],depth+1)
walk(d.get('menu') or [])
PY

TOTAL=$(wc -l < "$TMPDIR_M/urls.txt")
echo "module $ALIAS — $TOTAL mục menu"

# SISI 9c: moi muc ROOT phai co submenu hoac search_on, neu khong bam khong dieu huong.
ROOTBAD=$(python3 - "$TMPDIR_M/menu.json" <<'PY'
import json,sys
d=json.load(open(sys.argv[1]))
bad=[x.get('title') for x in (d.get('menu') or []) if not x.get('submenu') and not x.get('search_on')]
print(" | ".join(bad))
PY
)
if [ -n "$ROOTBAD" ]; then
  echo "ROOT ITEM CHET (9c): $ROOTBAD"
  FAIL=1
else
  echo "ROOT: ok (moi muc deu co submenu hoac search_on)"
fi

i=0
while IFS=$'\t' read -r depth title url; do
  i=$((i+1))
  case "$url" in *\?*) sep='&';; *) sep='?';; esac
  ( status=$(curl -s -m 15 -H "User-Agent: $UA" -o "$TMPDIR_M/$i.json" -w '%{http_code}' "${url}${sep}json=true")
    n=$(python3 - "$TMPDIR_M/$i.json" <<'PY' 2>/dev/null || echo -1
import json,sys
try: print(len(json.load(open(sys.argv[1])).get('list') or []))
except Exception: print(-1)
PY
)
    first=$(python3 - "$TMPDIR_M/$i.json" <<'PY' 2>/dev/null
import json,sys
try:
    l=json.load(open(sys.argv[1])).get('list') or []
    print((l[0].get('name') or '')[:44] if l else '')
except Exception: print('')
PY
)
    echo -e "$status\t$n\t$depth\t$title\t$first" > "$TMPDIR_M/$i.row" ) &
  [ $((i % 6)) -eq 0 ] && wait
done < "$TMPDIR_M/urls.txt"
wait

cat "$TMPDIR_M"/*.row | sort -k3,3n -k2,2n | awk -F'\t' '{printf "%-4s %-4s %-6s %s%s\n",$1,$2,"L"$3,$4,($5!=""?" — "$5:"")}'

FAIL=$(cat "$TMPDIR_M"/*.row | awk -F'\t' '$1!="200" || $2<=0' | wc -l)

# chống lặp trang: root p1 vs p2
p1=$(curl -s -m 15 -H "User-Agent: $UA" "$BASE/$ALIAS?json=true" | python3 -c "import json,sys
try: print((json.load(sys.stdin)['list'][0]['name'])[:40])
except: print('')")
p2=$(curl -s -m 15 -H "User-Agent: $UA" "$BASE/$ALIAS?pg=2&json=true" | python3 -c "import json,sys
try: print((json.load(sys.stdin)['list'][0]['name'])[:40])
except: print('')")
echo "---"
if [ "$p1" = "$p2" ] && [ -n "$p1" ]; then echo "PAGINATION: LẶP (p1 == p2: $p1)"; FAIL=$((FAIL+1)); else echo "PAGINATION: ok"; fi
if [ "$FAIL" -gt 0 ]; then echo "RESULT: FAIL ($FAIL mục rỗng/lỗi)"; exit 1; fi
echo "RESULT: PASS ($TOTAL mục, tất cả có item)"
