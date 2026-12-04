# Logcat

Log sink để **agent tự đọc log của app** (WebView Lampa/SISI) mà không cần user chụp màn hình.

## Cách dùng

- Client hook: `Core/wwwroot/sisi/logcat-hook.js`, được nhúng ở cuối `Core/wwwroot/sisi/index.html`.
  Hook lấy: `console.log/info/warn/error`, `window.onerror`, `unhandledrejection`,
  `Lampa.Player.play`, và mọi sự kiện của thẻ `<video>`
  (`loadstart`/`error`/`playing`/`waiting`/`stalled`/`ended`) kèm `currentSrc`, `readyState`,
  `error.code`.
- Client gửi về `GET /logcat?s=<text>` (dùng GET vì POST bị middleware đọc body → 500).
- Server ghi `logs/app-YYYY-MM-DD.log` trong thư mục chạy app (`~/lampac-run/logs/`).

## Đọc log

```sh
curl -s 'http://127.0.0.1:9118/logcat?lines=300'      # 300 dòng cuối
curl -s 'http://127.0.0.1:9118/logcat?clear=1'        # xoá log hôm nay trước khi test
```

## Vì sao có module này

Module Sxyprn từng "không phát được" suốt 2 giờ vì item list thiếu `json = true` (plugin sisi
play thẳng URL `/vidosik` như file media). Lỗi chỉ lộ ra trong log của app
(`play data {url: .../vidosik?...}`), mà agent không đọc được log app → phải đoán sai hướng.
Từ nay chỉ cần user bấm play, agent đọc `/logcat`.
