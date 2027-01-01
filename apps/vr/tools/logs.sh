#!/usr/bin/env bash
# Shortcut: pulls the headset's session logs, or follows logcat (headset/modules/logs.sh).
exec "$(dirname "$0")/headset/headset.sh" logs "$@"
