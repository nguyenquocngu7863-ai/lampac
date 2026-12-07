---
name: lampac-smoke
description: >-
  Verify một module Lampac "phát được thật" chứ không chỉ HTTP 200 — bước chính là `splay <alias>`
  (`~/lampac-native/sisi-play.sh`): mở đúng link SISI trong Chrome thật, lấy `qualitys` từ
  `/<alias>/vidosik?json=true` rồi gọi `Lampa.Player.play` — chính đường app đi — và đọc
  `readyState/currentTime/error` của thẻ video, chụp ảnh player. `play.sh` chỉ còn là kiểm tra
  phía server (ffprobe/ffmpeg/segment/key/cold-warm) để khoanh tầng lỗi. Dùng khi cần biết module
  mới có phát được không, khi curl 200 nhưng app báo manifestLoadError/đen màn, khi sửa
  player/resolve, hoặc trước khi bàn giao module.
  Hợp đồng popup nằm ở lampac-popup; phân tầng lỗi ở lampac-debug; deploy ở lampac-build.
compatibility: opencode
metadata:
  project: lampac
  runtime: termux
  scope: verify-video
---

# Lampac Smoke — "phát được thật" (≈90%)

## 0. Luật cứng

**Thời gian: `play.sh`/mọi smoke test phải xong trong ≤ 60 giây.** Wifi giờ nhanh — quá
60 s là **lỗi (treo/timeout) cần sửa**, không phải "chờ thêm": cấm `sleep`, cấm chạy lại
5 lần, cấm nâng timeout để "chắc ăn". FAIL thì đọc `fails[]`/`first_error` rồi sửa.

**`curl` 200 KHÔNG có nghĩa app phát được.** curl chỉ mở hop đầu: không đi tiếp variant →
media playlist, không fetch segment qua `/proxy/`, không đọc `EXT-X-KEY`/`EXT-X-MAP`, không
giải mã. Vì vậy mọi kết luận "stream OK" phải có **khối SMOKE = PASS** (hoặc nói rõ WARN gì).

## 0b. Bước chính: `splay <alias>` — player của app có decode được không

`~/lampac-native/sisi-play.sh` (shim `splay`, nguồn repo `termux-sisi-play.{sh,js}`). Nó đi **đúng
đường app đi** khi user bấm Enter vào card SISI:

1. mở `/?url=<host>/<alias>&component=sisi_view_lampac&page=1` trong Chrome thật (Xvnc);
2. `GET /<alias>` → `GET /<alias>/vidosik?json=true` → lấy `qualitys` thật;
3. gọi `Lampa.Player.play({url, quality})` (đúng cái plugin gọi), đợi 10 s;
4. đọc `<video>`: `readyState`, `currentTime`, `duration`, `error`, chụp ảnh player.

```bash
splay sxyprn                     # -> PLAYER DECODE DUOC | FAIL, exit 0/1
splay pornk ~/lampac-native/tmp/pornk.png
```

Kết luận nó in ra chỉ là **kỹ thuật**: `readyState >= 2` + `currentTime` chạy + `error == null`.
Đây là mức cao nhất agent tự đo được; **"phát được" trên máy user vẫn phải do user xác nhận**
(nhiều khi player web decode được mà ExoPlayer trên box vẫn chết vì codec/CORS).

Ảnh `~/lampac-native/tmp/player-<alias>.png` dùng để soi màn hình trắng/đen/lỗi bằng vision.

## 0c. Bước phụ: `play.sh` — kiểm tra phía server (khoanh tầng lỗi)

Tool: `~/lampac-native/play.sh` (nguồn: `~/lampac-native/play.py`). Nó chạy chuỗi server:
`ffprobe` đọc playlist + codec, `ffmpeg` decode 5s đầu và 5s cuối — qua **chính route cần kiểm tra**.
Dùng khi `splay` FAIL để biết lỗi ở route/resolve/segment/key hay ở client.

```bash
# route Lampac -> TỰ chạy SMOKE (không cần cờ)
~/lampac-native/play.sh 'http://127.0.0.1:9118/<mod>/video.m3u8?uri=<uri>&q=<q>'

~/lampac-native/play.sh 'https://cdn/x.m3u8' --smoke     # ép SMOKE cả với link ngoài
~/lampac-native/play.sh '<route>' --no-smoke             # tắt cho nhanh (chỉ soi chuỗi giải)
~/lampac-native/play.sh '<route>' --json                 # cho agent đọc: có key "smoke"
~/lampac-native/play.sh '<route>' --save /tmp/out         # ghi trace.json (kèm smoke)
```

Exit code: `0` = phát được, `1` = FAIL (hoặc không ra stream). **Đọc exit code, đừng chỉ đọc chữ.**

