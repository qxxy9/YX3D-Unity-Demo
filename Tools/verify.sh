#!/usr/bin/env bash
# ============================================================================
#  yx3d 三合一验证脚本
#
#  为什么是三个而不是一个：三者的检查能力互补，缺一个都有盲区。
#
#    ① check-static.py  —— 文本规则层
#       抓 System.Numerics 误用 / 类名撞引擎类型 / 声明了但没人赋值的自动属性 / 缺 using
#       优点：不需要编译。缺点：只看字符串，不懂类型。
#
#    ② CompileCheck     —— 离线类型解析层
#       用 dotnet 引用 Unity 编辑器自带托管程序集，编译 Assets/Script/** 全部源码
#       优点：真编译器，能抓 CS0117/CS0029 这类类型错误（历史事故就属于这类）
#       缺点：带 Unity 程序集，抓不到"L1 引用了引擎类型"
#
#    ③ HeadlessSim      —— 行为与纯度层
#       编译 Assets/Script/Logic/** 并真跑一场战斗 + 18 项断言
#       优点：唯一能证明"逻辑层不引用 UnityEngine 且真的跑得通"的手段
#       缺点：只覆盖纯逻辑层
#
#  用法：
#     bash "E:/unity/yx3d/Tools/verify.sh"
#  可选环境变量：
#     YX3D_STATIC_CHECK   check-static.py 路径（默认指向工作区里的那份）
#     PYTHON              python 解释器（默认 python）
#     DOTNET              dotnet 可执行文件（默认 dotnet）
# ============================================================================

set -u

DOTNET="${DOTNET:-dotnet}"
PYTHON="${PYTHON:-python}"
YX3D_STATIC_CHECK="${YX3D_STATIC_CHECK:-E:/AI agent/yx3d/tools/check-static.py}"

TOOLS_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_DIR="$(cd "$TOOLS_DIR/.." && pwd)"

FAILED=0
declare -a SUMMARY

hr() { printf -- '------------------------------------------------------------------------\n'; }

report() {
    local name="$1" ok="$2" detail="$3"
    if [ "$ok" = "1" ]; then
        SUMMARY+=("  PASS  $name  $detail")
    else
        SUMMARY+=("  FAIL  $name  $detail")
        FAILED=$((FAILED + 1))
    fi
}

# ---------------------------------------------------------------- ① 静态自检
hr
echo "① 静态自检（文本规则）"
hr
if [ ! -f "$YX3D_STATIC_CHECK" ]; then
    echo "  跳过：找不到 $YX3D_STATIC_CHECK"
    echo "  （可用 YX3D_STATIC_CHECK=... 指定路径）"
    report "check-static.py" 0 "脚本不存在"
else
    if "$PYTHON" "$YX3D_STATIC_CHECK" "$PROJECT_DIR/Assets/Script"; then
        report "check-static.py" 1 ""
    else
        report "check-static.py" 0 "见上方问题列表"
    fi
fi

# ------------------------------------------------------------ ② 离线类型解析
hr
echo "② 离线类型解析（dotnet + Unity 托管程序集）"
hr
if "$DOTNET" build "$TOOLS_DIR/CompileCheck" -v minimal --nologo; then
    report "CompileCheck" 1 "Assets/Script/** 全部通过"
else
    report "CompileCheck" 0 "存在编译错误"
fi

# --------------------------------------------------------------- ③ 无头战斗
hr
echo "③ 无头战斗（逻辑层纯度 + 行为断言）"
hr
if "$DOTNET" run --project "$TOOLS_DIR/HeadlessSim"; then
    report "HeadlessSim" 1 ""
else
    report "HeadlessSim" 0 "断言或编译失败"
fi

# ------------------------------------------------------------------- 汇总
hr
echo "汇总"
hr
for line in "${SUMMARY[@]}"; do
    echo "$line"
done
hr

if [ "$FAILED" -eq 0 ]; then
    echo "  ✅ 三项全过"
    exit 0
fi

echo "  ❌ 有 $FAILED 项失败"
exit 1
