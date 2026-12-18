using System.Diagnostics;
using Flipside.Game;

internal static class PerformanceChecks
{
    private const int Warmup = 200;
    private const int Samples = 1000;

    public static void Run(string[] args)
    {
        int[] tracks = args.Length == 0 ? [1, 6, 9, 13, 15] : args.Select(ParseTrack).ToArray();
        Console.WriteLine("Track  Mode    Tick ms (mean/p95)   B/tick    Draw ms (mean/p95)   B/draw    State");
        foreach (int track in tracks)
        {
            string name = track == 1 ? "track1" : $"track{track:D2}";
            byte[] inputs = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + "-dual.inputs"));
            if (inputs.Length < 2 * (Warmup + Samples))
                throw new InvalidDataException($"Track {track} has insufficient replay input for measurement.");
            Measure(track, false, inputs);
            Measure(track, true, inputs);
        }
    }

    private static int ParseTrack(string value) =>
        int.TryParse(value, out int track) && track is >= 1 and <= 15
            ? track : throw new ArgumentException($"Expected a track number from 1 to 15, got '{value}'.");

    private static void Measure(int track, bool split, byte[] inputs)
    {
        using var race = new RaceSession(track, split, 37) { SmoothMotion = true };
        long[] ticks = new long[Samples], draws = new long[Samples];
        long tickBytes = 0, drawBytes = 0;
        for (int frame = 0; frame < Warmup + Samples; frame++)
        {
            if (race.Finished)
                throw new InvalidDataException($"Track {track} ended before the measurement completed.");

            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            race.Tick(inputs[2 * frame], split ? inputs[2 * frame + 1] : (byte)0);
            race.DrainAudio(static _ => { });
            long update = Stopwatch.GetTimestamp() - start;
            long middle = GC.GetAllocatedBytesForCurrentThread();

            start = Stopwatch.GetTimestamp();
            for (int seat = 0; seat < race.PlayerViews; seat++)
                race.DrawLayers(seat, 0.5f, 712);
            long draw = Stopwatch.GetTimestamp() - start;
            long after = GC.GetAllocatedBytesForCurrentThread();

            if (frame < Warmup)
                continue;
            ticks[frame - Warmup] = update;
            draws[frame - Warmup] = draw;
            tickBytes += middle - before;
            drawBytes += after - middle;
        }

        string mode = split ? "split" : "solo";
        Console.WriteLine($"{track,5}  {mode,-5}   {Summary(ticks, tickBytes)}   {Summary(draws, drawBytes)}    {race.Checksum():X8}");
    }

    private static string Summary(long[] times, long bytes)
    {
        Array.Sort(times);
        double ms = 1000d / Stopwatch.Frequency;
        return FormattableString.Invariant(
            $"{times.Average() * ms,7:F3} / {times[Samples * 95 / 100 - 1] * ms,6:F3}  {bytes / Samples,8}");
    }
}
