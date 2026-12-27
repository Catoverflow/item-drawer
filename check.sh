#!/bin/sh
# Builds the mod, puts every one of its patches on the game's assembly, and runs the pile's
# arithmetic against known figures; all offline.
# Run after a game update: a "FAIL core" line means drawers would load frozen in the game,
# a "FAIL soft" line means one convenience would be missing.
# Known to fail here and work in the game: link, unlink (HopperHelper cannot be compiled by
# the system Mono outside the game).
# "CHANGED" lines: a patched method has other parameters, or a game method the mod's code follows
# has other code. Read them against the mod, then ./check.sh --update records the new state
# (--also: for the mirrors, this game build as well as the recorded one).
# Needs mono and mcs. Set GAME_DIR if the game is installed elsewhere.
set -eu
mode="${1:-}"
update=""; [ "$mode" = "--update" ] && update="--update"
here="$(cd "$(dirname "$0")" && pwd)"
game="${GAME_DIR:-$HOME/.local/share/Steam/steamapps/common/Probably Stolen}"
managed="$game/Probably Stolen_Data/Managed"
"$here/build.sh" >/dev/null
mkdir -p "$here/dist/tools"
mcs -nologo -out:"$here/dist/tools/Check.exe" -r:"$managed/0Harmony.dll" "$here/tools/Check.cs"
# The game's assemblies without its own copy of the framework, which the system Mono cannot run.
lib="$here/dist/tools/lib"
rm -rf "$lib"
mkdir -p "$lib"
for dll in "$managed"/*.dll; do
	case "$(basename "$dll")" in
		mscorlib.dll|netstandard.dll|System.*|System.dll|Mono.*|Microsoft.*) ;;
		*) ln -s "$dll" "$lib/" ;;
	esac
done
MONO_PATH="$lib" mono "$here/dist/tools/Check.exe" "$lib" "$here/dist/ItemDrawer/ItemDrawer.dll" "$here/tools/signatures.txt" $update 2>/dev/null | grep -E "^(ok|FAIL|CHANGED|signatures:|[0-9]+ ok)" || echo "The check did not run."
# Game methods the mod's own code follows (tools/mirrors.txt): which have changed since they were read.
mcs -nologo -out:"$here/dist/tools/Mirror.exe" -r:"$managed/0Harmony.dll" "$here/tools/Mirror.cs"
MONO_PATH="$lib" mono "$here/dist/tools/Mirror.exe" "$lib" "$here/tools/mirrors.txt" $mode 2>/dev/null | grep -E "^(FAIL|CHANGED|mirrors:)" || echo "The mirror check did not run."
# The pile's arithmetic (see tools/Lay.cs).
mcs -nologo -out:"$here/dist/tools/Lay.exe" -r:"$managed/UnityEngine.CoreModule.dll" -r:"$managed/netstandard.dll" "$here/tools/Lay.cs"
MONO_PATH="$lib" mono "$here/dist/tools/Lay.exe" "$lib" "$here/dist/ItemDrawer/ItemDrawer.dll" 2>/dev/null | grep -E "^(FAIL|pile:)" || echo "The pile check did not run."
# Real gesture selection and postfixes with controlled game queries, including the
# cross-mod slot/target recursion. A regression fails this script, not just its output.
mcs -nologo -out:"$here/dist/tools/Queries.exe" -r:"$managed/Assembly-CSharp.dll" -r:"$managed/0Harmony.dll" -r:"$managed/UnityEngine.CoreModule.dll" -r:"$managed/netstandard.dll" "$here/tools/Queries.cs"
MONO_PATH="$lib" mono "$here/dist/tools/Queries.exe" "$here/dist/ItemDrawer/ItemDrawer.dll"
