namespace Flipside.Client;

// Only compiled with -p:FlipsideSwitchReplay=true. Exercise the normal menu,
// asynchronous loading, rendering, audio and race paths with recorded input.
public sealed partial class FlipsideApp
{
    public Action<string> ReplayTrace { get; init; } = Console.Error.WriteLine;
    private byte[]? replay;
    private int raceStartGlow, raceStartLighten, raceStartPanes, raceStartFallback;
    private bool replayDriverLogged;

    private string RaceEffects() =>
        $"gpu={renderer.UsesGpuEffects} panes={renderer.ReplayPanes - raceStartPanes} glow={renderer.ReplayGlow - raceStartGlow} lighten={renderer.ReplayLighten - raceStartLighten} fallback={renderer.ReplayFallback - raceStartFallback}";
    private string? replayScreen;
    private int replayDraws;
    private bool replayFinished;

    private (byte, byte) ReplayInput(int tick)
    {
        if (replay is null)
        {
            using Stream input = typeof(FlipsideApp).Assembly.GetManifestResourceStream("track1-dual.inputs")
                ?? throw new InvalidDataException("Track 1 input fixture was not embedded.");
            raceStartGlow = renderer.ReplayGlow;
            raceStartLighten = renderer.ReplayLighten;
            raceStartPanes = renderer.ReplayPanes;
            raceStartFallback = renderer.ReplayFallback;
            replay = new byte[5320];
            input.ReadExactly(replay);
        }
        if ((uint)tick >= replay.Length / 2)
            throw new InvalidDataException("The race exceeded the reference length.");
        if (tick % 250 == 0)
            ReplayTrace($"[REPLAY] tick={tick} {RaceEffects()}");
        return (replay[2 * tick], replay[2 * tick + 1]);
    }

    private void ReplayAfterDraw(WindEngine.Graphics.Drawing.DrawingContext graphics)
    {
        if (!replayDriverLogged)
        {
            replayDriverLogged = true;
            var driver = graphics.Context.GraphicsDriver;
            ReplayTrace($"[REPLAY] driver={driver.GetType().Name} requestedEffects={EnableRaceGpuEffects} output={driver.BackBufferWidth}x{driver.BackBufferHeight}");
        }
        if (replayScreen != screen)
        {
            replayScreen = screen;
            replayDraws = 0;
            ReplayTrace($"[REPLAY] draw={screen} {RaceEffects()}");
        }
        if (transitionFrame >= 0 || ++replayDraws != 8)
            return;
        switch (screen)
        {
            case "title" when replayFinished:
                ReplayTrace("[REPLAY] PASS returned to title");
                RequestExit();
                break;
            case "title": QueueAction("play"); break;
            case "mode": QueueAction("double"); break;
            case "double": QueueAction("level:1"); break;
            case "p1win":
            case "p2win":
                if (race is null)
                    throw new InvalidOperationException("Missing race on the results screen.");
                uint checksum = race.Checksum();
                ReplayTrace($"[REPLAY] finish={race.Frame} winner={race.Winner} score={race.LevelScore} checksum={checksum:X8}");
                if (race.Frame != 2660 || race.Winner != 0 || race.LevelScore != 1331 || checksum != 0x239D3D68)
                    throw new InvalidDataException("Track 1 result differs from the recorded race.");
                ReplayTrace($"[REPLAY] effects {RaceEffects()}");
                replayFinished = true;
                QueueAction("end");
                break;
        }
    }
}
