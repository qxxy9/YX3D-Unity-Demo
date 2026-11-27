#!/usr/bin/env python3
"""角色立绘收尾：去背景 → 裁切 → 等比缩到 768 高 → 写进 Resources/Characters。

和 `node-art/finish_node_icon.py` 的差别只有三处，但每一处都来自这张图的实际问题：

① **背景仍然是"画进像素的棋盘格"**（模型把透明语义画成了灰白格子）。
   判据照旧用颜色：亮中性（lo ≥ 220、三通道差 ≤ 14）。
② **右下角有水印**（"16 图 wo…"），颜色也接近亮中性，颜色判据能抠掉一部分，
   剩下的残字会被当成"不连通的小块"——所以这里保留**最大块 + 面积 ≥ 15% 最大块**的块，
   而不是像图标那样用固定 400 px。水印实测只占主体的 0.5%，稳定被丢掉。
③ **输出不是正方形**：立绘是竖构图，套进 768×768 会被两侧大片空白压小。
   这里按主体比例等比缩到高 768（宽超过 768 时改按宽缩），交给 Unity 的 preserveAspect。

用法：
    python finish_hero_art.py <输入.png> <输出.png>
"""
import sys
from collections import deque
from pathlib import Path

from PIL import Image

TARGET_H = 768        # 与敌人立绘同高（Enemies/*.png 都是 768）
MARGIN = 0.03         # 四周留白比例（立绘不需要图标那么多边距）
BG_MIN_CHANNEL = 195  # 参与"背景判定"的最暗通道下限（再暗就不动，人物是暗的）
BG_MAX_SPREAD = 22    # 背景必须是中性色（三通道相近）
BG_TOLERANCE = 65     # 与"边缘采到的背景色"的曼哈顿距离上限
KEEP_RATIO = 0.15     # 小于"最大块"15% 的连通块一律当背景（水印在这个尺度之下）


def sample_background_tones(img, band: int = 6):
    """从四条边采样背景色。

    【为什么不再用"绝对阈值 lo ≥ 220"】这一批图的棋盘格是**两层灰**：
    纯白 ≈ (250,249,247) 和浅灰 ≈ (227,225,223)，压缩后还有 (212,212,212)、(204,204,204)
    这类过渡色。绝对阈值只能吃掉最亮的一层，剩下的小方块会留在人物周围 ——
    而且它们与主体**连通**（棋盘格线把它们串成一片贴在描边上），面积过滤也删不掉。

    【为什么采样边缘就够】角色立绘的主体永远在中间，四条边 6px 内只有背景。
    取这里的颜色当"背景色样本"，比任何固定阈值都准 —— 换一张图/换一种棋子灰都不用改代码。
    """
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
        # 与已有样本太近就合并（避免把同一层灰算成四个样本）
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
    print("  背景色样本:", tones)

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

    # 留白：按比例在四周补透明边（不改变主体比例）
    pad_x = int(round(out.width * MARGIN))
    pad_y = int(round(out.height * MARGIN))
    canvas = Image.new("RGBA", (out.width + pad_x * 2, out.height + pad_y * 2), (0, 0, 0, 0))
    canvas.paste(out, (pad_x, pad_y), out)

    # 等比缩放到高 768（宽超了改按宽缩，保证不越界）
    scale = TARGET_H / float(canvas.height)
    if canvas.width * scale > TARGET_H:
        scale = TARGET_H / float(canvas.width)

    size = (max(1, int(round(canvas.width * scale))), max(1, int(round(canvas.height * scale))))
    canvas = canvas.resize(size, Image.LANCZOS)

    dst.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(dst, "PNG")

    kept = sum(1 for p in canvas.getdata() if p[3] > 0)
    print("写入 %s（%d×%d，不透明像素 %.1f%%）"
          % (dst, size[0], size[1], kept * 100.0 / (size[0] * size[1])))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
