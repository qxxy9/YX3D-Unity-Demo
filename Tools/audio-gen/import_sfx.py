#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
用真实录音素材替换合成音（8 个），保留音乐性的 4 个合成音
==========================================================

【为什么要换】
纯合成能做出"正确"的频谱，但做不出"质感"。用户听完的反馈依次是：
"一惊一乍" → "攻击像鼓声" → "仿照一下其它游戏"。
前两个是我自己代码的 bug（包络参数没生效），第三个是方法本身的上限：
正弦 + 白噪声 = 电子鼓 + 静电，这是合成器的音色，不是世界的音色。

【素材来源与授权】
Kenney（www.kenney.nl）的游戏音效包，**CC0 1.0 Universal** ——
可商用、可修改、无需署名。完整授权文本见同目录 LICENSE-kenney-CC0.txt。
源文件已收进 Tools/audio-gen/sfx-src/，仓库自包含，不依赖网络。

为什么是 Kenney：它是独立游戏里用得最广的一套免费音效，
《杀戮尖塔》这类卡牌游戏在音效上要的"短、干、材质清楚"，
正好就是这套包的强项（impact_punch / impact_wood / book_flip / handle_coins）。

【换哪 8 个，留哪 4 个】
换（有明确物理原型，录音比合成好）：
    命中 / 受击 / 格挡 / 抽牌 / 出牌 / 敌人倒下 / 金币 / 点击

留（音乐性 > 物理性，合成反而可控）：
    回血 / 胜利 / 失败 / 遗物 —— 这四个是和弦音高，录音素材不对路。

【处理流程】每一步都有理由，不是随手加的
1. 截断：录音带着尾部混响和静音，直接用会拖。以「峰值 -45dB」为界找最后一点能量。
2. 最短 80ms / 最长按时长上限：太短的截断会把起音削掉；太长会拖在战斗节奏里。
3. 淡出 25ms：硬截断会"咔"一声（这是数字音频最典型的瑕疵）。
4. RMS 归一化（不是峰值归一化）：人耳感知的是平均能量。
   按峰值归一化会让本来就"尖"的音听起来比"闷"的音小很多。
5. 峰值保护：归一化后若峰值超过 -3dBFS 就整体下调，避免削波。

