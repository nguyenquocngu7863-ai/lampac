# Rusvideos

Tube Nga (`rusvideos.org`, theme rusvideos), HTML server-side, UTF-8. Port tay cho Lampac
NextGen — không qua NextHUB (`sites/rusvideos.yaml` đã `enable: false`).

## Host

| | |
|---|---|
| Site | `https://rusvideos.org` |
| Ảnh | `https://rvcdn.net/porno-kartinki/roliki/...` |
| Stream | `file: '/videorolik/<token>?exp=..&sig=..'` → **302** `nodepulse.net/.../*.mp4?ip=...` |

## URL

| loại | dạng |
|---|---|
| home (mới nhất) | `/{pg}/` · phân trang `/{n}` |
| phổ biến | `/{pg}?sortirovka=popularnoe` |
| thể loại | `/{cat}/` · trang N: `/{cat}/{N}` |
| tìm kiếm | `/poisk/{q}` · trang N: `/poisk/{q}/{N}` |
| detail | `/rolik/<slug>.html` |

⚠️ Sort "phổ biến" là **query param** trên trang chủ (`/?sortirovka=popularnoe`), không phải
path riêng. Search cũng dùng friendly path (`/poisk/milf`), không phải `?q=`.

## Card

```html
<div class="thumb wide">
  <a class="thumb-in" href="/rolik/<slug>.html">
    <div class="thumb-img">
      <img class="thumb-cover" src="https://rvcdn.net/..." data-video=".../preview.mp4" alt="TÊN">
      <span class="ttime">17 мин</span>
    </div>
    <div class="thumb-title">TÊN</div>
```

`data-video` là **preview clip** (mp4 ngắn), không phải stream. Duration `N мин` → `N phút`.

## Stream

```js
js_player = new Playerjs({ id:'player_container2',
  file: '/videorolik/<base64 token>?exp=...&sig=...' });
```

Path tương đối → ghép host. URL trả **302** sang `nodepulse.net/...mp4?ip=<IP client>` nên
bắt buộc `streamproxy = true` (Lampac giữ đúng IP của nó khi fetch). Quality: chỉ `auto`.

## Route

| route | việc |
|---|---|
| `GET /rusvideos?search=&c=&sort=&pg=` | list; `sort` ∈ `` (mới nhất) / `popularnoe` |
| `GET /rusvideos/vidosik?uri=/rolik/<slug>.html` | `qualitys.auto` + `recomends` (khối "Новые видео") |
| `GET /rusvideos/genres?uri=...` | popup: Thể loại (chip lọc từ tag detail, chỉ slug có trong menu) + Liên quan |
| `GET /rusvideos?rel=<uri>` | list "Liên quan" (`pg>1` trả rỗng) |
| `GET /rusvideos/menu` | menu 3 mục: Tìm kiếm · Sắp xếp · Thể loại (46 tag, nhãn tiếng Việt) |

## Verify (2026-12-05)

- `check.sh` 0 error · deploy + `nrestart` · `loaded module: Rusvideos`
- home 44/`tp=704` (một số card không phải `/rolik/` bị lọc) · pg2 42 · `sort=popularnoe` 52
- `c=zrelye` 42/`tp=66` · `search=milf` 42/`tp=64`
- `vidosik` qualitys `auto` (URL `/proxy/...`), `recomends` 22
- `genres` 2 nhóm / 13 chip · `?rel=` 22 item, `rel&pg=2` rỗng
- menu 0 CJK / 0 Cyrillic · `popup.sh rusvideos` **PASS**
- `splay rusvideos`: `rs=4`, `t=7.7s`, `d=1039` → **PLAYER DECODE DUOC** (chưa phải user xác nhận)
