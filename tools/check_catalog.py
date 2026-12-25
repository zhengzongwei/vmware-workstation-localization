#!/usr/bin/env python3
r"""Validate and rebuild a language catalog described by catalogs/<locale>/<release>/manifest.json.

This is the Python reference implementation used during development. install.ps1 has
its own dependency-free PowerShell implementation for end users; both must produce the
same SHA-256-pinned vmware.vmsg.

Typical use:
    py tools/check_catalog.py --base-dir C:\path\to\zh_CN

CI/offline use (no VMware installation required):
    py tools/check_catalog.py --base-dir C:\path\to\zh_CN \
        --keys-file catalogs/zh_CN/26H2/keys.txt
In keys-file mode the ordered key inventory replaces the installed ja/es/fr
catalogs. The SHA-256 of the complete merged result is still enforced.
"""
from __future__ import annotations

import argparse
import collections
import hashlib
import json
import os
import re
import sys
from pathlib import Path

FORMAT = re.compile(
    r"%(?:[0-9]+\$)?[-+#0]*(?:[0-9]+|\*)?(?:\.(?:[0-9]+|\*))?"
    r"(?:I64|I32|hh|h|ll|l|j|z|t|L)?[diuoxXfFeEgGaAcspn%]"
)
ESCAPE = re.compile(r"\|([0-9A-Fa-f]{2})")
LINE = re.compile(r'^\s*([^=]+?)\s*=\s*"(.*)"\s*$')


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def sha256_file(path: Path) -> str:
    return sha256_bytes(path.read_bytes())


def read_vmsg(path: Path) -> dict[str, str]:
    raw = path.read_bytes()
    try:
        text = raw.decode("utf-8-sig")
    except UnicodeDecodeError as exc:
        raise ValueError(f"{path}: not UTF-8: {exc}") from exc
    result: dict[str, str] = {}
    for line_number, line in enumerate(text.splitlines(), 1):
        if not line.strip():
            continue
        match = LINE.match(line)
        if not match:
            raise ValueError(f"{path}:{line_number}: malformed line")
        key, value = match.group(1).strip(), match.group(2)
        if key in result:
            raise ValueError(f"{path}:{line_number}: duplicate key {key}")
        if any(ch in value for ch in ('"', "\r", "\n", "\t")):
            raise ValueError(f"{path}:{line_number}: raw quote/control character in value for {key}")
        result[key] = value
    return result


def decoded(value: str) -> str:
    return ESCAPE.sub(lambda m: chr(int(m.group(1), 16)), value)


def format_signature(value: str) -> tuple[tuple[str, int], ...]:
    return tuple(sorted(collections.Counter(FORMAT.findall(decoded(value))).items()))


