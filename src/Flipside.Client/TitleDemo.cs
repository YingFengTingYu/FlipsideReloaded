using System.Diagnostics;
using Flipside.Game;

namespace Flipside.Client;

/// <summary>Runs the title race and publishes its draw commands to the menu.</summary>
internal sealed class TitleDemo : IDisposable
{
    private const int Capacity = 3;
    private readonly Queue<TitleRaceFrame> pending = new(Capacity);
    // Before the producer advances there are at most Capacity - 1 pending
    // frames plus the two poses still available to the renderer.
    private readonly TitleRaceFrame?[] frames = new TitleRaceFrame?[Capacity + 2];
    private int nextFrame;
    private readonly object gate = new();
    private readonly List<RaceDraw> worldCommands = [];
    private TitleRaceFrame current;
    private TitleRaceFrame? previous;
    private TitleRaceFrame? projectedFrame;
    private IReadOnlyList<RaceDraw> projectedCommands = [];
    private int projectedWidth;
    private int projectedHeight;
    private float projectedAlpha;
    private RaceSession? browserRace;
    private bool browserStarted;
    private bool stopped;

    public TitleDemo(TitleRaceFrame opening)
    {
        current = opening;
        if (!OperatingSystem.IsBrowser())
            new Thread(Produce) { Name = "Flipside title demo", IsBackground = true }.Start();
    }

    public IReadOnlyList<RaceDraw> CommandsFor(int width, int height, float alpha)
    {
        if (previous is null)
            alpha = 1;
        if (!ReferenceEquals(projectedFrame, current) || projectedWidth != width || projectedHeight != height || projectedAlpha != alpha)
        {
            projectedCommands = RaceSession.DrawTitleFrame(current, width, worldCommands, height, previous, alpha);
            projectedFrame = current;
            projectedWidth = width;
            projectedHeight = height;
            projectedAlpha = alpha;
        }
        return projectedCommands;
    }

    public bool TryAdvance()
    {
        // A missed tick must hold the current pose, not replay the last interval.
        previous = null;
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
            previous = current;
            current = Advance(browserRace);
            return true;
        }

        lock (gate)
        {
            if (!pending.TryDequeue(out var frame))
                return false;
            previous = current;
            current = frame;
            Monitor.Pulse(gate);
            return true;
        }
    }

    private TitleRaceFrame Advance(RaceSession race)
    {
        race.Tick(0, 0);
        race.DrainAudio(static _ => { });
        var frame = race.CaptureTitleFrame(frames[nextFrame]);
        frames[nextFrame] = frame;
        nextFrame = (nextFrame + 1) % frames.Length;
        return frame;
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
