#!/data/data/com.termux/files/usr/bin/python3
"""online.py — verify một module Online (OnlineRUS/VN/Anime/Paid) qua app Lampac.

Đo 5 bước user thật sự đi qua khi bấm 1 nguồn online:
  1. module có mặt trong /lite/events (balanser = alias route /lite/<alias>)
  2. checksearch=true  → probe Lampa dùng để biết module có nguồn (phải NHANH)
  3. search theo title  → có item trả về (JSON rjson hoặc HTML data-json)
  4. detail (kinopoisk_id/title) → có link movie/serial
  5. mở link đầu tiên → 200, có nội dung (không 500/treo)

Chỉ gọi 127.0.0.1. Không gọi site thật trực tiếp. Không đo stream (việc của play.sh).
Code: PASS = 0 lỗi; WARN = chạy được nhưng chậm/không đủ bước; FAIL = hỏng.
"""
import argparse
import json
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

BASE = os.environ.get("LAMPAC", "http://127.0.0.1:9118").rstrip("/")
RUN_MOD = os.path.expanduser("~/lampac-run/module")
REQ_TIMEOUT = float(os.environ.get("ONLINE_REQ_TIMEOUT", "12"))
BUDGET = float(os.environ.get("ONLINE_BUDGET", "55"))

# tiêu đề thử: phim phổ biến có cả bản Nga lẫn quốc tế
TITLE = "The Matrix"
KP_ID = "301"          # kinopoisk id của The Matrix
IMDB_ID = "tt0133093"


def get(path, timeout=None):
    url = path if path.startswith("http") else BASE + path
    req = urllib.request.Request(url, headers={"User-Agent": "online-check/1.0"})
    t0 = time.time()
    try:
        with urllib.request.urlopen(req, timeout=timeout or REQ_TIMEOUT) as r:
            return r.status, r.read(), time.time() - t0, None
    except urllib.error.HTTPError as e:
        return e.code, e.read()[:400], time.time() - t0, None
    except Exception as e:  # noqa: BLE001 - timeout/reset đều là dữ liệu đo
        return None, b"", time.time() - t0, f"{type(e).__name__}: {e}"


REPO_MODS = os.path.expanduser("~/lampac-clean/Modules")
_INFO_CACHE = {}


def module_info(mod):
    """Đọc ModInit.cs trong repo: module spider-only / chỉ nhận serial / cần Playwright."""
    key = norm(mod)
    if key in _INFO_CACHE:
        return _INFO_CACHE[key]
    info = {"spider": False, "serial": False, "playwright": False, "found": False}
    if os.path.isdir(REPO_MODS):
        for group in os.listdir(REPO_MODS):
            p = os.path.join(REPO_MODS, group, mod, "ModInit.cs")
            if not os.path.isfile(p):
                continue
            t = open(p, encoding="utf-8", errors="ignore").read()
            info = {"spider": "IModuleOnlineSpider" in t,
                    "serial": "args.serial" in t,
                    "playwright": "Playwright" in t,
                    "found": True}
            break
    _INFO_CACHE[key] = info
    return info


RUN_CONF = os.path.expanduser("~/lampac-run/current.conf")
_CONF_TXT = None


def conf_disabled(name):
    """Module bị tắt trong current.conf (enable=false) thì không cần coi là module hỏng."""
    global _CONF_TXT
    if _CONF_TXT is None:
        try:
            _CONF_TXT = open(RUN_CONF, encoding="utf-8", errors="ignore").read()
        except Exception:  # noqa: BLE001
            _CONF_TXT = ""
    want = norm(name)
    if not want:
        return False
    # khớp chính xác trước, rồi khớp mờ (VideoHUB → CDNvideohub)
    for key in re.findall(r'"([A-Za-z0-9_]+)":\s*{', _CONF_TXT):
        nk = norm(key)
        if not nk or not (nk == want or want in nk or nk in want):
            continue
        i = _CONF_TXT.find('"%s": {' % key)
        seg = _CONF_TXT[i:i + 2000]
        m = re.search(r'"enable":\s*(true|false)', seg)
        if m and m.group(1) == "false":
            return True
    return False


def norm(s):
    return re.sub(r"[^a-z0-9]", "", (s or "").lower())


