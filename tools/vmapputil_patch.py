#!/usr/bin/env python3
"""Build a localized vmapputil.dll from the user's own original installed DLL.

No VMware binary is bundled. The JSON contains only replacement dialog/string
resources authored for localization; the source DLL must be supplied locally.
Requires Python 3.10+, Windows, and an original build-25993741 vmapputil.dll.
"""
from __future__ import annotations
import argparse, base64, ctypes, hashlib, json, shutil, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_DATA = ROOT / "tools" / "data" / "vmapputil-resources.json"

def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main() -> int:
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--original", required=True, type=Path, help="user's original installed vmapputil.dll")
    p.add_argument("--data", type=Path, default=DEFAULT_DATA)
    p.add_argument("--output", required=True, type=Path)
    a = p.parse_args()
    if sys.platform != "win32":
        raise SystemExit("This generator uses Windows UpdateResourceW and must run on Windows.")
    data = json.loads(a.data.read_text(encoding="utf-8"))
    if sha(a.original) != data["original_sha256"].lower():
        raise SystemExit("Original vmapputil.dll SHA-256 mismatch; supply the original 26H2 build-25993741 file.")
    a.output.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(a.original, a.output)
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    k.BeginUpdateResourceW.argtypes = [ctypes.c_wchar_p, ctypes.c_bool]
    k.BeginUpdateResourceW.restype = ctypes.c_void_p
    k.UpdateResourceW.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_ushort, ctypes.c_void_p, ctypes.c_uint]
    k.UpdateResourceW.restype = ctypes.c_bool
    k.EndUpdateResourceW.argtypes = [ctypes.c_void_p, ctypes.c_bool]
    k.EndUpdateResourceW.restype = ctypes.c_bool
    for group in data["groups"]:
        h = k.BeginUpdateResourceW(str(a.output), False)
        if not h:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            for item in group:
                blob = base64.b64decode(item["data_base64"])
                buf = ctypes.create_string_buffer(blob, len(blob))
                if not k.UpdateResourceW(h, ctypes.c_void_p(item["type"]), ctypes.c_void_p(item["name"]), item["language"], ctypes.cast(buf, ctypes.c_void_p), len(blob)):
                    raise ctypes.WinError(ctypes.get_last_error())
        except Exception:
            k.EndUpdateResourceW(h, True)
            raise
        if not k.EndUpdateResourceW(h, False):
            raise ctypes.WinError(ctypes.get_last_error())
    result = sha(a.output)
    if result != data["result_sha256"].lower():
        print("WARNING: generated output hash differs from reference:", result, file=sys.stderr)
        return 2
    print("Built vmapputil.dll:", a.output)
    print("SHA-256:", result)
    return 0

if __name__ == "__main__":
    raise SystemExit(main())
