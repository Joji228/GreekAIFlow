#!/usr/bin/env python3
"""Drops lines that are not complete JSON from a .jsonl file (an interrupted writer can leave half a line).
Usage: python3 tools/clean_jsonl.py FILE.jsonl   (a missing file is fine)"""
import json, sys
from pathlib import Path

path = Path(sys.argv[1])
if path.exists():
    good = []
    for line in path.read_text(encoding="utf-8").splitlines():
        try:
            json.loads(line)
            good.append(line + "\n")
        except json.JSONDecodeError:
            pass
    path.write_text("".join(good), encoding="utf-8")
