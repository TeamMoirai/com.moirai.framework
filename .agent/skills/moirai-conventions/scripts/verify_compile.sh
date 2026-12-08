#!/usr/bin/env bash
# 编译验证门禁：用 Unity CLI 以 batchmode 编译项目，检查脚本编译错误。
#
# 项目路径解析优先级：命令行参数 > UNITY_PROJECT_PATH 环境变量 > 当前目录。
# 编辑器版本由 Unity CLI 从项目 ProjectVersion.txt 自动解析，不在此硬编码。
#
# 用法：
#   bash verify_compile.sh [项目路径] [日志文件]
#   UNITY_PROJECT_PATH="..." bash verify_compile.sh
#
# 退出码：0 编译通过；1 有编译错误或无法测量。

set -u

UNITY_CLI="${UNITY_CLI:-unity}"
PROJECT="${1:-${UNITY_PROJECT_PATH:-$PWD}}"
LOG="${2:-${TMPDIR:-/tmp}/moirai_verify_compile.log}"
TIMEOUT="${UNITY_RUN_TIMEOUT:-420}"

if ! command -v "$UNITY_CLI" >/dev/null 2>&1 && [ ! -x "$UNITY_CLI" ]; then
    echo "FAIL: Unity CLI 不可用: $UNITY_CLI"
    exit 1
fi

if [ ! -f "$PROJECT/ProjectSettings/ProjectVersion.txt" ]; then
    echo "FAIL: 不是有效的 Unity 项目（缺 ProjectVersion.txt）: $PROJECT"
    exit 1
fi

# 锁文件可能残留（batchmode 退出后未清理），以进程为准：
# 仅当锁存在且确有 Unity.exe 进程时才判定占用。
if [ -f "$PROJECT/Temp/UnityLockfile" ] && command -v tasklist >/dev/null 2>&1; then
    if tasklist //FI "IMAGENAME eq Unity.exe" 2>/dev/null | grep -qi "Unity.exe"; then
        echo "FAIL: 项目被运行中的 Unity 实例占用: $PROJECT"
        exit 1
    fi
    echo "提示: 存在陈旧 UnityLockfile，但无 Unity.exe 进程，忽略。"
fi

VERSION=$(sed -n 's/^m_EditorVersion: //p' "$PROJECT/ProjectSettings/ProjectVersion.txt" | head -1)
echo "项目: $PROJECT"
echo "编辑器: $VERSION （由 Unity CLI 解析）"

rm -f "$LOG"
# 注意：-quit / -batchmode 由 unity run 自身管理，转发会报参数冲突（退出码 6）
"$UNITY_CLI" --non-interactive --quiet run "$PROJECT" \
    --timeout "$TIMEOUT" --log-file "$LOG" --no-tail -- -nographics >/dev/null 2>&1
RUN_EXIT=$?

if grep -qiE "error CS[0-9]+|Scripts have compiler errors|Compilation failed|Aborting batchmode due to fatal error" "$LOG"; then
    echo "FAIL: 编译错误，摘录："
    grep -iE "error CS[0-9]+|Scripts have compiler errors|Compilation failed" "$LOG" | head -20
    exit 1
fi

if [ "$RUN_EXIT" -ne 0 ]; then
    echo "FAIL: unity run 退出码 $RUN_EXIT"
    tail -10 "$LOG"
    exit 1
fi

echo "PASS: 编译通过（无脚本编译错误）"
exit 0
