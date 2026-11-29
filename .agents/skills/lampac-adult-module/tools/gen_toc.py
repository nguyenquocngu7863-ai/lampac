import os, re

SK = os.path.expanduser("~/.config/opencode/skills")

def regen(f):
    L = open(f, encoding="utf-8").read().split("\n")

    # 1) go muc luc cu (neu co): tu "## Mục lục" den het dong "---" ke tiep
    if any(l.strip() == "## Mục lục" for l in L):
        i = next(i for i, l in enumerate(L) if l.strip() == "## Mục lục")
        j = next(j for j in range(i + 1, len(L)) if L[j].strip() == "---")
        # nuot luon 1 dong trong ngay sau
        j += 1
        while j < len(L) and L[j].strip() == "":
            j += 1
        L = L[:i] + L[j:]

    # 2) moc chen: heading "Khi nào dùng"
    ins = next(i for i, l in enumerate(L) if l.startswith("## ") and "Khi nào dùng" in l)

    # 3) thu heading sau moc
    heads = []
    fence = False
    for i, l in enumerate(L):
        t = l.rstrip()
        if t.startswith('```') or t.startswith('~~~'):      # bo qua heading trong code block
            fence = not fence
            continue
        if fence or i <= ins:
            continue
        if l.startswith("#### "):
            heads.append((i + 1, 4, l[5:].strip()))
        elif l.startswith("### "):
            heads.append((i + 1, 3, l[4:].strip()))
        elif l.startswith("## "):
            heads.append((i + 1, 2, l[3:].strip()))

    # 4) shift = so dong chen vao; block = 2 + n + 3
    n = len(heads)
    shift = n + 5
    toc = [f"{'  ' * (lv - 2)}- **{txt}** — L{ln + shift}" for ln, lv, txt in heads]
    block = ["## Mục lục", ""] + toc + ["", "---", ""]
    assert len(block) == shift, (len(block), shift)

    L = L[:ins] + block + L[ins:]
    open(f, "w", encoding="utf-8").write("\n".join(L))
    return n, len(block)

for f in ("lampac-adult-module/SKILL.md", "lampac-deobfuscate/SKILL.md"):
    n, b = regen(f"{SK}/{f}")
    print(f"{f} | heading={n} | muc luc={b} dong")

# 5) validate: moi dong muc luc phai tro dung heading
print("--- validate ---")
for f in ("lampac-adult-module/SKILL.md", "lampac-deobfuscate/SKILL.md"):
    L = open(f"{SK}/{f}", encoding="utf-8").read().split("\n")
    ok = bad = 0
    for l in L:
        m = re.match(r"^\s*- \*\*(.+?)\*\* — L(\d+)$", l)
        if not m:
            continue
        if L[int(m.group(2)) - 1].lstrip("#").strip() == m.group(1):
            ok += 1
        else:
            bad += 1
            print("  LECH:", f, m.group(2), m.group(1)[:40])
    print(f"  {f}: dung={ok} lech={bad} | tong dong={len(L)}")