## 1. Đọc khối SMOKE

```
══ SMOKE — PHÁT ĐƯỢC TRÊN LAMPAC? (~90%) ══
route    : <URL đã đo>
cold/warm: 0.44s / 0.10s          # cold = lúc app bấm lần đầu; >8s là sát timeout manifest 10s
body     : m3u8 · segment 54/54 qua Lampac
đuôi URL : .m3u8 ✔               # app chọn player THEO ĐUÔI; thiếu .m3u8 -> "no supported source"
key      : không có              # hoặc AES-128 · 200 16B
codec    : h264 720x1280 · 161.5s
decode   : 5s đầu ✔ · 5s cuối ✔
→ PASS (~90%)                    # PASS / PHÁT ĐƯỢC (có cảnh báo) / FAIL
```

`--json` trả `"smoke": {level, ok, codec, duration, cold_s, warm_s, segments:{total,via_lampac,raw},
key, decode_first, decode_tail, fails[], warns[], first_error}`.

## 2. Bảy phép đo (mỗi phép bắt 1 lớp lỗi)

| # | Đo | Bắt được |
|---|---|---|
| 1 | body bắt đầu `#EXTM3U` / có `ftyp` | route trả JSON lỗi/HTML → app `manifestLoadError` |
| 1b | **đuôi PATH của URL** (`.m3u8`/`.mp4`) khớp body | route HLS mà thiếu `.m3u8` → Lampa/SISI coi là file thường → **"no supported source"** (FAIL; mẫu đúng: SupJav khai báo cả `[Route("supjav/video")]` + `[Route("supjav/video.m3u8")]`) |
| 2 | segment đi qua `/proxy/` hay raw CDN | raw = web/TV chết vì CORS (WARN) |
| 3 | AES key: status + **16 byte** | key 404 / sai độ dài → không giải mã |
| 4 | ffprobe codec + WxH + duration | không có video stream; `av1`/`vp9`/`hevc` → WARN cho box |
| 5 | **ffmpeg decode 5s đầu** | chết ngay: 403 segment, key sai, playlist hỏng → **FAIL** |
| 6 | ffmpeg decode 5s cuối (`-sseof -5`) | đuôi stream lỗi / token CDN hết hạn → WARN |
| 7 | cold/warm (đo **không** qua cache) | cold >8s = app timeout; warm >2s = cache không ăn |

## 3. Ba mức kết luận

- **PASS (~90%)** — no `fails`, no `warns`. Báo được "phát được".
- **PHÁT ĐƯỢC (có cảnh báo)** — chạy được nhưng có `warns` (raw segment, codec box yếu, cold sát 8s,
  tail lỗi). Bàn giao kèm nguyên văn cảnh báo, đừng giấu.
- **FAIL** — có `fails`. **Không** được nói "xong"; dùng `fails` + `first_error` để phân tầng rồi sửa.

`first_error` = dòng lỗi đầu tiên của ffmpeg/HTTP — thường chứa luôn URL hỏng (segment/key), nên
biết ngay lỗi ở **segment** hay ở **route**.

## 4. Bẫy đã đo (tool đã tự xử lý — đừng bỏ qua khi tự chạy ffmpeg)

1. **Segment đuôi ngụy trang `.png`** → ffmpeg 8 từ chối:
   `URL ...png is not in allowed_segment_extensions` → false negative 100%.
   Tool tự dò bản ffmpeg rồi chèn `-extension_picky 0` / `-allowed_segment_extensions ALL` /
   `-allowed_extensions ALL`. Tự chạy tay thì **phải** thêm cờ này.
2. **ffmpeg KHÔNG tự gửi Referer.** Tool tự lấy Referer mà play.sh đã đo được và truyền qua
   `-headers "Referer: ...\r\n"`. Không có referer → 403 ở segment, tưởng stream chết.
3. **SMOKE route Lampac phải là CHÍNH route** (`/mod/video.m3u8?...`), không phải URL `/proxy/...`
   sau redirect: chỉ route gốc mới đo được bước resolve + 302 (cold/warm) như app.
4. **Tail decode chỉ WARN.** `-c copy -sseof -5` có thể trượt vì keyframe, không phải stream lỗi —
   nên nó không được phép lật PASS thành FAIL.
5. **`q=` sai chưa chắc lỗi** — nhiều module hardcode key (`links["HLS"]`), bỏ qua `q`. Muốn test
   FAIL thì dùng `uri=` sai/không tồn tại, đừng tin `q=NOPE`.
6. Thiếu `ffmpeg`/`ffprobe` → tool báo `fails: thiếu ffmpeg/ffprobe` (không im lặng pass).

## 5. Vòng lặp chuẩn khi làm/ sửa 1 module

