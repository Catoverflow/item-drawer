#!/bin/sh
# Builds the mod into dist/ItemDrawer against the game's own assemblies.
# "./build.sh install" also copies it into the game's Mods folder.
# Needs Mono's csc (mcs cannot: it stops at C# 7.2, and the game's generic Enum constraints
# need 7.3). Set GAME_DIR if the game is installed elsewhere.
set -eu

here="$(cd "$(dirname "$0")" && pwd)"
game="${GAME_DIR:-$HOME/.local/share/Steam/steamapps/common/Probably Stolen}"
managed="$game/Probably Stolen_Data/Managed"
out="$here/dist/ItemDrawer"

if [ ! -f "$managed/Assembly-CSharp.dll" ]; then
	echo "Game not found at: $game (set GAME_DIR)" >&2
	exit 1
fi

if command -v csc >/dev/null 2>&1; then compiler=csc; else echo "Needs csc (Mono's Roslyn compiler); mcs cannot build this mod." >&2; exit 1; fi

rm -rf "$out"
mkdir -p "$out/Localization"

"$compiler" -nologo -target:library -optimize+ -debug- -nostdlib -noconfig -langversion:7.3 \
	-out:"$out/ItemDrawer.dll" \
	-r:"$managed/mscorlib.dll" \
	-r:"$managed/netstandard.dll" \
	-r:"$managed/System.dll" \
	-r:"$managed/System.Core.dll" \
	-r:"$managed/Assembly-CSharp.dll" \
	-r:"$managed/0Harmony.dll" \
	-r:"$managed/UnityEngine.dll" \
	-r:"$managed/UnityEngine.CoreModule.dll" \
	-r:"$managed/UnityEngine.UI.dll" \
	-r:"$managed/UnityEngine.UIModule.dll" \
	-r:"$managed/UnityEngine.InputLegacyModule.dll" \
	-r:"$managed/UnityEngine.TextRenderingModule.dll" \
	-r:"$managed/UnityEngine.AudioModule.dll" \
	-r:"$managed/Unity.TextMeshPro.dll" \
	"$here"/src/*.cs

cp "$here/manifest.xml" "$out/manifest.xml"
cp "$here"/Localization/*.csv "$out/Localization/"
# Shown in the game's mod list for a local copy, and when Steam's preview is unavailable.
if [ -f "$here/preview.png" ]; then cp "$here/preview.png" "$out/preview.png"; fi
echo "Built $out"

if [ "${1:-}" = "install" ]; then
	target="$game/Mods/ItemDrawer"
	rm -rf "$target"
	mkdir -p "$game/Mods"
	cp -r "$out" "$target"
	echo "Installed $target"
fi
