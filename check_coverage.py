#!/usr/bin/env python3
"""Parse Cobertura coverage XML files and enforce a minimum line-coverage threshold.

Usage:
    python3 check_coverage.py --threshold 80 path/to/coverage.cobertura.xml [more.xml ...]

Exits 0 when coverage >= threshold, 1 otherwise.
"""

from __future__ import annotations

import argparse
import glob
import sys
import xml.etree.ElementTree as ET


def collect_files(patterns: list[str]) -> list[str]:
    expanded: list[str] = []
    for p in patterns:
        matches = sorted(glob.glob(p, recursive=True))
        if matches:
            expanded.extend(matches)
        else:
            expanded.append(p)
    return expanded


def coverage_from_file(path: str) -> tuple[int, int]:
    tree = ET.parse(path)
    root = tree.getroot()
    valid = int(root.attrib.get("lines-valid", "0"))
    covered = int(root.attrib.get("lines-covered", "0"))
    if valid == 0:
        valid = 0
        covered = 0
        for cls in root.iter("class"):
            cls_valid = int(cls.attrib.get("lines-valid", "0"))
            cls_cov = int(cls.attrib.get("lines-covered", "0"))
            valid += cls_valid
            covered += cls_cov
    return covered, valid


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--threshold", type=float, required=True)
    parser.add_argument("paths", nargs="+")
    args = parser.parse_args()

    files = collect_files(args.paths)
    if not files:
        print("[coverage] no coverage files found; failing")
        return 1

    total_covered = 0
    total_valid = 0
    for f in files:
        try:
            c, v = coverage_from_file(f)
            print(f"[coverage] {f}: covered={c} valid={v}")
            total_covered += c
            total_valid += v
        except Exception as exc:
            print(f"[coverage] failed to parse {f}: {exc}")

    if total_valid == 0:
        print("[coverage] zero lines reported; failing")
        return 1

    pct = 100.0 * total_covered / total_valid
    print(f"[coverage] aggregate line coverage = {pct:.2f}% (threshold {args.threshold:.2f}%)")
    if pct + 1e-9 < args.threshold:
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
