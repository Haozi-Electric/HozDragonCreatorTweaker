#!/usr/bin/env bash
# Build HozDragonCreatorTweaker.dll
#
# 需要：
#   - 游戏安装目录（默认 ../DragonCreator_071，可用 GAME_DIR 覆盖）
#   - BepInEx 5.4.x（x64 Mono）已解包进游戏目录
#   - 一个 C# 编译器：优先 `dotnet build`，其次 DOTNET_CSC，最后 PATH 里的 csc
#
# 用法：
#   ./build.sh                 # 编译并直接装进游戏的 BepInEx/plugins
#   GAME_DIR=/path/to/game ./build.sh
#   OUT_DIR=/tmp/out ./build.sh # 只编译到别处
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
GAME_DIR="${GAME_DIR:-$ROOT/../DragonCreator_071}"
MANAGED="$GAME_DIR/DragonCreator_Data/Managed"
BEPCORE="$GAME_DIR/BepInEx/core"
OUT_DIR="${OUT_DIR:-$GAME_DIR/BepInEx/plugins/HozDragonCreatorTweaker}"
OUT="$OUT_DIR/HozDragonCreatorTweaker.dll"

[ -d "$MANAGED" ] || { echo "找不到游戏托管程序集目录: $MANAGED" >&2; echo "用 GAME_DIR=... 指定游戏目录" >&2; exit 1; }
[ -f "$BEPCORE/BepInEx.dll" ] || { echo "找不到 BepInEx: $BEPCORE/BepInEx.dll" >&2; exit 1; }

# ---- 1) 有 .NET SDK 就直接用 csproj ----
if command -v dotnet >/dev/null 2>&1 && dotnet --list-sdks 2>/dev/null | grep -q '^[0-9]'; then
  echo "[build] dotnet SDK 可用，使用 csproj"
  dotnet build "$ROOT/HozDragonCreatorTweaker.csproj" -c Release \
    -p:GameDir="$GAME_DIR" -p:OutputPath="$OUT_DIR/" -v minimal
  echo "built: $OUT"
  exit 0
fi

# ---- 2) 回退到单文件 csc ----
CSC="${DOTNET_CSC:-${CSC_PATH:-$(command -v csc || true)}}"
if [ -z "$CSC" ] || [ ! -f "$CSC" ]; then
  for c in "/c/Program Files/dotnet/sdk"/*/Roslyn/bincore/csc.dll; do
    [ -f "$c" ] && CSC="$c" && CSC_DLL=1 && break
  done
fi
if [ -z "${CSC:-}" ]; then
  # 仓库自带的 Roslyn（可选，tools/roslyn/tasks/net472/csc.exe）
  for c in "$ROOT"/tools/roslyn/tasks/net472/csc.exe "$ROOT"/../tools/roslyn/tasks/net472/csc.exe; do
    [ -f "$c" ] && CSC="$c" && break
  done
fi
if [ -z "${CSC:-}" ] && [ -f "/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe" ]; then
  # 老版 .NET Framework 编译器只支持到 C# 5，源码里用了 C# 6+ 语法，给出明确提示
  echo "没有找到可用的 C# 编译器。" >&2
  echo "  方案一：安装 .NET SDK（https://aka.ms/dotnet/download），然后重新运行 ./build.sh" >&2
  echo "  方案二：DOTNET_CSC=<Roslyn csc.exe 路径> ./build.sh" >&2
  echo "  方案三：把 Roslyn 放到 tools/roslyn/tasks/net472/csc.exe（与 build.sh 同级）" >&2
  exit 1
fi
[ -n "${CSC:-}" ] || { echo "找不到 csc：安装 .NET SDK，或设置 DOTNET_CSC=<path to csc>" >&2; exit 1; }

W() { cygpath -w "$1" 2>/dev/null || echo "$1"; }
mkdir -p "$OUT_DIR"

REFS=(
  mscorlib.dll System.dll System.Core.dll
  UnityEngine.dll UnityEngine.CoreModule.dll UnityEngine.IMGUIModule.dll
  UnityEngine.UIModule.dll UnityEngine.UI.dll UnityEngine.ImageConversionModule.dll
  UnityEngine.JSONSerializeModule.dll UnityEngine.TextRenderingModule.dll
  UnityEngine.ScreenCaptureModule.dll UnityEngine.AnimationModule.dll
  UnityEngine.InputLegacyModule.dll
  Unity.RenderPipelines.Core.Runtime.dll Unity.RenderPipelines.Universal.Runtime.dll
)
RARGS=()
for r in "${REFS[@]}"; do
  [ -f "$MANAGED/$r" ] || { echo "缺少引用: $MANAGED/$r" >&2; exit 2; }
  RARGS+=("-r:$(W "$MANAGED/$r")")
done
RARGS+=("-r:$(W "$BEPCORE/BepInEx.dll")" "-r:$(W "$BEPCORE/0Harmony.dll")")

SOURCES=()
while IFS= read -r f; do SOURCES+=("$(W "$f")"); done < <(ls -1 "$ROOT"/src/*.cs)

run_csc() { "$@" -nologo -target:library -platform:x64 -optimize+ -nostdlib -langversion:latest \
  -out:"$(W "$OUT")" "${RARGS[@]}" "${SOURCES[@]}"; }

if [ "${CSC_DLL:-0}" = "1" ]; then
  run_csc dotnet "$(W "$CSC")"
else
  # MSYS 下 csc 是原生程序，避免路径被改写
  MSYS2_ARG_CONV_EXCL="*" run_csc "$CSC"
fi

# 语言文件随插件分发，首次启动复制到 BepInEx/config/HozDragonCreatorTweaker/lang/
if [ -d "$ROOT/lang" ]; then
  mkdir -p "$OUT_DIR/lang"
  cp -f "$ROOT"/lang/*.json "$OUT_DIR/lang/" 2>/dev/null || true
fi

echo "built: $OUT"
ls -l "$OUT"
