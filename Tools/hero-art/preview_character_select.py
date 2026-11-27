#!/usr/bin/env python3
"""角色选择界面的**布局预演图**（离线，不进 Unity）。

【为什么需要它】这一页的坐标全部来自代码里的数字（卡片 480×640、立绘 440、文字从 452 起…），
而 Unity 的 `UiKit.Anchor` 用的是"左上角 + pivot 跟随锚点"，肉眼算很容易差几十像素
（第一版就把一行文字算到了卡片外面）。这个脚本按**同一批数字**画一张 1920×1080 的图，
用来在进编辑器之前发现"字压到立绘上""文字溢出卡片""立绘太小"这类问题。

【它不是什么】不是像素级还原：字体渲染、行距、抗锯齿都和 Unity 不同，只能看**位置与比例**。

用法：
    python preview_character_select.py
输出：_output/2026-11-21-hero-art/preview_select.png
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "_output" / "2026-11-21-hero-art" / "preview_select.png"

W, H = 1920, 1080
CARD_W, CARD_H = 480, 640
CARD_GAP = 48
CARD_Y = -14                      # Unity: 卡片中心相对屏幕中心（向上为正）
ART_H = 500

FONT = "C:/Windows/Fonts/msyh.ttc"
FONT_B = "C:/Windows/Fonts/msyhbd.ttc"

HEROES = [
    {
        "id": "oathsworn", "name": "守誓者", "accent": (200, 161, 101),
        "tagline": "把誓言钉进铁里",
        "relic": "遗物　铁环　—　战斗开始时获得 6 点护甲",
    },
    {
        "id": "scavenger", "name": "拾荒者", "accent": (127, 168, 200),
        "tagline": "什么都能捡，什么都能扔",
        "relic": "遗物　宽口牌袋　—　手牌上限 +1（每回合多抽一张）",
    },
]


def font(path, size):
    return ImageFont.truetype(path, size)


def wrap(draw, text, f, max_w):
    """按宽度折断（中文逐字断）。"""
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


def rounded(draw, box, radius, fill):
    draw.rounded_rectangle(box, radius=radius, fill=fill)


def main():
    canvas = Image.new("RGB", (W, H), (11, 11, 14))
    draw = ImageDraw.Draw(canvas)

    # 顶部说明
    title_f = font(FONT_B, 48)
    sub_f = font(FONT, 20)
    t = "选择一位角色"
    tw = draw.textlength(t, font=title_f)
    draw.text(((W - tw) / 2, 92), t, font=title_f, fill=(245, 237, 214))

    sub = "两个人走的是同一条走廊，但手里的牌不是同一副。　点一张卡，以他开局。"
    sw = draw.textlength(sub, font=sub_f)
    draw.text(((W - sw) / 2, 158), sub, font=sub_f, fill=(153, 158, 173))

    total_w = len(HEROES) * CARD_W + (len(HEROES) - 1) * CARD_GAP
    start_x = (W - total_w) / 2
    card_top = H / 2 - CARD_Y - CARD_H / 2          # Unity y 向上 → 屏幕 y 向下

    for i, hero in enumerate(HEROES):
        x0 = start_x + i * (CARD_W + CARD_GAP)
        y0 = card_top
        accent = hero["accent"]

        # 卡片底：和 Unity 里同一个公式（0.085 + accent*0.10）
        bg = tuple(int((0.085 + c / 255 * 0.10) * 255) for c in accent)
        rounded(draw, (x0, y0, x0 + CARD_W, y0 + CARD_H), 14, bg)

        # 主色竖条（Unity: 距左 8、宽 4、上下各留 12）
        draw.rectangle((x0 + 8, y0 + 12, x0 + 12, y0 + CARD_H - 12), fill=accent)

        # 立绘：按 preserveAspect 的 fit 语义摆进 (CARD_W-8) × ART_H
        art_path = ROOT / "Assets" / "Resources" / "Characters" / (hero["id"] + ".png")
        if art_path.exists():
            art = Image.open(art_path).convert("RGBA")
            area_w, area_h = CARD_W - 8, ART_H
            scale = min(area_w / art.width, area_h / art.height)
            size = (int(art.width * scale), int(art.height * scale))
            art = art.resize(size, Image.LANCZOS)
            ax = int(x0 + 4 + (area_w - size[0]) / 2)
            ay = int(y0 + (area_h - size[1]) / 2)
            canvas.paste(art, (ax, ay), art)

        # 文字区（Unity 的锚点：卡片左上 + (30, -452) 这类偏移）
        left = x0 + 30
        width = CARD_W - 56

        name_f = font(FONT_B, 26)
        draw.text((left, y0 + 508), hero["name"], font=name_f, fill=accent)

        tag_f = font(FONT, 15)
        draw.text((left, y0 + 552), hero["tagline"], font=tag_f, fill=(199, 196, 184))

        relic_f = font(FONT, 14)
        lines = wrap(draw, hero["relic"], relic_f, width)
        y = y0 + 578
        for line in lines:
            draw.text((left, y), line, font=relic_f, fill=(189, 199, 163))
            y += 19

    OUT.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(OUT, "PNG")
    print("写入", OUT)


if __name__ == "__main__":
    main()
