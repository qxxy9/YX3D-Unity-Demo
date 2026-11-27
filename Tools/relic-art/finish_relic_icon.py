#!/usr/bin/env python3
"""遗物图标收尾：去背景 → 裁切 → 居中留白 → 256×256 → 写进 Resources/Relics。

和 `hero-art/finish_hero_art.py` 共用同一套"边缘采样背景色"判据（模型会把握手格画进像素），
只改两处：
  ① 输出 **正方形 256**（遗物栏显示 56、图鉴里 96，256 是给 2x 屏留的余量）；
  ② 留白更小（LABEL 6%）—— 图标在 56px 下本来就没多少像素，边距大了主体更小。

用法：
    python finish_relic_icon.py <输入.png> <输出.png>
"""
import sys
from collections import deque
from pathlib import Path

from PIL import Image

TARGET = 256
MARGIN = 0.06
BG_MIN_CHANNEL = 195
BG_MAX_SPREAD = 22
BG_TOLERANCE = 65
KEEP_RATIO = 0.10       # 图标只有一个物体，任何小于它 10% 的块都是噪点/水印


def sample_background_tones(img, band: int = 6):
    w, h = img.size
    px = img.load()

    counts = {}
    for y in range(h):
        for x in range(w):
            if not (x < band or x >= w - band or y < band or y >= h - band):
                continue
            col = px[x, y]
            key = (col[0] // 4 * 4, col[1] // 4 * 4, col[2] // 4 * 4)
            counts[key] = counts.get(key, 0) + 1

    ordered = sorted(counts.items(), key=lambda kv: kv[1], reverse=True)

    tones = []
    for col, _ in ordered:
        if len(tones) >= 4:
            break
        if any(abs(col[0] - t[0]) + abs(col[1] - t[1]) + abs(col[2] - t[2]) < 26 for t in tones):
            continue
        tones.append(col)
    return tones


def is_background(pixel, tones) -> bool:
    r, g, b = pixel[0], pixel[1], pixel[2]
    lo = min(r, g, b)
    if lo < BG_MIN_CHANNEL:
        return False
    if max(r, g, b) - lo > BG_MAX_SPREAD:
        return False
    for t in tones:
        if abs(r - t[0]) + abs(g - t[1]) + abs(b - t[2]) <= BG_TOLERANCE:
            return True
    return False


def keep_mask(bg: bytearray, w: int, h: int) -> bytearray:
    seen = bytearray(w * h)
    blobs = []

    for start in range(w * h):
        if bg[start] or seen[start]:
            continue
        seen[start] = 1
        q = deque([start])
        members = []
        while q:
            i = q.popleft()
            members.append(i)
            x, y = i % w, i // w
            for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
                if 0 <= nx < w and 0 <= ny < h:
                    j = ny * w + nx
                    if not bg[j] and not seen[j]:
                        seen[j] = 1
                        q.append(j)
        blobs.append(members)

    if not blobs:
        return bytearray(w * h)

    biggest = max(len(b) for b in blobs)
    threshold = max(1, int(biggest * KEEP_RATIO))

    keep = bytearray(w * h)
    for members in blobs:
        if len(members) >= threshold:
            for i in members:
                keep[i] = 1
    return keep


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__)
        return 2

    src, dst = Path(sys.argv[1]), Path(sys.argv[2])
    im = Image.open(src).convert("RGB")
    w, h = im.size
    px = im.load()

    tones = sample_background_tones(im)
    bg = bytearray(w * h)
    for y in range(h):
        row = y * w
        for x in range(w):
            if is_background(px[x, y], tones):
                bg[row + x] = 1

    keep = keep_mask(bg, w, h)

    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    op = out.load()
    for y in range(h):
        row = y * w
        for x in range(w):
            if keep[row + x]:
                r, g, b = px[x, y]
                op[x, y] = (r, g, b, 255)

    bbox = out.getchannel("A").getbbox()
    if bbox is None:
        print("整张图都被判成背景了，检查输入：" + str(src))
        return 1
    out = out.crop(bbox)

    side = int(round(max(out.size) / (1.0 - 2 * MARGIN)))
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(out, ((side - out.width) // 2, (side - out.height) // 2), out)

    canvas = canvas.resize((TARGET, TARGET), Image.LANCZOS)

    dst.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(dst, "PNG")

    kept = sum(1 for p in canvas.getdata() if p[3] > 0)
    print("%-34s 背景色 %s → %s（%d×%d，不透明 %.1f%%）"
          % (dst.name, tones[:2], dst, TARGET, TARGET, kept * 100.0 / TARGET / TARGET))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
