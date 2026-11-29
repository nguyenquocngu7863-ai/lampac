## F22. Sxyprn / YourPorn (`www.sxyprn.com`) — path `/cdn/…vid` không phải URL thật, `getvsrc()` trong `/js/main2.js`

Site: `https://www.sxyprn.com` (brand "SexyPorn", ThePornDude gọi SxyPrn/YourPorn).
Nhóm: HTML server-rendered, **không cần Chrome**, không Cloudflare challenge cho curl_cffi.

### 1. Dạng dữ liệu trong trang post

```html
<span style='display:none' class='vidsnfo'
      data-vnfo='{"6b081e3576dc2":"/cdn/c7/<dir>/<sig1>/<exp>/<sig2>/<file>.vid"}'></span>
```

`data-vnfo` là JSON `{postId: path}` (combo post có nhiều khoá). **GET thẳng path đó → 404**
(đo 2026-11-27). Path được ký lại **mỗi lần tải trang** (tải 2 lần ra `dir`/`sig` khác nhau),
nên phải tính từ HTML vừa fetch, không lưu path cũ.

### 2. Biến đổi (`getvsrc`, `/js/main2.js`)

```js
function ssut51(arg){                    // tong cac CHU SO trong chuoi
  var str = arg.replace(/[^0-9]/g,''), sut = 0;
  for (var i=0;i<str.length;i++) sut += parseInt(str.charAt(i),10);
  return sut;
}
function boo(ss, es){
  var b = btoa(ss + "-" + window.location.host + "-" + es);
  return b.replace(/\+/g,'-').replace(/\//g,'_').replace(/=/g,'.');
}
function preda(arg){ arg[5] -= parseInt(ssut51(arg[6])) + parseInt(ssut51(arg[7])); return arg; }

var tmp = src.split("/");
tmp[1] += "8" + "/" + boo(ssut51(tmp[6]), ssut51(tmp[7]));  // "cdn" -> "cdn8/<b64>"
tmp = preda(tmp);                                          // exp -= sum(sig1)+sum(sig2)
var src = tmp.join("/");
```

Kết quả C# (đã dùng trong `Modules/Adult/Sxyprn/Service.cs`):

```csharp
string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(
    $"{sum(t[6])}-www.sxyprn.com-{sum(t[7])}"))
    .Replace('+','-').Replace('/','_').Replace('=','.');
t[1] = t[1] + "8/" + b64;
t[5] = (int.Parse(t[5]) - sum(t[6]) - sum(t[7])).ToString();
url = SiteHost + string.Join("/", t);
```

### 3. Kiểm chứng

`/cdn8/…vid` trả **302** → `https://c7.trafficdeposit.com/vidi/<dir>/<sig>/<exp>/<num>/<postId>.vid`
→ MP4 progressive, `Accept-Ranges: bytes`, `Content-Type: video/mp4`.
**Không cần Referer, không cần cookie, không IP-bound** (đo Range 0-1023 không Referer → `206`).
VD thật: 1.95 GB, `ffprobe` → h264 1280x720 + aac 7307 s; `ffmpeg -ss 7200` decode OK.

### 4. Bẫy khác của site (2026-11-27)

- Trang chủ `/` chỉ ~100 post và **không phân trang**: `?p=2` và `?page=60` trả cùng pool
  (83–100% trùng) — đừng dùng `pg` trên home.
- Listing phân trang thật: `/<Tag>.html?page=<offset>` với **offset bước 30**, `sm=latest|trending|views|orgasmic`.
  `/All.html` = 8881 video (dùng làm feed chính). `/popular/top-pop.html`, `/popular/top-viewed.html` chỉ 1 trang.
- `<a href='/post/…html'>` không đủ để nhận item: post "EXTERNAL LINK" (chỉ có link ngoài) có
  `duration_small` = `EXTERNAL LINK` → phải lọc theo `HH:MM:SS`.
- `duration_small` có attribute chứa `>` (`title='s10->c7'`) → regex `[^>]*>` cắt sai; phải cắt
  từ `duration_small` tới `</span>` rồi lấy text sau dấu `>` cuối.
- Search: `POST /php/livesearch.php` body `uid=&aid=all&key=<k>&c=ls7` → JSON
  `{searches:[{title,link}], blogs:[...]}` — `blogs` **không có ảnh/thời lượng**; dùng
  `searches[0].link` (trang tag) làm kết quả tìm kiếm thật.
