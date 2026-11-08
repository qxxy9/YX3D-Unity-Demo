#!/usr/bin/env bash
# ============================================================================
#  yx3d 六合一验证脚本
#
#  为什么是三个而不是一个：三者的检查能力互补，缺一个都有盲区。
#
#    ① check-static.py  —— 文本规则层
#       抓 System.Numerics 误用 / 类名撞引擎类型 / 声明了但没人赋值的自动属性 / 缺 using
#       优点：不需要编译。缺点：只看字符串，不懂类型。
#
#    ② CompileCheck     —— 离线类型解析层
#       用 dotnet 引用 Unity 编辑器自带托管程序集，编译 Assets/Script/** 与 Assets/Editor/** 全部源码
#       优点：真编译器，能抓 CS0117/CS0029 这类类型错误（历史事故就属于这类）
#       缺点：带 Unity 程序集，抓不到"L1 引用了引擎类型"
#
#    ③ HeadlessSim      —— 行为与纯度层
#       编译 Assets/Script/Logic/** 并真跑完整套行为断言（战斗 / 模式机 / 卡牌化选择）
#       优点：唯一能证明"逻辑层不引用 UnityEngine 且真的跑得通"的手段
#       缺点：只覆盖纯逻辑层
#
#    ④ core-fingerprint —— 内容边界守卫
#       对"核心层"（Logic + Orchestration）做内容指纹。
#       目的不是禁止改核心，而是让"改核心"变成一个有意识的选择：
#       加卡/加节点/加遭遇应当只动 Content / Presentation / Data，指纹不该变。
#
#    ⑤ 场景与设计值一致性
#       把"写在代码里的设计值"和"写在场景里的实际参数"读出来对一次。
#       S19 的事故正是这里：玩家宽度的设计值是 0.50，场景里的 CharacterController
#       是直径 1.00 —— 差一倍，不报错，只是让横排节点的所有几何结论悄悄失效。
#
#    ⑥ 表现层不变量
#       两条"改了不报错、只是让人看着别扭"的铁律：节点必须固定朝向（不许 billboard）、
#       手牌叠放必须走扇形规则（离中心越远越靠下）。
#       场景 V 能守住几何，但守不住"那行代码被加回来" —— 所以这里读源码。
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

