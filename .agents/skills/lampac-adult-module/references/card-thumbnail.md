# Thumbnail card — luật 3 trường (SISI)

Mỗi card phim trong SISI chỉ chở được **3 trường chữ**, và cả 3 phải **lấy từ web**.
Không chế ra, không bỏ sót.

## 1. Hợp đồng 3 slot

| slot | nguồn hợp lệ trên site | web không có thì |
|---|---|---|
| `name` | tiêu đề của card (thẻ `<a title>` / `img alt` / heading) | gần như luôn có — thiếu là lỗi parse |
| `time` | **①** badge thời lượng (`duration`, `itemprop="duration" content="PT…"`) → **②** không có thì một nhãn site in trên card → **③** không có thì `null` | `null` |
| `quality` | nhãn chất lượng site in ra (`HD`, `4K`, `is-4k`, `is-hd`, `video-item-resolution`) | `null` |

Không có slot thứ 4. `country`, `năm`, `lượt xem`, `diễn viên` **không** phải slot —
muốn hiện thì phải hi sinh 1 trong 3 (thường là nhét vào `quality`), và phải nói rõ
với user rằng đã đánh đổi.

## 2. Ba luật con

- **Không bịa.** Cấm hằng số và nhãn tự nghĩ: `quality = "HD"` khi site không in gì,
  `time = "N/A"`, `"PHIM MỚI"`, `"FULL"`, chất lượng đoán theo tên domain.
  Biến khởi tạo `string time = "";` rồi gán sau **không** phải bịa — chỉ tính giá trị
  cuối cùng ghi vào `PlaylistItem`.
- **Không bỏ sót.** Site in thời lượng/chất lượng trên card list mà regex module không
  bắt = lỗi. Không được vin "khó parse" để bỏ. Nếu site chỉ in ở trang detail thì
  list để `null` là đúng, không được kéo detail về cho list (phá cache + N+1 request).
- **Suy ra từ dữ liệu site = được phép.** Đây là *dịch*, không phải *chế*:
  - `Xhamster`: `video.isUHD` → `"HD"`
  - `VnChich`: `duration` (giây) → `"mm:ss"`
  - `Po85`: class `is-4k` / `is-2k` / `is-hd` → `4K` / `2K` / `HD`
  - `Po85`: `Regex.Replace(time, "<[^>]+>", "")` — bóc thẻ trong chuỗi site trả

  Điều kiện: mọi ký tự xuất ra phải truy được về một field/element của site.
  Nếu phải *đoán* (site không nói) thì là bịa.

### 2.1. `time`: ưu tiên thời lượng, thiếu thì lấy **MỘT** nhãn (không nối, không bỏ trống)

Thứ tự cố định, dừng ở cái đầu tiên có:

1. **duration** site in trên card (`duration`, `video-item__duration`, `mm:ss`, `PT…`)
2. **một nhãn** site in trên card — nhãn **đầu tiên**, như `ribbon` (`Không Che`,
   `Vietsub`, `Uncensored Leak`) hoặc `.item__labels`
3. cả hai đều không có → `time = null`

**Một giá trị, không nối nhiều nhãn.** Lý do là hình thức, đã đo bằng Chrome thật:

- Badge `.card__quality` chỉ chịu ~1 dòng, nằm góc trái poster.
- Nối `"A · B"` → chuỗi dài, tràn hết chiều ngang poster.
- Nối bằng **ký tự xuống dòng** → **vô dụng**: `loader.js` gán `h.innerText = m`,
  `.card__quality` không có `white-space: pre*` ⇒ xuống dòng bị gộp thành **dấu cách**.
  Test trên `SexNetVc`: badge ra `KHÔNG CHE UNCENSORED LEAK` trên 1 dòng, tràn khung.
- `text-transform: uppercase` của Lampac còn làm mất dấu tiếng Việt
  (`Không Che` → `KHÔNG CHE`) — hiển thị, không phải lỗi dữ liệu.

Nhãn **thứ hai trở đi bỏ** — nó là thể loại, đã có ở chip dòng 1 và popup `/genres`.
Đây **không phải** "bỏ sót": bỏ sót là site in duration/chất lượng mà không parse.

Muốn hiện 2 nhãn 2 dòng thật thì phải sửa **CSS SISI** (`sisi-restyle.js`:
`white-space: pre-line !important`), không phải việc của module.

Đã kiểm chứng: `Modules/Adult/SexNetVc` — site in 0 duration ⇒ `time` = `Không Che`,
badge 1 dòng gọn; card không ribbon ⇒ `time: null`.

## 3. Hợp đồng kỹ thuật

- Model: `Shared/Models/SISI/Base/PlaylistItem.cs` — `name`, `time`, `quality`,
  `picture`, `preview`, `model{name,uri}`, `qualitys`, `bookmark`.
- Serialize: `Shared/Controllers/BaseSisiController.cs` (~L399–470), mỗi field ghi
  khi `!= null`. `null` = không có key trong JSON.
- Client (`SISI/plugins/sisi.js`): `fixList()` chỉ là **fallback** —
  `if (!a.quality && a.time) a.quality = a.time;`
- Client (`Core/wwwroot/sisi/loader.js`) chỉ vẽ **một** badge:
  `var m = e.quality || e.release_quality;` → `.card__quality` (góc trái dưới).
  Không có `card__time`, không có slot ribbon riêng.
- `NextHUB` (module gốc) có slot `quality` riêng trong YAML site
  (`Controllers/ListController.cs` L323–324: `duration` → `time`, `quality` → `quality`).
  File gốc nhét cả like/rating vào `quality` (`batsa.yaml`, `film-adult.yaml`) —
  nên `quality` không bắt buộc là độ phân giải.

## 4. Checklist khi làm module mới

1. Đo site: `grep -c duration`, `grep -c "is-hd\|is-4k"` trên 1 trang list thật.
2. Site có duration → parse duration vào `time`.
3. Site không có duration nhưng in nhãn trên card → **một nhãn đầu** vào `time`.
4. Site không có cả hai → `time: null`, `quality: null`, card chỉ `name` + ảnh.
5. Xác nhận bằng UI thật (Chrome headful), không chỉ nhìn JSON —
   badge dài/tràn chỉ thấy khi render.

