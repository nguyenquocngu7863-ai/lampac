## F21. JavQuick — AES-128-CTR, key hardcode trong `decryptor.wasm`, counter reset mỗi 6 MB

**Nhận diện:** detail page có `<video id="video-player" ... data-id="XXXX">` + nút play; JS bundle Vite
nạp động `player-*.js` → `fetch('/watch?token='+data-id)` → text trả về; trang cũng nạp
`/decryptor.wasm` + `/scripts/assets/stream-worker-*.js` + `player.abyssplayer`-style `MSEPlayer`
(class `EncryptedHFPlayer`). Payload có dạng `ticket|iv|url1|url2|...` (nhiều part) **hoặc** trả
thẳng 1 URL `https://...mp4` (không mã hoá).

**Ví dụ thật:**
- `https://javquick.com/movie/HYCOioYnj/abf-396-i-ll-cum-to-airi-suzumura-s-face`
- `/watch?token=R2C2jlza` → `AAABoa7S9...x0aEX|35VuD9l8e8PIiumi|https://stream.lhhuczbbbuc.cfd/stream?token=...|https://stream.lhhuczbbbuc.cfd/stream?token=...`

**Chuỗi resolve:**

1) `GET <detail>` → `data-id` (regex `id="video-player"[^>]*?data-id="([A-Za-z0-9_-]+)"`).
2) `GET https://javquick.com/watch?token=<data-id>` (Referer = trang detail) → text thô.
   - bắt đầu bằng `http` → **URL mp4 plaintext**, không cần giải mã (đã đo: `Content-Range
     bytes 0-255/2188949598`, magic `ftypisom`). Trả nguyên URL cho proxy.
   - ngược lại: split `|` → phần trước `http` đầu tiên = `[ticket, iv]` (iv **16 ký tự ASCII**),
     phần sau = danh sách part. (Bản thân `ticket` không cần dùng: `init_session()` không ticket
     vẫn cho ra đúng keystream; ticket chỉ là kiểm tra hạn dùng.)
3) File logic = nối các part theo thứ tự. **Size từng part lấy bằng `Range: bytes=0-0` →
   `Content-Range: bytes 0-0/<total>`** (part đầu đúng bằng `0x78000000` = 2013265920 = chunk size
   hardcode trong wasm; các part sau là phần dư).
4) Giải mã từng byte: `plain = cipher XOR keystream`, keystream sinh bằng **AES-128-ECB encrypt**
   trên counter 128-bit big-endian:

```
key        = ASCII "7ExuG3hz8CGdVZ5s"      // hằng số, đo tại offset 29580 của decryptor.wasm
counter    = IV + ((localOffset % 6291456) / 16)      // IV = 16 ký tự ASCII của field iv
             ^ reset về IV mỗi 6 MB (6291456 B), tính theo offset TRONG PART
```
   Trong mỗi block 6 MB, các block 16 byte liên tiếp dùng counter +1 (stream AES-CTR chuẩn).

```csharp
// Service.cs — hằng số
public static readonly byte[] EncKey = Encoding.ASCII.GetBytes("7ExuG3hz8CGdVZ5s");
public const long BlockSize = 6291456L;

// XOR buffer tai vi tri `off` (offset trong part) bang counter-block big-endian
long abs = off + i;                                  // i = chi so trong buffer
int inKs = (int)(abs % 16);
Buffer.BlockCopy(ivBytes, 0, ctr, 0, 16);
AddCounter(ctr, (abs % BlockSize) / 16);
ecb.TransformBlock(ctr, 0, 16, ks, 0);               // AES-128-ECB, Padding=None
for (int j = 0; j < take; j++) buf[i + j] ^= ks[inKs + j];
```

**Hằng số đã đo:**
| thứ | giá trị | kết quả đo |
|---|---|---|
| AES key trong `decryptor.wasm` | ASCII `7ExuG3hz8CGdVZ5s` (offset 29580) | brute 741687 cửa sổ 16 B, đúng **1** hit; ks0 = AES(key, iv) khớp 4096/4096 block đầu |
| counter layout | 128-bit big-endian, base = IV ASCII | `BE ok 4096/4096`, `LE ok 1/4096` |
| mốc reset keystream | **6291456** = 6 MB | ks(6291456)==ks(0), ks(12582912)==ks(0), ks(100000000)==AES(iv+351760) với `(100000000 % 6291456)/16 = 351760` |
| ghép part | part1 = `0x78000000` = 320 × 6 MB | `stco maxOff 2610318444 ≈ part1+part2 = 2610318815`; ffmpeg decode liền mạch ở seam |
| `/watch` trả URL trực tiếp | có (movie khác nhau) | PIYO-241 trả `wowzqcwoeua.cfd/vs/<tok>.mp4`, plaintext mp4 2188949598 B |

**Verify đã chạy (2026-11-06):** `ffmpeg -i '<lampac>/javquick/video.mp4?uri=...'` decode sạch
(rc=0, không warning) ở `-t 5`, `-ss 1200`, `-ss 3150` (đúng seam), `-ss 3160`, `-sseof -6`;
`ffprobe` đọc `duration=4093.5895 size=2610318815` khớp moov.

**Bẫy:**
1. **Đừng lấy `parts[0]` làm iv.** Thứ tự là `ticket|iv|urls`; nếu nhầm (dùng ticket làm
   fileHash) `init_session_with_ticket` vẫn trả session ≠ 0 nhưng **giải ra rác hoàn toàn** —
   kiểm tra bằng magic `ftyp` ở offset 0.
2. **`decrypt_slice_in_place` reset keystream mỗi 6 MB** (không phải CTR liên tục toàn file).
   Nếu dùng counter = `offset/16` toàn file thì 6 MB đầu đúng, các block sau **rác** — mà rác
   video thì không nhìn ra bằng mắt (mdat cũng trông ngẫu nhiên). Phải verify bằng ffmpeg hoặc
   bằng wasm làm oracle (`init_session(fh)` → `decrypt_slice_in_place` trên buffer 0 → keystream).
3. Có **2 kiểu** /watch trả về (plaintext mp4 vs payload mã hoá) — module phải rẽ nhánh, không
   giả định luôn mã hoá.
4. Nút "1"/"2" trên trang detail là **2 bản encode khác nhau của cùng phim** (4093.6 s, 2.4 GB vs
   2.6 GB), không phải 2 nửa — mỗi nút là 1 trang riêng có `data-id` riêng.
5. Muốn tra nhanh không cần mạng: instantiate wasm bằng Node → `init_session(<iv>|<urls>)` rồi
   `decrypt_slice_in_place(pos, ptrZeroed, n)` → chính là keystream.

**Đã dùng ở:** `Modules/Adult/JavQuick` (Service.cs + Controller.cs).
