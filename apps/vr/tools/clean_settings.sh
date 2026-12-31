#!/usr/bin/env bash
# Drops SENTIS_ANALYTICS_ENABLED from the project settings after a Unity run. The inference package
# adds or removes that define at every editor start, depending on the editor's analytics setting,
# which would leave ProjectSettings.asset changed in Git after each build. The app does not use it.
# Called by build.sh, scene.sh and test.sh once Unity has closed.
set -euo pipefail
cd "$(dirname "$0")/.."
settings="ProjectSettings/ProjectSettings.asset"
if grep -q "SENTIS_ANALYTICS_ENABLED" "$settings"; then
  sed -i -E 's/;SENTIS_ANALYTICS_ENABLED\b//; s/\bSENTIS_ANALYTICS_ENABLED;?//' "$settings"
fi

# A run on Vulkan (the scene tests) re-saves this sample material with three extra values.
# The sample is not ours and nothing depends on the change, so it is put back.
hand="Assets/Samples/XR Interaction Toolkit/3.5.1/Hands Interaction Demo/Materials/Unity_Hand_Medium.mat"
if git diff --quiet -- "$hand" 2>/dev/null; then :; else
  if [ -z "$(git diff -- "$hand" | grep -E '^[+-] ' | grep -vE '_(SrcBlendAlpha|DstBlendAlpha|XRMotionVectorsPass): ')" ]; then git checkout -- "$hand"; fi
fi
