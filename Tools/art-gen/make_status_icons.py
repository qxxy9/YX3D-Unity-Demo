#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
状态图标生成器（S127）
======================

【为什么要程序化生成】项目里 `Assets/Resources/StatusIcons/` 根本不存在 ——
`StatusIconLibrary.ForStatus()` 永远返回 null，战斗中 7 个状态全靠纯文字
（"力量 2" / "易伤 1"）。文字在混战中扫不出来，这是可读性最直接的短板。

没有美术资源，就用几何图形表达语义。原则只有一条：**形状要大、要能一眼分辨**，
因为实际显示尺寸只有 18×18 像素。

设计对照：
    strength      向上箭头        —— 变强，方向朝上
    vulnerable    裂开的心        —— 易伤，脆弱
    weak          断裂的向下箭头  —— 变弱，且"断了"
    deferred      沙漏            —— 延迟结算
    thorns        带刺的圆        —— 反伤
    fortify       盾牌            —— 护甲
    temp_strength 闪电            —— 本回合的爆发

【为什么要描边】状态 chip 的底色是深红（减益）或深绿（增益），
纯白图标在浅色底上会糊。深色描边把形状和底色隔开，两种底都清楚。

用法：<venv python> Tools/art-gen/make_status_icons.py
输出：Assets/Resources/Icons/Status/*.png（64×64，透明底）
"""

import math
from pathlib import Path

from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[2] / "Assets" / "Resources" / "Icons" / "Status"

SIZE = 64          # 最终尺寸（chip 里显示 18px，留 3.5 倍余量给高分屏）
SS = 4             # 超采样倍数：先画大再缩，边缘才干净
BIG = SIZE * SS

WHITE = (255, 255, 255, 255)
DARK = (12, 12, 16, 255)

OUTLINE_W = 5 * SS     # 描边宽度（大图上）


def canvas():
    img = Image.new("RGBA", (BIG, BIG), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def two_pass(draw_fn):
    """先用深色画粗版做描边，再用白色画正常版叠上去。"""
    img, d = canvas()
    draw_fn(d, OUTLINE_W, DARK)
    draw_fn(d, 0, WHITE)
    return img.resize((SIZE, SIZE), Image.LANCZOS)


def arrow_up(d, grow, color):
    """向上的粗箭头：三角头 + 矩形柄。"""
    cx = BIG // 2
    g = grow
    # 头
    d.polygon([(cx, BIG * 0.14 - g), (BIG * 0.80 + g, BIG * 0.46 + g),
               (BIG * 0.20 - g, BIG * 0.46 + g)], fill=color)
    # 柄
    d.rectangle([cx - BIG * 0.10 - g, BIG * 0.42 - g,
                 cx + BIG * 0.10 + g, BIG * 0.86 + g], fill=color)


def arrow_down_broken(d, grow, color):
    """断裂的向下箭头：中间断开一截 —— "弱"不只是方向，还是"它碎了"。"""
    cx = BIG // 2
    g = grow
    d.polygon([(cx, BIG * 0.86 + g), (BIG * 0.80 + g, BIG * 0.54 - g),
               (BIG * 0.20 - g, BIG * 0.54 - g)], fill=color)
    # 柄：上下两段，中间留缝
    d.rectangle([cx - BIG * 0.10 - g, BIG * 0.14 - g,
                 cx + BIG * 0.10 + g, BIG * 0.34 + g], fill=color)
    d.rectangle([cx - BIG * 0.10 - g, BIG * 0.42 - g,
                 cx + BIG * 0.10 + g, BIG * 0.54 + g], fill=color)


def broken_heart(d, grow, color):
    """裂开的心：两个圆 + 底部三角，中间一道折线缺口。"""
    cx = BIG // 2
    r = BIG * 0.21
    g = grow
    d.ellipse([cx - 2 * r - g, BIG * 0.22 - g, cx - g, BIG * 0.22 + 2 * r + g], fill=color)
    d.ellipse([cx + g, BIG * 0.22 - g, cx + 2 * r + g, BIG * 0.22 + 2 * r + g], fill=color)
    d.polygon([(cx - 2 * r - g, BIG * 0.42), (cx + 2 * r + g, BIG * 0.42),
               (cx, BIG * 0.84 + g)], fill=color)
    # 缺口（用透明色挖掉，制造裂缝）
    if grow == 0:
        d.polygon([(cx, BIG * 0.18), (cx - BIG * 0.05, BIG * 0.46),
                   (cx + BIG * 0.05, BIG * 0.56), (cx - BIG * 0.02, BIG * 0.86),
                   (cx + BIG * 0.06, BIG * 0.86), (cx + BIG * 0.11, BIG * 0.54),
                   (cx + BIG * 0.02, BIG * 0.44)], fill=(0, 0, 0, 0))


def hourglass(d, grow, color):
    """沙漏：上下两个三角对顶 + 上下盖。"""
    g = grow
    top, bot = BIG * 0.16, BIG * 0.84
    d.polygon([(BIG * 0.22 - g, top - g), (BIG * 0.78 + g, top - g), (BIG // 2, BIG * 0.52)], fill=color)
    d.polygon([(BIG * 0.22 - g, bot + g), (BIG * 0.78 + g, bot + g), (BIG // 2, BIG * 0.48)], fill=color)
    # 上下横盖
    d.rectangle([BIG * 0.16 - g, top - BIG * 0.07 - g, BIG * 0.84 + g, top - g], fill=color)
    d.rectangle([BIG * 0.16 - g, bot + g, BIG * 0.84 + g, bot + BIG * 0.07 + g], fill=color)


def thorn_ball(d, grow, color):
    """带刺的圆：一圈三角刺 + 实心圆。"""
    cx = cy = BIG // 2
    g = grow
    spikes = 8
    outer = BIG * 0.46
    inner = BIG * 0.26
    for i in range(spikes):
        a = (2 * math.pi / spikes) * i - math.pi / 2
        half = math.pi / spikes * 0.62
        p1 = (cx + math.cos(a) * (outer + g), cy + math.sin(a) * (outer + g))
        p2 = (cx + math.cos(a - half) * inner, cy + math.sin(a - half) * inner)
        p3 = (cx + math.cos(a + half) * inner, cy + math.sin(a + half) * inner)
        d.polygon([p1, p2, p3], fill=color)
    d.ellipse([cx - inner - g, cy - inner - g, cx + inner + g, cy + inner + g], fill=color)


def shield(d, grow, color):
    """盾牌：上宽下尖的五边形 + 中间竖线。"""
    g = grow
    pts = [
        (BIG * 0.20 - g, BIG * 0.20 - g),
        (BIG * 0.80 + g, BIG * 0.20 - g),
        (BIG * 0.80 + g, BIG * 0.52),
        (BIG * 0.50, BIG * 0.86 + g),
        (BIG * 0.20 - g, BIG * 0.52),
    ]
    d.polygon(pts, fill=color)
    if grow == 0:
        # 中间竖线（挖空，让盾有"结构"）
        d.rectangle([BIG * 0.465, BIG * 0.26, BIG * 0.535, BIG * 0.70], fill=(0, 0, 0, 0))


def lightning(d, grow, color):
    """闪电：折线多边形 —— 锐气的"一瞬间"。"""
    g = grow
    pts = [
        (BIG * 0.56, BIG * 0.10 - g),
        (BIG * 0.26 - g, BIG * 0.54),
        (BIG * 0.46, BIG * 0.54),
        (BIG * 0.40, BIG * 0.90 + g),
        (BIG * 0.74 + g, BIG * 0.44),
        (BIG * 0.52, BIG * 0.44),
    ]
    d.polygon(pts, fill=color)


ICONS = {
    "strength": arrow_up,
    "vulnerable": broken_heart,
    "weak": arrow_down_broken,
    "deferred": hourglass,
    "thorns": thorn_ball,
    "fortify": shield,
    "temp_strength": lightning,
}


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for name, fn in ICONS.items():
        img = two_pass(fn)
        path = OUT / (name + ".png")
        img.save(path)
        print("  %-14s -> %s (%d bytes)" % (name, path.name, path.stat().st_size))
    print("\n共 %d 个，输出到 %s" % (len(ICONS), OUT))


if __name__ == "__main__":
    main()
