#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
环境底噪生成器
==============

【为什么需要它：这是一条心理声学事实，不是"加点氛围"】
在**绝对安静**的环境里，任何突然出现的声音都是惊吓。同一记打击音，
在有稳定背景底噪时听感是"融入"，在 0 背景时听感是"吓一跳"。
用户最早抱怨的"一惊一乍"，有一部分不是音效本身，而是它出现时背景是 0。

所以底噪的作用不是"好听"，是**给所有音效一个参考电平**。

【为什么是合成的，不是找素材】
走廊需要的不是"某段音乐"，而是"没有内容的空气声"——
低频嗡鸣 + 极轻的气流。这类声音用正弦和噪声算出来比任何素材都干净：
没有版权、没有循环接缝问题（可以精确控制周期）、可以压低到几乎注意不到。

【无缝循环怎么保证】
1. 所有正弦与 LFO 的频率都取 1/时长 的整数倍 —— 20 秒里正好走完整数个周期，
   循环点上相位天然对齐，不会"咔"一下。
2. 噪声做不到这点，所以末尾 2 秒与开头 2 秒做**等功率交叉淡化**：
   循环播放时听到的是"尾巴淡出 + 开头淡入"，接缝处能量连续。

用法：<venv python> Tools/audio-gen/make_ambience.py
输出：Assets/Resources/Audio/ambience_corridor.wav
"""

import math
import wave
from pathlib import Path

import numpy as np

SR = 44100
DURATION = 20.0          # 循环长度（秒）
XFADE = 2.0              # 交叉淡化长度（秒）
TARGET_RMS = 0.022       # 极低：能感觉到，但注意不到

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets" / "Resources" / "Audio"


def white(n, seed):
    return np.random.default_rng(seed).uniform(-1.0, 1.0, n)


def onepole_lp(x, cutoff, sr=SR):
    a = math.exp(-2.0 * math.pi * cutoff / sr)
    y = np.zeros_like(x)
    prev = 0.0
    for i in range(len(x)):
        prev = (1.0 - a) * x[i] + a * prev
        y[i] = prev
    return y


def onepole_hp(x, cutoff, sr=SR):
    return x - onepole_lp(x, cutoff, sr)


def main():
    n = int(SR * DURATION)
    t = np.arange(n, dtype=np.float64) / SR

    # ——— 低频层：石质走廊的"体感" ———
    # 频率全部取 20 秒的整数倍（55×20=1100、82.5×20=1650、110×20=2200），循环点相位对齐。
    # LFO 频率取 1/20 的整数倍（0.05 / 0.10 / 0.15），同样能整除循环长度。
    drone = np.zeros(n)
    layers = (
        (55.0, 0.50, 0.05, 0.0),
        (82.5, 0.26, 0.10, 1.7),
        (110.0, 0.14, 0.15, 3.1),
    )
    for freq, amp, lfo_hz, phase in layers:
        lfo = 0.60 + 0.40 * np.sin(2.0 * np.pi * lfo_hz * t + phase)
        drone += amp * np.sin(2.0 * np.pi * freq * t + phase * 0.3) * lfo

    # ——— 空气层：极轻的气流 ———
    # 带宽 120~700 Hz：低于 120 会和 drone 打架，高于 700 会变成"嘶"抢耳朵。
    air = white(n, 7)
    air = onepole_hp(air, 120.0)
    air = onepole_lp(air, 700.0)
    air *= 0.55 + 0.45 * np.sin(2.0 * np.pi * 0.05 * t + 0.9)

    mix = drone * 0.55 + air * 0.30

    # ——— 无缝循环：末尾与开头交叉淡化 ———
    xf = int(SR * XFADE)
    head = mix[:xf].copy()
    tail = mix[-xf:].copy()
    # 等功率淡化（线性淡化在接缝处会掉 3dB，听感像"呼吸"）
    w = np.linspace(0.0, 1.0, xf)
    fade_in = np.sqrt(w)
    fade_out = np.sqrt(1.0 - w)

    body = mix[:-xf].copy()
    body[:xf] = tail * fade_out + head * fade_in

    # 电平：目标是"存在感"而不是"内容"
    rms = float(np.sqrt(np.mean(body ** 2)))
    body *= TARGET_RMS / max(1e-9, rms)

    peak = float(np.max(np.abs(body)))
    print("循环长度 %.1fs，RMS %.4f，峰值 %.1f dBFS"
          % (len(body) / SR, float(np.sqrt(np.mean(body ** 2))),
             20.0 * math.log10(max(peak, 1e-9))))

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    out = OUT_DIR / "ambience_corridor.wav"
    ints = (np.clip(body, -1.0, 1.0) * 32767.0).astype(np.int16)
    with wave.open(str(out), "wb") as w2:
        w2.setnchannels(1)
        w2.setsampwidth(2)
        w2.setframerate(SR)
        w2.writeframes(ints.tobytes())

    print("已写出：", out, "（%.1f MB）" % (out.stat().st_size / 1048576.0))


if __name__ == "__main__":
    main()
