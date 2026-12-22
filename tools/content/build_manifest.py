#!/usr/bin/env python3
"""Describe a loose source directory for the WindEngine content compiler."""

import argparse
import hashlib
import json
import math
import os
import tempfile
from pathlib import Path, PurePosixPath


class ContentManifest:
    def __init__(self, root: Path):
        self.root = root.resolve(strict=True)
        self.resources = {}
        self.atlas_images = {}

    def relative_source(self, name: str) -> str:
        path = PurePosixPath(name.replace("\\", "/"))
        if not name or path.is_absolute() or ":" in name or ".." in path.parts:
            raise ValueError(f"Content source must be relative: {name!r}")
        source = self.root.joinpath(*path.parts).resolve(strict=True)
        if not source.is_relative_to(self.root) or not source.is_file():
            raise ValueError(f"Content source is outside the source directory: {name!r}")
        return path.as_posix()

    def add(self, key: str, group: str, kind: str, name: str) -> str:
        entry = {"id": key, "group": group, "type": kind, "source": self.relative_source(name)}
        if self.resources.setdefault(key, entry) != entry:
            raise ValueError(f"Conflicting sources for content key {key!r}")
        return key

    @staticmethod
    def key(prefix: str, path: str) -> str:
        digest = hashlib.sha256(path.encode("utf-8")).hexdigest()[:20]
        return prefix + digest

    def sprites(self) -> dict:
        source = json.loads((self.root / "sprites.json").read_text(encoding="utf-8-sig"))
        if not isinstance(source, dict):
            raise ValueError("sprites.json must map sprite names to ordered frames.")
        sprites = {}
        for sprite, frames in sorted(source.items()):
            if not isinstance(frames, list):
                raise ValueError(f"Invalid frame list for {sprite!r}")
            entries = []
            for frame in frames:
                if not isinstance(frame, list) or len(frame) != 3 or not isinstance(frame[0], str):
                    raise ValueError(f"Expected [source, x, y] for a frame of {sprite!r}")
                path = PurePosixPath(frame[0].replace("\\", "/")).as_posix()
                if PurePosixPath(path).suffix.lower() != ".png":
                    raise ValueError(f"Expected a PNG source for {sprite!r}: {path!r}")
                x, y = frame[1:]
                if type(x) not in (float, int) or type(y) not in (float, int) or not (
                    math.isfinite(x) and math.isfinite(y)
                ):
                    raise ValueError(f"Invalid offset for {sprite!r}")
                image = self.key("Image", path)
                if image not in self.atlas_images:
                    self.atlas_images[image] = self.relative_source(path)
                elif self.atlas_images[image] != path:
                    raise ValueError(f"Conflicting images for atlas entry {image!r}")
                entries.append([image, x, y])
            sprites[sprite] = entries
        return sprites

    def audio(self, directory: str, prefix: str, kind: str, formats: tuple) -> dict:
        files = sorted(
            (path for path in (self.root / directory).rglob("*")
             if path.is_file() and path.suffix.lower() in formats),
            key=lambda path: (formats.index(path.suffix.lower()), path.as_posix()),
        )
        cues = {}
        for path in files:
            cue = path.stem
            if cue in cues:
                continue
            source = path.relative_to(self.root).as_posix()
            cues[cue] = self.add(self.key(prefix, source), "audio", kind, source)
        return cues

    def fonts(self) -> dict:
        fonts = {}
        for path in sorted((self.root / "fonts").rglob("*")):
            if path.is_file() and path.suffix.lower() in (".ttf", ".otf", ".ttc"):
                source = path.relative_to(self.root).as_posix()
                if path.stem in fonts:
                    raise ValueError(f"Duplicate font name {path.stem!r}")
                fonts[path.stem] = self.add(self.key("Font", source), "fonts", "wind.font", source)
        return fonts

    def write(self) -> None:
        index = {
            "sprites": self.sprites(),
            "sounds": self.audio("audio/sfx", "Sound", "wind.sound", (".ogg", ".wav")),
            "music": self.audio("audio/music", "Music", "wind.music", (".ogg", ".wav", ".mp3")),
            "fonts": self.fonts(),
        }
        self.add("Layout", "data", "wind.binary", "menu.json")
        self.add("TitleOpening", "data", "wind.binary", "title-opening.json")
        for language, name in (("en", "English"), ("zh-Hans", "Chinese")):
            self.add("Online" + name, "ui", "wind.localization", f"locale/{language}.txt")
        for effect in sorted((self.root / "effects").glob("*.windfx")):
            self.add(effect.stem, "effects", "wind.effect", effect.relative_to(self.root).as_posix())
        for track in range(16):
            self.add(f"Level{track:02}", "levels", "wind.binary", f"levels/{track:02}.xml")
        write_json(self.root / "asset-index.json", index)
        self.add("AssetIndex", "data", "wind.binary", "asset-index.json")
        write_json(self.root / "flipside.pack.json", {
            "package": "flipside",
            "namespace": "Flipside.Content",
            "class": "FlipsideResources",
            "compress": True,
            "textureFormat": "rgba8888",
            "variants": [
                {"id": "Online", "resource": "OnlineEnglish"},
                {"id": "Online", "resource": "OnlineChinese", "locale": "zh-Hans"},
            ],
            "resources": list(self.resources.values()),
            "atlases": [{
                "id": "SpriteAtlas",
                "group": "art",
                "maxSize": 2048,
                "padding": 1,
                "images": [{"id": key, "source": path} for key, path in sorted(self.atlas_images.items())],
            }],
        })


def write_json(path: Path, value) -> None:
    data = (json.dumps(value, ensure_ascii=False, allow_nan=False, indent=2) + "\n").encode("utf-8")
    if path.is_file() and path.read_bytes() == data:
        return
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as writer:
        writer.write(data)
        temporary = Path(writer.name)
    try:
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "source", type=Path, nargs="?",
        default=Path(__file__).resolve().parents[2] / "assets",
    )
    options = parser.parse_args()
    try:
        manifest = ContentManifest(options.source)
        manifest.write()
    except (OSError, ValueError, OverflowError) as error:
        parser.error(str(error))
    print(manifest.root / "flipside.pack.json")


if __name__ == "__main__":
    main()
