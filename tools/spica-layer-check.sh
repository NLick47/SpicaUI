#!/usr/bin/env bash
# 分层门禁：约束各程序集的引用方向与平台代码位置，防止内核和平台细节重新长在一起。
#
# 允许的依赖：
#   Abstractions → （无）
#   Native.Sdl   → （无）
#   Runtime      → Abstractions
#   Widgets      → Abstractions, Runtime
#   Render       → Abstractions, Runtime
#   Render.Sdl   → Abstractions, Native.Sdl
#   Platform     → Abstractions, Runtime, Native.Sdl
#   Platform.Fonts → Native.Sdl
#   Hosting      → Abstractions, Runtime, Render, Render.Sdl, Platform, Text
#   Recording    → Hosting, Runtime
#   Text         → Abstractions, Runtime, Render, Platform.Fonts
# Hosting 作为完整 UI 宿主可驱动 Widgets；其余非 UI 上层不得引用 Widgets。
# 平台判断和原生绑定只允许出现在 Platform / Native.Sdl，其余项目保持 OS 无关。
#
# 注意：macOS 自带 bash 3.2 不支持关联数组，这里用 case 逐个判断。
set -uo pipefail

cd "$(dirname "$0")/.." || exit 1

failed=0

allowed_refs() {
  case "$1" in
    Spica.Abstractions) echo "" ;;
    Spica.Native.Sdl) echo "" ;;
    Spica.Runtime) echo "Spica.Abstractions" ;;
    Spica.Widgets) echo "Spica.Abstractions Spica.Runtime" ;;
    Spica.Render) echo "Spica.Abstractions Spica.Runtime" ;;
    Spica.Render.Sdl) echo "Spica.Abstractions Spica.Native.Sdl" ;;
    Spica.Platform) echo "Spica.Abstractions Spica.Runtime Spica.Native.Sdl" ;;
    Spica.Platform.Fonts) echo "Spica.Native.Sdl" ;;
    Spica.Hosting) echo "Spica.Abstractions Spica.Runtime Spica.Render Spica.Render.Sdl Spica.Platform Spica.Text Spica.Widgets" ;;
    Spica.Recording) echo "Spica.Hosting Spica.Runtime" ;;
    Spica.Text) echo "Spica.Abstractions Spica.Runtime Spica.Render Spica.Platform.Fonts" ;;
    *) echo "__unknown__" ;;
  esac
}

projects="Spica.Abstractions Spica.Native.Sdl Spica.Runtime Spica.Widgets Spica.Render Spica.Render.Sdl Spica.Platform Spica.Platform.Fonts Spica.Hosting Spica.Recording Spica.Text"

for project in $projects; do
  csproj="src/$project/$project.csproj"
  if [ ! -f "$csproj" ]; then
    echo "[layer] missing $csproj"
    failed=1
    continue
  fi

  allowed=" $(allowed_refs "$project") "
  refs=$(grep -o 'ProjectReference Include="[^"]*"' "$csproj" \
        | sed 's/.*\/\([A-Za-z0-9._]*\)\.csproj"/\1/' | sort -u)

  for ref in $refs; do
    case "$allowed" in
      *" $ref "*) ;;
      *)
        echo "[layer] $project must not reference $ref"
        failed=1
        ;;
    esac
  done
done

# 旧命名空间残留：拆分后不应再出现 Spica.Core
stale=$(grep -rn "Spica\.Core" src tests --include="*.cs" --include="*.csproj" 2>/dev/null \
        | grep -v "/obj/" | grep -v "/bin/" | head -5)
if [ -n "$stale" ]; then
  echo "[layer] stale Spica.Core reference found"
  echo "$stale"
  failed=1
fi

# 原生绑定只允许出现在 Native.Sdl 和 Platform 的平台适配层
interop=$(grep -rnE "DllImport|LibraryImport|UnmanagedCallersOnly" src --include="*.cs" 2>/dev/null \
          | sed 's#\\#/#g' \
          | grep -v -E '(^|/)(bin|obj)/' \
          | grep -v -E '^src/Spica\.(Native\.Sdl|Platform|Platform\.Fonts)/' | head -5)
if [ -n "$interop" ]; then
  echo "[layer] native bindings outside Spica.Native.Sdl / Spica.Platform / Spica.Platform.Fonts:"
  echo "$interop"
  failed=1
fi

# 操作系统判断只允许出现在 Native.Sdl 和 Platform 的平台实现里
osleaks=$(grep -rn "OperatingSystem\.Is" src --include="*.cs" 2>/dev/null \
          | sed 's#\\#/#g' \
          | grep -v -E '(^|/)(bin|obj)/' \
          | grep -v -E '^src/Spica\.(Native\.Sdl|Platform|Platform\.Fonts)/' | head -5)
if [ -n "$osleaks" ]; then
  echo "[layer] OS checks outside Spica.Native.Sdl / Spica.Platform / Spica.Platform.Fonts:"
  echo "$osleaks"
  failed=1
fi

# 框架层不得反向依赖应用工程
reverse=$(grep -rn "using SpicaKg\|using Spica\.MusicPlayer\|using Spica\.Demo" \
          src/Spica.Runtime src/Spica.Widgets src/Spica.Abstractions --include="*.cs" 2>/dev/null | head -5)
if [ -n "$reverse" ]; then
  echo "[layer] framework must not depend on app projects"
  echo "$reverse"
  failed=1
fi

if [ "$failed" -eq 0 ]; then
  echo "[layer] ok"
else
  echo "[layer] FAILED"
fi
exit "$failed"
