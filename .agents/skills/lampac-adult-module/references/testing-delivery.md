# Kiểm thử runtime và tiêu chí bàn giao (§10–11b, 11d2)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.

### 10. Kiểm thử runtime

1. Xác định cơ chế sync từ `run-lampac.sh` hoặc cấu hình hiện tại; không đoán port và không sửa launcher nếu không cần.
2. Copy/build module vào runtime bằng cơ chế có sẵn, rồi kiểm tra module directory có đủ `manifest.json` và các file dynamic.
3. **Sau khi đổi URL/parser, xoá cache trước khi kết luận** — `InvokeCacheResult` ghi xuống đĩa và
   tồn tại qua cả lần restart:
   ```bash
   lampac nstop
   rm -rf ~/lampac-run/cache/static ~/lampac-run/cache/fdb
   lampac nstart
   ```
4. Kiểm tra route index trả playlist hợp lệ, route video trả link/proxy hợp lệ và module xuất hiện trong menu/init.
4. Với phân trang, gọi `?pg=1..5` và **so sánh tập slug giữa các trang**; trùng nhau nghĩa là còn khối lặp hoặc sai URL phân trang.
5. Với danh mục, so sánh tập slug với trang chủ để chắc danh mục thực sự lọc.
6. Với player HLS, kiểm tra `playlist` không chứa URL upstream/token, rồi tải thử segment ở đầu, giữa và cuối; gửi thêm request `Range` để xác nhận seek hoạt động.
7. Kiểm tra log không có exception, request loop, `401/403` lặp lại hoặc URL sai domain.
8. Nếu module đã tồn tại trong source nhưng chưa load runtime, báo riêng trạng thái source và runtime; không tuyên bố hoàn tất nếu chưa xác nhận route thực tế.

### 11. Quy tắc test — suy luận trước, deploy sau, user test thật

Nguyên tắc: **curl không thay được app.** curl chỉ chứng minh HTTP 200/206;
hls.js của Lampa (ABR, level switch, timeout, parse playlist 300–700KB) không
thể mô phỏng bằng curl. Chạy 16 vòng test nhiều video vẫn 200 mà app vẫn lỗi
là chuyện bình thường — test đó là test thừa.

**Cấm:**

- Quét hàng loạt video (vidosik → playlist → segment cho N phim) rồi tuyên bố
  "playback OK". Kiểm tra `206` + `#EXTM3U` không phải kiểm thử playback.
- Lặp lại cùng một dạng test sau khi đã có bằng chứng đủ. Test lặp chỉ để
  trấn an, không tạo thêm thông tin.
- Test nặng trên Termux: spawn nhiều process/curl song song gây LMK kill,
  kết quả méo. Đo RAM trước khi test nếu nghi ngờ.

**Được phép (tối thiểu, 1 lần cho mỗi endpoint sau deploy):**

- Deploy check: `lampac nstop → nstart` rồi grep
  `compilation <Module>|loaded module: <Module>|error CS` trong
  `~/lampac-native/lampac-native.log`. Log bị truncate mỗi restart nên grep ngay.
- Smoke check: 1 request `/<module>` (200 + list có item), 1 request vidosik
  video mới (chưa cache) xem có links không. Dừng ở đó.
- Player check bằng **`play.sh`** — 1 phim, 1 nguồn (không quét N phim):

  ```bash
  ~/lampac-native/play.sh 'http://127.0.0.1:9118/<mod>/video.m3u8?uri=<uri detail>'
  ```

  `[OK ]` + dòng `segment đầu OK 206` = stream bóc ra phát được. Đây **không** thay
  lần bấm thử trên app (hls.js/ABR không mô phỏng được), nhưng chặn được 90% lỗi
  "m3u8 rỗng / trả HTML / segment 403" trước khi làm phiền user.
- Parser check: chạy trên **fixture đã lưu** (file local), không quét site live.

**Khi app báo lỗi mới (ảnh chụp log player):**

