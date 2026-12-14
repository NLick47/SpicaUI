#!/usr/bin/env bash
# 一条命令跑完框架门禁：构建（零警告）→ 分层门禁 → 框架测试。
#
# 用法：
#   tools/spica-check.sh
#   tools/spica-check.sh --filter layout
#
# 退出码：0 全绿 / 1 有失败 / 2 参数或环境问题。
set -uo pipefail
cd "$(dirname "$0")/.." || exit 1

filter=""

while [ $# -gt 0 ]; do
  case "$1" in
    --filter) filter=${2:-}; shift ;;
    -h|--help)
      sed -n '2,8p' "$0" | sed 's/^# \{0,1\}//'
      exit 0
      ;;
    *) echo "未知参数：$1"; exit 2 ;;
  esac
  shift
done

fail=0
step=0
total_steps=3

# 构建：零警告是硬门槛（-warnaserror 让警告变错误）。
step=$((step + 1))
echo "[$step/$total_steps] 构建（0 警告）"
if ! dotnet build Spica.slnx -c Debug -warnaserror > /tmp/spica-check-build.log 2>&1; then
  echo "  构建失败，见 /tmp/spica-check-build.log"
  tail -20 /tmp/spica-check-build.log
  exit 1
fi
echo "  ok"

step=$((step + 1))
echo "[$step/$total_steps] 分层门禁"
if ! ./tools/spica-layer-check.sh; then fail=1; fi

step=$((step + 1))
echo "[$step/$total_steps] 框架测试"
if [ -n "$filter" ]; then
  test_args=(--filter "$filter")
else
  test_args=()
fi
if ! dotnet run --project tests/Spica.Tests -c Release -- ${test_args[@]+"${test_args[@]}"}; then fail=1; fi

echo
if [ "$fail" = 0 ]; then
  echo "[check] 全绿"
else
  echo "[check] 有失败"
fi
exit "$fail"
