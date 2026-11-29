# Đa server, lazy-resolve, soi server (§11c–11c3, 12–13)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.

### 11c. Server trùng/chết đồng loạt — luôn có chuỗi dự phòng + tự rơi xuống

> **LUẬT THỜI GIAN CHO SERVER NGHI HỎNG (chốt 2026-11-18, vụ LuluStream):**
> Site nhiều server ⇒ **không được dồn thời gian vào một server "nghi nghi
> hỏng"**. Ngân sách: **tối đa 3 hướng thử** (header → relay trong module →
> redirect ra client), mỗi hướng 1 lần đo; hết 3 hướng mà vẫn hỏng thì **ẩn
> server khỏi `/vidosik` + ghi chú trạng thái**, chốt module với các server
> đã PASS. Không bisect 12 tổ hợp header, không dựng probe riêng, không thử
> lại sau khi đã có bằng chứng provider chết (site lớn gỡ label = chết thật).
> Có **1 server PASS** là module đã đủ để bàn giao — server dự phòng là phần
> thêm, không phải điều kiện xong việc.

**Bài học JavTsunami (2026-09-27).** Site có 3 server embed từ một bảng `iframes`:

| host trong iframe | tên nút | nguồn phát |
|---|---|---|
| `turbovidhls.com/t/<id>` | Turbo | HLS (`data-hash`) hoặc MP4 (`urlPlay`) |
| `hicherri.com/e/<id>` | Hicherri | StreamHG — player **packer**, 3 CDN |
| `vide0.net/e/<id>` | Vide0 | DoodStream — 301 sang host đổi |

Ba sự thật phải biết **trước khi** viết code, cả ba đều lộ ra khi soi HTML thật:

1. **Server không phải lúc nào cũng có.** `category/jav-uncensored` trên chính
   site **không có** `turbovidhls` — chỉ còn hicherri + vide0. Lọc `/vidosik`
   chỉ theo server 1 thì **toàn bộ uncensored báo `stream_links`**. Suy ra:
   *đừng lọc cứng danh sách server; đưa hết server đã biết cách resolve vào
   menu, sắp xếp theo độ tin cậy, và luôn để chuỗi dự phòng.*
2. **Nhận diện server theo HOST, không theo thứ tự iframe.** Thứ tự iframe
   trong HTML đổi giữa các phim cùng site (`vide0` trước ở phim này, sau ở
   phim kia). Map theo vị trí là sai ngay lần phim thứ hai.
3. **Server "xong" vẫn có thể chết, và probe server-side có thể SAI.**
   DoodStream trả về URL `*.<rand>.cloudatacdn.com/...` nhưng URL đó **302 sang
   `*.dood.video`**, và trên máy đang chạy Lampac domain đó trỏ `127.0.0.1`
   (kiểm bằng DoH công cộng `https://dns.google/resolve?name=...&type=A`). Nếu
   vì thế mà thêm gate "probe link trước khi trả về" thì **hỏng đúng cái server
   duy nhất phát được**: user xác nhận app của họ vẫn phát DoodStream bình
   thường (khác đường mạng / resolver), còn probe từ máy server thì luôn thất
   bại. ⇒ **Đừng dùng kết quả probe server-side để chặn** link chỉ vì không tải
   được từ máy server; chỉ dùng nó để *xếp thứ tự ưu tiên* và để ghi log.
   Với CDN có token ngắn hạn thì hạ thời gian cache resolve xuống **1 phút**,
   đừng cache 10 phút — sẽ trả lại link đã chết.

**Mẫu code — ba tầng bắt buộc:**

- `Servers()`: lấy hết iframe, `Label` theo host, `OrderBy(Rank)`.
- `IsSupported(label)`: whitelist những server **đã có** `ResolveAsync` nhánh
  riêng; server lạ thì không đưa vào menu.
- `/video`: thử `srv` user chọn trước, **fail thì tự thú server còn lại** theo
  `Rank`, mỗi server một `sub-deadline` riêng. Host chết là chuyện thường
  ngày, đừng trả 503 khi còn server khác chưa thử.
