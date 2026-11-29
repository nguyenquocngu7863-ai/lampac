## F20. Abyss (player.abyssplayer.com) — mp4 CDN, 64 KB đầu mã hoá AES-256-CTR

**Nhận diện:** link server trên site là `data-server-type="abyss"` với
`data-server-url="https://player.abyssplayer.com/<slug>"` (8 ký tự). Trang player **không** chứa
link stream nào đọc được trực tiếp — chỉ một dòng:

```js
const datas = "<base64>";
```

**Ví dụ thật:** `https://player.abyssplayer.com/VjDOR3ZMo`, `https://player.abyssplayer.com/1mW5JiTtw`
(site nguồn: vietmup.lol)

**Ba lớp, đừng lẫn:**

| lớp | mã hoá | key |
|---|---|---|
| 1. `datas` (base64) | JSON thường, chỉ base64 | — |
| 2. field `media` trong JSON | **AES-256-CTR** | `ASCII(md5hex(user_id + ":" + slug + ":" + md5_id))` |
| 3. file mp4 trên CDN | **AES-256-CTR, CHỈ 64 KB đầu** | `ASCII(md5hex(segment cuối của path))` |

**Chuỗi resolve:**

1) `GET https://player.abyssplayer.com/<code>` → regex `const\s+datas\s*=\s*"([^"]+)"` → base64
   giải ra object:

```json
{"slug":"...","md5_id":...,"user_id":...,"media":"<chuỗi đã mã hoá>"}
```

2) Giải `media`:
   - `keyHex = md5hex($"{user_id}:{slug}:{md5_id}")` (hex thường, 32 ký tự)
   - `key = ASCII(keyHex)` — **32 byte** → AES-256
   - `counter/IV = ASCII(keyHex[0..16])` — 16 ký tự đầu của **chuỗi hex**, không phải bytes của key
   - plaintext = `AES-256-CTR-decrypt(base64→latin1 bytes của media)`

   Kết quả là JSON:

```json
{"mp4":{"sources":[{"label":"1080p","res_id":5,"size":81779427,"codec":"h264",
  "path":"e/a/0/ffc40eb89d9a8d8b3038b41ff1835.81779427.5","url":"https://8oekkfci14.sssrr.org"}],
  "domains":["..."],
  "fristDatas":[{"res_id":5,"size":81779427,
    "url":"https://uy8tgkg18.sssrr.org/6/1/f/f4446bc002c881f617e5f0a6cd393.81779427.5.fd",
    "partSize":6291456}]}}
```

3) URL file thật = `source.url` + `/` + `source.path` (chọn `size` lớn nhất = 1080p).
   Header khi tải: `Range: bytes=...`, `Referer: https://player.abyssplayer.com/`,
   `Origin: https://player.abyssplayer.com`, UA Chrome. Domain CDN xoay (`*.sssrr.org`).

4) Giải file:
   - `keyHex = md5hex(lastPathSegment)` — **cả tên file kèm size và res_id**, ví dụ
     `ffc40eb89d9a8d8b3038b41ff1835.81779427.5` (không phải chỉ phần hash!)
   - `key = ASCII(keyHex)`, `IV = ASCII(keyHex[0..16])`, giống hệt media JSON
   - **chỉ XOR 65536 byte đầu**; từ offset 65536 trở đi là **plaintext**, trả nguyên

```csharp
const long EncPrefix = 65536;

static async Task<StreamInfo> Resolve(string html)
{
    var m = Regex.Match(html, "const\\s+datas\\s*=\\s*\"([^\"]+)\"");
    string raw = Encoding.Latin1.GetString(Convert.FromBase64String(m.Groups[1].Value));
    using var doc = JsonDocument.Parse(raw);
    var r = doc.RootElement;

    string slug = r.GetProperty("slug").GetString();
    long md5id  = r.GetProperty("md5_id").GetInt64();
    long uid    = r.GetProperty("user_id").GetInt64();
    byte[] mkey = Encoding.ASCII.GetBytes(Md5Hex($"{uid}:{slug}:{md5id}"));

    byte[] plain = CtrXor(mkey, 0, Encoding.Latin1.GetBytes(r.GetProperty("media").GetString()));
    using var md = JsonDocument.Parse(plain);

    // chọn source size lớn nhất
    var s = best;
    string url = s.GetProperty("url").GetString().TrimEnd('/') + "/"
               + s.GetProperty("path").GetString().TrimStart('/');
    string keyHex = Md5Hex(url.Substring(url.LastIndexOf('/') + 1)); // segment cuối
    return new StreamInfo { url = url, keyHex = keyHex };
}

// StreamAsync: đọc Range từ upstream, XOR (ki - start) với điều kiện ki < 65536
```

