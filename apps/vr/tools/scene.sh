#!/usr/bin/env bash
# Regenerates Assets/Scenes/Hud.unity from the template rig prefab (see HudSceneBuilder.cs).
set -uo pipefail
cd "$(dirname "$0")/.."
mkdir -p Logs
unity run . --timeout 1800 --log-file Logs/scene.log --no-tail -- -buildTarget Android -executeMethod Hud.Editor.HudSceneBuilder.Build
code=$?
tools/clean_settings.sh
grep -E "error CS[0-9]+|\[HUD\]|Exception" Logs/scene.log | sort -u | head -40
exit $code
