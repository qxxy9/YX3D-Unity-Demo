#!/usr/bin/env python3
"""图鉴界面的布局预演图（离线，不进 Unity）。

S105 版：按角色分栏（守誓者 / 拾荒者 / 通用 / 遗物）、4 列 × 3 行、每格带费用与一行效果。
这一页有 12 个格子 + 4 个页签 + 详情条 + 翻页 + 关闭，全靠代码坐标摆 ——
肉眼算很容易让"关闭按钮压住详情条"这种问题混过去（2026-11-22 已经发生过一次）。

不是像素级还原（字体、行距与 Unity 不同），只看**位置与比例**。

用法：
    python preview_codex.py
输出：_output/2026-11-22-relic-icons/preview_codex2.png
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "_output" / "2026-11-22-relic-icons" / "preview_codex3.png"

W, H = 1920, 1080
COLUMNS, ROWS = 5, 2
CELL_W, CELL_H = 190, 264
GAP_X, GAP_Y = 20, 20

TABS = [("守誓者", (200, 161, 101), True), ("拾荒者", (127, 168, 200), False),
        ("通用", (158, 163, 179), False), ("遗物", (184, 153, 82), False)]

# 守誓者前 12 张（顺序与角色卡池一致）
CARDS = [
    ("cleave", "顺劈斩", 1, "对所有敌人造成 5 点伤害"),
    ("iron_wave", "铁流", 1, "获得 5 点护甲，造成 5 点伤害"),
    ("harden", "强韧", 1, "获得 2 层力量"),
    ("flurry", "猛刺", 1, "造成 3 点伤害 ×3"),
    ("heavy_blow", "重锤", 2, "造成 13 点伤害"),
    ("sunder", "破甲", 1, "移除护甲，造成 6 点伤害"),
    ("fortify", "铁壁", 1, "护甲保留 2 回合"),
    ("cleanse", "净化", 1, "清除负面状态，+1 能量"),
    ("press", "抢攻", 0, "获得 1 点能量，抽 1 张牌"),
    ("terminate", "终结", 2, "造成 20 点伤害（消耗）"),
    ("edge", "锋锐", 1, "获得 2 层力量（能力）"),
    ("frenzy", "暴怒", 2, "获得 5 层力量"),
]

FONT = "C:/Windows/Fonts/msyh.ttc"
FONT_B = "C:/Windows/Fonts/msyhbd.ttc"


def font(path, size):
    return ImageFont.truetype(path, size)


def sy(uy):
    return H / 2 - uy


def wrap(draw, text, f, max_w):
    lines, cur = [], ""
    for ch in text:
        trial = cur + ch
        if draw.textlength(trial, font=f) <= max_w or not cur:
            cur = trial
        else:
            lines.append(cur)
            cur = ch
    if cur:
        lines.append(cur)
    return lines


def main():
    canvas = Image.new("RGB", (W, H), (5, 5, 7))
    draw = ImageDraw.Draw(canvas)

    # 标题
    f = font(FONT_B, 32)
    t = "图鉴"
    tw = draw.textlength(t, font=f)
    draw.text(((W - tw) / 2, sy(452) - 16), t, font=f, fill=(245, 237, 214))

    # 页签（4 个，居中）
    tab_w, tab_gap = 152, 8
    total = len(TABS) * tab_w + (len(TABS) - 1) * tab_gap
    x0 = W / 2 - total / 2
    for i, (label, accent, active) in enumerate(TABS):
        x = x0 + i * (tab_w + tab_gap)
        y = sy(400) - 23
        fill = (int(accent[0] * 0.55), int(accent[1] * 0.55), int(accent[2] * 0.55)) if active else (36, 38, 46)
        draw.rounded_rectangle((x, y, x + tab_w, y + 46), radius=8, fill=fill)
        lf = font(FONT_B, 16)
        lw = draw.textlength(label, font=lf)
        draw.text((x + (tab_w - lw) / 2, y + 13), label, font=lf,
                  fill=(250, 242, 219) if active else (158, 163, 179))

    # 网格
    grid_w = COLUMNS * CELL_W + (COLUMNS - 1) * GAP_X
    grid_h = ROWS * CELL_H + (ROWS - 1) * GAP_Y
    left = W / 2 - grid_w / 2
    top = sy(60 + grid_h / 2)

    # 只画一页的量（现实里每页就是 COLUMNS*ROWS 张，多出来的在下一页）
    for i, (cid, name, cost, line) in enumerate(CARDS[:COLUMNS * ROWS]):
        col, row = i % COLUMNS, i // COLUMNS
        x = left + col * (CELL_W + GAP_X)
        y = top + row * (CELL_H + GAP_Y)

        draw.rounded_rectangle((x, y, x + CELL_W, y + CELL_H), radius=10, fill=(31, 32, 37))

        art = ROOT / "Assets" / "Resources" / "Cards" / (cid + ".png")
        if art.exists():
            im = Image.open(art).convert("RGBA")
            max_w, max_h = CELL_W - 12, 150
            scale = min(max_w / im.width, max_h / im.height)
            size = (int(im.width * scale), int(im.height * scale))
            im = im.resize(size, Image.LANCZOS)
            canvas.paste(im, (int(x + (CELL_W - size[0]) / 2), int(y + 4 + (max_h - size[1]) / 2)), im)

        # 费用角标
        draw.rounded_rectangle((x + 6, y + 6, x + 34, y + 34), radius=13, fill=(41, 56, 87))
        cf = font(FONT_B, 14)
        cw = draw.textlength(str(cost), font=cf)
        draw.text((x + 20 - cw / 2, y + 10), str(cost), font=cf, fill=(224, 237, 255))

        # 名字
        nf = font(FONT_B, 15)
        nw = draw.textlength(name, font=nf)
        draw.text((x + (CELL_W - nw) / 2, y + 168), name, font=nf, fill=(235, 227, 204))

        # 一行效果
        lf2 = font(FONT, 12)
        lines = wrap(draw, line, lf2, CELL_W - 18)[:3]
        yy = y + 194
        for l in lines:
            draw.text((x + 9, yy), l, font=lf2, fill=(168, 173, 189))
            yy += 16

    # 详情条
    d_w, d_h = 1420, 130
    d_x0 = W / 2 - d_w / 2
    d_y0 = sy(-390) - d_h / 2
    draw.rounded_rectangle((d_x0, d_y0, d_x0 + d_w, d_y0 + d_h), radius=12, fill=(18, 18, 22))

    tf = font(FONT_B, 18)
    draw.text((d_x0 + 26, d_y0 + 16), "盾击　· 攻击 · 0 费", font=tf, fill=(242, 230, 194))
    bf = font(FONT, 14)
    draw.text((d_x0 + 26, d_y0 + 48), "造成等同于当前护甲的伤害（并消耗全部护甲）", font=bf, fill=(194, 196, 204))
    draw.text((d_x0 + 26, d_y0 + 70), "升级后：「盾击+」造成等同于当前护甲的伤害 +4（并消耗全部护甲）",
              font=bf, fill=(194, 196, 204))

    # 翻页
    pf = font(FONT_B, 20)
    for cx, label in [(W / 2 - 150, "‹"), (W / 2 + 150, "›")]:
        y = sy(-272) - 22
        draw.rounded_rectangle((cx - 28, y, cx + 28, y + 44), radius=8, fill=(41, 43, 54))
        lw = draw.textlength(label, font=pf)
        draw.text((cx - lw / 2, y + 8), label, font=pf, fill=(230, 230, 235))

    pf2 = font(FONT, 14)
    pt = "1 / 2"
    pw = draw.textlength(pt, font=pf2)
    draw.text((W / 2 - pw / 2, sy(-272) - 12), pt, font=pf2, fill=(158, 161, 173))

    # 关闭（右上角，anchor (1,1) + 偏移 (-52, -40)，尺寸 136×46）
    cw_box, ch_box = 136, 46
    cx1 = W - 52 - cw_box
    cy1 = 40
    draw.rounded_rectangle((cx1, cy1, cx1 + cw_box, cy1 + ch_box), radius=8, fill=(51, 56, 66))
    cf2 = font(FONT_B, 16)
    label = "× 关闭"
    cw2 = draw.textlength(label, font=cf2)
    draw.text((cx1 + (cw_box - cw2) / 2, cy1 + 13), label, font=cf2, fill=(255, 255, 255))

    OUT.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(OUT, "PNG")
    print("写入", OUT)


if __name__ == "__main__":
    main()
