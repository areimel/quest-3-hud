"""Exports YOLO11n to ONNX, checks it, and writes its boxes for the test photo.

Run by tools/export-detector.sh, which sets up the Python environment.
"""
import argparse
import json
import os
import shutil

import numpy as np
import onnx
import onnxruntime
import ultralytics
from PIL import Image
from ultralytics import YOLO

SIZE = 416
BOXES = 3549          # 52*52 + 26*26 + 13*13
CLASSES = 80
MIN_CONFIDENCE = 0.35  # the same three values as ObjectDetector
IOU = 0.45
MAX_RESULTS = 20
GREY = 114


def main():
    parser = argparse.ArgumentParser()
    for name in ("work", "weights", "labels", "photo", "model-out", "reference-out"):
        parser.add_argument("--" + name, required=True)
    args = parser.parse_args()

    os.chdir(args.work)  # the weights and the export land here, not in the repository
    model = YOLO(args.weights)  # checked against a pinned SHA-256 by the calling script
    with open(args.labels, encoding="utf-8") as file:
        labels = [line.strip() for line in file.read().splitlines()]
    names = [model.names[i] for i in range(len(model.names))]
    if names != labels:
        raise SystemExit("The model's class names differ from labels.txt.")

    exported = model.export(format="onnx", imgsz=SIZE, opset=15, simplify=True,
                            dynamic=False, nms=False, half=False)
    check_shape(exported)
    shutil.copyfile(exported, args.model_out)

    boxes = detect(args.model_out, args.photo, labels)
    os.makedirs(os.path.dirname(args.reference_out), exist_ok=True)
    with open(args.reference_out, "w", encoding="utf-8") as file:
        json.dump({"ultralytics": ultralytics.__version__, "boxes": boxes}, file, indent=2)
        file.write("\n")
    print("Model: %s (%.1f MB)" % (args.model_out, os.path.getsize(args.model_out) / 1e6))
    print("Reference boxes: " + ", ".join("%s %.2f" % (b["label"], b["confidence"]) for b in boxes))


def check_shape(path):
    graph = onnx.load(path).graph
    shape = lambda value: [d.dim_value for d in value.type.tensor_type.shape.dim]
    inputs = [shape(i) for i in graph.input]
    outputs = [shape(o) for o in graph.output]
    if inputs != [[1, 3, SIZE, SIZE]] or outputs != [[1, 4 + CLASSES, BOXES]]:
        raise SystemExit("Unexpected shapes: inputs %s, outputs %s" % (inputs, outputs))


def detect(model_path, photo_path, labels):
    """The app's own steps: top-left letterbox on grey, best class per box, per-class NMS."""
    photo = Image.open(photo_path).convert("RGB")
    scale = min(SIZE / photo.width, SIZE / photo.height)
    width = max(1, min(SIZE, round(photo.width * scale)))
    height = max(1, min(SIZE, round(photo.height * scale)))
    square = Image.new("RGB", (SIZE, SIZE), (GREY, GREY, GREY))
    square.paste(photo.resize((width, height), Image.BILINEAR), (0, 0))
    pixels = np.asarray(square, dtype=np.float32) / 255.0
    tensor = pixels.transpose(2, 0, 1)[None]

    session = onnxruntime.InferenceSession(model_path, providers=["CPUExecutionProvider"])
    output = session.run(None, {session.get_inputs()[0].name: tensor})[0][0]  # [84, 3549]

    scores = output[4:]
    best = scores.argmax(axis=0)
    confidence = scores.max(axis=0)
    found = []
    for i in np.nonzero(confidence >= MIN_CONFIDENCE)[0]:
        found.append({
            "label": labels[int(best[i])],
            "classId": int(best[i]),
            "confidence": float(confidence[i]),
            "x": float(output[0, i] / width),
            "y": float(output[1, i] / height),
            "width": float(output[2, i] / width),
            "height": float(output[3, i] / height),
        })

    found.sort(key=lambda box: -box["confidence"])
    kept = []
    for box in found:
        if len(kept) == MAX_RESULTS:
            break
        if not any(k["classId"] == box["classId"] and iou(k, box) > IOU for k in kept):
            kept.append(box)
    return [{k: (round(v, 4) if isinstance(v, float) else v) for k, v in box.items()} for box in kept]


def iou(a, b):
    def overlap(ca, sa, cb, sb):
        return max(0.0, min(ca + sa / 2, cb + sb / 2) - max(ca - sa / 2, cb - sb / 2))
    inter = overlap(a["x"], a["width"], b["x"], b["width"]) * overlap(a["y"], a["height"], b["y"], b["height"])
    union = a["width"] * a["height"] + b["width"] * b["height"] - inter
    return inter / union if union > 0 else 0.0


if __name__ == "__main__":
    main()
