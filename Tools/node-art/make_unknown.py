#!/usr/bin/env python3
"""画"未知碑"：黑夜模式 C 层用的中性节点图。

【它解决什么】远处不该看出"这是敌人 / 商店 / 火堆 / 走不通的 ×"。
但完全不给东西也不行 —— 玩家需要知道"前方有东西"，否则走廊变成空白。
所以它的形状必须是**一块刻着模糊横线的石碑**：像被 wiped 掉的指示牌，
能读成"这里有信息，还没揭晓"，但读不出具体是哪一种。

【为什么不用问号】问号已经属于事件节点（event.png）。
重复之后"未知"会被误读成"事件"，那不是遮蔽，是撒谎。

【风格怎么对齐现有节点图】同一套语言：粗黑描边 + 平涂色块 + 一块浅色高光。
只是配色从青绿换成中性灰紫 —— 颜色本身也在说"没有信息"。

用法：
    python make_unknown.py ../../Assets/Resources/Nodes/unknown.png
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw

SIZE = 512
MARGIN = 0.10           # 与现有节点图一致的四周留白
OUTLINE = 16            # 粗黑描边宽度
BODY = (150, 143, 168)     # 灰紫主体（比真实图标亮，压暗后仍看得出轮廓）
BODY_DARK = (116, 110, 134)  # 右下暗部，给一点体积
SHADE = (86, 82, 102)      # 刻痕
HIGHLIGHT = (196, 191, 214)  # 左上高光
INK = (20, 18, 26)         # 描边


def blob_points(cx, cy, w, h, wobble):
    """一个略不规则的梯形轮廓：上窄下宽，底边平。

    刻意不用完美矩形 —— 现有图全是手绘的，规整几何会显得像另一个游戏的素材。
    """
    top_w = w * 0.86
    pts = []
    # 左沿（上→下），带一点外凸
    pts.append((cx - top_w / 2, cy - h / 2))
    pts.append((cx - top_w / 2 - wobble, cy - h * 0.18))
    pts.append((cx - w / 2, cy + h * 0.32))
    pts.append((cx - w / 2, cy + h / 2))
    # 底边
    pts.append((cx + w / 2, cy + h / 2))
    # 右沿（下→上）
    pts.append((cx + w / 2, cy + h * 0.32))
    pts.append((cx + top_w / 2 + wobble * 0.7, cy - h * 0.18))
    pts.append((cx + top_w / 2, cy - h / 2))
    return pts


def draw_unknown(path: Path):
    img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    pad = int(SIZE * MARGIN)
    usable = SIZE - pad * 2
    cx = SIZE // 2
    cy = int(SIZE * 0.47)
    w = usable * 0.62
    h = usable * 0.70
    pts = blob_points(cx, cy, w, h, wobble=usable * 0.03)

    # 描边：先把轮廓向外画一圈黑，再盖主体。不用 stroke_width，
    # 因为它只向内扩，看起来像"边框"而不是"手绘勾线"。
    for dx in range(-OUTLINE, OUTLINE + 1, 2):
        for dy in range(-OUTLINE, OUTLINE + 1, 2):
            if dx * dx + dy * dy > OUTLINE * OUTLINE:
                continue
            d.polygon([(x + dx, y + dy) for x, y in pts], fill=INK)

    d.polygon(pts, fill=BODY)

    # 【为什么没有暗部】
    # 第一版在右下角切了一块三角暗面，出图后看起来像"斜切了一刀"的错误，
    # 而不是体积 —— 现有图标全是纯平涂 + 高光，跟着它们更安全。

    # 三道模糊刻痕：像被擦掉的字，读不出内容
    for i, ratio in enumerate((0.34, 0.50, 0.66)):
        ly = cy - h * 0.5 + h * ratio
        half = w * (0.24 if i == 1 else 0.20)
        d.rounded_rectangle(
            [int(cx - half), int(ly - 7), int(cx + half), int(ly + 7)],
            radius=7, fill=SHADE,
        )

    # 左上高光：与现有图标同一处受光方向
    d.rounded_rectangle(
        [int(cx - w * 0.30), int(cy - h * 0.34), int(cx - w * 0.16), int(cy - h * 0.26)],
        radius=6, fill=HIGHLIGHT,
    )

    # 底边一条基座线 + 两缕雾：把"碑"钉在地上，也让轮廓不至于像一块肥皂
    d.rounded_rectangle(
        [int(cx - w * 0.58), int(cy + h * 0.50), int(cx + w * 0.58), int(cy + h * 0.56)],
        radius=8, fill=INK,
    )

    path.parent.mkdir(parents=True, exist_ok=True)
    img.save(path)
    print("wrote", path, img.size)


if __name__ == "__main__":
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("unknown.png")
    draw_unknown(out)
