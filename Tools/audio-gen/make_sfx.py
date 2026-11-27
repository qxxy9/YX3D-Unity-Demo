#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
yx3d 音效合成器（v3 · 材料声版）
================================

【v3 修的关键 bug —— 这是"声音奇怪"的真正原因】

v1/v2 的包络函数是：

    def env_ad(n, attack, decay, curve):
        a = int(SR * attack)
        d = n - a
        de = np.exp(-curve * np.linspace(0, 1, d))   # decay 一次都没用到

`decay` 参数被接收、被传值，但**函数体里从未使用**。于是每个音的衰减都
横跨它的完整时长：`dur=0.32` 的命中，低频从 170Hz 拖了 320ms 才消失。

低频正弦 + 几百毫秒缓慢衰减 = **鼓**。这不是"音色没调好"，是包络的节奏错了。
抽牌的"嘶——"同理：噪声本该 80ms 散掉，实际拖了 110ms，而且缺纸面颗粒的起伏。

v3 把 decay 变成真实时间常数（衰减到 e^-curve 所需的秒数），
所有音的节奏才第一次由参数真正控制。

【v3 的听感原则：合成"材料"，不是合成"音高"】

v1/v2 用"正弦扫频 + 白噪声"，做出来的东西像电子鼓和静电。
真实世界的短音效 = **瞬态 + 材质共振 + 极短的重量感**，三层缺一不可：

  接触层  宽带噪声，1~5ms 起音，40~60ms 散掉   → 让人听见"碰到了"
  材质层  少数几个共振峰（木头/金属/纸），各带独立衰减 → 让人听出"碰的是什么"
  重量层  一记很短的 150Hz 左右，**30ms 内必须消失** → 只给分量，不给"鼓"

凡是有 150Hz 以下长尾的音，听感都会变成鼓/雷。v3 里重量层的衰减全部压到 30~45ms。

【其他不变】
- 44.1kHz / 16bit / mono，峰值 -9 dBFS，输出目录与文件名不变。
- 程序化合成：无版权风险，参数可复现，改一个数字重跑即可。

