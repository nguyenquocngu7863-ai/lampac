# Online module health — 2026-11-30

Đo bằng `online.sh <module>` (mới): events → checksearch → search title → detail → mở link đầu.
73 module online đang bật. Chỉ gọi `127.0.0.1`, không quét stream (việc của `play.sh`).

## Kết quả

| Nhóm | Số | Module |
|---|---|---|
| PASS | 8 | Collaps, HDVB, VK Video, KKPhim, VsMov, Geosaitebi, AniLiberty, Kodik |
| Chạy được, title-only không hỗ trợ (search 503 nhưng mở bằng id OK) | 11 | Mirage, Phantom, Spectre, Vibix, VeoVeo, Kinogo, Kinotochka, LeProduction, LordFilm, Kinobase, NinePeso |
| Tắt trong `current.conf` (`enable=false`) | 10 | Alloha, GetsTV, IptvOnline, KinoPub, Rezka, SakhTV, VoKino, iRemux, FanCDN, Videoseed |
| Không quảng cáo cho request này (geo_hide/group/serial) | 13 | Ashdi, AsiaGe, BamBoo, KinoUkr, Kinoflix, Tortuga, VideoDB, AniLibria, AnimeGo, AnimeLib, MovPI, VidLink, Videasy |
| Hỏng thật (link 503 / không có detail / timeout) | 12 | VideoHUB, FlixCDN, RusTrio, Eneyida, RutubeMovie, UAFilm, Gencit, UaKino, Zetflix, ZetflixDB, AniMedia, WebStreamr |
| Chậm bất thường | 2 | pizdatoehd (~21 s), Animebesst (~10 s) |

## Nguyên nhân theo nhóm hỏng

- **Link đầu 503** (`VideoHUB`, `FlixCDN`): API/CDN trả 503 — host hoặc token đã đổi; cần soi lại `ModInit` host.
- **Không có detail** (`RusTrio`, `Eneyida`, `RutubeMovie`, `UAFilm`, `Gencit`, `AniMedia`): module stub (`RusTrio` host `127.0.0.1`) hoặc API đổi schema.
- **Cần Playwright/cookie** (`Zetflix`, `ZetflixDB`, `UaKino`): `PlaywrightBrowser.Status == disabled` trên máy này → Invoke trả null; muốn dùng phải bật Playwright, không thì tắt cho gọn list.
- **400/param** (`WebStreamr`, `AIOStreams`): module ENG cần tham số riêng (không phải lỗi mạng).

## Đã tắt 2026-11-30 (không xoá file, chỉ `enable=false`)

Tắt trong `~/lampac-run/init.conf` (file nguồn; `current.conf` chỉ là bản runtime sinh ra,
sửa nó sẽ bị ghi đè khi restart):

`CDNvideohub` (VideoHUB), `FlixCDN`, `RusTrio`, `Eneyida`, `RutubeMovie`, `UAFilm`, `Gencit`,
`UaKino`, `Zetflix`, `ZetflixDB`, `AniMedia`, `WebStreamr`.

Verify sau restart: cả 12 trả `[SKIP] tắt trong current.conf`; module còn tốt vẫn nguyên
(HDVB PASS, KKPhim PASS, Mirage WARN title-only). Backup: `init.conf.bak-disable-online-*`.

## Việc nên làm tiếp (theo thứ tự lãi)

1. Tắt/ẩn 12 module "hỏng thật" khỏi list online → bấm nguồn không bị treo chờ.
2. `VideoHUB` + `FlixCDN`: soi host/token mới (khả năng sửa được, API còn sống).
3. `Zetflix`/`ZetflixDB`/`UaKino`: quyết định bật Playwright hay tắt.
4. `pizdatoehd`: đo lại 1 lần với budget lớn để biết do site hay do module.
5. `similar`: 13 module thiếu `similar` đều **không có** title-search route → phải viết tích hợp API từng site, không phải sửa 1 dòng.

## Ghi chú kỹ thuật

- `503` khi gọi `?title=...` là **bình thường** với module spider/title-only; `online.sh` phân biệt:
  nếu detail + link đầu vẫn 200 thì chỉ WARN "title-only", không FAIL.
- Module `spider-only` tìm bằng `/lite/spider` + RCH client — server không tự trả kết quả
  (`{"rch":true}`), nên không đo được search server-side.
- `with_search` của các module VN (`kkphim`, `vsmov`) **đã có** — không cần thêm.
