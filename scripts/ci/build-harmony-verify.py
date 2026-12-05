"""Verify the ARM64 unsigned HAP against its staged DevEco project."""

import argparse
import hashlib
import json
from pathlib import Path
import struct
import zipfile
import zlib


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read_sections(data, name):
    require(len(data) >= 64 and data.startswith(b"\x7fELF\x02\x01") and
            struct.unpack_from("<HH", data, 16) == (3, 183),
            f"{name} is not a little-endian ARM64 shared library")
    start = struct.unpack_from("<Q", data, 40)[0]
    size, count, strings_index = struct.unpack_from("<HHH", data, 58)
    require(size >= 64 and strings_index < count and start + size * count <= len(data),
            f"{name} has an invalid ELF section table")
    strings_offset, strings_size = struct.unpack_from("<QQ", data, start + strings_index * size + 24)
    strings = data[strings_offset:strings_offset + strings_size]
    sections = {}
    for index in range(count):
        label, kind, flags, _, offset, length = struct.unpack_from("<IIQQQQ", data, start + index * size)
        if flags & 2 and kind != 8:  # Allocated sections with file contents survive stripping.
            section = strings[label:strings.index(0, label)].decode("ascii")
            require(offset + length <= len(data), f"{name} has an invalid {section} section")
            sections[section] = hashlib.sha256(data[offset:offset + length]).hexdigest()
    require(".text" in sections, f"{name} has no executable code")
    return sections


def verify(hap, stage):
    asset_prefix = "resources/resfile/wind-assets/"
    library_prefix = "libs/arm64-v8a/"
    with zipfile.ZipFile(hap) as archive:
        require(archive.testzip() is None, "HAP ZIP checksum mismatch")
        entries = archive.namelist()
        require(len(entries) == len(set(entries)), "Duplicate HAP ZIP entries")
        with hap.open("rb") as raw:
            raw.seek(max(0, archive.start_dir - 28))
            footer = raw.read(min(archive.start_dir, 28))
        require(b"HAP Sig Block 42" not in footer and b"<hap sign block>" not in footer,
                "Expected an unsigned HAP")
        info = json.loads(archive.read("module.json"))
        require(info["app"]["bundleName"] == "org.windengine.flipside" and
                info["module"]["mainElement"] == "EntryAbility" and info["module"]["type"] == "entry",
                "Unexpected package identity or entry ability")
        bytecode = archive.read("ets/modules.abc")
        require(len(bytecode) >= 20 and bytecode.startswith(b"PANDA\0\0\0") and
                struct.unpack_from("<I", bytecode, 16)[0] == len(bytecode) and
                struct.unpack_from("<I", bytecode, 8)[0] == zlib.adler32(bytecode[12:]),
                "Invalid Ark bytecode")

        resources = stage / "entry/src/main" / asset_prefix
        assets = sorted(path for path in resources.rglob("*") if path.is_file())
        require((resources / "Flipside.catalog").is_file() and (resources / "engine.catalog").is_file() and
                any(path.suffix == ".bundle" for path in assets), "Missing staged game assets")
        for asset in assets:
            entry = asset_prefix + asset.relative_to(resources).as_posix()
            with archive.open(entry) as stream, asset.open("rb") as original:
                require(hashlib.file_digest(stream, "sha256").digest() ==
                        hashlib.file_digest(original, "sha256").digest(), f"Asset changed in HAP: {entry}")

        bridge = archive.read(library_prefix + "libentry.so")
        read_sections(bridge, "libentry.so")
        require(b"napi_module_register\0" in bridge and b"wind_oh_initialize\0" in bridge,
                "Missing entry bridge exports")
        libraries = sorted((stage / "entry" / library_prefix).iterdir())
        require(any(path.name == "libgame.so" for path in libraries), "Missing staged game library")
        for library in libraries:
            if not library.is_file() or library.name.endswith(".dbg"):
                continue
            data = archive.read(library_prefix + library.name)
            require(read_sections(data, library.name) == read_sections(library.read_bytes(), library.name),
                    f"Native library changed in HAP: {library.name}")
            if library.name == "libgame.so":
                require(b"wind_oh_initialize\0" in data, "NativeAOT initialization export is missing")
    with hap.open("rb") as raw:
        digest = hashlib.file_digest(raw, "sha256").hexdigest()
    print(f"Verified {hap.name} ({hap.stat().st_size} bytes, SHA-256 {digest})")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("hap", type=Path)
    parser.add_argument("stage", type=Path)
    args = parser.parse_args()
    verify(args.hap, args.stage)
