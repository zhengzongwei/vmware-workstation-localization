#!/usr/bin/env python3
"""Pinned locale bootstrap patch for vmware-vnetcfg (Virtual Network Editor) 26H2.

vmnetcfg calls Locale_GetUserLanguage() and passes that locale to Msg_SetLocale,
ignoring pref.locale. On a Windows user-UI language outside its built-in range
the existing zh_CN catalog is never loaded. This patches a non-executed .text
padding cave with a trampoline that allocates "zh_CN" via CRT malloc and returns
it as the locale string (so the caller's normal free() remains valid).

The JSON contains only the two small byte changes, never the original binary.

    py tools/vnetcfg_patch.py build --source vmnetcfg.exe --output patches/vnetcfg/26H2/25993741.json [--patched-output test.exe]
    py tools/vnetcfg_patch.py apply --input original --output patched --patch json
    py tools/vnetcfg_patch.py verify --input patched --patch json
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import struct
import sys
from pathlib import Path

ORIGINAL_SHA256 = "a29663d0d41661e26ce5c2303e58c9f3307463435b9ad474763cca2a3417c9d1"
PATCHED_SHA256 = "fd3184aaab6d803a10426d2fcf81d6d5b809a057562e30712a92795424fbd29f"
TARGET = "vmnetcfg.exe"
VERSION = "26.5.0 build-25993741"
IMAGE_BASE = 0x140000000
CAVE_RVA = 0x58540
CAVE_FILE_OFFSET = 0x57940
CALL_VA = IMAGE_BASE + 0xCC4A
CALL_FILE_OFFSET = 0xC04A
LOCALE_GETTER = IMAGE_BASE + 0x50C50
MALLOC_IAT = IMAGE_BASE + 0x5A9F8


class VnetcfgPatchError(RuntimeError):
    pass


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def build_trampoline() -> bytes:
    cave_va = IMAGE_BASE + CAVE_RVA
    resume_va = CALL_VA + 5
    shell = bytearray()
    shell += b"\xE8" + struct.pack("<i", LOCALE_GETTER - (cave_va + 5))
    shell += b"\xB9" + struct.pack("<I", 6)  # mov ecx, 6 (malloc size)
    next_ip = cave_va + len(shell) + 6
    shell += b"\xFF\x15" + struct.pack("<i", MALLOC_IAT - next_ip)  # call [malloc]
    shell += b"\x48\x85\xC0"  # test rax, rax
    shell += b"\x74\x0C"  # jz past the two writes
    shell += b"\xC7\x00" + "zh_C".encode("ascii")  # mov dword ptr [rax], 'zh_C'
    shell += b"\x66\xC7\x40\x04" + "N\0".encode("ascii")  # mov word ptr [rax+4], 'N\0'
    next_ip = cave_va + len(shell) + 5
    shell += b"\xE9" + struct.pack("<i", resume_va - next_ip)
    if len(shell) != 38:
        raise VnetcfgPatchError("Unexpected trampoline size")
    return bytes(shell)


def expected_changes(original: bytes) -> list:
    if sha256(original) != ORIGINAL_SHA256:
        raise VnetcfgPatchError("Source vmnetcfg.exe SHA-256 is not the pinned 26H2 original")
    shell = build_trampoline()
    jump = b"\xE9" + struct.pack("<i", (IMAGE_BASE + CAVE_RVA) - (CALL_VA + 5))
    changes = [
        {"name": "locale-trampoline", "offset": CAVE_FILE_OFFSET, "original": original[CAVE_FILE_OFFSET:CAVE_FILE_OFFSET + len(shell)], "patched": shell},
        {"name": "locale-getter-redirect", "offset": CALL_FILE_OFFSET, "original": original[CALL_FILE_OFFSET:CALL_FILE_OFFSET + 5], "patched": jump},
    ]
    if changes[1]["original"] != bytes.fromhex("e801400400"):
        raise VnetcfgPatchError("Unexpected original locale call bytes")
    return changes


def build_patch(source: Path) -> dict:
    original = source.read_bytes()
    changes = expected_changes(original)
    patched = bytearray(original)
    for item in changes:
        off = item["offset"]
        patched[off:off + len(item["patched"])] = item["patched"]
    actual = sha256(bytes(patched))
    if actual != PATCHED_SHA256:
        raise VnetcfgPatchError(f"Built patched SHA-256 differs from pin: {actual}")
    return {
        "schema": 1,
        "target": TARGET,
        "vmware_version": VERSION,
        "original_sha256": ORIGINAL_SHA256,
        "patched_sha256": PATCHED_SHA256,
        "changes": [
            {
                "name": item["name"],
                "offset": item["offset"],
                "original_base64": base64.b64encode(item["original"]).decode("ascii"),
                "patched_base64": base64.b64encode(item["patched"]).decode("ascii"),
            }
            for item in changes
        ],
    }


def apply_bytes(original: bytes, patch: dict) -> bytes:
    if sha256(original) != patch["original_sha256"].lower():
        raise VnetcfgPatchError("Source SHA-256 does not match original vmnetcfg pin")
    out = bytearray(original)
    for item in patch["changes"]:
        off = int(item["offset"])
        old = base64.b64decode(item["original_base64"])
        new = base64.b64decode(item["patched_base64"])
        if len(old) != len(new) or out[off:off + len(old)] != old:
            raise VnetcfgPatchError(f"Unexpected bytes for {item['name']} at {off}")
        out[off:off + len(new)] = new
    result = bytes(out)
    if sha256(result) != patch["patched_sha256"].lower():
        raise VnetcfgPatchError("Patched vmnetcfg SHA-256 mismatch")
    return result


def main() -> int:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = p.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build"); b.add_argument("--source", required=True, type=Path); b.add_argument("--output", required=True, type=Path); b.add_argument("--patched-output", type=Path)
    a = sub.add_parser("apply"); a.add_argument("--input", required=True, type=Path); a.add_argument("--output", required=True, type=Path); a.add_argument("--patch", required=True, type=Path)
    v = sub.add_parser("verify"); v.add_argument("--input", required=True, type=Path); v.add_argument("--patch", required=True, type=Path)
    args = p.parse_args()
    try:
        if args.command == "build":
            patch = build_patch(args.source); args.output.parent.mkdir(parents=True, exist_ok=True); args.output.write_text(json.dumps(patch, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n"); print("Patch written:", args.output); print("patched_sha256=" + patch["patched_sha256"])
            if args.patched_output:
                data = apply_bytes(args.source.read_bytes(), patch); args.patched_output.write_bytes(data); print("Patched test copy:", args.patched_output)
        elif args.command == "apply":
            patch = json.loads(args.patch.read_text(encoding="utf-8-sig")); data = apply_bytes(args.input.read_bytes(), patch); args.output.parent.mkdir(parents=True, exist_ok=True); args.output.write_bytes(data); print("Patched:", args.output, sha256(data))
        else:
            patch = json.loads(args.patch.read_text(encoding="utf-8-sig")); actual = sha256(args.input.read_bytes()).lower()
            if actual != patch["patched_sha256"].lower(): raise VnetcfgPatchError("Patched vmnetcfg SHA-256 mismatch")
            print("Verified patched vmnetcfg:", args.input, actual)
        return 0
    except (OSError, ValueError, KeyError, VnetcfgPatchError) as exc:
        print("VNETCFG PATCH ERROR:", exc, file=sys.stderr); return 1


if __name__ == "__main__":
    raise SystemExit(main())
