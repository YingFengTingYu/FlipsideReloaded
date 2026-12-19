// Replay the repository's standard deterministic test without a video or audio host.
using Flipside.Game;

try
{
    Console.WriteLine("REPLAY.CS entered");
    TrackContent.LoadInstalled();
    Console.WriteLine("REPLAY.CS Flipside catalog and tracks loaded");
    ReplayChecks.Run();
    Console.WriteLine("REPLAY.CS PASS exit=0");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"REPLAY.CS FAIL {ex.GetType().Name} {ex.Message} {ex.InnerException?.Message}");
    return 99;
}
