using System.Diagnostics;
using Flipside.Game;

if (args.FirstOrDefault() == "online-proxy")
{
    await DelayedRelay.RunStandalone(args[1..]);
    return;
}

if (args.FirstOrDefault() == "atlas")
{
    AtlasChecks.Run(args[1..]);
    return;
}

if (args.FirstOrDefault() == "layout")
{
    LayoutChecks.Run();
    return;
}

TrackContent.LoadInstalled();
switch (args.FirstOrDefault())
{
    case "perf":
        PerformanceChecks.Run(args[1..]);
        return;
    case "ai":
        AiChecks.Run();
        return;
    case "player":
        PlayerChecks.Run(args.Skip(1).ToArray());
        return;
    case "scores":
        ScoresChecks.Run();
        return;
    case "online":
        await OnlineChecks.Run();
        return;
    case "online-latency":
        await OnlineChecks.MeasureLatency();
        return;
    case "online-results":
        await OnlineChecks.CheckResults();
        return;
    case "finish":
        int record = Array.IndexOf(args, "--record");
        FinishChecks.Run(
            args.Contains("dual"),
            args.Contains("sprint") ? 1 : 3,
            record < 0 ? null : args[record + 1]
        );
        return;
    case "numerics":
        NumericsChecks.Run();
        return;
    case "audio-priority":
        AudioPriorityChecks.Run();
        return;
    case "pressure":
        PressureChecks.Run();
        return;
    case "opening":
        OpeningChecks.Run();
        return;
    case "frame-rate":
        FrameRateChecks.Run();
        return;
    case "gamepad":
        GamepadChecks.Run();
        return;
    case "motion":
        MotionChecks.Run();
        return;
    case "languages":
        LanguageChecks.Run();
        return;
    case "replay":
        ReplayChecks.Run();
        return;
    case "toi":
        ToiChecks.Run();
        return;
    case "flash-samples":
        FlashSamples.Run(args.Skip(1).ToArray());
        return;
    case "course-replays":
        CourseReplayChecks.Run(args.Skip(1).ToArray());
        return;
    case "tracks":
        TrackChecks.Run(args.Skip(1).ToArray());
        return;
}
int number = args.Length > 0 ? int.Parse(args[0]) : 1,
    frames = args.Length > 1 ? int.Parse(args[1]) : 220;
var clock = Stopwatch.StartNew();
using var race = new RaceSession(number, true, 37);
Console.WriteLine($"Created track {number} in {clock.Elapsed.TotalMilliseconds:F2} ms");
var times = new List<double>();
for (int i = 0; i < frames; i++)
{
    long start = Stopwatch.GetTimestamp();
    race.Tick(2, 2);
    if (i >= 120)
        times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    if (i is 0 or 119 or 160 || i == frames - 1)
        Console.WriteLine(
            $"{race.Frame} {race.View(0)} {race.InspectCar(0)} draw {race.DrawList(0).Count} hash {race.Checksum():X8}"
        );
}
if (times.Count > 0)
{
    times.Sort();
    Console.WriteLine(
        $"Updates {times.Count}, mean {times.Average():F3} ms, p95 {times[(times.Count - 1) * 95 / 100]:F3} ms"
    );
}
