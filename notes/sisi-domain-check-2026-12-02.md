# Kiểm tra domain SISI — 2026-12-02

Quét **124 host** khai báo trong `Modules/Adult/*/Service.cs` (`SiteHost`) + `Modules/NextHUB/sites/*.yaml`
(`host:`, bỏ `enable: false`) bằng `curl_cffi` impersonate `chrome124`, timeout 8 s → 20 s → 25 s cho
các host lỗi; host lỗi tiếp tục đối chiếu qua `r.jina.ai` để tách **site chết** khỏi **mạng nhà chặn**.

## Kết quả tổng

| trạng thái | số lượng |
|---|---|
| OK (HTTP < 400) | 102 |
| Chết thật (DNS / TLS / connect / cert) | 6 |
| Site sống nhưng **máy này không vào được** (TLS reset / timeout) | 6 |
| Cloudflare 403 (không chết) | 4 |
| HTTP lỗi khác | 2 |

## 1. Chết thật — cần đổi domain

| module | host | lỗi |
|---|---|---|
| NextHUB `24rolika` | `w2.huyalkino.com` | DNS không phân giải |
| NextHUB `vporno` | `vv.vporno.video` | DNS không phân giải |
| NextHUB `vtrahetv` | `m.vtrahexxx.com` → `vtarhe.cc` | DNS đích không phân giải |
| NextHUB `prostoporno` | `prostoporno.zone` | connect 443 bị từ chối |
| NextHUB `huyamba` | `play.huyamba.mobi` | cert mismatch (no alternative name) |
| Adult `JavTsunami` | `javtsunami.com` | HTTP 526 (Cloudflare: cert origin hỏng), jina 422 |

## 2. Site sống, mạng nhà không vào được (không phải domain chết)

r.jina.ai trả 200 cho tất cả → site vẫn hoạt động; curl_cffi trên máy bị `SSL_connect` reset hoặc timeout:

`MissAV` missav.live · `PubJav` pubjav.com · `Viet69kz` sexviet69x.net · `Vjav` vjav.com ·
`Vietmup` vietmup.lol · `PhimSexVN88` phimsexvn88.com

→ Hướng xử lý nếu muốn dùng: relay/worker hoặc VPN trên thiết bị, **không** đổi domain.

## 3. Cloudflare 403 (bình thường, không phải chết)

`SupJav` supjav.com (đang PAUSED) · NextHUB `batsa` soq.batsa.pro · `fapguru` x.fap-guru.pro · `yaeby` m.yaeby.dad

## 4. Lỗi HTTP khác

| module | host | mã | ghi chú |
|---|---|---|---|
| Adult `SexHihi` | `sexhihih.blog` | 400 | jina 200 → site sống, chỉ chặn request trần |

## 5. Dao động (lần 1 fail, lần sau 200 → coi như sống)

`JAVSnap` javsnap.com · `Vjav` vjav.com · `TangThon` finquesrossello.com · NextHUB `porno365` porno365x.blue ·
`PhimSexVi` kidayteknoloji.com · `SexVietTuyChon` dongsexviet.com