def load_events():
    """Gộp events theo (ngôn ngữ, serial): nhiều module chỉ quảng cáo cho ru/uk/ka/vi/ja."""
    rows, seen = [], set()
    langs = [None, "ru", "uk", "ka", "vi", "en", "ja"]
    for lang in langs:
        for serial in (0, 1):
            q = ("?title=" + urllib.parse.quote(TITLE) + "&imdb_id=" + IMDB_ID
                 + "&kinopoisk_id=" + KP_ID + "&serial=" + str(serial))
            if lang:
                q += "&original_language=" + lang
            st, body, dt, err = get("/lite/events" + q)
            if err or st != 200:
                if lang is None and serial == 0:
                    return None, f"/lite/events lỗi: {err or ('HTTP %s' % st)}"
                continue
            try:
                for ev in json.loads(body):
                    key = ev.get("balanser") or ev.get("name")
                    if key and key not in seen:
                        seen.add(key)
                        rows.append(ev)
            except Exception:  # noqa: BLE001
                if lang is None and serial == 0:
                    return None, "/lite/events không phải JSON"
    return rows, None


def find_event(events, want):
    w = norm(want)
    best = None
    for ev in events:
        keys = [norm(ev.get("name")), norm(ev.get("balanser"))]
        if w in keys:
            return ev
        if best is None and any(k and (w in k or k in w) for k in keys):
            best = ev
    return best


def count_items(body):
    """Đếm item trong response search: JSON rjson, data-json HTML, hoặc HTML thẳng."""
    body = body.strip()
    if body.startswith(b"{"):
        try:
            j = json.loads(body)
            data = j.get("data") or []
            if isinstance(data, list):
                return len(data), j.get("type") or ""
        except Exception:  # noqa: BLE001
            pass
    text = body.decode("utf-8", "replace")
    if body.startswith(b"data-json="):
        n = len(re.findall(r'class="videos__item', text))
        if n == 0:
            n = len(re.findall(r"\?href=", text))
        return n, "data-json"
    return len(re.findall(r'class="videos__item', text)), "html"


def first_link(body):
    """URL của item đầu tiên trong JSON rjson để mở thử."""
    if not body.strip().startswith(b"{"):
        return None
    try:
        j = json.loads(body)
    except Exception:  # noqa: BLE001
        return None
    for it in j.get("data") or []:
        u = it.get("url")
        if u:
            if u.startswith("/"):
                u = BASE + u
            return u
    return None