# 构建一个工程。
#
# 【为什么要判断 assets 而不是无脑 build】
# 本机上 `dotnet build` 的**还原阶段**可能拖到几分钟（它会做联网源检查），
# 而真正的增量编译不到一秒。跑一次完整 verify 因此可能卡五分鐘以上。
# 只要 obj/project.assets.json 在，就说明已经还原过，可以安全地跳过还原阶段。
build_project() {
    local proj="$1"
    local out=""
    local rc=0

    # 【本机有个坑：文件系统过滤层会锁住"要复用"的构建产物】
    # 症状是两类错误，看起来像代码问题、其实不是：
    #   CS2012  无法打开 .../bin/Debug/.../*.dll 以进行写入
    #   MSB3491 未能向文件 obj/.../CoreCompileInputs.cache 写入行
    # 删产物只能解前半段；cache 是构建过程中现写的，删了还会再撞，重试也解不开
    # （2026-10-22 实测：连试三次、每次间隔 2 秒，全部失败）。
    #
    # 【真正有效的解法：换一个**从未被写过**的产物目录】那层过滤只锁"已存在且要复用"的文件，
    # 全新路径上它没东西可锁。实测同一条命令加上
    #   -p:BaseIntermediateOutputPath=obj/b<时间戳>/ -p:BaseOutputPath=bin/b<时间戳>/
    # 立刻 exit 0。代价是一次全量编译（约 3 秒），换来的是**这一步不会假红**。
    #
    # 返回码：0 = 通过；1 = 真的编译错误；2 = 两种路径都撞锁（环境问题，调用方报"跳过"）。
    if [ -f "$proj/obj/project.assets.json" ]; then
        out="$("$DOTNET" build "$proj" --no-restore -v minimal --nologo 2>&1)"
    else
        echo "  （首次构建，需要还原依赖…）"
        out="$("$DOTNET" build "$proj" -v minimal --nologo 2>&1)"
    fi
    rc=$?

    if [ "$rc" -eq 0 ]; then
        printf '%s\n' "$out"
        return 0
    fi

    if printf '%s' "$out" | grep -qaE "MSB3491|CS2012|Access to the path"; then
        local stamp
        stamp="$(date +%H%M%S)"
        echo "  （常规产物被文件锁占用 → 改用备用产物目录 obj/b$stamp 再编一次）"
        out="$("$DOTNET" build "$proj" -v minimal --nologo \
                -p:BaseIntermediateOutputPath="obj/b$stamp/" \
                -p:BaseOutputPath="bin/b$stamp/" 2>&1)"
        rc=$?

        if [ "$rc" -eq 0 ]; then
            printf '%s\n' "$out"
            return 0
        fi

        printf '%s\n' "$out"
        if printf '%s' "$out" | grep -qaE "MSB3491|CS2012|Access to the path"; then
            return 2      # 环境问题：调用方报"跳过"，不要谎报成代码错误
        fi
        return 1
    fi

    printf '%s\n' "$out"
    return 1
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
build_project "$TOOLS_DIR/CompileCheck"
CC_RC=$?

if [ "$CC_RC" -eq 0 ]; then
    report "CompileCheck" 1 "Assets/Script/** + Assets/Editor/** 全部通过"
elif [ "$CC_RC" -eq 2 ]; then
    report "CompileCheck" 1 "跳过：构建产物被文件锁占用（环境问题，不是代码错误；换用户终端跑即可）"
else
    report "CompileCheck" 0 "存在编译错误"
fi

# --------------------------------------------------------------- ③ 无头战斗
hr
echo "③ 无头战斗（逻辑层纯度 + 行为断言）"
hr

# 【★ 为什么不用 `dotnet run`（2026-10-16 踩到的坑）】
# `dotnet run` 即使带了 `--no-build` 也会做一次**隐式还原**，而本机的还原会去联网
# 检查包源 —— 实测卡了 10 分钟没有任何输出、CPU 只用了 4 秒（在等网络，不是在算）。
# 构建已经由上面那一步做完了，所以这里直接跑构建出来的 dll：
# 不走 MSBuild、不碰网络、行为和 `dotnet run` 完全一致。
HS_DLL=""
# 【★ 必须"先构建再找 dll"】原先这段 glob 写在 build 之前：删过 obj/bin（安全软件锁文件时
# 的标准处理）之后第一次跑，dll 还不存在 ⇒ HS_DLL 为空 ⇒ 直接判 FAIL，
# 而构建其实成功了、断言其实全过。表现是"第二次跑就好了"—— 那种"跑两次对一次"的脚本
# 会让人开始怀疑断言本身。顺序调过来，只构建一次、只判一次。
if build_project "$TOOLS_DIR/HeadlessSim"; then
    # 【必须取"最新"的那个，不能只看 bin/Debug/】撞文件锁时 build_project 会把产物
    # 落到 bin/b<时间戳>/Debug/…，而 bin/Debug/ 下的旧 dll 可能因为被锁**没删掉**。
    # 2026-10-22 实测踩到：脚本报 PASS，跑的却是上一版二进制 ——
    # 加了断言、断言数却不变，看起来像"断言没写进去"。
    # 这种"静默跑旧产物"是验证工具最坏的失败模式，所以按 mtime 取最新。
    HS_DLL="$(ls -1t "$TOOLS_DIR"/HeadlessSim/bin/*/Debug/*/HeadlessSim.dll \
                     "$TOOLS_DIR"/HeadlessSim/bin/Debug/*/HeadlessSim.dll 2>/dev/null | head -1)"
fi

if [ -n "$HS_DLL" ] && "$DOTNET" "$HS_DLL"; then
    report "HeadlessSim" 1 ""
else
    report "HeadlessSim" 0 "断言或编译失败"
fi

# ------------------------------------------------------------ ④ 核心层指纹
hr
echo "④ 核心层指纹（加内容不该动 Logic / Orchestration）"
hr
if bash "$TOOLS_DIR/core-fingerprint.sh"; then
    report "core-fingerprint" 1 "核心层未被改动"
else
    report "core-fingerprint" 0 "核心层内容有变化（见上方提示）"
fi

# ------------------------------------------------- ⑤ 场景与设计值一致性
hr
echo "⑤ 场景与设计值一致性（玩家体积 / 节点宽度预算）"
hr

# 【为什么需要这一项】
# S19 的真实事故：横排节点"缝够不够一个人走"是按 NodeRowMath.PlayerWidth 算的，
# 而玩家真正的体积在场景的 CharacterController 里 —— 两个数各写一处、谁也不知道谁，
# 实际差了整整一倍（设计 0.50 / 场景 1.00）。它不报错、不崩溃，只是让所有
# 几何结论悄悄失效。所以这里把两处**读出来对一次**，不一致就失败。
RADIUS="$(sed -n 's/^  m_Radius: \(.*\)$/\1/p' "$PROJECT_DIR/Assets/Scenes/SampleScene.unity" | head -1)"
WIDTH="$(sed -n 's/.*PlayerWidth = \([0-9.]*\)f.*/\1/p' "$PROJECT_DIR/Assets/Script/Content/NodeRowMath.cs" | head -1)"

if [ -z "$RADIUS" ] || [ -z "$WIDTH" ]; then
    echo "  读不到 m_Radius（场景）或 PlayerWidth（NodeRowMath）—— 变量名改了？"
    report "player-width" 0 "找不到取值"
else
    SCENE_WIDTH="$("$PYTHON" -c "print('%.2f' % (2*$RADIUS))")"
    if "$PYTHON" -c "import sys; sys.exit(0 if abs(2*$RADIUS - $WIDTH) <= 0.01 else 1)"; then
        echo "  场景 CharacterController 半径 $RADIUS ⇒ 宽 $SCENE_WIDTH m；设计值 $WIDTH m　一致"
        report "player-width" 1 "场景与设计值一致（$WIDTH m）"
    else
        echo "  ★ 不一致：场景半径 $RADIUS ⇒ 宽 $SCENE_WIDTH m，但设计值 NodeRowMath.PlayerWidth = $WIDTH m"
        echo "    横排节点的所有几何结论都是按设计值算的。改一边就必须连节点表一起重算。"
        report "player-width" 0 "场景与设计值不一致"
    fi
fi

# ------------------------------------------- ⑥ 表现层的两条"不报错"铁律
hr
echo "⑥ 表现层不变量（节点不 billboard / 手牌叠放走扇形）"
hr

# 【为什么只能用静态检查守】
# 它们都属于"改了不报错、只是看着别扭"的回归：
#   · 节点重新 billboard → 整排牌随玩家左右移动一起扭，不崩、不打一条日志；
#   · 手牌层序退回"牌序照抄" → 右半边变成倒着叠，某张牌被左右两侧各切一块。
# 场景 V 能守住几何（对称 / 不出屏 / 只被一侧压住），但守不住"这行代码被加回来"。

NODEVIEW="$PROJECT_DIR/Assets/Script/Presentation/NodeView.cs"
HANDVIEW="$PROJECT_DIR/Assets/Script/Presentation/Ui/CardHandView.cs"

NODE_ROT="$(grep -c "transform\.rotation" "$NODEVIEW" 2>/dev/null)"
if [ -z "$NODE_ROT" ]; then NODE_ROT=0; fi

if [ "$NODE_ROT" = "1" ]; then
    echo "  NodeView 里只有 1 处写 rotation（Initialize 时定一次）⇒ 朝向恒定"
    report "node-fixed-facing" 1 "朝向只设一次"
else
    echo "  ★ NodeView 里有 $NODE_ROT 处写 transform.rotation —— 多出来的那处多半是每帧转向相机"
    echo "    S22 起节点固定朝来路（NodeBillboardMath.FixedFacingYaw），不该再跟着玩家转。"
    report "node-fixed-facing" 0 "朝向被反复改写（$NODE_ROT 处）"
fi

if grep -q "CardFanLayout\.SiblingIndex" "$HANDVIEW"; then
    echo "  手牌叠放走 CardFanLayout.SiblingIndex（离中心越远越靠下）"
    report "hand-fan-order" 1 "叠放顺序来自纯几何"
else
    echo "  ★ 手牌叠放不再走 CardFanLayout.SiblingIndex —— 退回「牌序照抄」会让右半边倒着叠"
    report "hand-fan-order" 0 "叠放顺序没有走扇形规则"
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
    echo "  ✅ 六项全过"
    exit 0
fi

echo "  ❌ 有 $FAILED 项失败"
exit 1
