#!/usr/bin/env bash
# Exports the YOLO11n object detector to ONNX for the Scan and Highlight modes, checks its shape
# and class order, and writes the boxes it finds in the test photo, which a Unity test compares
# the app's own results with.
#
# The model and the tools that export it are Ultralytics', under AGPL-3.0; see
# Assets/Hud/Licenses/AGPL-3.0-ultralytics-yolo11n.md. The Python environment and the downloaded
# weights are kept outside the repository.
#
# Usage: tools/export-detector.sh
set -euo pipefail
cd "$(dirname "$0")/.."

# Pinned: what "nms=False" exports has changed between Ultralytics versions.
ULTRALYTICS="8.4.270"
ONNX="1.24.0"
ONNXRUNTIME="1.32.0"
ONNXSLIM="0.1.101"
PYTHON="${PYTHON:-python3.12}"

# The weights are a pickle, which runs code when loaded, so only this exact file is ever loaded.
WEIGHTS_URL="https://github.com/ultralytics/assets/releases/download/v8.4.0/yolo11n.pt"
WEIGHTS_SHA256="0ebbc80d4a7680d14987a577cd21342b65ecfd94632bd9a8da63ae6417644ee1"

WORK="${XDG_CACHE_HOME:-$HOME/.cache}/hud-detector-export"
VENV="$WORK/venv"
mkdir -p "$WORK"

if [ ! -x "$VENV/bin/python" ]; then
  "$PYTHON" -m venv "$VENV"
fi
"$VENV/bin/pip" install --quiet --upgrade pip
# The CPU build of PyTorch is enough to export and is far smaller than the default one.
"$VENV/bin/pip" install --quiet torch torchvision --index-url https://download.pytorch.org/whl/cpu
"$VENV/bin/pip" install --quiet "ultralytics==$ULTRALYTICS" "onnx==$ONNX" \
  "onnxruntime==$ONNXRUNTIME" "onnxslim==$ONNXSLIM"

WEIGHTS="$WORK/yolo11n.pt"
[ -f "$WEIGHTS" ] || curl --fail --location --silent --show-error -o "$WEIGHTS" "$WEIGHTS_URL"
# Checked on every run, a cached file included, before Python opens it.
echo "$WEIGHTS_SHA256  $WEIGHTS" | sha256sum --check --quiet

SCAN="$PWD/Assets/Hud/Resources/hud/scan"
YOLO_CONFIG_DIR="$WORK/config" "$VENV/bin/python" -I tools/export_detector.py \
  --work "$WORK" \
  --weights "$WEIGHTS" \
  --labels "$SCAN/labels.txt" \
  --photo "$SCAN/test-photo.jpg" \
  --model-out "$SCAN/detector-yolo11n.onnx" \
  --reference-out "$PWD/Assets/Hud/PlayTests/Data/yolo11n-reference.json"
