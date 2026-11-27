#!/usr/bin/env python3
"""把生成出来的怪物立绘处理成可直接进 Unity 的素材（S114）。

做三件事，顺序不能换：
  ① 去背景 —— 从四角 floodfill。为什么不是"亮度阈值"：怪物身上有浅色部分
     （灰袍、烟雾、骨白），一刀切会把它们一起打穿；从边界连通才只吃真正的背景。
  ② 裁掉底部水印 —— 生成器在右下角盖了字，进游戏会跟着立牌一起显示。
     宁可少 70 像素也不要去擦字：擦出来的糊斑在 3D 立牌上比缺一条边更明显。
  ③ 统一到高 768 —— 和 Resources/Enemies 里现有立绘同一规格（PPU 100，Sprite）。
     尺寸不一致时，立牌的宽高比会跟着变，走廊里并排站的两只怪会一大一小。

用法：
    python Tools/enemy-art/cutout.py                      # 处理 _scratch/enemy-art 下全部
    python Tools/enemy-art/cutout.py in.png out.png       # 只处理一张
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

TARGET_HEIGHT = 768
BOTTOM_CROP = 78      # 水印高度（含一点余量）
MARGIN = 14           # 裁完内容后四周留白，免得贴边
FLOOD_THRESH = 58     # floodfill 容差：背景 240 左右，烟雾 190 左右，58 只吃背景
CORNER_CLEAR = (150, 100)   # 生成器在左上/右上角留了伪影，先清掉这块矩形


def cut_one(src, dst):
    im = Image.open(src).convert("RGBA")
    w, h = im.size

    # ① 先 floodfill。
    # 【★ 顺序不能反：先清角会失效】清角把种子像素本身变成透明黑，于是"从种子点向颜色
    # 相近的区域扩散"根本没有起点 —— 整张图一个像素都不会被填。第一版就是这么写的，
    # 成品透明率只有 2.4%（那四个角），其余全是白底。
    for corner in [(0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)]:
        ImageDraw.floodfill(im, corner, (255, 0, 255, 255), thresh=FLOOD_THRESH)

    px = im.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if r == 255 and g == 0 and b == 255:
                px[x, y] = (0, 0, 0, 0)

    # ② 再清角上的伪影。
    # 生成器偶尔在角落留一个白色符号，它和背景**不连通**（中间有缝），floodfill 吃不到，
    # 会被 getbbox() 算进前景 —— 成品左上角就挂一小块白斑。
    cw, ch = CORNER_CLEAR
    for box in [(0, 0, cw, ch), (w - cw, 0, w, ch), (0, h - ch, cw, h), (w - cw, h - ch, w, ch)]:
        im.paste((0, 0, 0, 0), box)

    # ③ 裁掉水印
    im = im.crop((0, 0, w, max(1, h - BOTTOM_CROP)))

    # ③ 白边处理 + 羽化
    #
    # 【为什么光 floodfill 不够】主体和背景的交界处是**抗锯齿像素**：它们既不是背景色、
    # 也不是主体色，而是两者按比例混出来的浅灰。二值抠图会把这一圈留下来，
    # 在深色甲壳兽身上就是一圈明显的白边（3D 立牌上尤其刺眼）。
    #
    # 做法：先把 alpha 收缩 1 像素（啃掉外圈的混合像素），再模糊 0.6 —— 边缘因此从
    # "硬切口 + 白圈"变成"略柔的实边"。收缩两次是因为第一版只收一次时白圈还剩半像素宽。
    alpha = im.getchannel("A")
    alpha = alpha.filter(ImageFilter.MinFilter(3))
    alpha = alpha.filter(ImageFilter.MinFilter(3))
    alpha = alpha.filter(ImageFilter.GaussianBlur(0.6))
    im.putalpha(alpha)

    # ④ 按不透明内容裁边 + 留白，再统一高度
    bbox = im.getbbox()
    if bbox:
        left = max(0, bbox[0] - MARGIN)
        top = max(0, bbox[1] - MARGIN)
        right = min(im.width, bbox[2] + MARGIN)
        bottom = min(im.height, bbox[3] + MARGIN)
        im = im.crop((left, top, right, bottom))

    scale = TARGET_HEIGHT / float(im.height)
    im = im.resize((max(1, int(round(im.width * scale))), TARGET_HEIGHT), Image.LANCZOS)

    im.save(dst)
    return im.size


def main():
    args = sys.argv[1:]
    if len(args) >= 2:
        print(os.path.basename(args[1]), cut_one(args[0], args[1]))
        return 0

    folder = "_scratch/enemy-art"
    out_dir = "Assets/Resources/Enemies"

    # 文件名映射写死：生成器的输出名是随机串，靠"最新一张"猜会错配。
    naming = [
        ("05-16-43", "ash_chanter.png"),
        ("05-17-28", "cinder_shell.png"),
    ]

    files = sorted(os.listdir(folder))
    for tag, out_name in naming:
        hit = [f for f in files if tag in f]
        if not hit:
            print("缺文件：" + tag)
            continue
        src = os.path.join(folder, hit[0])
        dst = os.path.join(out_dir, out_name)
        size = cut_one(src, dst)
        print(out_name + " ← " + hit[0] + "  " + str(size))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