- **`Rank` phải bám thực tế user quan sát, không mặc định "tên nghe uy tín".**
  JavTsunami ban đầu xếp `Turbo > Hicherri > Vide0` vì Hicherri có HLS ổn
  định hơn MP4; user test lại rồi báo "video cũ đều die, chỉ DoodStream phát
  được" (vì các phim cũ vốn không có Turbo, còn host StreamHG của chúng đã
  chết). Đổi thành `Turbo > Vide0 > Hicherri`. **Lắng nghe kết quả app để sửa
  thứ tự ưu tiên** — suy từ tên host là đoán mò.

**Probe nhiều host: SONG SONG, không tuần tự.** StreamHG có 3 master trên 3
host (`hls4` trên chính `hicherri.com`, `hls3` trên CDN `.cfd`, `hls2` trên
`.cdn-centaurus.com`) và chúng chết **không theo quy luật**. Probe tuần tự
3×3s × 2 lần = 18s rồi còn 503. `Task.WhenAll` một vòng + một vòng verify
playlist = **~9s**. Đây là nguyên tắc chung cho mọi host đa-CDN:

- vòng 1: probe **tất cả** master song song, marker `#EXTM3U`;
- vòng 2: probe **tất cả** playlist media của variant cao nhất song song,
  marker `#EXTINF` — vì `hls3` master 200 nhưng playlist 403 (biến thể thiếu
  token), không kiểm playlist thì tra ra link chết;
- lấy theo thứ tự ưu tiên đã sắp, đừng lấy kẻ nào về trước.

**Công thức giải mã (StreamHG packer, DoodStream, UPN/PP, Playmate, Turbo) đã tách
sang skill `lampac-deobfuscate`** — F1/F2/F4/F5/F6 kèm code và bẫy. Ở đây chỉ giữ
kiến trúc: `ResolveAsync` riêng cho mỗi server, `Rank` theo đo, probe song song,
`sub-deadline` từng server.

**Đừng để 1 server chết nuốt deadline của server sau.** Mỗi server một
`sub-deadline` (12s), cả chuỗi một deadline (20s), trong khi Lampa bỏ ở 30s.

**Đừng quên:** xong phần danh sách + 1 server là đủ giao, nhưng nếu site có
sẵn danh sách server trên trang detail thì lấy hết + dự phòng là **bắt buộc**,
vì "video không có server 1" là chuyện bình thường chứ không phải lỗi.

**Nếu host đích bị sinkhole (trỏ `127.0.0.1`) thì đừng bọc stream proxy.**
DoodStream: `https://<rand>.cloudatacdn.com/...` 302 tiếp sang `*.dood.video`,
mà host đó trỏ `127.0.0.1` — **cả public DNS cũng vậy** (hỏi DoH Cloudflare +
Google đều ra `127.0.0.1`), tức DoodStream tự sinkhole CDN của chính nó, không
phải blocker cục bộ. Khi `streamproxy = true`, byte chảy qua máy Lampac nên
proxy chết ở hop thứ 2 (400/0 byte) dù app mở được. Cách sửa: riêng nhánh đó
trả `Redirect(url_thô)` cho app tự tải bằng mạng máy người dùng. Không sửa được
thì báo user biết server đó chết, **đừng âm thầm để nó đứng đầu Rank**.

### 11c2. Player đa server: LAZY-RESOLVE (chuẩn SupJav 2026-10-07)

> **BẪY "resolve hết rồi mới trả":** SupJav `/vidosik` cũ resolve TUẦN TỰ từng
> server trước khi trả dict — VAS (15s location + 15s POST), VOE (8s),
> gateway (25s + fallback 15/25s) — popup mất **~11s**, app chờ mòn.
> JavGuru từng dính y hệt (20–30s, app timeout, popup không mở) và đã bỏ từ
> trước. **Không phải bản chất site — là sai kiến trúc.**

**Công thức chuẩn (module đa server nào cũng làm y hệt):**

1. **`/vidosik` chỉ liệt kê, KHÔNG resolve.** Fetch 1 trang detail + `Servers()`
   rồi suy kind từ label/tên gateway (biết ngay, không fetch):
   `ST=StreamTape→.mp4`, còn lại (VAS/VOE/FST/EVS…)→`.m3u8` (SupJav);
   Dood=mp4, Cloud/javhdz=HLS (JavHDToday); DD=mp4, JK/LU/SB=HLS (JavGuru).
   Server nào không suy được thì probe song song có deadline (JavGuru 6s,
   JavHDToday 4s), còn nhanh hơn resolve thật hàng chục lần.
