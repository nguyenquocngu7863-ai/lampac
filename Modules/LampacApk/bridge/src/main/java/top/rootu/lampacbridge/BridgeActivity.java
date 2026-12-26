package top.rootu.lampacbridge;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.ArrayList;
import java.util.List;

/**
 * Điểm vào của bridge:
 *
 *   lampacbridge://play?url=<video>&sub=<sub1>|<sub2>|...&title=<ten>&lang=vi
 *
 * Nhận link video, tải phụ đề về /sdcard/Android/data/top.rootu.lampacbridge/files/
 * (hoặc cache nội bộ) với tên <video-base>.<lang>.srt/.vtt, rồi mở video bằng
 * MX Player / VLC kèm file phụ đề cùng tên (MX Player tự dò sub cùng thư mục/tên).
 *
 * Ngoài ra còn hỗ trợ intent VIEW trên URL với query ?sub=... để mở từ app
 * khác (LampacAPK).
 */
public class BridgeActivity extends Activity {

    static final String TAG = "LampacBridge";
    static final String DIR_NAME = "subs";

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        TextView tv = new TextView(this);
        tv.setPadding(40, 40, 40, 40);
        tv.setText("Lampac Bridge\nĐang nhận link...");
        setContentView(tv);

        Intent i = getIntent();
        Uri data = i.getData();
        if (data == null) {
            tv.setText("Lampac Bridge — mở từ Lampa (lampacbridge://play?url=...&sub=...)");
            return;
        }

        // lampacbridge://play?url=...&sub=a|b|c&title=...&session=...&endpoint=...
        if ("lampacbridge".equalsIgnoreCase(data.getScheme())) {
            String url = data.getQueryParameter("url");
            String subParam = data.getQueryParameter("sub");
            String title = data.getQueryParameter("title");
            String session = data.getQueryParameter("session");
            String endpoint = data.getQueryParameter("endpoint");
            if (session != null && !session.isEmpty() && endpoint != null && !endpoint.isEmpty()) {
                // Torr-shelf style: bridge tự GET session (stream+subs) rồi mở player
                resolveSession(endpoint, session, tv);
                return;
            }
            if (url == null) { tv.setText("Thiếu tham số url"); return; }
            start(url, subParam, title, tv);
            return;
        }

