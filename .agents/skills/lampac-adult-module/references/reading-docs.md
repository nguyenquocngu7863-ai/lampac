# Đọc song song local + GitHub + git, tài liệu module (§16)

> Tách từ SKILL.md để giữ ngữ cảnh gọn. Nội dung giữ nguyên bản gốc; luật cứng và nguyên tắc bắt buộc nằm trong SKILL.md. Skill: lampac-adult-module.

## 16. ĐỌC SONG SONG — local file + GitHub + lịch sử git

Mổ một tính năng lạ **không được** đọc tuần tự rồi mới tra cứu. Gom điều tra
và chạy **song song** trong cùng một lượt: đọc file local, grep code quanh nó,
fetch README/upstream, và dò `git log` — 4 việc này độc lập với nhau.

### 16a. Kho tham chiếu sẵn có (đừng fetch lại mỗi lần)

- `~/lampac-src` — mirror clone cùng repo, **chỉ đọc**, không commit vào đó.
- `~/lampac` — workspace đang sửa.

```bash
git -C ~/lampac-src log --oneline -- <file>    # lịch sử không cần fetch
diff <(git -C ~/lampac show HEAD:<file>) <file> # đang lệch bao nhiêu
```

### 16b. Git docs quan trọng ngang docs code

`git log` / `git blame` trả lời "tại sao dòng này tồn tại" — phần lớn lý do
**không nằm trong comment** mà nằm trong commit message.

```bash
git blame -L 60,80 -- <file>       # ai viết, commit nào, message đầy đủ
git log --oneline -S"ServerKind" -- Modules/Adult   # thêm/xoá chuỗi này
git log -p --follow -- <file> | less               # fix có bị revert?
git log --oneline --grep="DoodStream" -i           # tìm theo message
git show <hash> --stat                             # commit đó đổi gì
git log --reverse --oneline                        # đọc theo thứ tự dựng
```

`-S<string>` là chìa khoá: tìm commit **thêm** hoặc **xoá** đúng chuỗi đó, nên
dùng khi một hàm bất ngờ biến mất hoặc khi muốn biết lần thử lỗi trước.

### 16c. GitHub đọc qua `gh` / webfetch, không scrape HTML

```bash
gh repo view <owner>/<repo>                       # mô tả + README
gh api repos/<o>/<r>/readme -q .content | base64 -d
gh search code "applyHlsType" --repo <o>/<r>
gh api "repos/<o>/<r>/contents/<path>" -q .content
gh api "search/code?q=repo:<o>/<r>+ServerKind" -q '.items[].path'
```

`gh` đã login sẵn (`gh auth status`) → không cần token trong lệnh. HTML của
GitHub nặng, đừng `curl` rồi đọc trong chat: dùng `webfetch` (markdown) hoặc
`gh api` (JSON/text).

### 16d. Quy tắc lúc chạy

Một lượt gọi cùng lúc: `read` file A + `grep` keyword + `gh api` README +
`git log -S`. Chỉ viết code khi đủ dữ kiện — tránh sửa xong mới phát hiện
upstream đã có sẵn hàm đó, hoặc phát hiện một commit trước đã từng sửa đúng
nơi mình đang sửa lại.


API web mã hoá + Cloudflare chặn headless, token gắn phiên → module `enable: false`,
code giữ lại. Toàn bộ ghi chú kỹ thuật (string-table xoay, checksum rotation,
`meatusbyway.cfd/cuid`, Vercel free vô dụng, origin 522) nằm ở F8. **Đừng mở lại
mà không đọc F8 trước.**
## Tài liệu: skill vs README module

**Luật chia — một câu hỏi:** *"Làm module MỚI, tôi có cần biết cái này không?"*
- **Không** → **README của module đó**: route, cấu trúc URL site, parser, danh sách server,
  số đo riêng, lỗi phía site, config vận hành.
- **Có** → **skill**: công thức tái dùng, bẫy chung, luật menu/phân trang/cache, quy trình.

