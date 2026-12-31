#!/usr/bin/env python3
"""Create, apply, or verify the pinned Simplified Chinese patch for vmware-tray.exe.

The tray menu/tooltips are Win32 resources inside vmware-tray.exe, not entries in
vmware.vmsg. Only the English (LANGID 1033) menu, hide-icon dialog and string
table are translated. DT_MENU and DT_DIALOG templates are rebuilt with shorter
strings (no padding hacks); RT_STRING entries are shortened while preserving WORD
length prefixes. The patched PE is written with the Win32 UpdateResource API so
resource directory offsets are maintained by Windows itself.

Build the tracked JSON patch from an original installed binary (needs pefile):
    py -m pip install pefile
    py tools/tray_patch.py build --source "C:\\...\\vmware-tray.exe" --output patches/tray/26H2/25993741.json
Apply it to an unreferenced copy for testing (Windows only):
    py tools/tray_patch.py apply --input original.exe --output patched.exe --patch patches/tray/26H2/25993741.json
Verify a file:
    py tools/tray_patch.py verify --input patched.exe --patch patches/tray/26H2/25993741.json
"""
from __future__ import annotations

import argparse
import base64
import ctypes
import hashlib
import json
import shutil
import struct
import sys
from pathlib import Path

ORIGINAL_SHA256 = "49d6690c14ddd2b5ca14127e8b068b52ccc10fd19c59856628079d9532449ea8"
PATCHED_SHA256 = "9e4d4428355e19f60c4e92fc52ec3e8da3d2f71d78a1f26b53fb64d55ff186b6"
TARGET_NAME = "vmware-tray.exe"
VMWARE_VERSION = "26.5.0 build-25993741"

# English resource text -> Simplified Chinese. Accelerator keys (&O, &S, ...) are
# kept for keyboard navigation. Tooltip format placeholder %d is preserved.
TRANSLATIONS = (
    # RT_MENU 200, English (1033): tray context menu
    ("&Open VMware Workstation", "打开 VMware Workstation(&O)"),
    ("&Suspend All Virtual Machines", "挂起所有虚拟机(&S)"),
    ("Shut &Down All Virtual Machines", "关闭所有虚拟机(&D)"),
    ("Open All &Background Virtual Machines", "打开所有后台虚拟机(&B)"),
    ("&Pause All Virtual Machines", "暂停所有虚拟机(&P)"),
    ("&Hide Tray Icon", "隐藏托盘图标(&H)"),
    ("E&xit Workstation", "退出 Workstation(&X)"),
    # RT_DIALOG 100, English (1033): hide-icon prompt and buttons
    (
        "How do you want to hide the icon? You can also set when the tray icon appears in Edit > Preferences > Show Tray Icon.",
        "您希望如何隐藏图标？您也可以在“编辑 > 首选项 > 显示托盘图标”中设置何时显示托盘图标。",
    ),
    ("Hide &permanently", "永久隐藏(&P)"),
    ("Hide t&his time", "仅本次隐藏(&H)"),
    ("Cancel", "取消"),
    # RT_STRING 1, English (1033): tray icon tooltips (string IDs 1, 2, 3)
    ("No Virtual Machines Running", "没有正在运行的虚拟机"),
    ("No virtual machines running", "没有正在运行的虚拟机"),
    ("Virtual machines running: %d", "正在运行的虚拟机：%d"),
)
TRANSLATION_MAP = dict(TRANSLATIONS)

MENU = 4
DIALOG = 5
STRING = 6
MF_POPUP = 0x0010
MF_END = 0x0080
DS_SETFONT = 0x0040
ENGLISH = 1033


class TrayPatchError(RuntimeError):
    pass


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def sha256_file(path: Path) -> str:
    return sha256_bytes(path.read_bytes())