**Hằng số đã đo** (2026-11, 3 file khác nhau):

| thứ | giá trị | kết quả đo |
|---|---|---|
| key `media` | `ASCII(md5hex("user_id:slug:md5_id"))` | 3/3 giải ra JSON hợp lệ |
| key file CDN | `ASCII(md5hex(segment cuối path))` | 3/3 |
| vùng mã hoá file | **đúng 64 KB đầu** (`bytes 0..65535`) | 3/3 khớp bytes với file `.fd` |
| `partSize` trong `fristDatas` | 6291456 / 4194304 | **không liên quan** vùng mã hoá |
| `size` trong `fristDatas` | = size video | chỉ để biết tổng |

**Bẫy (đã dính hết, đọc kỹ):**

1. **Đừng tìm biên theo box (`moov`/`trak`/walk box).** Byte 65536..83900 trên file thật là
   plaintext **giữa** bảng `stsz`, nên khi giải mã "cả moov" rồi đi theo box thì chuỗi box vẫn
   liền mạch một đoạn — ra 79989 / 67300 / 83900 cho 3 file, **cả ba đều sai**. Header `moov`
   vẫn parse được (player hiện đúng duration/resolution) nhưng sample table sau biên bị XOR
   thêm lần nữa → `PTS/DTS` rác (`dts=-2146652039`) → ffmpeg báo
   `invalid dropping st:0` / `DEMUXER SEEK FAILED`, hình ra nhiễu.
   **Triệu chứng đặc trưng:** audio giải mã ổn, video gần như 0 frame.
2. **Đừng tin "ctr liên tục".** Counter **reset về 0** ở đầu file; server seek counter theo
   `Range` nên `bytes=100000-` vẫn phải XOR byte đầu tiên bằng keystream **offset 0 của range**,
   không phải offset 100000. Proxy phải tự tính `offset = vị trí byte trong file`.
3. **Chỉ tin ground truth, không tin "parse được".** Cách chốt: tải `fristDatas[].url` (file `.fd`)
   rồi so **từng byte** với output của proxy. `.fd` khác file chính **đúng ở 64 KB đầu** (vì nó
   mã hoá bằng key của chính nó, có `.fd` trong tên) — phần sau giống hệt nhau. Chỗ đầu tiên
   lệch chính là biên.
4. **File `.fd` là decoy-ish:** nó là **bản đầy đủ** (6291456 B) nhưng nếu giải mã `.fd` rồi đi
   theo box cũng gãy y như trên — đừng lấy nó làm "bản đúng" để suy ra biên.
5. **`elst` của track video** (`version=0, segment_duration=0x60a9e`, `media_time=0x40000`) trông
   như nguồn gây DTS rác — **không phải**. Nó đúng; sửa byte rồi mới hết lỗi.
6. **Cache key phải có version** (`vietmup:abyss:v3:`) và dùng `inmemory: true`. Bản deploy đầu
   ghi `headerEnd` sai vào **file cache**, sửa code mà app vẫn chạy số cũ → tưởng code không ăn.
7. `partSize=0` trong `sources` là bình thường; không phải file bị chia part.

**Verify bắt buộc (đủ 3 bước):**

```bash
# 1. proxy trả đúng size + 206
curl -sI -H "Range: bytes=0-7" "$PROXY" | grep -i "content-range"

# 2. tải full rồi decode — KHÔNG được có dòng lỗi nào
ffmpeg -v warning -i file.mp4 -frames:v 30 -f framemd5 - 2>err.txt >md5.txt
grep -c '^0,' md5.txt   # phải = 30
wc -c < err.txt         # phải = 0

# 3. seek qua HTTP (đây mới là thứ app gọi)
ffmpeg -v warning -ss 300 -i "$PROXY" -frames:v 20 -f framemd5 -
```

**Đã dùng ở:** `Modules/Adult/Vietmup` (`Abyss.cs`, route `/vietmup/abyss?p=<playerUrl>`),
server "Abyss" trên vietmup.lol. Link giữ dạng `"abyss|" + url` trong danh sách server để
`/vietmup/video` biết redirect sang route proxy thay vì `HostStreamProxy`.
