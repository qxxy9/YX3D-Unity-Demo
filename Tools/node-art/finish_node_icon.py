#!/usr/bin/env python3
"""节点图标收尾：去背景 → 裁切 → 居中留白 → 512×512 → 写进 Resources/Nodes。

【为什么需要这一步】ImageGen 出的图是 1024×1024 的**不透明** PNG：
背景有时是纯白、有时干脆把"透明棋盘格"画进像素里（两种都见过）。
Unity 那边只认带 alpha 的贴图，直接把原图丢进 Resources 会在地图里立一块白板。

【为什么不按"逐行建模"去猜棋盘格】棋盘的格子大小/相位每次都不同（这是踩过的坑），
但**颜色**极稳：两种灰白都接近中性且很亮（≥220、三通道差 ≤14）。
所以判据是"颜色"：全区扫一遍，吃掉所有亮中性像素。
这套图标是纯平面填色 + 粗黑描边，没有任何白色/浅灰填充（骨骼米白、招牌奶黄，
三通道差都 ≥20），所以不会误伤主体 —— 即使被描边围住的背景块也能一起清掉。

【只用 PIL，不引 numpy】本机默认解释器没装 numpy（装它会污染全局环境），
而这一步是 1024² 的一次性离线处理，纯 Python 的 BFS 几秒就跑完。

用法：
    python finish_node_icon.py <输入.png> <输出.png>
"""
import sys
from collections import deque
from pathlib import Path

from PIL import Image

TARGET = 512          # 现有节点图统一 512（2 的幂，不吃非 POT 缩放）
MARGIN = 0.06         # 四周留白比例（与 chest/rest_site 的观感对齐）
BG_MIN_CHANNEL = 220  # 背景最暗通道的下限
BG_MAX_SPREAD = 14    # 背景三通道最大差（中性灰/白）


def is_background(pixel) -> bool:
    r, g, b = pixel[0], pixel[1], pixel[2]
    lo = min(r, g, b)
    spread = max(r, g, b) - lo
    return lo >= BG_MIN_CHANNEL and spread <= BG_MAX_SPREAD


def filter_speckles(bg: bytearray, w: int, h: int) -> bytearray:
    """把"不透明但只是噪点"的连通块也划进背景，返回最终的"保留"掩码。

    规则：最大的连通块一定留；其余块只有面积 ≥ MIN_BLOB 才留。
    阈值 400 的依据：一张 1024² 图里，任何**有意的**图形碎片（火花、飞溅）
    都在 20×20 以上；而压缩噪声的孤岛实测 1~6 像素。
    """
    MIN_BLOB = 400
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
    keep = bytearray(w * h)
    for members in blobs:
        if len(members) == biggest or len(members) >= MIN_BLOB:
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

    # 【★ 判据只看颜色、不看连通性】
    # 一开始写的是"从边界 BFS"，实测漏了两类：
    #   ① 被黑描边**围住**的背景块（尸堆那张，骨头和钱袋之间那一小块白）—— 边界到不了；
    #   ② 背景里夹在两种棋盘灰之间的过渡像素（lo≈210），压根不满足判据。
    # 而颜色本身极稳：这套图标是纯平面填色 + 粗黑描边，**没有任何白色/浅灰的填充**
    # （骨骼是米白、招牌是奶黄，三通道差都 ≥20，天然躲开判据）。
    # 所以直接全区按颜色抠，反而更干净；剩下非中性的压缩噪点交给下面的形状过滤。
    bg = bytearray(w * h)
    for y in range(h):
        row = y * w
        for x in range(w):
            if is_background(px[x, y]):
                bg[row + x] = 1

    # 【★ 必须再清一遍"噪点孤岛"】生成图的背景不是两种纯色，而是带压缩噪声的棋盘：
    # 夹在两种灰之间的过渡像素（lo≈210、三通道差≈20）不满足判据，BFS 会绕开它们，
    # 于是整片背景上撒着几百个 1~3 像素的不透明麻点（放大看是一层脏雾）。
    # 判据换成"形状"而不是"颜色"：与图标主体不连通、且很小的连通块一律当背景。
    keep = filter_speckles(bg, w, h)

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

    # 居中放进正方形画布（图标本身不能变形，只能补边）
    side = int(round(max(out.size) / (1.0 - 2 * MARGIN)))
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(out, ((side - out.width) // 2, (side - out.height) // 2), out)

    canvas = canvas.resize((TARGET, TARGET), Image.LANCZOS)
    dst.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(dst, "PNG")

    kept = sum(1 for p in canvas.getdata() if p[3] > 0)
    print("写入 %s（%d×%d，不透明像素 %.1f%%）" % (dst, TARGET, TARGET, kept * 100.0 / TARGET / TARGET))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