def check(want):
    fails, warns, notes = [], [], []
    soft = []  # lỗi title-only: nếu detail/link vẫn chạy thì chỉ là WARN
    link_ok = False
    t0 = time.time()
    label = want

    # 1. events
    events, err = load_events()
    if err:
        return label, "FAIL", notes, [err], 0.0
    ev = find_event(events, want)
    if not ev:
        if conf_disabled(want):
            return label, "SKIP", notes, ["tắt trong current.conf (enable=false)"], 0.0
        return label, "WARN", notes, [
            f"không quảng cáo cho request này ({len(events)} module trong events; có thể do geo_hide/group/serial)"
        ], 0.0
    route = ev.get("url") or f"{BASE}/lite/{ev.get('balanser')}"
    label = f"{ev.get('name')} ({ev.get('balanser')})"
    notes.append(f"events OK · balanser={ev.get('balanser')}")

    def left():
        return BUDGET - (time.time() - t0)

    # 2. checksearch (Lampa probe) — phải nhanh
    st, body, dt, rerr = get(f"{route}?title={urllib.parse.quote(TITLE)}&checksearch=true",
                             timeout=min(REQ_TIMEOUT, max(3, left())))
    info = module_info(want)
    spider_only = st == 503 and (info["spider"] or b"results" in body)
    if rerr:
        soft.append(f"checksearch lỗi ({rerr})")
    elif spider_only:
        notes.append(f"checksearch {dt:.1f}s · spider-only (cần RCH client)")
    elif st == 503 and info["serial"]:
        # module chỉ nhận serial: probe lại bằng serial=1 như Lampa gửi cho phim bộ
        st2, b2, dt2, e2 = get(f"{route}?title={urllib.parse.quote(TITLE)}&checksearch=true&serial=1&kinopoisk_id={KP_ID}&imdb_id={IMDB_ID}",
                               timeout=min(REQ_TIMEOUT, max(3, left())))
        notes.append(f"checksearch serial-only {dt2:.1f}s {st2} {len(b2)}B")
        if e2 or (st2 and st2 >= 500):
            soft.append(f"checksearch serial HTTP {st2 or e2}")
    elif st and st >= 400:
        soft.append(f"checksearch HTTP {st}")
    elif dt > 10:
        fails.append(f"checksearch {dt:.1f}s (>10s → Lampa cắt)")
    elif dt > 2:
        warns.append(f"checksearch {dt:.1f}s (chưa có nhánh nhanh?)")
    if not spider_only:
        notes.append(f"checksearch {dt:.1f}s {st} {len(body)}B")

    # 3. search theo title
    st, body, dt, rerr = get(f"{route}?title={urllib.parse.quote(TITLE)}&rjson=true",
                             timeout=min(REQ_TIMEOUT, max(3, left())))
    n_search, kind = 0, "?"
    if rerr:
        soft.append(f"search lỗi ({rerr})")
    elif st == 503 and info["spider"]:
        notes.append("search · spider-only (qua /lite/spider + RCH)")
    elif st and st >= 500:
        soft.append(f"search HTTP {st}")
    else:
        n_search, kind = count_items(body)
        if n_search == 0:
            if b"error" in body[:200].lower():
                warns.append(f"search báo lỗi ({body[:60].decode('utf-8', 'replace')})")
            else:
                warns.append(f"search 0 item ({kind}, {len(body)}B)")
        notes.append(f"search {n_search} item ({kind}) {dt:.1f}s")

    # 4. detail: có kinopoisk_id thì ưu tiên, fallback title-only
    detail = None
    for q in (f"kinopoisk_id={KP_ID}&imdb_id={IMDB_ID}&title={urllib.parse.quote(TITLE)}&rjson=true",
              f"kinopoisk_id={KP_ID}&imdb_id={IMDB_ID}&title={urllib.parse.quote(TITLE)}&serial=1&rjson=true",
              f"title={urllib.parse.quote(TITLE)}&rjson=true"):
        st, body, dt, rerr = get(f"{route}?{q}", timeout=min(REQ_TIMEOUT, max(3, left())))
        if rerr or (st and st >= 500):
            continue
        n, kind = count_items(body)
        if n > 0:
            detail = (body, dt, n, kind)
            break
    if detail:
        body, dt, n, kind = detail
        notes.append(f"detail {n} link ({kind}) {dt:.1f}s")
        # 5. mở link đầu
        u = first_link(body)
        if u:
            st, body2, dt2, rerr2 = get(u, timeout=min(REQ_TIMEOUT, max(3, left())))
            if rerr2:
                warns.append(f"mở link đầu lỗi ({rerr2})")
            elif st and st >= 400:
                warns.append(f"link đầu HTTP {st}")
            elif len(body2) < 40:
                warns.append(f"link đầu trả {len(body2)}B")
            else:
                link_ok = True
                notes.append(f"link đầu {st} {len(body2)}B {dt2:.1f}s")
    else:
        warns.append("detail không trả link nào")

    if soft:
        if link_ok:
            warns.extend(f"{x} (title-only; vẫn mở được bằng id)" for x in soft)
        else:
            fails.extend(soft)

    if info["playwright"]:
        warns.append("module cần Playwright/cookie (kiểm tra cấu hình trên máy này)")

    if time.time() - t0 > BUDGET:
        warns.append(f"tổng {time.time() - t0:.1f}s > {BUDGET:.0f}s")

    verdict = "FAIL" if fails else ("WARN" if warns else "PASS")
    return label, verdict, notes, fails + warns, round(time.time() - t0, 1)


def enabled_modules():
    out = []
    for group in sorted(os.listdir(RUN_MOD)):
        if not group.startswith("Online"):
            continue
        gdir = os.path.join(RUN_MOD, group)
        if not os.path.isdir(gdir):
            continue
        for mod in sorted(os.listdir(gdir)):
            mf = os.path.join(gdir, mod, "manifest.json")
            try:
                if json.load(open(mf, encoding="utf-8")).get("enable", True) is False:
                    continue
            except Exception:  # noqa: BLE001
                pass
            out.append((group, mod))
    return out


def main():
    ap = argparse.ArgumentParser(description="verify một module online qua app Lampac")
    ap.add_argument("module", nargs="?", help="tên module hoặc alias (vd NinePeso, ninepeso)")
    ap.add_argument("--list", action="store_true", help="liệt kê module online đang bật")
    a = ap.parse_args()

    if a.list or not a.module:
        mods = enabled_modules()
        print(f"{len(mods)} module online đang bật (chạy: online.sh <module>):")
        for g, m in mods:
            print(f"  {g:14} {m}")
        return 0 if a.list else 2

    label, verdict, notes, problems, secs = check(a.module)
    print(f"[{verdict}] {label} · {secs}s")
    for n in notes:
        print(f"  · {n}")
    for p in problems:
        print(f"  ! {p}")
    return 0 if verdict in ("PASS", "SKIP") else 1


if __name__ == "__main__":
    sys.exit(main())