1. Đọc log app trước: dòng `play url`, `hls_type`, `hlsjs support`, câu lỗi chính
   xác (`no supported source` / `no EXTM3U delimiter` / `Found no media in msn N`).
   Mỗi câu lỗi ánh xạ một nguyên nhân khác nhau, không đoán chung chung.
2. Đối chiếu với source Lampac local (`Core/Middlewares/ProxyAPI*.cs`,
   `Shared/Services/ProxyLink.cs`, `BaseController.cs`) — đọc code thật, không
   suy diễn từ tên lỗi.
3. Lấy đúng 1 response mẫu liên quan (master/variant/segment) qua proxy để xác
   nhận hình dạng dữ liệu (levels hay media, số frag, EXT-X-KEY).
4. Đưa ra giả thuyết duy nhất phù hợp nhất → sửa code → deploy → **user test
   trực tiếp trên Lampac**. Không vòng lặp "test thêm cho chắc".

Nhớ `hybridCache`/`InvokeCacheResult` sống qua restart: sau deploy phải test
bằng video chưa từng resolve, hoặc xoá `~/lampac-run/cache/static` +
`~/lampac-run/cache/fdb` trước khi kết luận.

### 11b. Tiêu chí bàn giao — hoàn chỉnh phần danh sách, player 80% là đủ giao

**Điều kiện xong (bàn giao được, không cần test thêm):**

- **Home + search + category + phân trang phải chạy thật** — đây là phần
  quyết định module "hoàn chỉnh". Mỗi route trả list đúng số item, slug
  không lặp giữa các trang, danh mục thật sự lọc. Thiếu phần này thì chưa
  được bàn giao dù player có chạy.
- **Player chỉ cần chạy được ~1 server chính, resolve trả 302 + playlist
  hợp lệ** là đủ để giao. Không chờ đủ mọi server. Trước khi giao, chạy `play.sh`
  1 lần để chắc không phải "m3u8 rỗng mà vẫn 200".
- Deploy check xanh + 1 smoke request mỗi endpoint (`/<module>`, `vidosik`,
  `video`) → **bàn giao ngay**, không lặp thêm vòng test.


### 11d2. Lý thuyết 80% là đủ giao — user test thực tế quyết định

Ngược với linh cảm: **đừng cố chứng minh phát được từ server.** Môi trường
test server-side bị hạn chế 2 cách, cả hai đều cho kết quả âm tính giả:

1. **curl nhiều bị block.** Quét dồn dập từ 1 IP (vòng lặp test, retry, warm)
   là hành vi bot điển hình — CDN/WAF bóp dần: 200 xen kẽ 000/403/429, càng
   test càng chết. Kết luận "upstream chết" lúc đó là kết luận trên mẫu méo.
2. **Đường mạng khác nhau.** Máy server (Termux, DNS/MTU/IPv6 riêng) ≠ điện
   thoại user. Đã gặp: curl báo 000 mà app phát mượt, và ngược lại.

Quy tắc (2026-10-01, user chốt):

- Viết code theo lý thuyết đã soi (HTML/API/thuật toán giải mã) — **cảm thấy
  chắc ~80% là giao user test thật**, đừng vòng vo chứng minh 100% ở server.
- "Upstream chết nhưng app vẫn phát được" là bình thường, không phải nghịch
  lý. Đừng dùng probe server-side để **chặn** link (đã ghi ở 11c-bẫy 3 và F5-bẫy
  1); probe chỉ để **xếp ưu tiên** và ghi log.
- Khi user báo "phát được/không được" trên app thì tin tuyệt đối — đó là môi
  trường quyết định. Sửa theo hướng đó, đừng cãi bằng kết quả curl.
- Test server-side chỉ dừng ở: compile sạch + 1 smoke mỗi endpoint + parser
  đúng trên fixture. Mọi vòng "tải segment thứ N cho chắc" sau đó là thừa và
  còn tăng nguy cơ bị block IP.