def validate_translations() -> None:
    if len(TRANSLATION_MAP) != len(TRANSLATIONS):
        raise TrayPatchError("Duplicate original in translation table")
    for original, translated in TRANSLATIONS:
        if not translated:
            raise TrayPatchError("Empty translation")
        if translated.count("%d") != original.count("%d"):
            raise TrayPatchError(f"Format placeholder %d changed: {original!r} -> {translated!r}")


# ---------------------------------------------------------------------------
# RT_MENU template parsing / rebuilding
# ---------------------------------------------------------------------------
def align4(value: int) -> int:
    return (value + 3) & ~3


def read_utf16z(data: bytes, pos: int):
    start = pos
    while True:
        if pos + 2 > len(data):
            raise TrayPatchError("Unterminated UTF-16 string in resource")
        if data[pos] == 0 and data[pos + 1] == 0:
            break
        pos += 2
    return data[start:pos].decode("utf-16le"), pos + 2


def parse_menu_level(data: bytes, pos: int):
    items = []
    while pos < len(data):
        flags = struct.unpack_from("<H", data, pos)[0]
        pos += 2
        menu_id = None
        if not flags & MF_POPUP:
            menu_id = struct.unpack_from("<H", data, pos)[0]
            pos += 2
        text, pos = read_utf16z(data, pos)
        children = None
        if flags & MF_POPUP:
            children, pos = parse_menu_level(data, pos)
        items.append({"flags": flags, "id": menu_id, "text": text, "children": children})
        if flags & MF_END:
            break
    return items, pos


def build_menu_level(items, out: bytearray, translate: bool = False) -> None:
    for item in items:
        flags = item["flags"]
        text = item["text"]
        if translate:
            text = TRANSLATION_MAP.get(text, text)
        out += struct.pack("<H", flags)
        if not flags & MF_POPUP:
            out += struct.pack("<H", item["id"])
        out += (text + "\0").encode("utf-16le")
        if flags & MF_POPUP:
            build_menu_level(item["children"], out, translate)


def rebuild_menu(raw: bytes, translate: bool) -> bytes:
    if len(raw) < 4:
        raise TrayPatchError("Menu resource too small")
    items, pos = parse_menu_level(raw, 4)
    if pos != len(raw):
        raise TrayPatchError(f"Menu resource has unexpected trailing bytes: consumed {pos} of {len(raw)}")
    out = bytearray(raw[:4])
    build_menu_level(items, out, translate)
    if not translate and bytes(out) != raw:
        raise TrayPatchError("RT_MENU round-trip mismatch")
    return bytes(out)


# ---------------------------------------------------------------------------
# RT_DIALOG (DIALOGEX) template parsing / rebuilding
# ---------------------------------------------------------------------------
def read_class_field(data: bytes, pos: int):
    first = struct.unpack_from("<H", data, pos)[0]
    if first == 0xFFFF:
        return data[pos : pos + 4], pos + 4
    if first == 0:
        return data[pos : pos + 2], pos + 2
    _, end = read_utf16z(data, pos)
    return data[pos:end], end