        // fallback: http(s) URL có ?sub=
        String url = data.toString();
        String subParam = data.getQueryParameter("sub");
        start(url, subParam, null, tv);
    }

    // GET endpoint/subs/session/<token> → {streamUrl,title,subs:[{url,lang,label}]}
    private void resolveSession(final String endpoint, final String token, final TextView status) {
        new Thread(() -> {
            try {
                String base = endpoint.endsWith("/") ? endpoint : endpoint + "/";
                URL u = new URL(base + "subs/session/" + token);
                HttpURLConnection c = (HttpURLConnection) u.openConnection();
                c.setConnectTimeout(8000);
                c.setReadTimeout(15000);
                int code = c.getResponseCode();
                if (code != 200) {
                    Log.e(TAG, "session http " + code);
                    runOnUiThread(() -> status.setText("Session lỗi " + code));
                    return;
                }
                java.io.InputStream in = c.getInputStream();
                java.io.ByteArrayOutputStream bos = new java.io.ByteArrayOutputStream();
                byte[] buf = new byte[8192];
                int n;
                while ((n = in.read(buf)) > 0) bos.write(buf, 0, n);
                in.close();
                c.disconnect();
                String body = new String(bos.toByteArray(), "UTF-8");
                org.json.JSONObject root = new org.json.JSONObject(body);
                String streamUrl = root.optString("streamUrl", "");
                String title = root.optString("title", "");
                org.json.JSONArray subsArr = root.optJSONArray("subs");
                List<String> subUrls = new ArrayList<>();
                if (subsArr != null) {
                    for (int i = 0; i < subsArr.length(); i++) {
                        org.json.JSONObject so = subsArr.optJSONObject(i);
                        if (so == null) continue;
                        String su = so.optString("url", "");
                        if (su.startsWith("http://") || su.startsWith("https://")) subUrls.add(su);
                    }
                }
                Log.i(TAG, "session resolved: stream=" + (streamUrl.isEmpty() ? "none" : "ok") + " subs=" + subUrls.size());
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < subUrls.size(); i++) {
                    if (i > 0) sb.append('|');
                    sb.append(subUrls.get(i));
                }
                final String subParam = sb.toString();
                final String frUrl = streamUrl;
                final String frTitle = title;
                runOnUiThread(() -> start(frUrl, subParam.isEmpty() ? null : subParam, frTitle, status));
            } catch (Throwable t) {
                Log.e(TAG, "session resolve", t);
                runOnUiThread(() -> status.setText("Session lỗi: " + t.getMessage()));
            }
        }).start();
    }

    private void start(final String videoUrl, final String subParam, final String title, final TextView status) {
        if (subParam == null || subParam.isEmpty()) {
            runOnUiThread(() -> playWithSub(videoUrl, new ArrayList<>(), title));
            return;
        }

        new Thread(() -> {
            List<File> files = new ArrayList<>();
            try {
                List<String> subs = new ArrayList<>();
                for (String s : subParam.split("\\|")) {
                    if (!s.trim().isEmpty()) subs.add(s.trim());
                }
                File dir = subtitleDir();
                if (dir != null && (dir.exists() || dir.mkdirs())) {
                    for (int i = 0; i < subs.size(); i++) {
                        File f = download(subs.get(i), dir, "bridge-" + i);
                        if (f != null) files.add(f);
                    }
                }
                Log.i(TAG, "subs downloaded: " + files.size());
            } catch (Throwable t) {
                Log.e(TAG, "download subs", t);
            }
            final List<File> finalFiles = files;
            runOnUiThread(() -> playWithSub(videoUrl, finalFiles, title));
        }).start();
    }

    /** Thư mục phụ đề: ưu tiên external app dir (visible cho player), fallback cache */
    private File subtitleDir() {
        try {
            File dir = getExternalFilesDir("subs");
            if (dir == null) dir = new File(getCacheDir(), "subs");
            return dir;
        } catch (Exception e) {
            return null;
        }
    }

    private File download(String url, File dir, String name) {
        HttpURLConnection c = null;
        try {
            c = (HttpURLConnection) new URL(url).openConnection();
            c.setConnectTimeout(6000);
            c.setReadTimeout(15000);
            c.setInstanceFollowRedirects(true);
            c.setRequestProperty("User-Agent", "Mozilla/5.0 (Linux; Android 13; Mobile) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Mobile Safari/537.36");
            c.setRequestProperty("Accept", "*/*");
            int code = c.getResponseCode();
            if (code != 200) return null;
            String ct = c.getContentType();
            String ext = ".vtt";
            if (ct != null && ct.toLowerCase().contains("subrip")) ext = ".srt";
            if (url.toLowerCase().contains(".srt")) ext = ".srt";
            File out = new File(dir, name + ext);
            try (InputStream in = c.getInputStream(); FileOutputStream fo = new FileOutputStream(out)) {
                byte[] buf = new byte[16384];
                int n;
                while ((n = in.read(buf)) > 0) fo.write(buf, 0, n);
            }
            return out;
        } catch (Exception e) {
            Log.e(TAG, "download " + url, e);
            return null;
        } finally {
            if (c != null) c.disconnect();
        }
    }

    /** Mở video bằng MX Player / VLC; attach sub nếu có. */
    private void playWithSub(String videoUrl, List<File> subs, String title) {
        String[] packages = {
            "com.mxtech.videoplayer.pro",
            "com.mxtech.videoplayer.ad",
            "org.videolan.vlc",
            "com.brouken.player"
        };
        Intent intent = new Intent(Intent.ACTION_VIEW);
        // Link http(s) cần type video/* để MX/VLC nhận; KHÔNG dùng mime khiến OS tải file.
        // setDataAndType với url http + video/* — MX Player nhận, không rơi DownloadManager.
        intent.setDataAndType(Uri.parse(videoUrl), "video/*");
        // MX Player API: subs = Parcelable/Serializable Uri[]; subs.name; subs.enable
        // VLC: subtitles_location = String; mpv: sub-file
        if (!subs.isEmpty()) {
            try {
                Uri[] subUris = new Uri[subs.size()];
                String[] subNames = new String[subs.size()];
                for (int i = 0; i < subs.size(); i++) {
                    subUris[i] = Uri.fromFile(subs.get(i));
                    subNames[i] = subs.get(i).getName();
                }
                // putExtra với ArrayList<Uri>? MX đọc Parcelable[] Uri[] → dùng Serializable hoặc putExtra(String, Uri[])
                // Dùng Bundle.putParcelableArray thông qua Intent extras
                Bundle b = new Bundle();
                b.putParcelableArray("subs", subUris);
                b.putStringArray("subs.name", subNames);
                b.putParcelableArray("subs.enable", new Uri[]{ subUris[0] });
                b.putStringArray("subs.filename", subNames);
                intent.putExtras(b);

                // VLC / mpv extras
                intent.putExtra("subtitles_location", subUris[0].toString());
                intent.putExtra("sub-file", subUris[0].toString());
                // legacy extras (kept harmless)
                intent.putExtra("subtitle", subs.get(0).getAbsolutePath());
                intent.putExtra("subtitle_path", subs.get(0).getAbsolutePath());
            } catch (Exception e) { Log.e(TAG, "attach subs", e); }
        }
        intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);

        boolean launched = false;
        for (String pkg : packages) {
            Intent i = new Intent(intent);
            i.setPackage(pkg);
            try {
                startActivity(i);
                launched = true;
                Log.i(TAG, "launched " + pkg);
                break;
            } catch (Exception e) {
                Log.e(TAG, "launch " + pkg, e);
            }
        }
        if (!launched) {
            try {
                startActivity(Intent.createChooser(intent, "Chọn player"));
            } catch (Exception e) {
                Log.e(TAG, "chooser", e);
            }
        }
        // close bridge activity immediately (avoid a frozen-looking screen behind player)
        runOnUiThread(this::finish);
    }
}
