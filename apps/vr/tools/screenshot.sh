#!/usr/bin/env bash
# Shortcut: saves a screenshot from the headset into Logs/ (headset/modules/capture.sh).
exec "$(dirname "$0")/headset/headset.sh" capture screenshot "$@"
