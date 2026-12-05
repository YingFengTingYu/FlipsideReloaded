"""Compare two measured trajectories with matching course bytes, inputs and seed."""
import argparse
import json
import math
from pathlib import Path

PIXELS_PER_UNIT = 32


def position_error(first, second):
    return PIXELS_PER_UNIT * math.hypot(first[0] - second[0], first[1] - second[1])


def angle_error(first, second):
    return abs(math.degrees(math.remainder(first[2] - second[2], math.tau)))


def flip_landings(rows, seats):
    result = []
    inverted = [False] * seats
    for frame, _, poses, _ in rows:
        for seat, pose in enumerate(poses[:seats]):
            air = min(pose[6:8])
            if air > 7 and math.cos(pose[0][2]) < 0:
                inverted[seat] = True
            if inverted[seat] and air <= 2:
                result.append([frame, seat + 1, pose[0][0], pose[0][1]])
                inverted[seat] = False
    return result


def compare(fixed, adobe, players):
    if adobe["error"] or not adobe["runtime"].startswith("WIN 32,0,0,465"):
        raise ValueError(f"Invalid Adobe capture for {fixed['track']}: {adobe['error']}")
    for key in ("track", "seed", "levelSha256", "inputsSha256"):
        if fixed[key] != adobe[key]:
            raise ValueError(f"Track {fixed['track']} used different {key} values.")

    fixed_rows = {row[0]: row for row in fixed["rows"]}
    adobe_rows = {row[0]: row for row in adobe["rows"]}
    shared = sorted(fixed_rows.keys() & adobe_rows.keys())
    if not shared or shared[0] != 0:
        raise ValueError("Missing the initial pose.")
    maximum = 0
    maximum_angle = 0
    early = 0
    first_pixel = None
    ai_changes = []
    previously = [None] * len(adobe_rows[0][2])
    for frame in shared:
        a, b = fixed_rows[frame], adobe_rows[frame]
        if a[1] != b[1] or len(a[2]) != len(b[2]):
            raise ValueError(f"Different inputs or car counts at frame {frame}.")
        error = max(position_error(p[0], q[0]) for p, q in zip(a[2], b[2]))
        maximum = max(maximum, error)
        maximum_angle = max(maximum_angle, *(angle_error(p[0], q[0]) for p, q in zip(a[2], b[2])))
        if frame <= 120:
            early = max(early, error)
        if first_pixel is None and error >= 1:
            first_pixel = frame
        for seat, pose in enumerate(b[2]):
            if seat >= players and previously[seat] is not None and previously[seat] != pose[9]:
                ai_changes.append([frame, seat + 1, pose[9], a[2][seat][9], pose[5], a[2][seat][5]])
            previously[seat] = pose[9]

    obstacles = []
    initial = dict(adobe["bodies"])
    for index, role, pose in fixed["bodies"]:
        origin = initial.get(index)
        if origin is None or position_error(origin, pose) > .00001:
            obstacles.append(dict(role=role, body=index, matchingSpawn=False))
            continue
        pairs = []
        for frame in shared:
            poses_a, poses_b = (dict(fixed_rows[frame][3]), dict(adobe_rows[frame][3]))
            pairs.append((poses_a[index], poses_b[index]))
        obstacles.append(dict(
            role=role,
            body=index,
            matchingSpawn=True,
            originalMotionPx=max(position_error(origin, q) for _, q in pairs),
            originalRotationDeg=max(angle_error(origin, q) for _, q in pairs),
            maxDeltaPx=max(position_error(p, q) for p, q in pairs),
            maxAngleDeg=max(angle_error(p, q) for p, q in pairs),
        ))

    return dict(
        track=fixed["track"], frames=shared[-1], samples=len(shared), seed=fixed["seed"],
        players=players, levelSha256=fixed["levelSha256"], inputsSha256=fixed["inputsSha256"],
        maxPositionDeltaPx=maximum, maxAngleDeltaDeg=maximum_angle, maxPositionDeltaThroughCountdownPx=early,
        firstOnePixelDeltaSample=first_pixel, adobeRngCalls=adobe["randomCalls"], adobeRngState=adobe["randomState"],
        fixedRngState=fixed["randomState"],
        adobeLapAndGate=[(pose[3], pose[5]) for pose in adobe_rows[shared[-1]][2]],
        fixedLapAndGate=[(pose[3], pose[5]) for pose in fixed_rows[shared[-1]][2]],
        adobeFlipLandings=flip_landings(adobe["rows"], players),
        fixedFlipLandings=flip_landings(fixed["rows"], players),
        adobeAiInstructionChanges=ai_changes,
        obstacles=obstacles,
    )


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("fixed", type=Path)
    cli.add_argument("adobe", type=Path)
    cli.add_argument("--output", type=Path)
    args = cli.parse_args()

    results = []
    for adobe_path in sorted(args.adobe.glob("track*.json")):
        fixed = json.loads((args.fixed / adobe_path.name).read_text(encoding="utf-8"))
        adobe = json.loads(adobe_path.read_text(encoding="utf-8"))
        summary = compare(fixed, adobe, 2 if fixed["dual"] else 1)
        results.append(summary)
        print(f"Track {summary['track']:02}, {summary['frames']} ticks: "
              f"first ≥1 px sample {summary['firstOnePixelDeltaSample']}, "
              f"max {summary['maxPositionDeltaPx']:.3f} px, {summary['maxAngleDeltaDeg']:.3f}°.")
    if not results:
        raise ValueError(f"No Adobe measurements found in {args.adobe}.")
    if args.output:
        args.output.write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
