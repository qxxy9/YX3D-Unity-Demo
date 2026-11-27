"""卡图占位生成器（S73）。

风格照抄现有的 strike / defend / bash：**纯色深底 + 一个粗大的扁平几何符号**。
这三张本来就是程序画的占位，不是插画 —— 所以"补齐卡图"的正确做法是延续同一套语言，
而不是塞一批 AI 厚涂进去（那样 13 张牌里会有两种风格）。

输出 328×224，与现有三张完全一致（卡面区 164×112 的 2 倍）。

用法：
    python gen_card_art.py <输出目录>
"""

import sys
import os
import math

from PIL import Image, ImageDraw

W, H = 328, 224
K = 4                      # 超采样倍数
CW, CH = W * K, H * K

# 与 UiTheme 的卡牌类型色一致（0~1 → 0~255）
TYPE_COLOR = {
    "attack": (217, 89, 48),
    "skill": (56, 138, 222),
    "power": (128, 120, 222),
    "event": (99, 153, 33),
}

INK = (236, 228, 210)      # 符号主色（米白）
INK_DIM = (255, 255, 255)  # 高光


def bg_color(kind, k=0.30):
    base = TYPE_COLOR[kind]
    return tuple(int(c * k) for c in base)


def make_canvas(kind):
    """深色底 + 中心一点微弱提亮（纯平底会让符号显得贴纸感）。"""
    bg = Image.new("RGB", (CW, CH), bg_color(kind))
    d = ImageDraw.Draw(bg)

    cx, cy = CW // 2, CH // 2
    steps = 26
    for i in range(steps, 0, -1):
        r = int(max(CW, CH) * 0.62 * i / steps)
        t = 1.0 - i / steps                     # 0 = 外圈
        a = 0.055 * t
        col = tuple(min(255, int(c + (255 - c) * a)) for c in bg_color(kind))
        d.ellipse([cx - r, cy - r * 0.75, cx + r, cy + r * 0.75], fill=col)

    return bg


def pp(x, y):
    """0~1 的归一化坐标 → 像素。所有符号都按"画面比例"描述，改尺寸不用重算。"""
    return (x * CW, y * CH)


def rect(x0, y0, x1, y1):
    """接收"两个角"，内部排序 —— 画圆/弧时很容易把角写反（sin 为负时 y1 < y0）。"""
    return [min(x0, x1) * CW, min(y0, y1) * CH, max(x0, x1) * CW, max(y0, y1) * CH]


def poly(d, pts, color=INK, scale=1.0):
    d.polygon([pp(x, y) for (x, y) in pts], fill=color)


def thick_line(d, pts, color, width):
    d.line([pp(x, y) for (x, y) in pts], fill=color, width=int(width * K), joint="curve")


# ————————————————————————————————————————————————
#  符号
# ————————————————————————————————————————————————

def sym_strike(d):
    # 三条平行斜带（原图的语言：从右上压到左下）
    for i, x in enumerate((0.34, 0.48, 0.62)):
        poly(d, [(x, 0.10), (x + 0.10, 0.10), (x - 0.10, 0.90), (x - 0.20, 0.90)])


def sym_defend(d):
    shield = [(0.50, 0.10), (0.80, 0.24), (0.76, 0.58), (0.50, 0.88), (0.24, 0.58), (0.20, 0.24)]
    poly(d, shield, (116, 176, 230))
    thick_line(d, [(0.50, 0.20), (0.50, 0.78)], (245, 250, 255), 4)


def sym_bash(d):
    # 锥形（下落的重量）+ 落地的一圈
    poly(d, [(0.44, 0.08), (0.56, 0.08), (0.62, 0.54), (0.38, 0.54)], (240, 170, 60))
    d.ellipse(rect(0.30, 0.58, 0.70, 0.84),
              fill=None, outline=(245, 230, 205), width=int(5 * K))
    d.ellipse(rect(0.40, 0.65, 0.60, 0.78),
              fill=(240, 170, 60))


def sym_cleave(d):
    # 三道同心弧（圆心在画面左下角外）：一刀扫过一片 —— 横带读起来像汉堡，弧才像挥砍
    for r in (0.62, 0.78, 0.94):
        d.arc(rect(0.10 - r, 0.95 - r, 0.10 + r, 0.95 + r),
              288, 356, fill=INK, width=int(10 * K))


