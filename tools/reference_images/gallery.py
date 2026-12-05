"""Make a side-by-side gallery from Adobe Flash and WindEngine captures of the same replay ticks."""
import argparse
import hashlib
from html import escape
import importlib.util
import json
import math
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import time
import uuid
import zlib


HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
FIXTURES = REPO / "tests/Flipside.Checks/Fixtures"
CASES = {
    1: {170: "两辆赛车在空中翻转", 200: "翻转后继续下落"},
    10: {395: "上屏赛车经过绳桥"},
    12: {365: "上屏赛车接近弹簧翻板", 370: "撞开弹簧翻板", 375: "翻板摆至高点"},
}
PNG_MARKER = b"FLIPSIDE_FLASH_PNG\n"

SNAPSHOT_METHODS = """    private var visualFrames:Array = [];
    private var visualSource:Sprite;
    private var visualPart:int = 0;
    private var visualInProgress:Boolean = false;

    private function advanceVisualFrame(event:Event):void {
        advance();
    }

    private function captureVisual(tick:int):void {
        var canvas:BitmapData = new BitmapData(550, 400, false, 0x101420);
        try {
            canvas.draw(visualSource);
            if (canvas.getColorBoundsRect(0xffffff, 0x101420, false).isEmpty())
                throw new Error("The Flash race scene is empty at tick " + tick);
            var size:Rectangle = canvas.rect;
            var png:ByteArray = canvas.encode(size, new PNGEncoderOptions(false));
            visualFrames.push([tick, png]);
        } finally {
            canvas.dispose();
        }
    }

    private function finish(error:String):void {
        if (visualInProgress) return;
        if (stage) stage.removeEventListener(Event.EXIT_FRAME, advanceVisualFrame);
        if (error || visualFrames.length == 0) {
            finishVisualReport(error);
            return;
        }
        visualInProgress = true;
        publishVisual();
    }

    private function publishVisual():void {
        try {
            if (visualFrames.length == 0) {
                finishVisualReport(null);
                return;
            }
            var current:Array = visualFrames[0];
            var png:ByteArray = current[1];
            var offset:int = visualPart * 28672;
            var size:int = Math.min(28672, png.length - offset);
            var payload:ByteArray = new ByteArray();
            payload.writeUTFBytes("FLIPSIDE_FLASH_PNG\\n");
            payload.writeBytes(png, offset, size);
            payload.compress();
            var name:String = "flipside-visual-" + config.run + "-" + current[0] + "-" + visualPart;
            var storage:SharedObject = SharedObject.getLocal(name);
            storage.data.png = payload;
            var status:String = storage.flush();
            storage.close();
            if (status != "flushed") throw new Error("Could not save snapshot " + name);
            if (offset + size == png.length) {
                visualFrames.shift();
                visualPart = 0;
            } else {
                ++visualPart;
            }
            setTimeout(publishVisual, 180);
        } catch (error:Error) {
            finishVisualReport(error.getStackTrace());
        }
    }

"""

VISUAL_ADVANCE = """        private function advance():void {
            try {
                MovieClip(movieLoader.content).stop();
                if (!controller.gameplayRunning || inputs.bytesAvailable < 2)
                    throw new Error("Race ended before the requested visual samples.");
                var expected:int = controller.frameNumber + 1;
                var mask:int = inputs.readUnsignedByte() | (inputs.readUnsignedByte() << 3);
                for (var bit:int = 0; bit < buttons.length; ++bit) {
                    var flag:int = 1 << bit;
                    if ((mask & flag) != (previous & flag)) {
                        var kind:String = (mask & flag) != 0 ? KeyboardEvent.KEY_DOWN : KeyboardEvent.KEY_UP;
                        stage.dispatchEvent(new KeyboardEvent(kind, true, false, 0, buttons[bit]));
                    }
                }
                previous = mask;
                controller[advanceName](null);
                if (controller.frameNumber != expected)
                    throw new Error("Unexpected Adobe frame " + controller.frameNumber + "; expected " + expected);
                capture(mask);
                if (controller.frameNumber == int(config.frames)) finish(null);
            } catch (error:Error) {
                finish(error.getStackTrace());
            }
        }
"""