2. **`/video` resolve ĐÚNG 1 server** user bấm (`srv`; giữ tương thích `q` cũ).
   Không fallback chain nếu server ra cùng 1 master (SupJav: bấm nút nào phát
   đúng nút đó, hỏng thì báo lỗi — fallback che lỗi nút hỏng).
   Hoặc fallback theo `Rank` nếu mỗi server là nguồn độc lập (JavGuru/JavTsunami).
3. **Cache resolve 10 phút** (`{mod}:stream:{uri}:{label}`) — lần bấm 2 ăn ngay.
4. **Warm-up nền server chậm** sau khi mở popup (`Task.Run` + `Task.WhenAll`,
   không `await`): Playwright 30s (VAS/VOE), SB/LU 6–15s. App cắt manifest sau
   ~10s nên không warm thì lần đầu vẫn timeout dù đã lazy.
5. **Cache danh sách server 15 phút** (`{mod}:servers:{uri}`) — popup lần 2
   không fetch lại detail.
6. **Đuôi URL trong `/vidosik` quyết định engine của player.** Lampa đọc đuôi
   URL TRƯỚC khi gọi: `.m3u8` → hls.js, `.mp4` → ExoPlayer/video tag. Vì vậy
   route `/video` phải tách theo đuôi (`/video.m3u8`, `/video.mp4`) và chọn
   đuôi từ **label server**, không từ kết quả resolve: Dood/ST → `.mp4`,
   HLS → `.m3u8`. Sai đuôi → app báo `manifestLoadError`, không phải lỗi mạng.
7. **Bấm là vào player ngay, load sau.** `/vidosik` chỉ 1 request trang detail
   (cache) rồi trả dict — không resolve, không probe, không warm-up chặn đường.
   Resolve chỉ xảy ra trong `/video` của đúng server user bấm. Đo được: TellyHD
   `/vidosik` cold **0.6s** / warm **0.02s**, resolve 1 server 1.4–2.9s sau khi
   player đã mở.

Kết quả SupJav: popup **11s → 0.34s** (mới) / **0.04s** (cache), play 2–4s
(ST 4.2s, EVS 2.7s, manifest thật 2 chất lượng).

### 11c2b. Nguồn HLS "bẩn": relay playlist qua module (TellyHD 2026-11-18)

Hai kiểu nguồn làm player/ffmpeg chết dù URL master trả 200:

1. **Segment đuôi lạ** — telly.xin trả segment MPEG-TS đặt tên `*.png` trên
   `watchonlinemovies.my`. ffmpeg từ chối: `... is not in allowed_segment_extensions`
   (`-extension_picky` bật mặc định) → `play.sh` FAIL trong khi hls.js vẫn chạy.
2. **Nhóm phụ đề trỏ PHP** — `#EXT-X-MEDIA:TYPE=SUBTITLES,...,URI=".../serve-vtt.php"`
   trả HTML: ffmpeg `parse_playlist error Invalid data found` và bỏ luôn master
   (probe ra `program,` rỗng), hls.js thì báo lỗi phụ đề.

Cách chữa (đã verify PASS trên TellyHD): module tự làm relay, không đẩy
playlist thô ra ngoài.

```
/tellyhd/hls.m3u8   ← mọi playlist (master + variant), Content-Type application/vnd.apple.mpegurl
/tellyhd/hls.ts     ← segment, luôn trả video/mp2t (đuôi chuẩn, bất kể tên gốc)
/tellyhd/hls.vtt    ← phụ đề (nếu giữ)
```

- Đóng gói URL gốc bằng base64url (`u=`) + referer (`r=`) trong query.
- Phân loại dòng: sau `#EXT-X-STREAM-INF` → `hls.m3u8`; chứa `.vtt`/`serve-vtt`
  → `hls.vtt`; còn lại → `hls.ts`. Đường dẫn tương đối thì resolve bằng
  `new Uri(basePlaylistUri, raw)`.
