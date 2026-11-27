#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
BGM 处理：无缝循环 + 电平对齐（支持多曲目）
============================================

【为什么需要这一步，而不是直接把 ogg 丢进 Resources 循环】
实测 Dungeon Ambience（206 秒）的首尾是**淡入淡出**的：

    开头 1s RMS 0.0004    结尾 1s RMS 0.0000

直接 loop ⇒ 每循环一次就有约 2 秒静音间隙，听感是"音乐停了又起"。
这是现成曲目最常见的坑 —— 它们是按"播放一次"设计的，不是按循环设计的。

【解法：等功率交叉淡化】
把结尾 4 秒与开头 4 秒混合成一段放在新文件开头，其余保持不变：

    out = [ tail*(1-w) + head*w ] + a[XFADE : -XFADE]

于是 out 的结尾（a[-XFADE]）与 out 的开头（tail 的起点，也是 a[-XFADE]）
时间上连续 ⇒ 循环点没有跳变，也没有静音。

为什么是等功率而不是线性：线性淡化在接缝处掉 3dB，
听感变成"呼吸"——一个周期一次的起伏，比直接断掉更容易被注意到。

【两条轨】
    bgm_night  地牢氛围（3:26）—— 黑夜模式专属
    bgm_day    森林主题（1:33）—— 普通模式
两首都是 OpenGameArt 的 CC0（可商用、无需署名）。

