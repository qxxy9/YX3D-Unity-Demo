#!/usr/bin/env bash
#
# yx3d · 核心层指纹守卫
#
# 【它解决什么问题】
# 本项目的验收标准之一是「加内容不改核心代码」。但这句话很容易在几周后变成空话 ——
# 没人记得当初划的边界在哪，改动就悄悄渗进去了，而且不会有人发现。
#
# 有了指纹之后，"核心层有没有被改动"变成一个**可自动检查的事实**。
# 注意它的定位：**不是禁止改核心，而是让改核心变成一个有意识的选择**：
# 指纹变了，verify 就会提示你 —— 如果确实是有意改的，刷新基线即可。
#
# 【核心层 = Logic + Orchestration】
# 这两层是"机制"，不含任何具体内容；Content / Presentation / Data 是"内容与表现"，
# 加卡、加节点、加遭遇都应该只动那三层。
#
# 用法：
#   bash Tools/core-fingerprint.sh           # 检查（verify.sh 会调）
#   bash Tools/core-fingerprint.sh --update  # 有意改动核心层后，刷新基线

set -u

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
BASELINE="$ROOT/Tools/core-fingerprint.txt"

current() {
  cd "$ROOT" || exit 1
  find Assets/Script/Logic Assets/Script/Orchestration -name '*.cs' -type f -print0 \
    | sort -z \
    | xargs -0 sha256sum \
    | sha256sum \
    | cut -d' ' -f1
}

cur="$(current)"

# 【为什么写入要判失败】原先这两处是"写 + 无条件报成功"。
# 本机安全软件会拦 .txt 的写入（报 Permission denied），于是基线其实没变，
# 脚本却打印"已刷新" —— 下一次 verify 继续红，而人会以为已经刷过了。
if [ "${1:-}" = "--update" ]; then
  if printf '%s\n' "$cur" > "$BASELINE"; then
    echo "已刷新核心层指纹基线：$cur"
    exit 0
  fi
  echo "✗ 基线写入失败（$BASELINE 不可写），基线仍是旧的"
  exit 2
fi

if [ ! -f "$BASELINE" ]; then
  if printf '%s\n' "$cur" > "$BASELINE"; then
    echo "首次运行，已写入基线：$cur"
    exit 0
  fi
  echo "✗ 基线写入失败（$BASELINE 不可写）"
  exit 2
fi

want="$(cat "$BASELINE" | tr -d '[:space:]')"

if [ "$cur" = "$want" ]; then
  echo "核心层指纹一致（Logic + Orchestration 未被改动）：$cur"
  exit 0
fi

echo "⚠ 核心层（Logic + Orchestration）的内容有变化"
echo "    基线：$want"
echo "    当前：$cur"
echo "    如果这是有意的（真的在改机制），跑一次刷新即可："
echo "      bash Tools/core-fingerprint.sh --update"
exit 1