- **Bỏ hẳn** `#EXT-X-MEDIA` có `TYPE=SUBTITLES` + attribute `SUBTITLES="..."`
  khi URI phụ đề là PHP/không phải `.vtt` thật.
- Không dùng `/proxy/` cho segment: nó giữ nguyên đuôi + content-type gốc.

Verify bằng `play.sh` trên URL module (không phải URL gốc): phải ra
`codec: h264`, `decode: 5s đầu ✔ · 5s cuối ✔`.

### 11c2c. CDN chặn TLS fingerprint: relay KHÔNG cứu được, phải redirect ra client

tnmr.org (LuluStream) trả **403 với mọi tổ hợp header** của `HttpClient` .NET —
đã đo 12 tổ hợp (UA / UA+Referer / UA+Accept / UA+Referer+Accept / UA Android /
full browser header × HTTP/1.1 × HTTP/2) = **403 hết**, body 146B `text/html`,
trong khi `curl_cffi impersonate="chrome124"` trả 200. Đây là cổng TLS/HTTP2
fingerprint, không phải header.

⇒ Module **không thể** relay loại CDN này (relay = module tự fetch = 403 ở
playlist lẫn segment). Cách duy nhất còn lại: `/video` trả `Redirect(url_thô)`
để **player tự tải bằng TLS của nó** (Chrome/hls.js thường lọt, ExoPlayer tuỳ
máy). Đừng hứa "server này chắc phát"; nói rõ là hên xui.

Cách phân biệt nhanh với "CDN chỉ cần header đúng" (SupJav LUC, JavGuru LU):
thử 3 tổ hợp UA / UA+Referer / UA+Referer+Accept — nếu 403 cả 3 thì là
fingerprint, đừng bisect header nữa, đừng thử /proxy/.

**Trạng thái tnmr.org (2026-11-18):** đã chết thật. TellyHD thử redirect thẳng
ra CDN cho client tự tải → user test trên Opera vẫn không phát; cùng lúc
JavGuru **gỡ LU khỏi trang video**. ⇒ Đừng đưa LuluStream vào danh sách server;
giữ code parse (`LuluMaster`) nhưng lọc ở `/vidosik`, bật lại chỉ sau khi đo
lại thấy 200.

**Heuristic đáng dùng:** site lớn kiểu JavGuru tự ghi chú "post phim hand pick"
⇒ họ kiểm tra server sau mỗi lần post, nên **họ gỡ label nào thì label đó chết
thật**, mạnh hơn mọi phép đo local của mình. Thấy server mình đang giữ biến mất
khỏi trang detail của họ → kiểm tra lại nguồn của mình, đừng cố "chữa" bằng
header/relay.

**Áp dụng cho module đa server còn lại:** JavTsunami,
JavMoi — soi `/vidosik` nào còn `foreach` resolve thì chuyển sang công thức
này. PubJav (`ba4106e4` 2026-10-07), SupJav (`3032ff2d`), JavGuru,
JavHDToday, SexTb (`170c88d1`), JavCt (2026-10-09) đã lazy.

### 11c2d. Vidara (vidara.to) — server dự phòng, resolve thuần HTTP

Gặp ở nhánh JAV của TellyHD (`Vidara` nằm cạnh `Ultra Stream`, còn trang
phim Âu/Mỹ không có). Chuỗi 3 bước, không cần Chrome, không packer:

```text
embed  https://vidara.to/e/<CODE>
   → GET 302  → https://<host>/e/<FILECODE>
   → POST https://<host>/api/stream
          json {"filecode":"<FILECODE>","device":"web"}
          Referer: https://<host>/e/<FILECODE>   Origin: https://<host>
   → JSON {"streaming_url":"https://sNN-sNNNN.<cdn>/hls/<id>/index_1270x720.m3u8"}
```

- `Referer` của API **phải là trang embed của chính nó**, không phải trang phim.
- Master trả về là HLS chuẩn → đẩy qua relay `.m3u8/.ts` của module là phát được
  (TellyHD: `play.sh` PASS, h264 1270x720, decode 5s đầu + cuối ✔).
- Thời gian: ~4.6s cold (302 + POST), nên để trong `/video` chứ đừng đưa vào
  `/vidosik`.
