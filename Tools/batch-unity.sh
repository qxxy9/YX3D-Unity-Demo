#!/usr/bin/env bash
# Unity 批处理运行器（带前置体检）
#
# 【为什么需要它 —— 2026-10-22 排查结论】
# 在**本工程**上跑 `Unity.exe -batchmode -quit -executeMethod ...` 长期失败。
# 先说清一个已经证伪的旧结论：**不是"本机 Unity 坏了"** —— 同一个编辑器去跑另一个工程
# （E:/github/yx）能完整走完编译管线（Csc → ILPostProcess → exit 0）。
# 坏的是本工程的 Library 状态。症状有三种，成因不同：
#
#   ① `Access to the path .../Library/ilpp.pid is denied`
#        上一次失败的 ILPP 子进程（Unity.ILPP.Trigger.exe）还活着，占着那个 pid 文件与命名管道。
#   ② `tundra: error: Failed to open file "Library/Bee/tundra.log.json"`
#        `UnauthorizedAccessException: ... Bee/<dag>-inputdata.json is denied`
#        Bee 的编译状态被占/写不进去 —— 多半是 ①的连带，也可能是杀毒软件在扫。
#   ③ `Internal build system error. ... while the backend process is still running`
#        字面意思：上一次的 bee_backend.exe 真的还在跑。
#
# 还有一条与上面并列、但更常见的：**编辑器正开着同一个工程**。
# 两个 Unity 抢同一个 Library，上面三种症状全都会出现，而且日志不会告诉你"是因为开了两个"。
#
# 【为什么要写成脚本，而不是"记住那几步"】
# 社区对这类问题的共识解法不是装插件（**没有这种插件** —— 它不是 Unity 的功能缺失，
# 而是编译器状态与进程/文件锁的工程卫生问题），而是每次批处理前固定做三件事：
#     确认没有第二个 Unity → 清 Bee → 清 ilpp.pid
# 每次手做都会漏一步，漏了就是"白等五分钟然后看到一句 Aborting"。
#
# 用法：
#   bash Tools/batch-unity.sh 命名空间.类.方法            # 跑一个 Editor 静态方法
#   bash Tools/batch-unity.sh --headless 类.方法          # 加 -nographics（纯编译/构建用）
#   bash Tools/batch-unity.sh --force 类.方法             # 编辑器开着也硬跑（不推荐）
#   bash Tools/batch-unity.sh --logs                      # 只做体检并报告状态，不运行
#   bash Tools/batch-unity.sh --keep-bee 类.方法          # 不动 Bee（状态干净时先试这个，省一次全量重编）
#
# 环境变量：UNITY=<编辑器路径>  UNITY_LOG=<日志路径>

set -u

PROJECT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
UNITY="${UNITY:-E:/Unity/2022.3.53f1c1/Editor/Unity.exe}"
METHOD=""
FORCE=0
HEADLESS=0
CHECK_ONLY=0
KEEP_BEE=0

for arg in "$@"; do
    case "$arg" in
        --force)    FORCE=1 ;;
        --headless) HEADLESS=1 ;;
        --logs)     CHECK_ONLY=1 ;;
        --keep-bee) KEEP_BEE=1 ;;
        -h|--help)  sed -n '1,32p' "${BASH_SOURCE[0]}"; exit 0 ;;
        *)          METHOD="$arg" ;;
    esac
done

hr() { printf '%s\n' "------------------------------------------------------------"; }

# ---------------------------------------------------------------- ① 有没有第二个 Unity
#
# 【怎么判断"编辑器还开着"】不看进程列表（不同环境被禁），而是**试着独占打开 UnityLockfile**：
#   · 打得开  → 没有任何进程在用它 ⇒ 这是上次崩溃留下的残留，删掉继续；
#   · 打不开  → 有活进程持着它 ⇒ 编辑器确实开着，拒绝。
# 这个判据比 `ls Temp/UnityLockfile` 准得多：崩溃一次就会留下那个文件，
# 而"有文件"和"编辑器开着"是两件事。
LOCKFILE="$PROJECT_DIR/Temp/UnityLockfile"

