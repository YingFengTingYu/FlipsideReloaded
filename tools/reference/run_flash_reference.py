"""Run the supplied Flash movie offline on the Adobe projector and extract measured telemetry."""
import argparse
import concurrent.futures
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
import uuid
import zlib


SOURCE_SHA = "c5f35051a56e8889ca3688216d360de2ce2e8e84c01ee49331b5034511e4e785"
ADOBE_SHA = "9d51df0c26e9ec4717a3da2e184cde831ca139d49e4a7c2f9e26028f8c4dfa52"
MARKER = b"FLIPSIDE_FLASH_TRACE\n"
HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent


def checked_file(value, digest):
    path = value.resolve(strict=True)
    if hashlib.sha256(path.read_bytes()).hexdigest() != digest:
        raise ValueError(f"Unexpected SHA-256 for {path}")
    return path


def filename(track):
    return "track1-dual" if track == 1 else f"track{track:02}-dual"


def read_result(path):
    if not path.exists():
        return None
    stored = path.read_bytes()
    for start, value in enumerate(stored):
        if value != 0x78:
            continue
        try:
            payload = zlib.decompress(stored[start:])
        except zlib.error:
            continue
        if payload.startswith(MARKER):
            return json.loads(payload[len(MARKER):])
    return None


def launch(projector, working, run, timeout, progress):
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = 0
    movie = working / "probe.swf"
    shared = Path(os.environ["APPDATA"]) / "Macromedia" / "Flash Player" / "#SharedObjects"
    movie_key = Path(*movie.parts[1:])
    name = f"flipside-reference-probe-{run}.sol"
    with subprocess.Popen([projector, movie], cwd=working, startupinfo=startup) as process:
        try:
            deadline = time.monotonic() + timeout
            reported = None
            while time.monotonic() < deadline:
                for namespace in shared.glob("*/localhost"):
                    record = namespace / movie_key / name
                    if progress:
                        update = record.with_name(record.stem + "-progress.sol")
                        pulse = read_result(update)
                        if pulse and pulse["frame"] != reported:
                            reported = pulse["frame"]
                            print(f"Adobe track {working.name}: processed {reported} input frames", flush=True)
                    result = read_result(record)
                    if result is not None:
                        record.unlink()
                        if progress:
                            update.unlink(missing_ok=True)
                        return result
                if process.poll() is not None:
                    raise RuntimeError(f"The Adobe projector exited with code {process.returncode} before writing telemetry.")
                time.sleep(.08)
            raise TimeoutError(f"The Adobe debugger did not finish {movie} within {timeout} seconds. Last reported frame: {reported}.")
        finally:
            if process.poll() is None:
                process.terminate()
                process.wait(timeout=30)


