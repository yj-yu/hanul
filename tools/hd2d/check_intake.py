#!/usr/bin/env python3
"""Fail-closed intake check for approved HD-2D source archives; stdlib only."""
import argparse
import hashlib
import json
import pathlib
import re
import sys

def check(manifest, root):
    errors = []
    sources = {s["id"]: s for s in manifest["sources"]}
    seen = set()
    for asset in manifest["approved_assets"]:
        label = asset.get("id", "?")
        if label in seen:
            errors.append(f"{label}: duplicate id")
        seen.add(label)
        if asset.get("source") not in sources:
            errors.append(f"{label}: unknown source")
        for field in ("id", "source", "author", "version", "archive", "sha256", "license_file", "license_sha256", "license", "modifications"):
            if not asset.get(field):
                errors.append(f"{label}: missing {field}")
        if asset.get("license") != "CC0-1.0":
            errors.append(f"{label}: only verified CC0-1.0 in automatic intake")
        for file_key, hash_key in (("archive", "sha256"), ("license_file", "license_sha256")):
            value = asset.get(file_key)
            digest = asset.get(hash_key, "")
            if not isinstance(value, str) or not re.fullmatch(r"[0-9a-f]{64}", digest):
                errors.append(f"{label}: invalid {file_key} or digest")
                continue
            p = (root / value).resolve()
            if not p.is_relative_to(root) or not p.is_file():
                errors.append(f"{label}: missing or outside intake root: {value}")
                continue
            with p.open("rb") as f:
                actual = hashlib.file_digest(f, "sha256").hexdigest()
            if actual != digest:
                errors.append(f"{label}: hash mismatch: {value}")
    return errors

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=pathlib.Path, default=pathlib.Path(__file__).with_name("asset_manifest.json"))
    parser.add_argument("--root", type=pathlib.Path, required=True)
    args = parser.parse_args()
    manifest = json.loads(args.manifest.read_text(encoding="utf-8"))
    errors = check(manifest, args.root.resolve())
    for error in errors:
        print(error, file=sys.stderr)
    print(f"approved archives: {len(manifest['approved_assets'])}; errors: {len(errors)}")
    return bool(errors)

if __name__ == "__main__":
    sys.exit(main())