**Vì sao phải chia** (đo 2026-10-17): invoke skill = nạp **cả file** vào context.
`lampac-adult-module` ~140k ký tự (~50k token), `lampac-deobfuscate` ~105k (~38k token);
còn README 1 module chỉ 20–70 dòng (~0,5–1,5k token) và đọc theo nhu cầu.
Kỷ luật: **giữ mỗi skill dưới ~1200 dòng, vượt thì tách** (vd menu/danh mục ↔ parser/list).
Số liệu của **một site** (tốc độ segment, số mục danh mục, key/iv từng trang, đoạn playlist…)
**không chép vào skill** — site đổi là hết đúng; để ở README module.

Mục lục đầu mỗi skill **sinh tự động** — sửa skill xong thì chạy lại `tools/gen_toc.py`
(đổi nội dung là số dòng lệch hết; script tự bỏ heading nằm trong code block).

**Template README** (27/48 module Adult đang dùng; bổ sung dần khi đụng module đó, không làm ồ ạt):

~~~markdown
# <Tên> (<host>)

<module làm gì>. Công thức giải mã player: skill `lampac-deobfuscate` F<N>.

## Route
| route | việc |

## Cấu trúc site
- list / detail / search: pattern URL
- selector: card, title, thumb, ngày, phân trang (site có `total_pages` không?)

## Danh mục
- nguồn + số mục + quirk (chia nhiều bộ? trùng tên? mục nào lỗi?)

## Server + player
- bảng server → prefix/host; header bắt buộc (Referer/UA); thứ tự ưu tiên

## Số đo (ngày đo, mấy trang mẫu)
| thứ | giá trị |

## Đã biết là lỗi phía site
- (ghi rõ để lần sau không đi sửa module)

## Vận hành
- proxy / rch / CF, cách restart, cache cần xoá
~~~


## Kiểm tra trước khi bàn giao

- JSON/frontmatter hợp lệ; skill hoặc config có schema đúng.
- Không có file ngoài phạm vi bị sửa ngoài ý muốn.
- `git diff --check` cho các file mới/sửa.
- Build và test pass; ghi rõ lệnh bị chặn bởi môi trường nếu có.
- Route, namespace, manifest, menu và runtime copy đồng bộ.
- **Danh mục đầy đủ, lấy động từ trang taxonomy của site** (mục 9a) — không
  hardcode từ menu nav. Đọc response thật: đếm số mục mỗi submenu, kiểm URL
  mẫu không bị nhân đôi tiền tố, và bấm thử 2–3 mục ở đầu/cuối/giữa mỗi loại.
- **Menu đúng 2 tầng** (mục 9a): tầng 1 = tên nhóm trần, tầng 2 = toàn bộ mục
  tìm được, bấm ra thẳng list phim. Không tầng 3, không mục trung gian, không
  gắn số đếm trong tên.
- **Dòng 2 sort CHO LIST ĐANG MỞ** (mục 9g): title = `Sắp xếp: <sort hiện tại>`;
  mọi entry trong submenu **vẫn giữ `c`/`search` của list đang xem**; site
  không có sort ở context đó thì **bỏ hẳn dòng 2**. Đo bằng cách lấy 2–3 link
  trong submenu, bấm và so **toàn bộ danh sách (set + thứ tự)** với link `base` —
  đổi thì đúng, trùng sequence thì sai; **đo theo từng context** vì cùng 1 sort
  có thể sống ở đây chết ở kia (9g #6). Kiểm cả `sort=<giá trị lạ>` không được 503.
  **Mục nào không đổi thứ tự list (chỉ nhảy sang URL khác) là LINK, không phải
  sort** → phải chuyển sang nhóm dòng 3 (`Bảng xếp hạng` / `Danh sách khác`).
- **Server mới đã giải được → ghi công thức vào skill `lampac-deobfuscate`**,
  theo đúng template ở cuối file kia: dấu hiệu nhận diện, chuỗi resolve, code
  C#, bảng hằng số **kèm tỉ lệ thành công đo thật**, bẫy đã dính, và danh sách
  site đã áp dụng. Không ghi thì lần sau phải đoán lại từ đầu.
- Không có secrets, dữ liệu người dùng hoặc log nhạy cảm.
- Không commit nếu chưa được yêu cầu.
