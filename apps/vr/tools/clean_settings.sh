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
