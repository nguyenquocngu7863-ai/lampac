# Lampac Bridge APK

APK nhỏ (~17 KB) nhận phụ đề + video từ Lampa rồi mở player ngoài (MX Player / VLC / mpv / Just Player) kèm file phụ đề.

## Cài đặt
1. Mở `http://<lampac-host>:9118/lampacbridge.apk` trên điện thoại → cài (Android 11+ có thể cần bật "Cài đặt từ nguồn không xác định").
2. Trong Lampa: **Cài đặt → Trình phát → Phát bằng player ngoài** → chọn **MX Player** (hoặc VLC).
   Tùy chọn **"Gửi phụ đề sang player ngoài"** → Bật.

## Luồng
1. Plugin `subsbridge.js` chặn `Lampa.Player.play`, gọi `/subs.json` để lấy danh sách phụ đề (AIOStreams / SubDL / SubSource).
2. Plugin mở `lampacbridge://play?url=<video>&sub=<sub1>|<sub2>|...&title=<ten>`.
3. APK tải các file sub về `Android/data/top.rootu.lampacbridge/files/subs/` rồi mở video bằng MX Player / VLC kèm extra phụ đề.

## Build
```bash
# cần java 17 + aapt2 + android.jar (platform-34)
cd Modules/LampacApk/bridge
javac -cp <android.jar> -d out/classes src/main/java/top/rootu/lampacbridge/BridgeActivity.java
java -cp d8.jar com.android.tools.r8.D8 --min-api 21 --lib <android.jar> --output out/dex out/classes/...
aapt2 compile --dir src/main/res -o compiled.zip
aapt2 link -o base.apk -I <android.jar> --manifest src/main/AndroidManifest.xml compiled.zip --java gen
cd out/dex && zip -q ../../app.apk classes.dex
zipalign -f 4 app.apk aligned.apk
apksigner sign --ks bridge.keystore --ks-pass pass:lampac123 --out lampacbridge.apk aligned.apk
```
