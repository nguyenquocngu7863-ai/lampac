# TorrServer

Встраивает **[TorrServer](https://github.com/YouROK/TorrServer)** в Lampac: скачивает бинарник под ОС/архитектуру, держит процесс, проксирует веб-UI и API под префиксом **`/ts`**, выдаёт **`ts.js`** для клиента.

## Назначение

- Данные и бинарник лежат в **`data/ts/`** (от корня рабочей директории процесса): `TorrServer-windows-amd64.exe` или `TorrServer-linux-*`.
- При первом запуске копируется **`settings.json`** из каталога модуля; пароль процесса совпадает с **`tspass`** (генерируется при старте), записывается в **`accs.db`** рядом с данными.
- Фоновый поток **скачивает/обновляет** релиз с GitHub (`releases` в конфиге — тег или **`latest`**), выставляет **`chmod +x`** на Linux.
- HTTP-клиент контроллера ходит на **`http://{listen.localhost}:{tsport}`** с Basic **`ts:{tspass}`**.

## HTTP (обзор)

| Маршрут | Описание |
|---------|----------|
| `GET ts.js`, `ts/js/{token}` | Плагин TorrServer для Lampa; опционально подставляет `torrserver_login` из token. |
| `GET /ts`, `/ts/static/js/{suffix}` | HTML/JS веб-интерфейса TorrServer с подменой путей на префикс `/ts/`. |
| `GET/POST /ts/{*suffix}` | Прокси на API TorrServer; для потоков `/ts/stream` и `/ts/play` при включённом **accsdb** — особая логика авторизации (см. `Controller.cs`). |

В белый список базовых путей модулей добавлено **`/ts/`**.

## Конфигурация

Секция в `init.conf`: **`TorrServer`** (`ModuleConf`).

| Поле | Смысл |
|------|--------|
| `tsport` | Порт локального TorrServer (по умолчанию **9085**). |
| `releases` | Версия GitHub или **`latest`**. |
| `proxyurl` | Адрес прокси для BitTorrent (`--proxyurl`). |
| `proxymode` | Режим `--proxymode`: `tracker`, `peers` или `full`. |
| `defaultPasswd` | Служебный пароль по умолчанию в конфиге модуля (**не** равен динамическому `tspass` без проверки кода). |
| `checkfile` | Участвует в логике установки/проверки бинарника. |
| `rdb` | Флаг конфигурации расширенного режима (см. использование в коде). |
| `group` | Группировка в UI/настройках. |
| `limit_map` | WAF для **`^/ts/`**. |

## Зависимости

- Сеть для загрузки релиза с GitHub.
- На Linux — доступ к **`uname`** для выбора архитектуры.

## Остановка

При выгрузке модуля процесс TorrServer принудительно завершается (`Dispose`).

## Termux / Android (native arm64)

На Termux дочерний процесс модуля наследует `LD_LIBRARY_PATH` от `dotnet-host`
(там пути glibc/proot-distro), из-за чего bionic-linker не может запустить
`data/ts/TorrServer-linux` («cannot find libc.so / libdl.so»). Поэтому
TorrServer запускается **отдельно**, нативно:

- `~/lampac-clean/termux-torrserver-start.sh` → `~/lampac-native/start-torrserver.sh`
  — запускает `data/ts/TorrServer-android-arm64` (MatriX.152) с `unset LD_LIBRARY_PATH LD_PRELOAD`
  и `-p 9085 -d data/ts` (без `--httpauth` — auth отключён), лог в `data/ts/native.log`.
- `termux-lampac-cli.sh` (`lampac nstart|nrestart`) вызывает этот скрипт **после** `/sisi` 200,
  чтобы TorrServer прочитал `accs.db` с актуальным `tspass`; `nstop` гасит и TorrServer.
- Клиент по-прежнему ходит через Lampac: `http://<host>:9118/ts` (прокси модуля) и `/ts.js`.

Проверка: `curl -o /dev/null -w '%{http_code}' http://127.0.0.1:9118/ts` → **200**.