用法：<venv python> Tools/audio-gen/make_sfx.py
"""

import math
import wave
from pathlib import Path

import numpy as np

SR = 44100
PEAK_DBFS = -9.0

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets" / "Resources" / "Audio"


# ————————————————————————————————————————————————
# 基础工具
# ————————————————————————————————————————————————

def t_axis(seconds):
    return np.arange(int(SR * seconds), dtype=np.float64) / SR


def white(n, seed):
    return np.random.default_rng(seed).uniform(-1.0, 1.0, n)


def env_ad(n, attack, decay, curve=3.0):
    """攻击-衰减包络。

    v3 修复：decay 现在是**真实秒数**（衰减到 e^-curve 所需时间）。
    v1/v2 里这个参数被完全忽略，导致所有音都在整个时长里缓慢衰减 ——
    低频因此拖成长尾，听感变成"鼓"。这一行改动是 v3 最重要的改动。

    参数：
      attack  起音时长（秒）
      decay   衰减时间常数（秒）
      curve   衰减深度，3.0 ≈ 衰减到 5%
    """
    a = max(1, int(SR * attack))
    a = min(a, n - 1)
    d = n - a

    at = np.linspace(0.0, 1.0, a, endpoint=False)
    tt = np.arange(d, dtype=np.float64) / SR
    de = np.exp(-curve * tt / max(1e-4, decay))
    return np.concatenate([at, de])


def onepole_lp(x, cutoff_fn, sr=SR):
    y = np.zeros_like(x)
    prev = 0.0
    n = len(x)
    for i in range(n):
        fc = cutoff_fn(i) if callable(cutoff_fn) else cutoff_fn
        a = math.exp(-2.0 * math.pi * fc / sr)
        prev = (1.0 - a) * x[i] + a * prev
        y[i] = prev
    return y


def onepole_hp(x, cutoff_fn, sr=SR):
    return x - onepole_lp(x, cutoff_fn, sr)


def sweep_sine(n, f0, f1, curve=2.0):
    u = np.linspace(0.0, 1.0, n)
    if curve != 1.0:
        u = u ** curve
    freq = f0 + (f1 - f0) * u
    phase = 2.0 * np.pi * np.cumsum(freq) / SR
    return np.sin(phase)


def soft_clip(x, drive=1.6):
    return np.tanh(x * drive) / math.tanh(drive)


def comb_tail(x, delay_s, feedback=0.24, wet=0.10):
    d = int(SR * delay_s)
    out = x.copy()
    for i in range(d, len(x)):
        out[i] += out[i - d] * feedback
    return x * (1.0 - wet) + out * wet


def soften_attack(x, ms):
    k = int(SR * ms / 1000.0)
    if k <= 1 or k >= len(x):
        return x
    x = x.copy()
    x[:k] *= np.linspace(0.0, 1.0, k) ** 1.4
    return x


def fade_edges(x, ms=3.0):
    k = max(1, int(SR * ms / 1000.0))
    if len(x) <= 2 * k:
        return x
    ramp = np.linspace(0.0, 1.0, k)
    x[:k] *= ramp
    x[-k:] *= ramp[::-1]
    return x


def grain_noise(n, seed, min_ms=2.5, max_ms=6.0, min_gap_ms=1.2, max_gap_ms=4.0, peak=1.0):
    """v3 新增：颗粒化噪声。

    连续白噪声听起来像"静电嘶嘶"；真实纸面/布料的摩擦是**一堆极短的小脉冲**。
    把噪声切成 2~6ms 的颗粒、随机间隔、各自带汉宁窗，就能听出"沙沙"而不是"嘶——"。
    """
    rng = np.random.default_rng(seed)
    out = np.zeros(n)
    pos = 0
    while pos < n:
        glen = int(SR * rng.uniform(min_ms, max_ms) / 1000.0)
        glen = max(2, min(glen, n - pos))
        amp = rng.uniform(0.35, peak)
        seg = white(glen, seed + pos) * np.hanning(glen) * amp
        out[pos:pos + glen] += seg
        pos += glen + int(SR * rng.uniform(min_gap_ms, max_gap_ms) / 1000.0)
    return out


def polish(x, wet=0.09, delay=0.042, feedback=0.22):
    """去 sub-bass → 轻混响 → 高频滚降。顺序不能换（先混响后低通会把尾巴削没）。"""
    y = onepole_hp(x, 70)
    y = comb_tail(y, delay, feedback, wet)
    y = onepole_lp(y, 6500)
    return y


def normalize(x, peak_dbfs=PEAK_DBFS):
    peak = float(np.max(np.abs(x)))
    if peak < 1e-9:
        return x
    return x * (10.0 ** (peak_dbfs / 20.0) / peak)


def finish(x, attack_ms=0.0, wet=0.09):
    if attack_ms > 0:
        x = soften_attack(x, attack_ms)
    x = polish(x, wet=wet)
    x = fade_edges(x, 3.0)
    return normalize(x)


# ————————————————————————————————————————————————
# 音效
# ————————————————————————————————————————————————

def sfx_card_play(seed=11):
    """出牌（当前未接入）。纯纸牌摩擦，颗粒化处理。"""
    dur = 0.22
    n = int(SR * dur)

    rub = grain_noise(n, seed, 2.0, 5.0, 1.0, 3.0)
    rub = onepole_hp(rub, 1400)
    rub = onepole_lp(rub, 5000)
    rub *= env_ad(n, 0.010, 0.11, 3.2)

    return finish(rub, attack_ms=0.0, wet=0.06)


def sfx_hit(seed=23):
    """命中 —— 三层"材料声"，不是"敲鼓"。

    v2 的问题：170→85Hz 的正弦按完整时长衰减（因为 env_ad 的 bug），
    低频拖了 320ms ⇒ 听感就是鼓。

    v3：
      接触层  噪声 600~5200Hz，45ms 散掉 —— "碰到了"
      锐利层  噪声 4kHz 以上，12ms —— 那一记边缘感
      重量层  160Hz 正弦，**30ms 内消失** —— 只给分量，不给鼓
    """
    dur = 0.20
    n = int(SR * dur)
    t = t_axis(dur)

    contact = white(n, seed)
    contact = onepole_hp(contact, 600)
    contact = onepole_lp(contact, 5200)
    contact *= env_ad(n, 0.0015, 0.045, 4.0)

    sharp = onepole_hp(white(n, seed + 1), 4200)
    sharp *= env_ad(n, 0.0008, 0.012, 5.0) * 0.55

    # 重量层：40ms 就没了。这是"不像鼓"的关键 ——
    # 鼓的定义是"低频持续几百毫秒"，只要把它压到 40ms，同一个频率也不会是鼓。
    weight = np.sin(2.0 * np.pi * 160.0 * t) * env_ad(n, 0.0012, 0.030, 5.0) * 0.50
    weight = soft_clip(weight, 1.3)

    return finish(contact * 0.95 + sharp + weight, attack_ms=1.2, wet=0.07)


def sfx_block(seed=37):
    """格挡：木头/皮革。260Hz 基频 + 两个泛音，各自独立衰减（不经过 env_ad）。"""
    dur = 0.30
    n = int(SR * dur)
    t = t_axis(dur)

    body = np.zeros(n)
    for ratio, gain, decay in ((1.0, 0.55, 16.0), (1.92, 0.24, 26.0), (2.87, 0.10, 38.0)):
        f = 260.0 * ratio
        body += gain * np.sin(2 * np.pi * f * t + seed * 0.07 * ratio) * np.exp(-t * decay)

    thud = onepole_lp(white(n, seed), 1800) * env_ad(n, 0.003, 0.045, 5.0) * 0.45

    return finish(body + thud, attack_ms=2.0, wet=0.12)


def sfx_hurt(seed=41):
    """玩家受击：比命中更闷，但同样不许拖低频。

    150→80Hz 只维持 60ms，之后交给低通噪声的"闷"。
    """
    dur = 0.30
    n = int(SR * dur)

    thud = sweep_sine(n, 200, 110, curve=0.8) * env_ad(n, 0.002, 0.050, 4.5)
    thud = soft_clip(thud, 1.6)

    # 【自检逼出来的改动】第一版 hurt 的低频占比 56.8%，自检直接判"像鼓"。
    # 修法不是把 thud 调小声，而是**把中频的"闷"抬上来** ——
    # 受击的听感应该来自"闷"，不是"沉"。低频只是底下一层，不能当主体。
    dull = onepole_lp(white(n, seed), 1200) * env_ad(n, 0.004, 0.10, 3.6) * 0.90

    return finish(thud * 0.42 + dull, attack_ms=2.5, wet=0.10)


def sfx_draw(seed=53):
    """抽牌：纸牌在手里滑了一下。

    v2 是连续高通噪声 —— 听感是"嘶"，不是"沙"。
    v3 改成颗粒化：2.5~6ms 的小脉冲，随机间隔 1.2~4ms。
    这层颗粒感就是"纸张"和"静电"的区别。
    """
    dur = 0.09
    n = int(SR * dur)

    rub = grain_noise(n, seed, 2.0, 5.0, 1.0, 3.2)
    rub = onepole_hp(rub, 1300)
    rub = onepole_lp(rub, 5200)

    # 第二段更轻（翻过第二张），整体包络让它"扫过去"
    rub *= env_ad(n, 0.005, 0.045, 2.4)

    return finish(rub, attack_ms=0.0, wet=0.05)


def sfx_enemy_die(seed=67):
    """敌人倒下：下沉的钝响 + 尘灰。低频也只拖 180ms，不拖全程。"""
    dur = 0.55
    n = int(SR * dur)

    fall = sweep_sine(n, 190, 70, curve=1.15) * env_ad(n, 0.006, 0.18, 3.0)
    fall = soft_clip(fall, 1.5)

    dust = grain_noise(n, seed + 3, 4.0, 12.0, 2.0, 8.0)
    dust = onepole_lp(dust, 1800)
    dust *= env_ad(n, 0.008, 0.20, 3.0) * 0.55

    return finish(fall + dust, attack_ms=7.0, wet=0.18)


def sfx_heal(seed=71):
    """回血：柔和上行两音。"""
    dur = 0.55
    n = int(SR * dur)
    t = t_axis(dur)

    warm = np.zeros(n)
    for f, delay, g in ((523.25, 0.0, 0.50), (783.99, 0.11, 0.34)):
        start = int(SR * delay)
        seg = t[: n - start]
        tone = np.sin(2 * np.pi * f * seg) + 0.22 * np.sin(2 * np.pi * f * 2 * seg)
        warm[start:] += tone * env_ad(n - start, 0.020, 0.32, 3.0) * g

    return finish(warm, attack_ms=15.0, wet=0.16)


def sfx_victory(seed=83):
    """战斗胜利：大三和弦上行。这一声是"松一口气"，不是"爆炸"。"""
    dur = 0.95
    n = int(SR * dur)
    t = t_axis(dur)

    out = np.zeros(n)
    notes = ((523.25, 0.00, 0.52), (659.25, 0.11, 0.46), (783.99, 0.22, 0.50), (1046.50, 0.36, 0.40))
    for f, delay, g in notes:
        start = int(SR * delay)
        seg_t = t[: n - start]
        tone = np.sin(2 * np.pi * f * seg_t) + 0.26 * np.sin(2 * np.pi * f * 2 * seg_t)
        out[start:] += tone * env_ad(n - start, 0.020, 0.42, 2.8) * g

    return finish(out, attack_ms=16.0, wet=0.20)


def sfx_defeat(seed=97):
    """陨落：小调下行，慢起、长尾。"""
    dur = 1.10
    n = int(SR * dur)
    t = t_axis(dur)

    out = np.zeros(n)
    notes = ((440.00, 0.00, 0.52), (349.23, 0.24, 0.48), (293.66, 0.50, 0.58))
    for f, delay, g in notes:
        start = int(SR * delay)
        seg_t = t[: n - start]
        tone = np.sin(2 * np.pi * f * seg_t) + 0.18 * np.sin(2 * np.pi * f * 1.5 * seg_t)
        out[start:] += tone * env_ad(n - start, 0.030, 0.50, 2.4) * g

    return finish(out, attack_ms=20.0, wet=0.22)


def sfx_click(seed=101):
    """UI 点击：木头"嗒"。比 v2 的 900Hz 正弦更像按钮，不像电子提示音。"""
    dur = 0.055
    n = int(SR * dur)
    t = t_axis(dur)

    body = np.zeros(n)
    for ratio, gain, decay in ((1.0, 0.6, 90.0), (2.35, 0.22, 150.0)):
        body += gain * np.sin(2 * np.pi * 420.0 * ratio * t) * np.exp(-t * decay)

    tick = onepole_hp(white(n, seed), 3000) * env_ad(n, 0.0006, 0.008, 6.0) * 0.35

    return finish(body + tick, attack_ms=0.8, wet=0.04)


def sfx_gold(seed=103):
    """金币：两记短 ping。"""
    dur = 0.30
    n = int(SR * dur)
    t = t_axis(dur)

    out = np.zeros(n)
    for f, delay, g in ((1046.5, 0.0, 1.0), (1318.5, 0.07, 0.70)):
        start = int(SR * delay)
        seg_t = t[: n - start]
        tone = (np.sin(2 * np.pi * f * seg_t) + 0.25 * np.sin(2 * np.pi * f * 2.0 * seg_t)) * np.exp(-seg_t * 16.0)
        out[start:] += tone * g

    return finish(out, attack_ms=5.0, wet=0.10)


def sfx_relic(seed=107):
    """获得遗物：水晶三连。"""
    dur = 0.45
    n = int(SR * dur)
    t = t_axis(dur)

    out = np.zeros(n)
    for f, delay, g in ((784.0, 0.00, 0.55), (1046.5, 0.07, 0.46), (1318.5, 0.14, 0.40)):
        start = int(SR * delay)
        seg_t = t[: n - start]
        tone = np.sin(2 * np.pi * f * seg_t) + 0.28 * np.sin(2 * np.pi * f * 2.01 * seg_t)
        out[start:] += tone * env_ad(n - start, 0.015, 0.22, 3.6) * g

    return finish(out, attack_ms=10.0, wet=0.16)


TRACKS = {
    "sfx_card_play": sfx_card_play,
    "sfx_hit": sfx_hit,
    "sfx_block": sfx_block,
    "sfx_hurt": sfx_hurt,
    "sfx_draw": sfx_draw,
    "sfx_enemy_die": sfx_enemy_die,
    "sfx_heal": sfx_heal,
    "sfx_victory": sfx_victory,
    "sfx_defeat": sfx_defeat,
    "sfx_click": sfx_click,
    "sfx_gold": sfx_gold,
    "sfx_relic": sfx_relic,
}


# ————————————————————————————————————————————————
# 写出 + 自检
# ————————————————————————————————————————————————

def write_wav(path, samples):
    data = np.clip(samples, -1.0, 1.0)
    ints = (data * 32767.0).astype(np.int16)
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(ints.tobytes())


def low_band_energy(samples, cutoff=150.0):
    """150Hz 以下能量占比 —— 这是"鼓不鼓"的客观指标。

    低频长尾是鼓/雷的听感来源。v3 把这层能量全部压到 45ms 以内，
    所以这个比例应该显著低于 v2。
    """
    spec = np.abs(np.fft.rfft(samples))
    freqs = np.fft.rfftfreq(len(samples), 1.0 / SR)
    total = float(np.sum(spec ** 2)) + 1e-12
    low = float(np.sum(spec[freqs < cutoff] ** 2))
    return low / total


def measure(samples):
    peak = float(np.max(np.abs(samples)))
    rms = float(np.sqrt(np.mean(samples ** 2)))
    dbfs = 20.0 * math.log10(peak) if peak > 0 else -999.0

    thresh = peak * 0.9
    idx = int(np.argmax(np.abs(samples) >= thresh))
    attack_ms = idx * 1000.0 / SR

    tail = samples[int(len(samples) * 0.8):]
    tail_ratio = float(np.sqrt(np.mean(tail ** 2))) / max(1e-9, rms)
    return dbfs, rms, attack_ms, tail_ratio, low_band_energy(samples)


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    print("输出目录:", OUT_DIR)
    print("%-16s %8s %7s %7s %9s %8s %8s"
          % ("名称", "时长(s)", "峰值dB", "RMS", "起音(ms)", "尾能比", "低频占比"))
    rows = []
    for name, fn in TRACKS.items():
        sig = fn()
        write_wav(OUT_DIR / (name + ".wav"), sig)
        dbfs, rms, attack_ms, tail_ratio, low = measure(sig)
        secs = len(sig) / SR
        print("%-16s %8.2f %7.1f %7.3f %9.1f %8.2f %7.1f%%"
              % (name, secs, dbfs, rms, attack_ms, tail_ratio, low * 100.0))
        rows.append((name, secs, dbfs, rms, attack_ms, tail_ratio, low))

    problems = []
    for name, secs, dbfs, rms, attack_ms, tail_ratio, low in rows:
        if abs(dbfs - PEAK_DBFS) > 0.6:
            problems.append(f"{name}: 峰值 {dbfs:.1f}dB 偏离目标 {PEAK_DBFS}dB")
        if secs < 0.03 or secs > 1.4:
            problems.append(f"{name}: 时长 {secs:.2f}s 超出 0.03~1.4s")
        if rms < 0.004:
            problems.append(f"{name}: RMS {rms:.4f} 过低")
        if name != "sfx_click" and attack_ms < 3.0 and name != "sfx_hit" and name != "sfx_hurt" and name != "sfx_block":
            problems.append(f"{name}: 起音 {attack_ms:.1f}ms 太快，会显得突兀")
        # v3 新硬约束：150Hz 以下能量占比超过 25% 基本就是"鼓/轰"了
        if low > 0.25:
            problems.append(f"{name}: 低频占比 {low*100:.1f}% 过高，听感会像鼓/轰")

    print()
    if problems:
        print("!! 有 %d 个指标不合格：" % len(problems))
        for p in problems:
            print("   -", p)
        raise SystemExit(1)
    print("全部 %d 个音效通过自检（峰值 %.0f dBFS，低频占比全部 <25%%。）" % (len(rows), PEAK_DBFS))


if __name__ == "__main__":
    main()