if [ -f "$LOCKFILE" ]; then
    if { exec 9<>"$LOCKFILE"; } 2>/dev/null; then
        exec 9>&-
        rm -f "$LOCKFILE"
        echo "· Temp/UnityLockfile 能独占打开 ⇒ 上次崩溃的残留，已清掉"
    else
        echo "✗ 工程正被 Unity 编辑器打开（Temp/UnityLockfile 被真实占用）"
        echo "  同一个工程不能同时跑两个 Unity —— Library 会被抢，症状是"
        echo "  ilpp.pid denied / Bee 写不进去 / 'backend process is still running' / LMDB 库被锁。"
        echo
        echo "  请先关闭编辑器再重跑。"
        [ "$FORCE" = "1" ] || exit 2
        echo "  （--force：继续）"
    fi
fi

# ---------------------------------------------------------------- ② 清掉会互相打架的编译状态
STAMP="$(date +%Y%m%d-%H%M%S)"

if [ "$KEEP_BEE" = "1" ]; then
    echo "· 按 --keep-bee 跳过清 Bee（状态看起来是干净的就先别付全量重编的代价）"
else
    if [ -d "$PROJECT_DIR/Library/Bee" ]; then
        if mv "$PROJECT_DIR/Library/Bee" "$PROJECT_DIR/Library/Bee.stale-$STAMP" 2>/dev/null; then
            echo "· 已把 Library/Bee 挪到 Bee.stale-$STAMP（下次会全量重编；这是社区对 ②③ 的标准解法）"
        else
            echo "· Library/Bee 挪不动（被占）—— 大概率还有 bee_backend 在跑，先结束它"
        fi
    fi
fi

if [ -f "$PROJECT_DIR/Library/ilpp.pid" ]; then
    if mv "$PROJECT_DIR/Library/ilpp.pid" "$PROJECT_DIR/Library/ilpp.pid.stale-$STAMP" 2>/dev/null; then
        echo "· 已把 Library/ilpp.pid 挪走（上一个 ILPP 进程的残留）"
    else
        echo "· Library/ilpp.pid 挪不动（被占）—— 大概率还有 Unity.ILPP.Trigger 在跑"
    fi
fi

# LMDB 的锁文件：只挪 -lock，不动数据库本体 —— 代价极低，可回退。
#
# 【为什么这一步单列】`Cannot open lmdb database ... another process has a lock on it`
# 有两种成因：真的有进程在用（那就说明编辑器没关干净），或者**锁文件里记着一个僵尸 owner**
# （上一个 Unity 崩掉后，它记的 PID 被别的进程复用，LMDB 一直以为它还在）。
# 后者删掉锁文件即可恢复，而数据库本体是完好的 —— 所以先只挪锁文件，别急着挪库。
for lock in SourceAssetDB-lock ArtifactDB-lock; do
    if [ -f "$PROJECT_DIR/Library/$lock" ]; then
        if mv "$PROJECT_DIR/Library/$lock" "$PROJECT_DIR/Library/$lock.stale-$STAMP" 2>/dev/null; then
            echo "· 已把 Library/$lock 挪走（僵尸 owner 会让 LMDB 一直报「被占用」）"
        else
            echo "· Library/$lock 挪不动（被占）"
        fi
    fi
done

if [ "$CHECK_ONLY" = "1" ]; then
    hr
    echo "只做体检：状态已清理，未运行 Unity。"
    exit 0
fi

[ -n "$METHOD" ] || { echo "✗ 没给方法名。用法：bash Tools/batch-unity.sh 命名空间.类.方法"; exit 2; }

# ---------------------------------------------------------------- ③ 跑
LOG="${UNITY_LOG:-$PROJECT_DIR/Logs/batch-$STAMP.log}"
mkdir -p "$(dirname "$LOG")"

EXTRA=""
[ "$HEADLESS" = "1" ] && EXTRA="-nographics"

hr
echo "Unity   : $UNITY"
echo "方法    : $METHOD"
echo "日志    : $LOG"
[ -n "$EXTRA" ] && echo "额外参数: $EXTRA"
hr

"$UNITY" -batchmode -quit -projectPath "$PROJECT_DIR" -executeMethod "$METHOD" -logFile "$LOG" $EXTRA
CODE=$?

