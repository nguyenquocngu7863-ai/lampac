# NextHUB

Расширяемые **Sisi-каналы на YAML**: парсинг сайтов через **HTTP и Playwright**, списки и карточки контента, выдача видео по URI. Регистрируется как источник раздела для взрослых через **`IModuleSisi`** (`SisiApi`), UI хостится под **`/nexthub`**.

## Назначение

- Каждый файл `sites/*.yaml` в каталоге модуля описывает «плагин» (меню, списки, поиск, разбор страницы просмотра).
- `Root.goInit(plugin)` загружает и кеширует конфигурацию; каналы в Sisi формируются с зашифрованным query-параметром `plugin`.
- Для сайтов, где нужен браузер, учитывается состояние **Playwright** (`PlaywrightBrowser.Status`); при отключённом Chromium записи с приоритетом не-http могут отфильтроваться.

## HTTP-маршруты

| Маршрут | Описание |
|---------|----------|
| `GET /nexthub` | Лента/меню/поиск: параметры `plugin`, `search`, `sort`, `cat`, `model`, `pg`. Часть query может быть зашифрована (`DecryptQuery`). |
| `GET /nexthub/vidosik` | Страница просмотра: параметр `uri` вида `plugin_-:-_url` (разделитель `_-:-_`). |

Кэширование ответов — через атрибуты/`InvokeCacheResult` в контроллерах.

## WAF

При загрузке в **`CoreInit.conf.WAF.limit_map`** добавляется правило для **`^/nexthub`** с лимитом и учётом query-параметра **`plugin`**.

## Конфигурация

Секция в `init.conf`: **`NextHUB`** (`ModuleInvoke.Init("NextHUB", new ModuleConf())`).

Дополнительные ключи — в **`ModuleConf.cs`** проекта.

## Зависимости

- **Playwright** (для сценариев с браузером), **HtmlAgilityPack**, возможность выполнения **CSharpEval** для динамических выражений в YAML.

## Структура каталога

| Путь | Роль |
|------|------|
| `sites/*.yaml` | Описание каждого источника (списки, view, парсеры). |
| `Controllers/ListController.cs` | Списки и поиск. |
| `Controllers/ViewController.cs` | Карточка просмотра. |
| `SisiApi.cs` | Регистрация каналов в разделе Sisi. |
| `Root.cs` | Загрузка init из YAML. |

## Trạng thái port sang module lẻ (cập nhật 2026-12-21)

NextHUB hiện giữ **16 site** `enable: true` (xem `grep -l '^enable: true' sites/*.yaml`).
**38 site đã port** sang `Modules/Adult/<Module>` → `sites/<name>.yaml` đặt `enable: false`
(phải copy sang runtime `~/lampac-run/module/NextHUB/sites/` + restart thì SISI mới bỏ bản trùng).

### Đã port (yaml `enable: false`, route `/...` ở module Adult)