def load_json(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def read_keys(path: Path) -> list[str]:
    keys = [line.strip() for line in path.read_text(encoding="utf-8-sig").splitlines() if line.strip()]
    if len(keys) != len(set(keys)):
        raise ValueError(f"{path}: duplicate key")
    return keys


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--install-dir", default=r"C:\Program Files\VMware\VMware Workstation")
    parser.add_argument("--locale", default="zh_CN")
    parser.add_argument("--release", default="26H2")
    parser.add_argument("--base-dir", required=True, type=Path, help="directory containing the three 17.6.4 zh_CN base files")
    parser.add_argument("--keys-file", type=Path, help="ordered key inventory for CI builds without a local VMware installation")
    parser.add_argument("--write-preview", type=Path, help="write the rebuilt vmware.vmsg here for manual inspection")
    args = parser.parse_args()

    repo = Path(__file__).resolve().parents[1]
    install_dir = Path(args.install_dir)
    manifest_dir = repo / "catalogs" / args.locale / args.release
    manifest = load_json(manifest_dir / "manifest.json")
    base_meta = load_json((manifest_dir / manifest["base_manifest"]).resolve())

    errors: list[str] = []

    def check(condition: bool, message: str) -> None:
        if not condition:
            errors.append(message)

    for item in base_meta["files"]:
        path = args.base_dir / item["name"]
        check(path.is_file(), f"missing base file: {path}")
        if path.is_file():
            check(sha256_file(path) == item["sha256"].lower(), f"base hash mismatch: {item['name']}")

    keys_mode = args.keys_file is not None
    official: dict[str, dict[str, str]] = {}
    if keys_mode:
        try:
            reference_keys = read_keys(args.keys_file)
        except (OSError, ValueError) as exc:
            print(f"cannot load keys file: {exc}", file=sys.stderr)
            return 2
        reference: dict[str, str] = {}
        reference_key_set = set(reference_keys)
    else:
        for locale in ("es", "fr", "ja"):
            path = install_dir / "messages" / locale / "vmware.vmsg"
            check(path.is_file(), f"missing official catalog: {path}")
            if path.is_file():
                official[locale] = read_vmsg(path)
        if "ja" not in official:
            print("\n".join(errors) or "official catalogs unavailable", file=sys.stderr)
            return 2
        reference = official["ja"]
        reference_keys = list(reference)
        reference_key_set = set(reference_keys)

    expected_keys = int(manifest["target"]["reference_key_count"])
    check(len(reference_keys) == expected_keys, f"reference key count {len(reference_keys)} != manifest {expected_keys}")

    overlays: list[tuple[dict, dict[str, str]]] = []
    for overlay in manifest["overlays"]:
        path = manifest_dir / overlay["file"]
        check(path.is_file(), f"missing overlay: {overlay['file']}")
        if not path.is_file():
            continue
        check(sha256_file(path) == overlay["sha256"].lower(), f"overlay hash mismatch: {overlay['file']}")
        overlays.append((overlay, read_vmsg(path)))

    try:
        base = read_vmsg(args.base_dir / "vmware.vmsg")
    except (OSError, ValueError) as exc:
        print(f"cannot load base catalog: {exc}", file=sys.stderr)
        return 2

    final = {key: base[key] for key in reference_keys if key in base}
    counts = [("base", len(final))]
    for overlay, entries in overlays:
        mode = overlay["mode"]
        for key, value in entries.items():
            if key not in reference_key_set:
                errors.append(f"{overlay['file']}: key absent from 26H2 reference key set: {key}")
                continue
            if mode == "replace":
                if key not in final:
                    errors.append(f"{overlay['file']}: override target absent from base: {key}")
                else:
                    final[key] = value
            elif mode == "append":
                if key in final:
                    errors.append(f"{overlay['file']}: increment key already in catalog: {key}")
                else:
                    final[key] = value
            else:
                errors.append(f"{overlay['file']}: unsupported mode {mode}")
        counts.append((overlay["file"], len(entries)))

    missing = sorted(reference_key_set - set(final))
    extra = sorted(set(final) - reference_key_set)
    check(not missing, f"missing {len(missing)} keys, first 10: {missing[:10]}")
    check(not extra, f"unexpected {len(extra)} keys, first 10: {extra[:10]}")
    check(len(final) == expected_keys, f"final key count {len(final)} != {expected_keys}")

    # Every shipped official catalog should agree; a 2-of-3 majority is the
    # expected argument contract for format specifiers. ja has a few official
    # typos (for example %0A instead of |0A), so do not require all three.
    if not keys_mode:
        format_mismatches: list[str] = []
        for key, source_text in reference.items():
            if key not in final or not all(locale in official for locale in ("es", "fr", "ja")):
                continue
            signatures = collections.Counter(format_signature(official[loc][key]) for loc in ("es", "fr", "ja"))
            majority, votes = signatures.most_common(1)[0]
            if votes < 2:
                errors.append(f"no official majority for format placeholders of {key}: {dict(signatures)}")
                continue
            if format_signature(final[key]) != majority:
                format_mismatches.append(f"{key}: expected {majority}, got {format_signature(final[key])}")
        errors.extend(format_mismatches)

    lines = "".join(f'{key} = "{final[key]}"\r\n' for key in reference_keys if key in final)
    data = lines.encode("utf-8")
    actual_hash = sha256_bytes(data)
    expected_hash = manifest["result"]["sha256"].lower()
    check(actual_hash == expected_hash, f"merged catalog hash {actual_hash} != manifest {expected_hash}")
    check(len(data) == int(manifest["result"]["bytes"]), f"merged catalog size {len(data)} != manifest {manifest['result']['bytes']}")

    if args.write_preview:
        args.write_preview.parent.mkdir(parents=True, exist_ok=True)
        args.write_preview.write_bytes(data)

    print(f"locale / release : {args.locale} / {args.release}")
    if keys_mode:
        print(f"reference keys   : {args.keys_file} (sha256 {sha256_file(args.keys_file)})")
        print("format check     : skipped in keys-file mode; final result SHA-256/size are enforced")
    else:
        print(f"install dir      : {install_dir}")
    print(f"base dir         : {args.base_dir}")
    print(f"base keys kept   : {counts[0][1]}")
    for name, count in counts[1:]:
        print(f"overlay          : {name} ({count} entries)")
    print(f"merged keys      : {len(final)} / {expected_keys} expected")
    print(f"merged bytes      : {len(data)}")
    print(f"merged sha256     : {actual_hash}")
    if errors:
        print(f"\nRESULT: FAIL ({len(errors)} problems)", file=sys.stderr)
        for error in errors[:50]:
            print(f"- {error}", file=sys.stderr)
        return 1
    print("\nRESULT: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