```bash
# 1) compile nhanh (không cần SDK)
~/lampac-native/csc/check.sh ~/lampac-clean/Modules/Adult/<M>      # 0 error

# 2) deploy (xem skill lampac-build)
cp ~/lampac-clean/Modules/Adult/<M>/*.cs ~/lampac-run/module/Adult/<M>/
nrestart && sleep 5
grep -a 'loaded module: <M>' ~/lampac-native/lampac-native.log | tail -1

# 3) smoke 5 endpoint (list/menu — xem lampac-build §5)
for p in "" "?pg=2" "?search=<kw>" "?c=<cat>"; do
  curl -s "http://127.0.0.1:9118/<mod>$p" | python3 -c "import sys,json;d=json.load(sys.stdin);print('$p',d.get('count'),d.get('msg',''))"
done

# 4) popup (nếu có) — xem skill lampac-popup §6

# 5) PHÁT ĐƯỢC THẬT — bắt buộc
splay <alias>; echo "exit=$?"                       # -> PLAYER DECODE DUOC, exit 0
#    FAIL -> khoanh tầng bằng play.sh trên route vidosik trả về:
U=$(curl -s 'http://127.0.0.1:9118/<mod>/vidosik?uri=<uri>' | python3 -c "import sys,json;d=json.load(sys.stdin);print(list(d.values())[0])")
~/lampac-native/play.sh "$U"; echo "exit=$?"        # -> đọc SMOKE fails/warns
```

`video.mp4` cũng phải smoke: kiểm luôn **Range** cho seek:
`curl -s -r 0-99 -o /dev/null -w '%{http_code}\n' '<route mp4>'` → **206**.

## 6. FAIL thì phân tầng (đừng đoán)

| Triệu chứng trong `fails` / `first_error` | Tầng | Việc cần làm |
|---|---|---|
| `body KHÔNG phải m3u8/mp4` / `HTTP 404/503` | route/resolve | module `ResolveAsync`/`vidosik` trả sai — soi `play.sh '<trang detail>'` để so lại chuỗi giải |
| `HTTP 403` + URL **segment** | proxy/segment headers | thiếu/Referer-Cookie sai ở `HostStreamProxy` hoặc token sinh theo IP (đừng đẩy qua proxy khác IP) |
| `AES key tải hỏng` | key URI | key phải đi cùng proxy + header như playlist |
| `ffprobe không mở được stream` (rc≠0) | playlist hợp lệ nhưng decode | master/media lệch (chọn nhầm variant), hoặc playlist cần header mà ta chưa gửi |
| `decode 5s đầu FAIL` | ruột stream | segment đầu lỗi/decoy, key sai, hoặc codec lạ |
| `cold ...s` WARN > 8s | độ trễ resolve | cache/warm-up (`_ = Task.Run`) trước khi user bấm |
| `codec av1/hevc` WARN | box | vẫn PASS nhưng cảnh báo user/ box yếu |

Bằng chứng phải là **output thật dán vào báo cáo** (level + fails/warns + exit code), không phải
"tôi đã kiểm tra".

## 7. 10% không phủ được (nói thật khi bàn giao)

TLS/CORS của app thật, ExoPlayer (Android) vs hls.js (web/TV), codec box yếu, DRM/ads chèn giữa,
bitrate so với mạng, và **token sống ngắn** (F4 ~5 phút, helvid theo IP) — nên test cả lúc vừa
resolve và lúc warm, cuối cùng vẫn phải **bấm thử trên app**. Nói "PASS (~90%)", đừng nói "chắc chắn phát".

## 8. Bàn giao

- Dán kết quả `splay` (`qualitys` + `video` JSON + dòng kết luận + exit code) và ảnh player nếu có.
- Nói đúng mức: `PLAYER DECODE DUOC` ≠ user xác nhận. Chỉ ghi "phát được" khi user nói vậy.
- Nếu FAIL, dán thêm SMOKE của `play.sh` (level + fails/warns) để chỉ rõ tầng lỗi.
- Nếu repo có `todo.md` (hàng đợi module chưa làm popup/verify): tick mục tương ứng khi đã có xác nhận.
- Trước khi kết thúc: dọn rác build (skill `lampac-cleanup` §2).

## 9. Skill liên quan

| việc | skill |
|---|---|
| hợp đồng popup `/genres` + `?rel=` | `lampac-popup` |
| tìm module còn thiếu popup | `todo.md` trong repo |
| đo tầng lỗi (mạng → TLS → parse → route) | `lampac-debug` |
| build/deploy/smoke endpoint | `lampac-build` |
| soi site, giải player obfuscate | `lampac-decode-offline`, `lampac-deobfuscate` |
| dọn rác sau build | `lampac-cleanup` |