def sym_iron_wave(d):
    # 两股波浪（铁流）
    for base in (0.40, 0.60):
        pts = []
        for i in range(25):
            t = i / 24.0
            pts.append((0.12 + t * 0.76, base + 0.055 * math.sin(t * math.pi * 2.6)))
        thick_line(d, pts, INK, 7)


def sym_press(d):
    # 两个向右的实心箭头：抢一拍
    for y in (0.34, 0.62):
        poly(d, [(0.16, y), (0.52, y), (0.52, y - 0.07), (0.78, y + 0.04),
                 (0.52, y + 0.15), (0.52, y + 0.08), (0.16, y + 0.08)])


def sym_hollow_ring(d):
    # 一只空环，中心只有一点 —— "空鸣"
    d.ellipse(rect(0.22, 0.14, 0.78, 0.86),
              fill=None, outline=INK, width=int(9 * K))
    d.ellipse(rect(0.46, 0.44, 0.54, 0.56),
              fill=INK)


def sym_salvage(d):
    # 一块被拆开的方块：四片错位
    quads = [
        [(0.18, 0.22), (0.44, 0.18), (0.46, 0.44), (0.20, 0.48)],
        [(0.54, 0.16), (0.80, 0.20), (0.78, 0.46), (0.52, 0.42)],
        [(0.22, 0.56), (0.46, 0.52), (0.48, 0.80), (0.24, 0.84)],
        [(0.56, 0.50), (0.80, 0.54), (0.76, 0.82), (0.52, 0.78)],
    ]
    for i, q in enumerate(quads):
        poly(d, q, INK if i % 2 == 0 else (200, 190, 172))


def sym_powder_keg(d):
    # 一个桶 + 一根引线 + 一点火星
    d.ellipse(rect(0.30, 0.30, 0.70, 0.88),
              fill=(200, 150, 90), outline=INK, width=int(4 * K))
    thick_line(d, [(0.50, 0.32), (0.56, 0.20), (0.66, 0.14)], INK, 4)
    d.ellipse(rect(0.64, 0.08, 0.72, 0.18),
              fill=(255, 220, 120))


def sym_barb_shell(d):
    # 半圆壳 + 外圈尖刺
    # 壳身
    d.pieslice(rect(0.22, 0.30, 0.78, 0.90), 180, 360, fill=INK)

    # 壳缘的三角刺：底边贴在壳上、尖朝外，且只占上半圈
    # （细辐条读起来像太阳，横着伸到画面外的又会像"耳朵"）
    for i in range(5):
        ang = math.radians(196 + i * 37)          # 196°~344°，均匀铺在上半圈
        a1 = ang - 0.17
        a2 = ang + 0.17
        poly(d, [
            (0.50 + 0.27 * math.cos(a1), 0.60 + 0.29 * math.sin(a1)),
            (0.50 + 0.27 * math.cos(a2), 0.60 + 0.29 * math.sin(a2)),
            (0.50 + 0.40 * math.cos(ang), 0.60 + 0.43 * math.sin(ang)),
        ], INK)


def sym_echo_page(d):
    # 一张纸：折角 + 一道撕痕
    poly(d, [(0.26, 0.12), (0.66, 0.12), (0.78, 0.26), (0.78, 0.88), (0.26, 0.88)], INK)
    poly(d, [(0.66, 0.12), (0.78, 0.26), (0.66, 0.26)], (200, 190, 172))
    thick_line(d, [(0.34, 0.34), (0.40, 0.50), (0.33, 0.66)], (120, 120, 130), 4)


def sym_quick_turn(d):
    # 一圈几乎闭合的环 + 箭头：转起来
    d.arc(rect(0.22, 0.16, 0.78, 0.84),
          40, 330, fill=INK, width=int(9 * K))
    poly(d, [(0.72, 0.20), (0.84, 0.30), (0.70, 0.36)])


# ————————————————————————————————————————————————
#  S73 第二批：奖励池里会同时出现的卡
# ————————————————————————————————————————————————

def sym_cards(d):
    # 三张卡：两侧暗且低、中间亮且高 —— 读作"从三张里抽一张"。
    # （三根等高的竖条会读成"书脊"，而且和「打击」的三道斜线撞脸）
    for dx, dy, col in ((-0.16, 0.05, (170, 162, 148)),
                        (0.0, -0.04, INK),
                        (0.16, 0.05, (170, 162, 148))):
        poly(d, [(0.50 + dx - 0.065, 0.30 + dy), (0.50 + dx + 0.065, 0.30 + dy),
                 (0.50 + dx + 0.065, 0.74 + dy), (0.50 + dx - 0.065, 0.74 + dy)], col)


