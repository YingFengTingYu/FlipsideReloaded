using System.Reflection;
using Flipside.Client;
using Flipside.Client.Presentation;
using Flipside.Game;
using Flipside.Network;
using WindEngine;
using WindEngine.App.Storage;
using WindEngine.Graphics.Rendering;
using WindEngine.Resources;

internal static class OpeningChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        using var app = Create();
        object? Field(string name) => typeof(FlipsideApp).GetField(name, Private)!.GetValue(app);
        void Action(string name) => typeof(FlipsideApp).GetMethod("QueueAction", Private)!.Invoke(app, [name]);
        void Step() => app.Tick(TimeSpan.FromMilliseconds(40));
        void Select(string action)
        {
            Action(action);
            for (int i = 0; i < 24; i++) Step();
        }
        void Until(Func<bool> done)
        {
            for (int i = 0; i < 500; i++)
            {
                Step();
                if (done()) return;
                Thread.Sleep(1);
            }
            throw new TimeoutException($"Race load stalled on {Field("screen")}.");
        }
        ResourceResidency[] Assets() => app.Resources.CaptureResidency(AssetBank.PackageName);
        bool Loading() => Field("raceOpening") is not null && Assets().Any(r => r.PreloadLeaseCount > 0);
        bool Released() => Field("raceOpening") is null && Assets().All(r => r.PreloadLeaseCount == 0);

        if (app.Resources.PreloadFrameBudget == TimeSpan.MaxValue)
            throw new Exception("No frame limit for preloading.");
        app.Resources.PreloadFrameBudget = TimeSpan.FromTicks(1);
        Select("skip");
        Select("play");
        Select("double");
        var label = LayoutChecks.FindMenuNode(app, "race-loading").Node;
        if (label.Visible) throw new Exception("Progress was visible before loading.");
        Action("level:1");
        Until(Loading);
        Until(() => label.Visible && label.AccessibleName.Contains('%'));
        var opening = (RacePreload)Field("raceOpening")!;
        if (opening.Percent is < 0 or >= 100 || !label.AccessibleName.Contains($"{opening.Percent}%"))
            throw new Exception("Loading label did not reflect the current engine progress.");
        if (Field("race") is not null)
            throw new Exception("Started the race before the preload finished.");
        Action("back");
        Step();
        if (!Released() || Field("race") is not null || Field("pendingRaceLoad") is not null)
            throw new Exception("Cancel left a race or preload behind.");

        Select("double");
        Action($"level:{RaceSetup.TrackCount - 1}");
        Until(Loading);
        app.Resize(960, 540, 550, 400);
        app.Resources.SetMemoryPressure(GraphicsMemoryPressure.OverBudget);
        app.Resources.PreloadFrameBudget = TimeSpan.FromMilliseconds(3);
        Until(() => Field("race") is RaceSession { Track: RaceSetup.TrackCount - 1, PlayerViews: 2 });
        if (!Released())
            throw new Exception("First draw left preload leases behind.");
        var pages = Assets().Where(r => r.Id.Name.StartsWith("SpriteAtlasPage")).ToArray();
        int loaded = pages.Count(r => r.IsLoaded);
        if (loaded == 0 || loaded == pages.Length)
            throw new Exception($"Unexpected opening atlas count {loaded}/{pages.Length}.");
        Console.WriteLine($"PASS budget, cancellation, resize, required loads under pressure and handoff ({loaded}/{pages.Length} atlas pages loaded).");
    }

    internal static FlipsideApp Create()
    {
        var app = new FlipsideApp(new(new HeadlessGraphicsDriver(new TestDisplay(550, 400)),
            new TestInput(), new MemoryRegistry(), _ => { }));
        app.Resize(550, 400, 550, 400);
        app.Initialize();
        return app;
    }
}