def validate_input_alignment(result, inputs, track, limit):
    consumed = result["consumedInputs"]
    if result["track"] != track or consumed != result["frame"] or not 0 < consumed <= limit:
        raise ValueError(f"Unexpected course or input length in Adobe track {track}.")
    if not result["completed"] and consumed != limit:
        raise ValueError(f"Adobe track {track} stopped before its input ended.")
    if not result["rows"] or result["rows"][0][0] != 0:
        raise ValueError(f"Missing initial frame in Adobe track {track}.")
    previous = -1
    for frame, mask, *_ in result["rows"]:
        if not previous < frame <= consumed:
            raise ValueError(f"Unexpected sample order in Adobe track {track}, frame {frame}.")
        expected = inputs[2 * frame - 2] | (inputs[2 * frame - 1] << 3) if frame else 0
        if mask != expected:
            raise ValueError(f"Input/sample misalignment in Adobe track {track}, frame {frame}.")
        previous = frame
    if previous != consumed:
        raise ValueError(f"Missing final frame in Adobe track {track}.")


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--swf", required=True, type=Path)
    cli.add_argument("--projector", required=True, type=Path)
    cli.add_argument("--ffdec", required=True, type=Path)
    cli.add_argument("--java", default="java")
    cli.add_argument("--inputs", default=REPO / "tests/Flipside.Checks/Fixtures", type=Path)
    cli.add_argument("--fixed-samples", type=Path)
    cli.add_argument("--output", required=True, type=Path)
    cli.add_argument("--frames", default=480, type=int)
    cli.add_argument("--stride", default=5, type=int)
    cli.add_argument("--seed", default=37, type=int)
    cli.add_argument("--jobs", default=2, type=int)
    cli.add_argument("--timeout", default=65, type=int)
    cli.add_argument("--unseeded", action="store_true", help="Use the unmodified movie and the projector's own RNG.")
    cli.add_argument("--progress", action="store_true", help="Print the input frame after each completed batch.")
    cli.add_argument("--diagnose", nargs=2, type=int, metavar=("FIRST_FRAME", "LAST_FRAME"))
    cli.add_argument("--solo", action="store_true", help="Keep the other drivers under the movie's AI.")
    cli.add_argument("tracks", nargs="*", type=int, default=list(range(1, 16)))
    args = cli.parse_args()
    if os.name != "nt" or not all(1 <= track <= 15 for track in args.tracks):
        cli.error("Use a Windows terminal and tracks 1 through 15.")
    if min(args.frames, args.stride, args.jobs, args.timeout) < 1 or not 0 <= args.seed <= 0xffffffff:
        cli.error("Frame count, stride, jobs and timeout must be positive, and the seed must fit uint32.")

    if args.diagnose and (args.solo or args.unseeded or not 121 <= args.diagnose[0] <= args.diagnose[1]):
        cli.error("Substep diagnostics require a seeded dual race after the countdown.")

    swf = checked_file(args.swf, SOURCE_SHA)
    projector = checked_file(args.projector, ADOBE_SHA)
    ffdec = args.ffdec.resolve(strict=True)
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    java = [args.java, "-Djava.awt.headless=true", "-cp", str(ffdec / "lib/*")]

    with tempfile.TemporaryDirectory(prefix="Flipside.FlashReference-") as raw:
        working = Path(raw)
        probe = working / "probe.swf"
        subprocess.run([*java, HERE / "MakeFlashProbe.java", ffdec / "flashlib/playerglobal32_0.swc",
                        HERE / "FlashProbe.as", probe], check=True)
        reference = swf
        if not args.unseeded:
            reference = working / "seeded.swf"
            subprocess.run([*java, HERE / "SeedFlashReference.java", swf, reference,
                            *(["--trace-toi"] if args.diagnose else [])], check=True)

        def record(track):
            folder = working / f"{track:02}"
            folder.mkdir()
            stem = filename(track)
            fixture = args.inputs / (stem + ".inputs")
            if not fixture.exists():
                fixture = args.inputs / (stem + ".unfinished")
            inputs = bytearray(fixture.read_bytes())
            if args.solo:
                inputs[1::2] = bytes(len(inputs) // 2)
            metadata = args.inputs / (stem + ".json")
            laps = json.loads(metadata.read_text())["Laps"] if metadata.exists() else 3
            selected = []
            if args.fixed_samples:
                sample = json.loads((args.fixed_samples / f"track{track:02}.json").read_text())
                selected = [entry[0] for entry in sample["bodies"]]
            run = uuid.uuid4().hex
            options = dict(track=track, dual=not args.solo, seed=args.seed, seeded=not args.unseeded,
                           frames=args.frames, stride=args.stride, run=run, laps=laps, bodies=selected, diagnose=args.diagnose, progress=args.progress)
            (folder / "probe.json").write_text(json.dumps(options), encoding="utf-8")
            (folder / "controls.inputs").write_bytes(inputs)
            shutil.copyfile(REPO / f"assets/levels/{track:02}.xml", folder / "level.xml")
            shutil.copyfile(reference, folder / "reference.swf")
            shutil.copyfile(probe, folder / "probe.swf")
            result = launch(projector, folder, run, args.timeout, args.progress)
            result["levelSha256"] = hashlib.sha256((folder / "level.xml").read_bytes()).hexdigest()
            result["inputsSha256"] = hashlib.sha256(inputs).hexdigest()
            if result["error"]:
                raise RuntimeError(f"Adobe track {track}: {result['error']}")
            validate_input_alignment(result, inputs, track, min(args.frames, len(inputs) // 2))
            (output / f"track{track:02}.json").write_text(json.dumps(result, separators=(",", ":")) + "\n",
                                                        encoding="utf-8")
            print(f"Adobe track {track:02}: {len(result['rows'])} observations through frame {result['rows'][-1][0]}, "
                  f"{result['randomCalls']} seeded RNG calls.", flush=True)

        errors = []
        with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
            active = {pool.submit(record, track): track for track in args.tracks}
            for future in concurrent.futures.as_completed(active):
                try:
                    future.result()
                except Exception as error:
                    error.add_note(f"Track {active[future]:02}")
                    errors.append(error)
        if errors:
            raise ExceptionGroup("Adobe observations failed", errors)


if __name__ == "__main__":
    main()