| yaml | module Adult | ghi chú |
|---|---|---|
| `24video` | `V24Video` (`/v24video`) | |
| `3movs` | `ThreeMovs` (`/threemovs`) | |
| `analdin` | `Analdin` (`/analdin`) | |
| `beeg` | `BeeG` (`/beeg`) | thuần HTTP (API externulls) |
| `bigboss` | `BigBoss` (`/bigboss`) | |
| `cam4` | `Cam4` (`/cam4`) | cam live, GraphQL |
| `crocotube` | `Crocotube` (`/crocotube`) | |
| `ebun` | `Ebun` (`/ebun`) | 2026-12-20 |
| `familyporn` | `FamilyPorn` (`/familyporn`) | |
| `fpo` | `Fpo` (`/fpo`) | |
| `gayporntube` | `GayPornTube` (`/gayporntube`) | |
| `hellporno` | `HellPorno` (`/hellporno`) | |
| `jopaonline` | `JopaOnline` (`/jopaonline`) | |
| `lenkino` | `Lenkino` (`/lenkino`) | |
| `lenporno` | `Lenporno` (`/lenporno`) | |
| `noodlemagazine` | `NoodleMagazine` (`/noodlemagazine`) | |
| `perfektdamen` | `PerfektDamen` (`/perfektdamen`) | |
| `porn4days` | `Porn4Days` (`/porn4days`) | |
| `pornhub` | `PornHub` (`/phub`) | SISI gốc; title channel `pornhub.com` |
| `pornk` | `Pornk` (`/pornk`) | |
| `porno365` | `Porno365` (`/porno365`) | |
| `porno666` | `Porno666` (`/porno666`) | |
| `pornoakt` | `PornoAkt` (`/pornoakt`) | |
| `pornobolt` | `Pornobolt` (`/pornobolt`) | |
| `pornobriz` | `Pornobriz` (`/pornobriz`) | |
| `pornokaef` | `Pornokaef` (`/pornokaef`) | |
| `pornone` | `Pornone` (`/pornone`) | 2026-12-09 |
| `pornve` | `Pornve` (`/pornve`) | |
| `rusvideos` | `Rusvideos` (`/rusvideos`) | |
| `sexxxxhub` | `Sexxxxhub` (`/sexxxxhub`) | |
| `uporno` | `Uporno` (`/uporno`) | |
| `veporn` | `Veporn` (`/veporn`) | |
| `vtrahe` | `Vtrahe` (`/vtrahe`) | |
| `watchporn` | `Watchporn` (`/watchporn`) | |
| `xasiat` | `Xasiat` (`/xas`) | title channel `xasiat.com` |
| `xozilla` | `Xozilla` (`/xozilla`) | 2026-12-11 |
| `xxxperevod` | `XxxPerevod` (`/xxxperevod`) | 2026-12-20 |
| `sexporno` | `SexPorno` (`/sexporno`) | 2026-12-21 |
| `sosushka` | `Sosushka` (`/sosushka`) | 2026-12-21 |
| `ebasos` | `Ebasos` (`/ebasos`) | 2026-12-21 |
| `porndig` | `Porndig` (`/porndig`) | 2026-12-21 |
| `sex-studentki` | `SexStudentki` (`/sexstudentki`) | 2026-12-24 |
| `hochutv` | `HochuTV` (`/hochutv`) | 2026-12-24 — yaml đổi tên `hochutv.yaml.disabled` |
| `oxax` | `Oxax` (`/oxax`) | 2026-12-24 |
| `youjizz` | `YouJizz` (`/youjizz`) | |

### Skip / chết (yaml giữ `enable: false`, không port)

| yaml | lý do |
|---|---|
| `brazzrus` | chết 2026-12-07 — `bzrus.pro`/`brazzrus.pro` parking; team chuyển Telegram |
| `film-adult` | chưa port (`hd.film-adult.com`) |
| `rusporno` | `wwv.rusporno.org` khác domain với module `RusPornoNet` (`wvw.russkoe-porno.net`), chưa port |

### Còn `enable: true` (10 site chưa port)

`24rolika`, `batsa`, `fapguru`, `huyamba`,
`prostoporno`, `trahkino`, `vporno`, `vtrahetv`, `yaeby`.

> Đo 2026-12-24 (lượt port `sex-studentki`): trong 11 site trên, 8 domain đã chết/DNS lỗi
> (`vporno`, `vtrahetv`, `24rolika`, `huyamba`, `prostoporno`, `trahkino`) hoặc chặn
> 403/Cloudflare (`batsa`, `fapguru`, `yaeby`); chỉ `hochutv` (200) và `oxax` (200, redirect `ox.oxax.tv`)
> còn sống. `sex-studentki` đã port (`SexStudentki`) và `enable:false`.

> Khi port tiếp: đặt `enable: false` trong repo **và** `cp` sang
> `~/lampac-run/module/NextHUB/sites/` rồi `nrestart` (cache `goInit` đến hết ngày + `lowMemoryMode`
> khiến sửa file không tự nạp). Không gắn relay vào module gốc khi chưa có quyết định của user.
