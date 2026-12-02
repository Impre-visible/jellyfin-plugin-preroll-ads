#!/usr/bin/env python3
"""Adds (or replaces) a version in manifest.json, newest first.

usage: update_manifest.py <manifest.json> <version> <targetAbi> <sourceUrl> <zip> <changelog>
"""
import datetime
import hashlib
import json
import sys


def main() -> None:
    manifest_path, version, target_abi, source_url, zip_path, changelog = sys.argv[1:7]
    with open(manifest_path, encoding="utf-8") as f:
        manifest = json.load(f)

    with open(zip_path, "rb") as f:
        checksum = hashlib.md5(f.read()).hexdigest()

    entry = {
        "version": version,
        "changelog": changelog,
        "targetAbi": target_abi,
        "sourceUrl": source_url,
        "checksum": checksum,
        "timestamp": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }

    plugin = manifest[0]
    versions = [v for v in plugin.get("versions", []) if v["version"] != version]
    versions.insert(0, entry)
    versions.sort(key=lambda v: tuple(int(p) for p in v["version"].split(".")), reverse=True)
    plugin["versions"] = versions

    with open(manifest_path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2)
        f.write("\n")
    print(f"manifest: {version} ({checksum})")


if __name__ == "__main__":
    main()