# ---------------------------------------------------------------- ④ 说清楚是哪一类失败
#
# 【为什么不能只看 exit code】Unity 在 batchmode 下有几种"自己退出"的路径会返回 **0**：
#   · `Exiting because Library/SourceAssetDB file is locked`（LMDB 锁被占）
#   · `Exiting without the bug reporter. Application will terminate with return code 0`
# 也就是说 exit=0 **不代表方法跑过了**。第一次实测就踩到：脚本报了 ✓，实际 Unity 在读库阶段
# 就退出了，executeMethod 一行没执行。所以判据必须是"exit=0 且日志里没有任何致命标记"。
hr

FATAL="$(grep -aE "error CS|Internal build system error|mdb_env_open failed|Cannot open lmdb database|Exiting because|could not be found|Aborting batchmode due to failure|只读|read-only|Cancelling DisplayDialog" "$LOG" | head -20)"

if [ "$CODE" -eq 0 ] && [ -z "$FATAL" ]; then
    echo "✓ 通过（exit=0，日志里没有编译错误 / 构建系统错误 / 库被锁 / 只读判定）"
    exit 0
fi

if grep -qa "只读\|read-only\|Cancelling DisplayDialog" "$LOG"; then
    echo "✗ Unity 自己判定「项目文件夹或磁盘是只读的」（不是代码问题）："
    grep -a "只读\|read-only\|Cancelling DisplayDialog" "$LOG" | head -3
    echo
    echo "  它启动时会往 Temp/ 写一个探针文件（FSTimeGet-*）并读回校验。"
    echo "  如果那个文件是 0 字节，说明**写被文件系统过滤层拦截了** —— 同一类原因还会表现为"
    echo "  LMDB「Input/output error」、SQLite「readonly database」、ilpp.pid denied。"
    echo
    echo "  排查顺序：① 用**你自己的终端**跑同一条命令（区分是不是启动上下文的问题）；"
    echo "           ② 给终端防护 / 杀毒软件对本工程目录（至少 Library）加排除；"
    echo "           ③ 把工程放到另一块盘上试一次。"
elif grep -qa "mdb_env_open failed\|Cannot open lmdb database\|file is locked" "$LOG"; then
    echo "✗ Library 的 LMDB 被占（不是代码问题）："
    grep -a "Cannot open lmdb database\|mdb_env_open failed\|Exiting because" "$LOG" | sort -u | head -4
    echo
    echo "  这一类是**锁文件里的僵尸 owner**：上一个 Unity 崩掉后，它记录的 PID 被别的进程复用，"
    echo "  LMDB 就一直以为还有人在用。处理：把下面两个锁文件改名（Unity 会重建）："
    echo "      Library/SourceAssetDB-lock"
    echo "      Library/ArtifactDB-lock"
    echo "  还不行就连同 SourceAssetDB / ArtifactDB 一起改名（代价是一次全量导入）。"
elif grep -qa "Internal build system error" "$LOG"; then
    echo "✗ Bee 驱动失败（不是代码问题）：上一次的 bee_backend 还在跑，或 Bee 缓存被占。"
    echo "  处理：结束 bee_backend.exe / Unity.ILPP.Trigger.exe，然后重跑本脚本；还不行就重启。"
elif grep -qa "error CS" "$LOG"; then
    echo "✗ 真的编译错误（这一类是代码问题，按下面改就行）："
    grep -a "error CS" "$LOG" | sort -u | head -20
elif grep -qa "Access to the path" "$LOG"; then
    echo "✗ 文件被占用/拒写（不是代码问题）："
    grep -a "Access to the path" "$LOG" | sort -u | head -5
    echo "  处理：确认编辑器已关闭；把杀毒软件的实时扫描对 <工程>/Library 加排除。"
elif grep -qa "could not be found" "$LOG"; then
    echo "✗ executeMethod 找不到那个类 —— 编辑器程序集根本没编出来。"
    echo "  往上翻第一个 error（本脚本已把 CS 错误排在前面显示）。"
else
    echo "✗ exit=$CODE，日志里没有已知特征，看日志：$LOG"
fi

exit 1
