# Stripchat

Webcam live sex cam site.

## Module info

- **Route**: `/strip`
- **Site**: `https://stripchat.com`
- **Type**: Live webcam (HLS streaming)
- **Display index**: 63

## Features

- **Menu 2 tầng**:
  - Giới tính: Nữ, Cặp đôi, Nam, Chuyển giới
  - Danh mục: Age (Teen, MILF, Mature...), Ethnicity (Asian, Latina, White...), Body Type, Hair, Popular tags
- **Stream**: HLS qua proxy (streamproxy = true)

## Lưu ý

- **Chặn direct access**: Stripchat chặn kết nối từ Termux/server IPs. Cần **rhub** (remote hub) để hoạt động.
- **HLS token-bound**: Stream URL bị bind theo IP, không play trực tiếp trên Android → tự động qua proxy.
- **Kit = false**: Không dùng Kit profile vì token mismatch.

## Sources

- Category pages: `/girls/`, `/girls/<category>`, `/couples`, `/men`, `/trans`
- Model room: `/<username>`
- Images: `img.doppiocdn.net` (snapshot/thumbs)

## Aliases

- `strip` — girls (mặc định)

## Chưa có

- Search (site không hỗ trợ search public)
- Popup /genres (chưa implement)
- Gay/Trans aliases riêng
