# YOLO11n detector model

`Assets/Hud/Resources/hud/scan/detector-yolo11n.onnx` is the object detector of the Scan and Highlight
modes. It is **not** under this repository's MIT licence.

| | |
| --- | --- |
| Model | YOLO11n (detection), pretrained on COCO, 80 classes |
| Author | Ultralytics |
| Source | https://github.com/ultralytics/ultralytics, weights `yolo11n.pt` from https://github.com/ultralytics/assets/releases/download/v8.4.0/yolo11n.pt |
| Licence | GNU Affero General Public License v3.0 (AGPL-3.0), https://www.gnu.org/licenses/agpl-3.0.html; Ultralytics also sells an Enterprise licence, https://www.ultralytics.com/license |
| Exported with | Ultralytics 8.4.270, `format=onnx imgsz=416 opset=15 simplify=True dynamic=False nms=False`, 32-bit floats |
| Date exported | 2026-12-31 |

The weights are unchanged; the file is a format conversion. `tools/export-detector.sh` reproduces it and
pins the versions used.

AGPL-3.0 has conditions that reach the software a covered work is distributed with. The owner has
decided to use this model at this stage of the project. Before the app is distributed outside the
project (a store release, a shared build), decide between releasing under terms compatible with
AGPL-3.0, an Ultralytics Enterprise licence, or going back to the model below.

`Assets/Hud/Resources/hud/scan/detector.onnx` (YOLOX-Tiny, Apache-2.0, see `Apache-2.0-yolox.txt`) is the
earlier detector and stays in the repository.

`Assets/Hud/PlayTests/Data/yolo11n-reference.json` holds the boxes this model gives for the test photo,
written by the same script. It is test data and is not shipped.