def reference_tools():
    spec = importlib.util.spec_from_file_location("flash_reference", HERE.parent / "reference/run_flash_reference.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def probe_source(source):
    start = source.index("        private function advance():void {")
    end = source.index("\n        private function ", start + 1)
    source = source[:start] + VISUAL_ADVANCE + source[end:]
    replacements = [
        ("    import flash.display.Loader;",
         "    import flash.display.BitmapData;\n    import flash.display.PNGEncoderOptions;\n"
         "    import flash.geom.Rectangle;\n    import flash.display.Loader;"),
        ("                original.stop();", "                original.stop();\n                original.removeChildren();"),
        ("                controller.startGame(content, false);",
         "                controller.startGame(content, false);\n                visualSource = content;"),
        ("                capture(0);\n                advance();",
         "                capture(0);\n                stage.addEventListener(Event.EXIT_FRAME, advanceVisualFrame);"),
        ("        private function capture(mask:int):void {",
         "        private function capture(mask:int):void {\n"
         "            if (config.pictures.indexOf(controller.frameNumber) >= 0) captureVisual(controller.frameNumber);\n"
         "            else if (controller.frameNumber != 0) return;"),
        ("        private function finish(error:String):void {",
         SNAPSHOT_METHODS + "        private function finishVisualReport(error:String):void {"),
    ]
    for original, replacement in replacements:
        if source.count(original) != 1:
            raise RuntimeError(f"Reference probe has changed around {original.strip()}")
        source = source.replace(original, replacement)
    return source


def picture_payload(path):
    data = path.read_bytes()
    offset = data.find(b"\x78")
    while offset >= 0:
        try:
            content = zlib.decompress(data[offset:])
        except zlib.error:
            content = b""
        if content.startswith(PNG_MARKER):
            return content[len(PNG_MARKER):]
        offset = data.find(b"\x78", offset + 1)
    return None


def read_flash(files, working, projector, token, timeout, reference):
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = 0
    movie = working / "probe.swf"
    shared = Path(os.environ["APPDATA"]) / "Macromedia/Flash Player/#SharedObjects"
    movie_key = Path(*movie.parts[1:])
    prefix = f"flipside-visual-{token}-"
    trace_name = f"flipside-reference-probe-{token}.sol"
    parts = {frame: {} for frame in files}
    with subprocess.Popen([projector, movie], cwd=working, startupinfo=startup) as process:
        deadline = time.monotonic() + timeout
        try:
            while time.monotonic() < deadline:
                for namespace in shared.glob("*/localhost"):
                    messages = namespace / movie_key
                    for record in messages.glob(prefix + "*.sol"):
                        frame, index = (int(number) for number in record.stem[len(prefix):].split("-"))
                        payload = picture_payload(record)
                        if payload is not None:
                            parts[frame][index] = payload
                            record.unlink()
                    trace = reference.read_result(messages / trace_name)
                    if trace is not None:
                        if trace["error"]:
                            raise RuntimeError(trace["error"])
                        for frame, destination in files.items():
                            blocks = parts[frame]
                            png = b"".join(blocks[index] for index in range(len(blocks)))
                            try:
                                require_png(png)
                            except ValueError as error:
                                raise ValueError(f"Flash tick {frame}: {len(blocks)} PNG blocks, {len(png)} bytes.") from error
                            destination.write_bytes(png)
                        return trace
                if process.poll() is not None:
                    raise RuntimeError(f"Adobe projector exited before reporting all screenshots, code {process.returncode}")
                time.sleep(0.035)
            raise TimeoutError(f"Adobe projector did not finish {working} within {timeout} seconds.")
        finally:
            if process.poll() is None:
                process.terminate()
                process.wait(timeout=10)
            for namespace in shared.glob("*/localhost"):
                messages = namespace / movie_key
                for record in messages.glob(prefix + "*.sol"):
                    record.unlink(missing_ok=True)
                (messages / trace_name).unlink(missing_ok=True)


def require_png(png):
    if (png[:16] != b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR"
            or struct.unpack_from(">II", png, 16) != (550, 400)
            or png[-8:-4] != b"IEND"):
        raise ValueError("Expected a complete 550 × 400 native PNG.")


def digest(data):
    return hashlib.sha256(data).hexdigest()


def image_name(track, frame, side):
    return f"track{track:02}-tick{frame:04}-{side}.png"


def gallery(output, tracks):
    entries = []
    for track in tracks:
        adobe = json.loads((output / f"track{track:02}-flash.json").read_text(encoding="utf-8"))
        native = json.loads((output / f"track{track:02}-csharp.json").read_text(encoding="utf-8"))
        if (adobe["seed"] != 37 or adobe["track"] != track
                or any(adobe[key] != native[key] for key in ("track", "seed", "laps", "inputsSha256", "levelSha256"))):
            raise ValueError(f"Replay provenance differs on track {track:02}.")
        flash_rows = {row[0]: row for row in adobe["rows"]}
        native_rows = {row["frame"]: row for row in native["frames"]}
        for tick, title in CASES[track].items():
            flash = flash_rows[tick]
            current = native_rows[tick]
            if flash[1] != current["mask"]:
                raise ValueError(f"Different inputs on track {track:02}, tick {tick}.")
            deltas = []
            for adobe_car, csharp_car in zip(flash[2][:2], current["positions"], strict=True):
                x, y, angle = adobe_car[0][:3]
                distance = math.hypot(x - csharp_car[0], y - csharp_car[1]) * 32
                turn = abs(math.degrees(math.remainder(angle - csharp_car[2], math.tau)))
                deltas.append(f"{distance:.2f} px / {turn:.2f}°")
            pictures = []
            for side, name in (("flash", "Adobe Flash Player 32"), ("csharp", "Flipside C# · WindEngine D3D11")):
                path = image_name(track, tick, side)
                require_png((output / path).read_bytes())
                pictures.append(
                    f'<figure><a href="{path}"><img src="{path}" width="550" height="400" '
                    f'alt="{escape(title)}，{name}"></a><figcaption>{name}</figcaption></figure>')
            entries.append(
                f'<section><h2>赛道 {track:02} · 第 {tick} 帧 · {escape(title)}</h2>'
                f'<p class="readout">赛车物理坐标与角度差，上屏 {deltas[0]}，下屏 {deltas[1]}。</p>'
                f'<div class="pair">{"".join(pictures)}</div>'
                f'<p class="meta"><a href="track{track:02}-flash.json">Flash 采样</a> · '
                f'<a href="track{track:02}-csharp.json">C# 采样</a></p></section>')
    (output / "index.html").write_text(
        """<!doctype html>
<html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Flipside 画面对照</title>
<style>
body { margin: 2rem auto; max-width: 70rem; padding: 0 1rem; color: #e8edf6; background: #101420;
font: 1rem/1.55 system-ui,sans-serif; }
a { color: #a7e1fa; }
h1 { margin: 0; }
h2 { margin: 0; font-size: 1.24rem; }
.readout,.meta { margin: .35rem 0 .8rem; color: #bdc9de; }
section { margin: 2.2rem 0; }
.pair { display: grid; grid-template-columns: repeat(2,minmax(0,1fr)); gap: .9rem; }
figure { margin: 0; }
figure img { display: block; width: 100%; height: auto; background: black; }
figcaption { margin-top: .45rem; }
@media(max-width: 620px) { .pair { grid-template-columns: 1fr; } }
</style>
<h1>Flipside 画面对照</h1>
<p>两端使用同一赛道、逐 tick 双人输入和随机种子 37。画面按 550 × 400 原始逻辑坐标对齐，
关闭平滑渲染。点击画面可打开原尺寸 PNG。赛车坐标差来自物理状态，屏幕上的位置还会受镜头影响。</p>
""" + "\n".join(entries), encoding="utf-8")


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--swf", required=True, type=Path)
    cli.add_argument("--projector", required=True, type=Path)
    cli.add_argument("--ffdec", required=True, type=Path)
    cli.add_argument("--java", default="java")
    cli.add_argument("--output", type=Path, default=REPO / "outputs/reference")
    cli.add_argument("--timeout", type=int, default=90)
    cli.add_argument("tracks", type=int, nargs="*", help="Choose tracks 1, 10 or 12; omit for all three.")
    args = cli.parse_args()
    if os.name != "nt" or args.timeout < 1:
        cli.error("Run on Windows with a positive timeout.")
    if any(track not in CASES for track in args.tracks):
        cli.error("Choose tracks 1, 10 or 12.")
    tracks = list(dict.fromkeys(args.tracks or CASES))
    reference = reference_tools()
    swf = reference.checked_file(args.swf, reference.SOURCE_SHA)
    projector = reference.checked_file(args.projector, reference.ADOBE_SHA)
    ffdec = args.ffdec.resolve(strict=True)
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    java = [args.java, "-Djava.awt.headless=true", "-cp", str(ffdec / "lib/*")]

    with tempfile.TemporaryDirectory(prefix="Flipside.VisualReference-") as temporary:
        work = Path(temporary)
        probe = work / "FlashProbe.as"
        probe.write_text(probe_source((reference.HERE / "FlashProbe.as").read_text(encoding="utf-8")), encoding="utf-8")
        original = work / "seeded.swf"
        wrapper = work / "probe.swf"
        subprocess.run([*java, reference.HERE / "MakeFlashProbe.java", ffdec / "flashlib/playerglobal32_0.swc",
                        probe, wrapper], check=True)
        subprocess.run([*java, reference.HERE / "SeedFlashReference.java", swf, original], check=True)
        native_tracks = []
        for track in tracks:
            frames = list(CASES[track])
            folder = work / f"{track:02}"
            folder.mkdir()
            token = uuid.uuid4().hex
            stem = FIXTURES / reference.filename(track)
            inputs = stem.with_suffix(".inputs")
            metadata = stem.with_suffix(".json")
            laps = json.loads(metadata.read_text(encoding="utf-8"))["Laps"] if metadata.exists() else 3
            config = dict(track=track, dual=True, seed=37, seeded=True, frames=max(frames), stride=1,
                          run=token, laps=laps, bodies=[], pictures=frames)
            (folder / "probe.json").write_text(json.dumps(config), encoding="utf-8")
            level = REPO / f"assets/levels/{track:02}.xml"
            for source, name in ((inputs, "controls.inputs"), (level, "level.xml"),
                                 (original, "reference.swf"), (wrapper, "probe.swf")):
                shutil.copyfile(source, folder / name)
            files = {tick: output / image_name(track, tick, "flash") for tick in frames}
            trace = read_flash(files, folder, projector, token, args.timeout, reference)
            if trace.get("frame", max(frames)) != max(frames):
                raise ValueError(f"Adobe track {track:02} did not stop at the requested tick.")
            trace["levelSha256"] = digest(level.read_bytes())
            trace["inputsSha256"] = digest(inputs.read_bytes())
            trace["laps"] = laps
            (output / f"track{track:02}-flash.json").write_text(json.dumps(trace), encoding="utf-8")
            native_tracks.append(dict(Track=track, Inputs=str(inputs), Laps=laps, Frames=frames))
            print(f"Adobe {trace['runtime']}: track {track:02}, ticks {frames}", flush=True)

        request = work / "capture.json"
        request.write_text(json.dumps(dict(Output=str(output), Profile=str(work / "profile"),
                                          Seed=37, Tracks=native_tracks)), encoding="utf-8")
        build = work / "native"
        subprocess.run(["dotnet", "build", HERE / "Capture.csproj", "-c", "Release",
                        "--artifacts-path", build, "--nologo"], cwd=REPO, check=True)
        subprocess.run(["dotnet", build / "bin/Capture/release/Capture.dll", request], cwd=REPO, check=True)
    gallery(output, tracks)
    print(output / "index.html")


if __name__ == "__main__":
    main()