用法：<venv python> Tools/audio-gen/import_sfx.py
前置：先跑 make_sfx.py（它负责另外 4 个合成音）
"""

import math
import time
import wave
from pathlib import Path

import numpy as np

SR = 44100
PEAK_CEILING_DBFS = -3.0

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "Tools" / "audio-gen" / "sfx-src"
OUT_DIR = ROOT / "Assets" / "Resources" / "Audio"

# (输出名, 源文件名, 最长时长秒, 目标RMS, 高通Hz, 变调)
# 目标 RMS 的差异就是"层次"：命中/受击最实，抽牌和点击最轻。
#
# 高通 Hz：impact_soft_heavy 的低频占比 99%，高通到 120Hz 之后中频仍只有 1%
# —— 它的能量全挤在 120~150Hz，切不动。**这类素材只能换，不能滤。**
# 所以受击与死亡改用 impact_punch_heavy（中频 17%），再用变调压闷。
#
# 变调：<1 是降调（同时会拉长）。受击 0.88、死亡 0.72 —— 同一个"打击"声
# 降调后就变成"更重、更闷的一下"，这是游戏音效里常用的复用手法。
MAPPING = [
    # v5：打击类整体提了约 3dB（RMS 0.075→0.110）。用户反馈"打击声音太小"——
    # 原因是 RMS 归一化定得太保守，真实打击音的能量集中在极短的瞬态里，
    # 平均 RMS 天然偏低，按 0.075 对齐就等于把它压小了。
    ("sfx_hit",       "impact_punch_heavy_002", 0.26, 0.110,  60.0, 1.00),
    ("sfx_hurt",      "impact_punch_heavy_001", 0.30, 0.100,  80.0, 0.88),
    ("sfx_block",     "impact_wood_medium_002", 0.26, 0.075,   0.0, 1.00),
    ("sfx_draw",      "book_flip_3",            0.20, 0.045,   0.0, 1.00),
    ("sfx_card_play", "cloth_4",                0.26, 0.055,   0.0, 1.00),
    ("sfx_enemy_die", "impact_punch_heavy_000", 0.50, 0.095,  70.0, 0.72),
    ("sfx_gold",      "handle_coins",           0.45, 0.060,   0.0, 1.00),
    # v5：点击换掉 ui_click4。它低频占比 0% —— 全是高频瞬态，听感像硬塑料开关。
    # 换 ui_click1（低频 55%，有"闷"的成分），再降调 0.85 把高频压下去，更像木头。
    ("sfx_click",     "ui_click1",              0.12, 0.034,   0.0, 0.85),
]

MIN_MS = 30.0

# 脚步声：5 个变体，文件名必须带三位序号（FootstepPlayer 按 000~004 硬找）
STEP_PREFIX = "footstep_concrete_"
STEP_COUNT = 5
STEP_MAX_SEC = 0.22
STEP_RMS = 0.052          # 比战斗音轻一档：它每秒都在响，不能抢
STEP_HP_HZ = 90.0
FADE_IN_MS = 2.0
FADE_OUT_MS = 25.0
FLOOR_DB = -45.0


def read_wav(path):
    with wave.open(str(path), "rb") as w:
        n = w.getnframes()
        ch = w.getnchannels()
        sw = w.getsampwidth()
        sr = w.getframerate()
        raw = w.readframes(n)

    if sw != 2:
        raise ValueError(f"{path.name}: 只支持 16bit PCM（实际 {sw*8}bit）")

    data = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    if ch > 1:
        data = data.reshape(-1, ch).mean(axis=1)

    # 采样率不对就线性重采样（不追求高保真，因为源基本都已是 44.1k）
    if sr != SR and len(data) > 1:
        idx = np.linspace(0, len(data) - 1, int(len(data) * SR / sr))
        data = np.interp(idx, np.arange(len(data)), data)

    return data


def trim(x, max_seconds):
    """以 -45dB 为静音阈值，找到最后一个有效采样。"""
    peak = float(np.max(np.abs(x)))
    if peak <= 1e-9:
        return x

    thresh = peak * (10.0 ** (FLOOR_DB / 20.0))
    above = np.where(np.abs(x) > thresh)[0]
    end = int(above[-1]) + 1 if len(above) else len(x)

    end = max(end, int(SR * MIN_MS / 1000.0))
    end = min(end, int(SR * max_seconds), len(x))
    return x[:end]


def fade(x, in_ms, out_ms):
    x = x.copy()
    a = max(1, int(SR * in_ms / 1000.0))
    b = max(1, int(SR * out_ms / 1000.0))
    a = min(a, len(x) - 1)
    b = min(b, len(x) - 1)
    x[:a] *= np.linspace(0.0, 1.0, a)
    x[-b:] *= np.linspace(1.0, 0.0, b)
    return x


def normalize_rms(x, target_rms):
    rms = float(np.sqrt(np.mean(x ** 2)))
    if rms > 1e-9:
        x = x * (target_rms / rms)

    peak = float(np.max(np.abs(x)))
    if peak > 0:
        dbfs = 20.0 * math.log10(peak)
        if dbfs > PEAK_CEILING_DBFS:
            x = x * (10.0 ** ((PEAK_CEILING_DBFS - dbfs) / 20.0))
    return x


def write_wav(path, samples):
    """写 wav。

    【为什么要重试】Unity 在后台导入素材时会短暂锁住 Assets 下的文件，
    这时写入会抛 PermissionError。不是权限问题，是"等它两秒就好"。
    """
    ints = np.clip(samples, -1.0, 1.0)
    ints = (ints * 32767.0).astype(np.int16)
    payload = ints.tobytes()

    last = None
    for attempt in range(8):
        try:
            with wave.open(str(path), "wb") as w:
                w.setnchannels(1)
                w.setsampwidth(2)
                w.setframerate(SR)
                w.writeframes(payload)
            return
        except PermissionError as e:
            last = e
            time.sleep(0.5)

    raise last


def low_ratio(x, cutoff=150.0):
    spec = np.abs(np.fft.rfft(x)) ** 2
    freqs = np.fft.rfftfreq(len(x), 1.0 / SR)
    total = float(np.sum(spec)) + 1e-12
    return float(np.sum(spec[freqs < cutoff])) / total


def band_ratio(x, lo, hi):
    spec = np.abs(np.fft.rfft(x)) ** 2
    freqs = np.fft.rfftfreq(len(x), 1.0 / SR)
    total = float(np.sum(spec)) + 1e-12
    return float(np.sum(spec[(freqs >= lo) & (freqs < hi)])) / total


def highpass(x, hz):
    """一阶高通。用来削掉"轰"的部分，保留瞬态。"""
    if hz <= 0:
        return x
    a = math.exp(-2.0 * math.pi * hz / SR)
    y = np.zeros_like(x)
    prev = 0.0
    for i in range(len(x)):
        prev = (1.0 - a) * x[i] + a * prev
        y[i] = x[i] - prev
    return y


def pitch_shift(x, factor):
    """变调。factor < 1 = 降调 + 拉长。

    用线性插值重采样实现（不追求高质量变调器，因为这里只是把同一个打击声
    "变重一点"，轻微的插值损失反而是想要的粗糙感）。
    """
    if abs(factor - 1.0) < 1e-6:
        return x
    n = max(2, int(len(x) / factor))
    idx = np.linspace(0.0, len(x) - 1.0, n)
    return np.interp(idx, np.arange(len(x), dtype=np.float64), x)


def main():
    if not SRC_DIR.exists():
        print("找不到源目录:", SRC_DIR)
        raise SystemExit(1)

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    print("源：", SRC_DIR)
    print("出：", OUT_DIR)
    print()
    print("%-14s %-26s %7s %7s %8s %8s %8s"
          % ("输出", "来源", "时长s", "RMS", "峰值dB", "低频%", "中频%"))

    problems = []
    for out_name, src_name, max_sec, target_rms, hp_hz, pitch in MAPPING:
        src = SRC_DIR / (src_name + ".wav")
        if not src.exists():
            problems.append(f"{out_name}: 缺源文件 {src.name}")
            continue

        audio = read_wav(src)
        audio = pitch_shift(audio, pitch)
        audio = trim(audio, max_sec)
        audio = highpass(audio, hp_hz)
        audio = fade(audio, FADE_IN_MS, FADE_OUT_MS)
        audio = normalize_rms(audio, target_rms)

        write_wav(OUT_DIR / (out_name + ".wav"), audio)

        secs = len(audio) / SR
        rms = float(np.sqrt(np.mean(audio ** 2)))
        peak_db = 20.0 * math.log10(max(float(np.max(np.abs(audio))), 1e-9))
        low = low_ratio(audio) * 100.0
        mid = band_ratio(audio, 200.0, 3000.0) * 100.0

        print("%-14s %-26s %7.2f %7.4f %8.1f %7.1f %7.1f"
              % (out_name, src_name, secs, rms, peak_db, low, mid))

        if secs < 0.03:
            problems.append(f"{out_name}: 截完只剩 {secs:.2f}s，可能削掉了起音")
        if peak_db > PEAK_CEILING_DBFS + 0.2:
            problems.append(f"{out_name}: 峰值 {peak_db:.1f}dB 超过天花板")
        # 【关键判据】"低频占绝大多数 且 中频几乎没有" = 只剩轰，那就是鼓。
        # 注意不能只看中频：金币几乎全在高频（中频只有 2.4%），但那是"叮"不是鼓，
        # 所以必须两个条件同时成立才判不合格。
        if low > 90.0 and mid < 5.0:
            problems.append(f"{out_name}: 低频 {low:.0f}% 且中频只有 {mid:.1f}%，听感会是鼓/轰")

    print()
    if problems:
        print("!! 有 %d 个问题：" % len(problems))
        for p in problems:
            print("   -", p)
        raise SystemExit(1)

    # ————————————————————————————————————————————————
    # 脚步：5 个变体单独处理（不走 MAPPING，因为是一对多）
    # ————————————————————————————————————————————————
    print()
    print("%-24s %7s %7s %7s" % ("脚步变体", "时长s", "RMS", "低频%"))
    step_ok = 0
    for i in range(STEP_COUNT):
        name = "%s%03d" % (STEP_PREFIX, i)
        src = SRC_DIR / (name + ".wav")
        if not src.exists():
            problems.append(f"{name}: 缺源文件")
            continue

        audio = read_wav(src)
        audio = trim(audio, STEP_MAX_SEC)
        audio = highpass(audio, STEP_HP_HZ)
        audio = fade(audio, 2.0, 20.0)
        audio = normalize_rms(audio, STEP_RMS)
        write_wav(OUT_DIR / (name + ".wav"), audio)

        rms = float(np.sqrt(np.mean(audio ** 2)))
        print("%-24s %7.2f %7.4f %7.1f"
              % (name, len(audio) / SR, rms, low_ratio(audio) * 100.0))
        step_ok += 1

    if step_ok == 0:
        problems.append("脚步：一个变体都没生成")

    print()
    print("已用 CC0 真实录音替换 %d 个音效，脚步 %d 个变体（其余 4 个合成音保持不变）。"
          % (len(MAPPING), step_ok))


if __name__ == "__main__":
    main()