- Nhận diện theo **label server** (`Vidara`/`VAS`), đừng đoán theo host embed.

### 11c3. Tool soi site mới: `Tools/MediaProbe` (2026-10-09)

Console `dotnet` tự chứa (không phụ thuộc lampac): cho URL detail/embed →
fetch → liệt kê ứng viên (iframe, `data-source`/`__pt`/`__pk`, `data-api`,
nút `data-id`, marker pass_md5/packer/robotlink/ajax) → thử resolver các họ
đã biết (Dood, StreamHg, UPN, Playmate, F4, Vidara, Streamtape) → in link.
Trang detail kiểu POST thì không resolve mà in hint làm module theo mẫu
JavCt/SexTb. Biết 8 họ (Dood, StreamHg, UPN, Playmate, F4, Vidara, Streamtape, StreamQQ). Chi tiết xem `Tools/MediaProbe/README.md`.


### 12. Soi server mới — dùng `eprobe`, đừng dựng chuỗi curl rời rạc

Tool `embed-probe.js` (`~/lampac-native/bin/embed-probe.js`, chạy bằng
`~/lampac-native/node-bin/node`, alias `eprobe`): nhận URL detail hoặc URL player,
tự đi hết chuỗi gateway → 302 → unpack packer → in `var links` / jwplayer file →
probe từng master (code/len/time, http2 rồi http1.1) → tải 1 segment đầu + đo tốc độ.

```bash
eprobe "https://jav.guru/1056004/ome-718-.../"   # liet ke server + iframe
eprobe "https://jav.guru/searcho/?xr=61333..."    # soi 1 server: links, variants, toc do seg
```

**Bốn thứ phải ghi ra khi soi một server mới** (chi tiết trong skill
`lampac-deobfuscate`, mục F1–F10 + template ghi công thức):

1. **Dạng link: mp4/HLS cố định hay đa dạng?** Đa dạng thì **phải đo ở `/vidosik`**,
   không đoán theo tên server — JavGuru TV trên 5 phim mẫu: 3 phim mp4, 2 phim HLS.
   Không có quy tắc tĩnh nào đúng.
2. **Header bắt buộc**: Referer/Origin/UA nào làm rơi `200 → 403`. Gọi thẳng URL
   upstream bằng curl với từng header riêng lẻ để tìm thủ phạm.
3. **Có cần giải mã không?** Packer, payload mã hoá, bảng tra chuỗi → sang skill
   `lampac-deobfuscate`. Đừng viết lại công thức ở đây.
4. **Tốc độ thật** để đặt `Rank` — đo `KB/s` từ segment đầu, không suy từ tên host.

Ba bẫy kiến trúc đã dính (đừng dính lại):

1. Vớt URL `.m3u8` absolute đầu tiên trong HTML là sai — với StreamHG đó là
   `hls2` trong khi `hls4` mới sống. **Ưu tiên `var links` theo đúng thứ tự player.**
2. `IsSbGateway` match sai param → cả nhánh SB tắt âm thầm, log vẫn `jsFile=ok`
   nên tưởng đúng. **Luôn log `sbLinks=N`** để thấy nhánh nào chạy.
3. App Lampa `manifestLoadTimeout` ~10s trong khi server resolve 6–15s → app cắt
   trước khi có 302 dù server vẫn resolve đúng. Chữa bằng cache resolve
   `hybridCache` 10 phút + warm-up server chậm trong `/vidosik` (`Task.WhenAll`,
   deadline 25s).
### 12b. Thứ tự server trong `/vidosik` = thứ tự player, PHẦN ĐẦU là mặc định

`/javguru/vidosik` trả dict 6 entry (`STREAM TV/JK/LU/SB/DD/VO`) và app Lampa
lấy **phần đầu** làm mức mặc định. Muốn đổi mặc định → sửa `Priority()` trong
`Controller`, không cần đụng `Service`:

```csharp
static int Priority(string label)   // 0 = tot nhat
{
    if (label.IndexOf("LU"...) >= 0) return 0;  // user: LU nhanh nhat -> mac dinh
    if (JavGuruTo.IsDdServer(label)) return 1;  // DoodStream: ben nhat
    if (label.IndexOf("TV"...) >= 0) return 2;  // gateway /searcho hay 520
    if (label.IndexOf("JK"...) >= 0) return 3;
    if (label.IndexOf("SB"...) >= 0) return 4;  // ~26KB/s, khong tua duoc
    return 5;                                   // VO: CHUA lam -> LUON cuoi
}
```

Bốn điểm học được:

1. **Thứ tự do user quan sát, không do tên host.** "LU nhanh nhất, DD bền nhất,
   VO chưa làm" là dữ liệu từ app thật; không tự suy từ tên máy chủ (xem 11c).
2. **`/video` chuyển sang chuỗi dự phòng** (cấu trúc như JavTsunami, mục 11c):
   thử `srv` người dùng bấm trước → chết thì tự thử phần còn lại theo đúng
   `Priority`, mỗi server `sub-deadline` 12s, tổng 26s (Lampa bỏ ở 30s).
   - **Chỉ fallback cùng dạng (kind)** — app đã chọn player theo đuôi URL
     (`video.mp4` vs `video.m3u8`); trả nguồn khác dạng là "no EXTM3U delimiter".
   - Kind lấy từ cache `/vidosik` đã đo (`javguru:kind:{uri}:{label}`, 15 phút),
     thiếu thì suy từ `ServerKind(gateway)` — không fetch thêm (tiết kiệm 4–6s).
   - Server chưa làm vẫn để trong menu: bấm vào → 0 stream → rơi sang LU
     (~1.6s), tốt hơn che đi làm user tưởng server bị bỏ sót.
3. **Warm-up phải `Task.WhenAll`**, không `foreach`: 2 server × 25s tuần tự =
   50s mới xong popup. Giữ 2 server chậm (LU mặc định + SB) ủ song song.
4. **Cache 15 phút của `DetailServersAsync` + `Staticache` sống qua restart** —
   đổi `Priority` mà `/vidosik` vẫn ra thứ tự cũ là cache đĩa, không phải code
   không chạy:

```bash
lampac nstop
rm -rf ~/lampac-run/cache/static ~/lampac-run/cache/fdb
lampac nstart
```

### 13. App chọn player theo ĐUÔI URL — mp4 đừng đi qua route `.m3u8`

Đây là lý do `VidNest`/`VixSrc` phải chèn `"hls_type":"hlsjs"` vào JSON
play-data. Xem `SISI/plugins/sisi.js` và `Online/plugin.js`:

```js
function applyHlsType(data) {
  if (!data || data.hls_type) return;
  var url = data.url;
  if (typeof url === 'string' && /\.m3u8?(?:$|[?#])/i.test(url)) data.hls_type = 'hlsjs';
}
```

`url` lấy từ `qualityDefault(qualitys)` — tức dict `/vidosik` trả về. Không
có `.m3u8` thì app **không** coi là HLS (chính vì vậy module proxy URL phải
tự chèn `hls_type`). Hệ quả: **nguồn mp4 phát ra URL đuôi `.m3u8` sẽ bị
hls.js cắn → log `no EXTM3U delimiter` + `manifestParsingError`**, dễ tưởng
là link chết/định dạng hỏng.

Cách làm đúng (mẫu JavTsunami):

1. `/vidosik` đo dạng thức từng server **song song** (`Task.WhenAll`,
   deadline ~6s) rồi phát URL theo dạng: `video.mp4` cho mp4, `video.m3u8`
   cho HLS. Dạng biết từ host thì trả ngay (DoodStream=mp4, StreamHG=HLS),
   chỉ server "đa dạng" (Turbo: HLS 2/3, MP4 1/3) mới cần fetch player.
2. Lưu dạng đã đo vào cache server (`JavTsunamiServer.Kind`) để `/video`
   khỏi đo lại.
3. `/video` **không fallback chéo dạng**. Trả mp4 qua route `.m3u8` chắc
   chắn hỏng; `OnError("stream_links")` (503) rõ ràng hơn một lỗi định
   dạng khiến user tưởng module hỏng.
4. Route phải khai báo **cả hai**: `[Route("x/video.mp4")]` +
   `[Route("x/video.m3u8")]`.