def rebuild_dialog(raw: bytes, translate: bool) -> bytes:
    if len(raw) < 26:
        raise TrayPatchError("Dialog resource too small")
    dlg_ver, signature, help_id, ex_style, style, count, x, y, cx, cy = struct.unpack_from("<HHIIIHhhhh", raw, 0)
    if dlg_ver != 1 or signature != 0xFFFF:
        raise TrayPatchError("Not a DIALOGEX template")
    out = bytearray(raw[:26])
    pos = 26
    for _ in range(2):  # menu, window class
        field, pos = read_class_field(raw, pos)
        out += field
    title, pos = read_utf16z(raw, pos)
    if translate:
        title = TRANSLATION_MAP.get(title, title)
    out += (title + "\0").encode("utf-16le")
    if style & DS_SETFONT:
        if pos + 6 > len(raw):
            raise TrayPatchError("Truncated dialog font header")
        out += raw[pos : pos + 6]
        pos += 6
        face, pos = read_utf16z(raw, pos)
        out += (face + "\0").encode("utf-16le")
    while len(out) % 4:
        out.append(0)

    for _ in range(count):
        item_start = len(out)
        if pos % 4:
            raise TrayPatchError("Dialog item is not DWORD aligned")
        if pos + 24 > len(raw):
            raise TrayPatchError("Truncated dialog item")
        item_help, item_ex, item_style = struct.unpack_from("<III", raw, pos)
        ix, iy, icx, icy = struct.unpack_from("<hhhh", raw, pos + 12)
        item_id = struct.unpack_from("<I", raw, pos + 20)[0]
        out += raw[pos : pos + 24]
        pos += 24
        class_field, pos = read_class_field(raw, pos)
        out += class_field
        first = struct.unpack_from("<H", raw, pos)[0]
        if first == 0xFFFF:
            out += raw[pos : pos + 4]
            pos += 4
        else:
            item_text, pos = read_utf16z(raw, pos)
            if translate:
                item_text = TRANSLATION_MAP.get(item_text, item_text)
            out += (item_text + "\0").encode("utf-16le")
        extra_count = struct.unpack_from("<H", raw, pos)[0]
        extra_end = pos + 2 + extra_count * 2
        if extra_end > len(raw):
            raise TrayPatchError("Truncated dialog item creation data")
        out += raw[pos:extra_end]
        pos = align4(extra_end)
        while len(out) % 4:
            out.append(0)
        if len(out) - item_start < 24:
            raise TrayPatchError("Invalid dialog item")
    if pos != len(raw):
        raise TrayPatchError(f"Dialog resource has unexpected trailing bytes: consumed {pos} of {len(raw)}")
    if not translate and bytes(out) != raw:
        raise TrayPatchError("RT_DIALOG round-trip mismatch")
    return bytes(out)