用法：<venv python> Tools/audio-gen/make_bgm.py
"""

import math
import os
import shutil
import subprocess
import sys
import wave
from pathlib import Path

import numpy as np

SR = 44100
TARGET_RMS = 0.045   # 目标电平（约 -27 dBFS）
PEAK_CEILING = -3.0  # 峰值天花板 dBFS

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "Tools" / "audio-gen" / "bgm-src"
OUT_DIR = ROOT / "Assets" / "Resources" / "Audio"

# (源文件名, 输出名, 交叉淡化秒数)
# 黑夜：地牢氛围，3 分半 —— 黑夜里玩家走得慢、看得少，长曲子不容易腻。
# 白天：森林主题，1 分半 —— 短一些但节奏明确，适合正常推进。
TRACKS = (
    ("dungeon002.ogg", "bgm_night", 4.0),
    ("forest_theme.mp3", "bgm_day", 4.0),
)


def read_wav_stereo(path):
    with wave.open(str(path), "rb") as w:
        n, ch = w.getnframes(), w.getnchannels()
        raw = w.readframes(n)
    a = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    if ch == 1:
        a = np.stack([a, a], axis=1)
    else:
        a = a.reshape(-1, ch)[:, :2]
    return a


def write_wav_stereo(path, data):
    ints = (np.clip(data, -1.0, 1.0) * 32767.0).astype(np.int16)
    with wave.open(str(path), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(ints.tobytes())


def find_ffmpeg():
    env = os.environ.get("FFMPEG")
    if env and Path(env).exists():
        return env
    found = shutil.which("ffmpeg")
    if found:
        return found
    guess = Path(r"C:/Users/23966/AppData/Local/JianyingPro/Apps/10.7.0.14095/ffmpeg.exe")
    if guess.exists():
        return str(guess)
    return None


def decode_source(src_name, ffmpeg, temp_wav):
    """把 ogg/mp3 解成 44.1k 立体声 wav（临时），返回路径。"""
    src = SRC_DIR / src_name
    if not src.exists():
        return None

    subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", str(src),
                    "-ac", "2", "-ar", str(SR), "-c:a", "pcm_s16le", str(temp_wav)],
                   check=True)
    return temp_wav


def build_loop(audio, xfade_sec):
    """等功率首尾交叉淡化，返回无缝循环的数组。"""
    fade = int(SR * xfade_sec)
    if fade * 2 >= len(audio):
        return None

    head = audio[:fade]
    tail = audio[-fade:]
    w = np.linspace(0.0, 1.0, fade)[:, None]
    blend = tail * np.sqrt(1.0 - w) + head * np.sqrt(w)

    body = audio[fade:-fade]
    return np.concatenate([blend, body], axis=0)


def apply_level(out):
    rms = float(np.sqrt(np.mean(out ** 2)))
    out = out * (TARGET_RMS / max(1e-9, rms))

    peak_db = 20.0 * math.log10(max(float(np.max(np.abs(out))), 1e-9))
    if peak_db > PEAK_CEILING:
        out = out * (10.0 ** ((PEAK_CEILING - peak_db) / 20.0))
    return out


def seam_check(out):
    """循环点自检：末尾 50ms 与开头 50ms 的电平差。"""
    k = int(SR * 0.05)
    tail = float(np.sqrt(np.mean(out[-k:] ** 2)))
    head = float(np.sqrt(np.mean(out[:k] ** 2)))
    if tail <= 1e-6:
        return 0.0
    return 20.0 * math.log10(max(head, 1e-9) / tail)


def encode(wav_path, out_base, ffmpeg):
    """优先 ogg/vorbis（无缝），失败回退 mp3。返回写出的路径或 None。"""
    attempts = (
        ("vorbis", ".ogg", ["-strict", "-2", "-q:a", "5"]),
        ("mp3_mf", ".mp3", ["-b:a", "160k"]),
    )
    for codec, ext, extra in attempts:
        target = OUT_DIR / (out_base + ext)
        cmd = [ffmpeg, "-y", "-loglevel", "error", "-i", str(wav_path), "-c:a", codec] + extra + [str(target)]
        r = subprocess.run(cmd, capture_output=True, text=True)
        if r.returncode == 0 and target.exists():
            return target, codec
    return None, None


def main():
    ffmpeg = find_ffmpeg()
    if ffmpeg is None:
        print("找不到 ffmpeg（可用环境变量 FFMPEG 指定）")
        sys.exit(1)

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    problems = []

    for src_name, out_base, xfade in TRACKS:
        print("=== %s -> %s ===" % (src_name, out_base))

        tmp_src = SRC_DIR / "_decode_tmp.wav"
        decoded = decode_source(src_name, ffmpeg, tmp_src)
        if decoded is None:
            problems.append("%s: 源文件不存在" % src_name)
            continue

        audio = read_wav_stereo(decoded)
        print("  源 %.1fs  %d 声道" % (len(audio) / SR, audio.shape[1]))

        looped = build_loop(audio, xfade)
        if looped is None:
            problems.append("%s: 曲子太短，做不了 %.1fs 交叉淡化" % (src_name, xfade))
            tmp_src.unlink(missing_ok=True)
            continue

        looped = apply_level(looped)
        jump = seam_check(looped)
        rms = float(np.sqrt(np.mean(looped ** 2)))

        print("  循环 %.1fs  RMS %.4f (%.0f dBFS)  接缝差 %.1f dB"
              % (len(looped) / SR, rms, 20.0 * math.log10(max(rms, 1e-9)), jump))

        if abs(jump) > 6.0:
            problems.append("%s: 接缝电平差 %.1f dB 过大，循环点会听得出来" % (out_base, jump))

        tmp_out = SRC_DIR / ("_" + out_base + ".wav")
        write_wav_stereo(tmp_out, looped)

        written, codec = encode(tmp_out, out_base, ffmpeg)
        tmp_out.unlink(missing_ok=True)
        tmp_src.unlink(missing_ok=True)

        if written is None:
            problems.append("%s: 所有编码器都失败" % out_base)
            continue

        print("  已写出 %s（%s，%.1f MB）"
              % (written.name, codec, written.stat().st_size / 1048576.0))
        print()

    if problems:
        print("!! 有 %d 个问题：" % len(problems))
        for p in problems:
            print("   -", p)
        sys.exit(1)

    print("两条轨都完成。")


if __name__ == "__main__":
    main()
