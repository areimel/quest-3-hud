#!/usr/bin/env python3
"""Prints totals and failures from a Unity NUnit result file. Exit code 1 if anything failed."""
import os
import sys
import xml.etree.ElementTree as ET

path = sys.argv[1]
if not os.path.exists(path):
    print(f"No test results at {path} (compile error or Unity did not start; see the log).")
    sys.exit(1)

root = ET.parse(path).getroot()
print(" ".join(f"{k}={root.get(k)}" for k in ("total", "passed", "failed", "skipped")))
failed = [tc for tc in root.iter("test-case") if tc.get("result") == "Failed"]
for tc in failed:
    message = tc.find("failure/message")
    text = (message.text or "").strip().replace("\n", " ")[:300] if message is not None else ""
    print(f"FAIL {tc.get('fullname')}: {text}")
sys.exit(1 if failed or int(root.get("total") or 0) == 0 else 0)