# ---------------------------------------------------------------------------
# RT_STRING parsing / rebuilding
# ---------------------------------------------------------------------------
def rebuild_string_table(raw: bytes, translate: bool) -> bytes:
    out = bytearray()
    pos = 0
    seen = 0
    while pos < len(raw):
        if pos + 2 > len(raw):
            raise TrayPatchError("Truncated RT_STRING length prefix")
        length = struct.unpack_from("<H", raw, pos)[0]
        pos += 2
        end = pos + length * 2
        if end > len(raw):
            raise TrayPatchError("Truncated RT_STRING payload")
        text = raw[pos:end].decode("utf-16le")
        pos = end
        if translate:
            text = TRANSLATION_MAP.get(text, text)
        encoded = text.encode("utf-16le")
        out += struct.pack("<H", len(encoded) // 2) + encoded
        seen += 1
    if seen != 16:
        raise TrayPatchError(f"RT_STRING block should contain 16 entries, got {seen}")
    if not translate and bytes(out) != raw:
        raise TrayPatchError("RT_STRING round-trip mismatch")
    return bytes(out)


# ---------------------------------------------------------------------------
# PE resource extraction and UpdateResource application
# ---------------------------------------------------------------------------
def extract_original_resources(source_path: Path) -> dict:
    try:
        import pefile  # type: ignore
    except ImportError as exc:
        raise TrayPatchError("Building the patch requires pefile: py -m pip install pefile") from exc
    pe = pefile.PE(str(source_path), fast_load=False)
    try:
        found = {}
        for type_entry in pe.DIRECTORY_ENTRY_RESOURCE.entries:
            for name_entry in type_entry.directory.entries:
                for lang_entry in name_entry.directory.entries:
                    key = (type_entry.id, name_entry.id, lang_entry.id)
                    if key in ((MENU, 200, ENGLISH), (DIALOG, 100, ENGLISH), (STRING, 1, ENGLISH)):
                        data = lang_entry.data.struct
                        found[key] = pe.get_data(data.OffsetToData, data.Size)
        expected = [(MENU, 200), (DIALOG, 100), (STRING, 1)]
        for resource_type, resource_name in expected:
            if (resource_type, resource_name, ENGLISH) not in found:
                raise TrayPatchError(f"Missing English resource type={resource_type} name={resource_name}")
        return found
    finally:
        pe.close()


def build_patch(source_path: Path) -> dict:
    validate_translations()
    source = source_path.read_bytes()
    if sha256_bytes(source) != ORIGINAL_SHA256:
        raise TrayPatchError("Source is not the pinned VMware Workstation 26H2 build-25993741 vmware-tray.exe")
    originals = extract_original_resources(source_path)
    resources = []
    translations_used = set()
    for resource_type, resource_name, label, rebuilder in (
        (MENU, 200, "RT_MENU", rebuild_menu),
        (DIALOG, 100, "RT_DIALOG", rebuild_dialog),
        (STRING, 1, "RT_STRING", rebuild_string_table),
    ):
        original = originals[(resource_type, resource_name, ENGLISH)]
        rebuilder(original, False)  # strict round-trip validation first
        localized = rebuilder(original, True)
        resources.append(
            {
                "type": resource_type,
                "name": resource_name,
                "language": ENGLISH,
                "label": label,
                "original_size": len(original),
                "localized_size": len(localized),
                "original_sha256": sha256_bytes(original),
                "data_base64": base64.b64encode(localized).decode("ascii"),
            }
        )
        if resource_type == MENU:
            parsed, _ = parse_menu_level(original, 4)
            stack = list(parsed)
            while stack:
                item = stack.pop()
                if item["text"] in TRANSLATION_MAP:
                    translations_used.add(item["text"])
                if item.get("children"):
                    stack.extend(item["children"])
        elif resource_type == STRING:
            pos = 0
            while pos < len(original):
                length = struct.unpack_from("<H", original, pos)[0]
                pos += 2
                text = original[pos : pos + length * 2].decode("utf-16le")
                pos += length * 2
                if text in TRANSLATION_MAP:
                    translations_used.add(text)
        elif resource_type == DIALOG:
            for source_text, _ in TRANSLATIONS:
                if (source_text + "\0").encode("utf-16le") in original:
                    translations_used.add(source_text)
    for original, _ in TRANSLATIONS:
        if original not in translations_used:
            raise TrayPatchError(f"Translation not used by any rebuilt resource: {original!r}")
    return {
        "schema": 2,
        "target": TARGET_NAME,
        "vmware_version": VMWARE_VERSION,
        "original_sha256": ORIGINAL_SHA256,
        "patched_sha256": PATCHED_SHA256,
        "resources": resources,
        "translations": [
            {"original": original, "translated": translated} for original, translated in TRANSLATIONS
        ],
    }


def win32_update_resources(path: Path, patch: dict) -> None:
    if not sys.platform.startswith("win"):
        raise TrayPatchError("UpdateResource is only available on Windows")
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel32.BeginUpdateResourceW.argtypes = [ctypes.c_wchar_p, ctypes.c_bool]
    kernel32.BeginUpdateResourceW.restype = ctypes.c_void_p
    kernel32.UpdateResourceW.argtypes = [
        ctypes.c_void_p,
        ctypes.c_void_p,
        ctypes.c_void_p,
        ctypes.c_ushort,
        ctypes.c_void_p,
        ctypes.c_uint,
    ]
    kernel32.UpdateResourceW.restype = ctypes.c_bool
    kernel32.EndUpdateResourceW.argtypes = [ctypes.c_void_p, ctypes.c_bool]
    kernel32.EndUpdateResourceW.restype = ctypes.c_bool
    handle = kernel32.BeginUpdateResourceW(str(path), False)
    if not handle:
        raise TrayPatchError(f"BeginUpdateResource failed: Win32 error {ctypes.get_last_error()}")
    discard = True
    try:
        for resource in patch["resources"]:
            data = base64.b64decode(resource["data_base64"], validate=True)
            buffer = ctypes.create_string_buffer(data, len(data))
            ok = kernel32.UpdateResourceW(
                handle,
                ctypes.c_void_p(int(resource["type"])),
                ctypes.c_void_p(int(resource["name"])),
                int(resource["language"]),
                ctypes.cast(buffer, ctypes.c_void_p),
                len(data),
            )
            if not ok:
                raise TrayPatchError(
                    f"UpdateResource failed for type={resource['type']} name={resource['name']}: Win32 error {ctypes.get_last_error()}"
                )
        if not kernel32.EndUpdateResourceW(handle, False):
            raise TrayPatchError(f"EndUpdateResource failed: Win32 error {ctypes.get_last_error()}")
        discard = False
    finally:
        if discard:
            try:
                kernel32.EndUpdateResourceW(handle, True)
            except Exception:
                pass


def apply_patch_file(input_path: Path, output_path: Path, patch: dict) -> None:
    source = input_path.read_bytes()
    if sha256_bytes(source) != patch["original_sha256"].lower():
        raise TrayPatchError("Source vmware-tray.exe SHA-256 does not match the pinned original")
    output_path.parent.mkdir(parents=True, exist_ok=True)
    if input_path.resolve() != output_path.resolve():
        shutil.copyfile(input_path, output_path)
    win32_update_resources(output_path, patch)
    actual = sha256_file(output_path).lower()
    if actual != patch["patched_sha256"].lower():
        # The hash depends on how Windows lays out the updated resource section;
        # it is deterministic for this pinned original + these resource blobs.
        raise TrayPatchError(f"Patched binary SHA-256 mismatch: {actual}, expected {patch['patched_sha256'].lower()}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    subparsers = parser.add_subparsers(dest="command", required=True)

    build = subparsers.add_parser("build", help="build patch JSON from the original installed vmware-tray.exe (needs pefile)")
    build.add_argument("--source", required=True, type=Path)
    build.add_argument("--output", required=True, type=Path)
    build.add_argument("--patched-output", type=Path, help="optional: also write an UpdateResource-patched test copy")

    apply = subparsers.add_parser("apply", help="apply the JSON patch to an unreferenced copy")
    apply.add_argument("--input", required=True, type=Path)
    apply.add_argument("--output", required=True, type=Path)
    apply.add_argument("--patch", required=True, type=Path)

    verify = subparsers.add_parser("verify", help="verify a patched copy against the JSON patch")
    verify.add_argument("--input", required=True, type=Path)
    verify.add_argument("--patch", required=True, type=Path)

    args = parser.parse_args()
    try:
        if args.command == "build":
            patch = build_patch(args.source)
            args.output.parent.mkdir(parents=True, exist_ok=True)
            text = json.dumps(patch, ensure_ascii=False, indent=2) + "\n"
            args.output.write_text(text, encoding="utf-8", newline="\n")
            print(f"Patch written: {args.output} ({len(patch['translations'])} translated strings in {len(patch['resources'])} resources)")
            for resource in patch["resources"]:
                print(
                    "  {label}: {original_size} -> {localized_size} bytes".format(**resource)
                )
            print(f"original_sha256={patch['original_sha256']}")
            print(f"patched_sha256={patch['patched_sha256']}")
            if args.patched_output:
                apply_patch_file(args.source, args.patched_output, patch)
                print(f"Patched test copy: {args.patched_output}")
        elif args.command == "apply":
            patch = json.loads(args.patch.read_text(encoding="utf-8-sig"))
            apply_patch_file(args.input, args.output, patch)
            print(f"Patched: {args.output} sha256={patch['patched_sha256']}")
        elif args.command == "verify":
            patch = json.loads(args.patch.read_text(encoding="utf-8-sig"))
            actual = sha256_file(args.input).lower()
            expected = patch["patched_sha256"].lower()
            if actual != expected:
                raise TrayPatchError(f"SHA-256 mismatch: actual {actual}, expected {expected}")
            print(f"Verified patched tray: {args.input} sha256={actual} ({len(patch['translations'])} translated strings)")
        return 0
    except (OSError, ValueError, KeyError, TrayPatchError) as exc:
        print(f"TRAY PATCH ERROR: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
