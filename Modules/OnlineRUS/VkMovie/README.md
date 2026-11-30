# VkMovie

Онлайн-источник **VK Видео**: API **`https://api.vkvideo.ru`**, в интерфейсе — плагин **`vkmovie`**, название **`VK Видео`**.

## Интерфейс

**`IModuleLoaded`**, **`IModuleOnline`**.

## Условие (`Invoke`)

Источник добавляется, если **`args.serial == -1`** или **`args.serial == 0`** (не режим конкретного сезона сериала в этом контексте). Иначе **`null`**.

## Поиск и языки

Источник ищет сначала по **`original_title + year`**, затем по локализованному **`title + year`**, объединяет результаты по `owner_id/id` и ранжирует совпадения вместо выбора только русскоязычного названия.

Для сериалов источник дополнительно ищет `season N`, `сезон N` и `SxxE`, распознаёт обозначения `S01E02`, `1x02`, `Season 1 Episode 2` и русские варианты, затем строит меню сезонов/серий.

**HLS fMP4** выводится первым: проверка на VK Mobile показала, что именно этот вариант сохраняет переключение аудиодорожек. HLS/DASH и MP4 остаются резервными вариантами.

## Глобальный поиск

**`CoreInit.conf.online.with_search.Add("vkmovie")`**.

## Конфигурация

Секция в `init.conf`: **`VkMovie`** (`OnlinesSettings`).

По умолчанию: **`displayindex = 570`**, **`streamproxy = true`**, **`headers`** с **`origin`/`referer`** на **`vkvideo.ru`**.

## Подпись качества

**`OnlineApiQuality`**: для **`e.balanser == "vkmovie"`** → **` ~ 2160p`**.

## HTTP

| Маршрут | Назначение |
|---------|------------|
| **`lite/vkmovie`** | Основная выдача. |

## Файлы

**`ModInit.cs`**, **`Controller.cs`**.

## Relay (tùy chọn)

`VKMOVIE_RELAY` (env, mặc định **tắt**) — đẩy HLS qua Cloudflare Worker trong
`Tools/cf-relay` (`__rw=1`: worker rewrite URI playlist nên segment cũng qua relay).

```sh
export VKMOVIE_RELAY="https://xn-relay.nguyenquocngu7863.workers.dev"
```

Đo 2026-11-30 từ mạng gia đình (Cloudflare speedtest 6.8 MB/s): VK CDN giới hạn
**~2 Mbit/s mỗi kết nối** cho mọi host `vkvd*.okcdn.ru` (0.21–0.24 MB/s), 4 kết nối
song song ≈ 0.77 MB/s. Qua worker: 0.18–0.52 MB/s → **relay không nhanh hơn**, chỉ có ích
khi `okcdn.ru` bị chặn ở tầng mạng. Muốn nhanh: dùng VPN trên thiết bị phát hoặc VPS có
peering tốt làm egress.
