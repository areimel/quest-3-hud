#!/usr/bin/env bash
# Shortcut: installs the built APK on the headset and launches it (headset/modules/deploy.sh).
exec "$(dirname "$0")/headset/headset.sh" deploy "$@"