def sym_glass(d):
    # 放大镜：勘察 = 看清牌堆
    d.ellipse(rect(0.22, 0.16, 0.64, 0.58), fill=None, outline=INK, width=int(7 * K))
    thick_line(d, [(0.60, 0.56), (0.82, 0.82)], INK, 7)


def sym_bolt(d):
    poly(d, [(0.58, 0.08), (0.34, 0.50), (0.47, 0.50), (0.38, 0.90),
             (0.64, 0.46), (0.51, 0.46), (0.64, 0.08)])


def sym_spikes(d):
    # 三根向上的尖刺：猛刺（3 伤 ×3）
    for x in (0.28, 0.50, 0.72):
        poly(d, [(x - 0.055, 0.74), (x, 0.12), (x + 0.055, 0.74)])


def sym_x(d):
    # 交叉两刀：双刃
    thick_line(d, [(0.24, 0.18), (0.76, 0.82)], INK, 9)
    thick_line(d, [(0.76, 0.18), (0.24, 0.82)], INK, 9)


def sym_hammer(d):
    # 锤头 + 柄：重锤
    poly(d, [(0.22, 0.20), (0.66, 0.20), (0.66, 0.46), (0.22, 0.46)])
    thick_line(d, [(0.44, 0.46), (0.56, 0.86)], INK, 8)


def sym_up_arrows(d):
    # 两支向上的箭头：力量
    for dx in (-0.13, 0.13):
        x = 0.50 + dx
        poly(d, [(x, 0.12), (x + 0.10, 0.38), (x + 0.04, 0.38),
                 (x + 0.04, 0.86), (x - 0.04, 0.86), (x - 0.04, 0.38),
                 (x - 0.10, 0.38)])


def sym_drop(d):
    # 一滴落下 + 地上一滩：饮血
    # （原来是"尖顶水滴 + 内部小圆"，那个轮廓和「余烬」的火苗几乎一样 —— 两张不同名
    #   的卡撞图形，正是这一轮要消掉的问题）
    poly(d, [(0.50, 0.10), (0.62, 0.38), (0.60, 0.50), (0.50, 0.56),
             (0.40, 0.50), (0.38, 0.38)])
    d.ellipse(rect(0.24, 0.64, 0.76, 0.86), fill=(160, 60, 52))


def sym_cross(d):
    poly(d, [(0.43, 0.14), (0.57, 0.14), (0.57, 0.43), (0.86, 0.43),
             (0.86, 0.57), (0.57, 0.57), (0.57, 0.86), (0.43, 0.86),
             (0.43, 0.57), (0.14, 0.57), (0.14, 0.43), (0.43, 0.43)])


def sym_flame(d):
    poly(d, [(0.50, 0.06), (0.66, 0.38), (0.70, 0.60), (0.60, 0.84),
             (0.40, 0.84), (0.30, 0.60), (0.34, 0.38), (0.42, 0.26)])
    poly(d, [(0.50, 0.46), (0.57, 0.62), (0.53, 0.78), (0.45, 0.76),
             (0.42, 0.60)], (170, 110, 60))


def sym_crescent(d):
    # 一弯月：夜行（右侧开口的 C）
    d.arc(rect(0.24, 0.14, 0.76, 0.86), 40, 320, fill=INK, width=int(12 * K))


def sym_double_ring(d):
    # 两个错开的环：回响
    d.ellipse(rect(0.18, 0.20, 0.60, 0.72), fill=None, outline=INK, width=int(7 * K))
    d.ellipse(rect(0.40, 0.28, 0.82, 0.80), fill=None, outline=INK, width=int(7 * K))


# ————————————————————————————————————————————————
#  S73 第三批：把奖励池的覆盖率再抬一档
# ————————————————————————————————————————————————

def sym_eye(d):
    # 杏仁眼 + 深色瞳：凝视
    poly(d, [(0.10, 0.50), (0.32, 0.28), (0.68, 0.28), (0.90, 0.50),
             (0.68, 0.72), (0.32, 0.72)], INK)
    d.ellipse(rect(0.42, 0.38, 0.58, 0.62), fill=(52, 56, 70))


def sym_breath(d):
    # 三道向上开口的弧：喘息（气息往上走）
    for r in (0.14, 0.25, 0.36):
        d.arc(rect(0.50 - r, 0.52 - r * 0.66, 0.50 + r, 0.52 + r * 0.66),
              196, 344, fill=INK, width=int(6 * K))


