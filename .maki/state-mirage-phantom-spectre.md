# Trạng thái sửa Mirage / Phantom / Spectre (2026-12-25, tạm dừng giữa chừng)

## Vấn đề
3 nguồn OnlineRUS (Mirage, Phantom, Spectre) broken: detail 200 (link OK), nhưng phát thì:
- Mirage: trans/…/master.m3u8 500 (không tạo được cache) — ĐÃ SỬA.
- Phantom/Spectre: video 200/302 nhưng proxy m3u8 → variant 200, segment/init 403 (CDN nginx).

## Nguyên nhân chung
Trang player linkhost (aport-as.allarknow.online) đổi bundle JS mới (/build/app.56333d54.js),
`edge_hash` chỉ đến qua WebSocket (pnr?sid=pnk&v=2.1). Hai kiểu đọc:
- Mirage bản 5d25a03d đọc `window.__edge` (hook WebSocket trong page) → không có → fail.
- Phantom/Spectre tự mở ClientWebSocket tới pnr/pnk, chờ `edge_hash` trong message JSON.

## Đã sửa (CHƯA COMMIT)
- `Modules/OnlineRUS/Mirage/Controller.cs`: thêm fallback — nếu `GetEdgeHashFromPage()` (rút còn 1.2s) không có thì
  gọi lại `GetEdgeHash(pnr, pnk, resolution)` (bản WS cũ port từ 59236c87) chờ tối đa 15s; thêm `using System.Net.WebSockets; using System.Text;`.
  Compile OK (`~/lampac-native/csc/check.sh Modules/OnlineRUS/Mirage` → 0 error).
  Đã deploy `~/lampac-run/module/OnlineRUS/Mirage/Controller.cs` + `nrestart`.
  Verify: video 200, `trans/901105/master.m3u8` 200 · 61248B, `cache/mirage/901105/` có master/index/init/seg, `seg-1.m4s` 200 · 2866877B.

## Còn dở
- **Phantom/Spectre 403 segment**: hướng dò (chưa làm):
  - Spectre `Service.WebSocket` catch nuốt lỗi → thêm log tạm ở catch: `ws connect error: {wsUri} | {ex.Message}` (đã soạn patch, đã revert, compile OK — làm lại nhanh), bật `init.conf` Spectre.debug=true (backup `init.conf.bak-spdebug`), gọi `GET /lite/spectre/video?id_file=901105&token_movie=fc4f8e05dd7f31e582e9bc7234e98b` xem log.
  - Nguyên nhân đo được: `streamId` = token_movie (mux=true, requestInfo.IsLocalIp), WS connect có thể fail (pnr domain/format đổi?) hoặc `edge_hash` đến nhưng handler `ProxyApiCreateHttpRequest` không được gọi (plugin name so sánh OrdinalIgnoreCase với "phantom"/"spectre" — ổn), hoặc CDN đòi thêm header mới.
  - Test nhanh: lấy `GET /lite/phantom/video?id_file=…&token_movie=…` → JSON quality → GET m3u8 → variant (200) → seg (403). So headers phantom Service (Accepts-Controls + Authorizations) với Mirage AddStreamHeaders (cùng nội dung nhưng Mirage tải segment server-side bằng dlClient + Accepts-Controls, đang chạy OK!) → đáng nghi chỗ `EventProxyApiCreateHttpRequest` nhận `e.decryptLink.userdata` là `StreamData` (Phantom: watch lưu trong hybridCache; Spectre: watchs dict). Nếu `watch null` log sẽ hiện khi debug=true.
- `init.conf`: Spectre debug đã bật → **đã tắt lại** false. Có backup `init.conf.bak-spdebug` (đề phòng còn trong run).
- `Modules/OnlineRUS/Spectre/Service.cs`: đã `git checkout` về nguyên trạng (không còn thay đổi).

## File cần chú ý
- `~/lampac-clean/Modules/OnlineRUS/Mirage/Controller.cs` (modified, uncommitted)
- `~/lampac-run/module/OnlineRUS/Mirage/Controller.cs` = bản đã sửa (đang chạy)
- Token phim test: `token_movie=fc4f8e05dd7f31e582e9bc7234e98b`, `id_file=901105` (Inception, imdb tt1375666)
- Probe: `~/lampac-native/tmp/kk_probe_pw.js` (Playwright bị "Unsupported platform: android"; có shim `~/lampac-native/tmp/pw_shim.js` set process.platform=linux nhưng launch vẫn fail → dùng `x.sh <url> <giây>` để soi Chrome headful)
