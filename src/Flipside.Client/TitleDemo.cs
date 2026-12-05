using System.Diagnostics;
using Flipside.Game;

namespace Flipside.Client;

/// <summary>Runs the title race and publishes its draw commands to the menu.</summary>
internal sealed class TitleDemo : IDisposable
{
    private const int Capacity = 3;
    private readonly Queue<TitleRaceFrame> pending = new(Capacity);
    private readonly object gate = new();
    private readonly List<RaceDraw> worldCommands = [];
    private TitleRaceFrame current;
    private TitleRaceFrame? projectedFrame;
    private IReadOnlyList<RaceDraw> projectedCommands = [];
    private int projectedWidth;
    private int projectedHeight;
    private RaceSession? browserRace;
    private bool browserStarted;
    private bool stopped;

    public TitleDemo(TitleRaceFrame opening)
    {
        current = opening;
        if (!OperatingSystem.IsBrowser())
            new Thread(Produce) { Name = "Flipside title demo", IsBackground = true }.Start();
    }

    public IReadOnlyList<RaceDraw> CommandsFor(int width, int height)
    {
        if (projectedFrame != current || projectedWidth != width || projectedHeight != height)
        {
            projectedCommands = RaceSession.DrawTitleFrame(current, width, worldCommands, height);
            projectedFrame = current;
            projectedWidth = width;
            projectedHeight = height;
        }
        return projectedCommands;
    }

    public bool TryAdvance()
    {
        if (OperatingSystem.IsBrowser())
        {
            if (stopped)
                return false;
            if (!browserStarted)
            {
                // Present the embedded opening before constructing a world on single-threaded hosts.
                browserStarted = true;
                return false;
            }
            browserRace ??= new RaceSession(0, false, demo: true);
            current = Advance(browserRace);
            return true;
        }

        lock (gate)
        {
            if (!pending.TryDequeue(out var frame))
                return false;
            current = frame;
            Monitor.Pulse(gate);
            return true;
        }
    }

    private static TitleRaceFrame Advance(RaceSession race)
    {
        race.Tick(0, 0);
        race.DrainAudio(static _ => { });
        return race.CaptureTitleFrame();
    }

    private void Produce()
    {
        try
        {
            lock (gate)
            {
                if (stopped)
                    return;
            }
            using var race = new RaceSession(0, false, demo: true);
            while (true)
            {
                lock (gate)
                {
                    while (!stopped && pending.Count == Capacity)
                        Monitor.Wait(gate);
                    if (stopped)
                        return;
                }
                // A queued frame carries the world across both axes for viewport projection.
                var frame = Advance(race);
                lock (gate)
                {
                    if (stopped)
                        return;
                    pending.Enqueue(frame);
                }
            }
        }
        catch (Exception error)
        {
            Trace.TraceError("Could not advance the title demo. " + error);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            stopped = true;
            pending.Clear();
            Monitor.Pulse(gate);
        }
        // Desktop producers dispose their own sessions when their current tick returns.
        browserRace?.Dispose();
        browserRace = null;
    }
}