def sym_wall(d):
    # 三条错缝的横砖：铁壁
    for i, y in enumerate((0.26, 0.46, 0.66)):
        col = INK if i % 2 == 0 else (196, 188, 172)
        poly(d, [(0.14, y), (0.86, y), (0.86, y + 0.13), (0.14, y + 0.13)], col)


def sym_cracked_shield(d):
    # 裂开的盾：破甲
    shield = [(0.50, 0.08), (0.82, 0.22), (0.78, 0.58), (0.50, 0.90), (0.22, 0.58), (0.18, 0.22)]
    poly(d, shield, (116, 176, 230))
    poly(d, [(0.50, 0.10), (0.44, 0.32), (0.56, 0.46), (0.46, 0.60), (0.54, 0.88),
             (0.44, 0.88), (0.36, 0.58), (0.46, 0.44), (0.36, 0.30)], (30, 52, 82))


def sym_blade(d):
    # 单刃 + 护手：锋锐（一道斜刃，不是「打击」那三道）
    poly(d, [(0.56, 0.10), (0.70, 0.18), (0.44, 0.78), (0.32, 0.70)])
    thick_line(d, [(0.24, 0.62), (0.50, 0.86)], (196, 186, 168), 6)


GENERIC = None      # 通用占位：见 sym_generic


def sym_generic(d):
    """通用占位：菌丝 + 孢子环。

    【为什么不是一张具体的画】它要被一百多张卡共用。具体的场景（哪怕是好画）
    共用一百次，第一眼就是"同一张图复制粘贴"；抽象的孢子纹不会。
    """
    for r, a in ((0.30, 0), (0.18, 1)):
        col = INK if a == 0 else (170, 165, 155)
        d.ellipse(rect(0.50 - r, 0.50 - r * 0.72, 0.50 + r, 0.50 + r * 0.72),
                  fill=None, outline=col, width=int((5 if a == 0 else 4) * K))

    for i in range(7):
        ang = -math.pi / 2 + i * (2 * math.pi / 7)
        x0 = 0.50 + 0.34 * math.cos(ang)
        y0 = 0.50 + 0.25 * math.sin(ang)
        x1 = 0.50 + 0.44 * math.cos(ang)
        y1 = 0.50 + 0.32 * math.sin(ang)
        d.ellipse(rect(x0 - 0.03, y0 - 0.03, x1 + 0.02, y1 + 0.02),
                  fill=(190, 200, 170))


SYMBOLS = {
    "strike": ("attack", sym_strike),
    "defend": ("skill", sym_defend),
    "bash": ("attack", sym_bash),
    "cleave": ("attack", sym_cleave),
    "iron_wave": ("attack", sym_iron_wave),
    "press": ("attack", sym_press),
    "hollow_ring": ("attack", sym_hollow_ring),
    "salvage": ("skill", sym_salvage),
    "powder_keg": ("attack", sym_powder_keg),
    "barb_shell": ("skill", sym_barb_shell),
    "echo_page": ("skill", sym_echo_page),
    "quick_turn": ("skill", sym_quick_turn),
    # S73 第二批：奖励池里会同时出现的
    "discover": ("skill", sym_cards),
    "survey": ("skill", sym_glass),
    "charge": ("skill", sym_bolt),
    "flurry": ("attack", sym_spikes),
    "twin_cut": ("attack", sym_x),
    "heavy_blow": ("attack", sym_hammer),
    "harden": ("skill", sym_up_arrows),
    "drain": ("attack", sym_drop),
    "bandage": ("skill", sym_cross),
    "ember": ("attack", sym_flame),
    "nightwalk": ("skill", sym_crescent),
    "echo": ("skill", sym_double_ring),

    # 第三批
    "gaze": ("skill", sym_eye),
    "breathe": ("skill", sym_breath),
    "fortify": ("power", sym_wall),
    "sunder": ("attack", sym_cracked_shield),
    "edge": ("power", sym_blade),

    "card_art_default": ("skill", sym_generic),
}


def render(name, out_dir):
    kind, fn = SYMBOLS[name]
    img = make_canvas(kind)
    d = ImageDraw.Draw(img)
    fn(d)

    img = img.resize((W, H), Image.LANCZOS)
    path = os.path.join(out_dir, name + ".png")
    img.save(path)
    print("wrote", path)


def main():
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "out"
    os.makedirs(out_dir, exist_ok=True)
    for name in SYMBOLS:
        render(name, out_dir)


if __name__ == "__main__":
    main()
