using Flipside.Network;
using WindEngine.App;
using WindEngine.App.Storage;
using static TestMenu;

internal static class FrameRateChecks
{
    public static void Run()
    {
        var registry = new MemoryRegistry();
        var input = new TestInput();
        using (var app = Create(registry, input))
        {
            Check(app.Presentation.Requested.Rate == RenderRate.FollowDisplay, "default follows display");
            Click(app, input, 275, 200);
            ClickMenu(app, input, "settings");
            var button = LayoutChecks.FindMenuNode(app, "frame-rate");
            Check(button.Bounds.Top >= LayoutChecks.FindMenuNode(app, "smooth").Bounds.Bottom &&
                  button.Bounds.Bottom <= LayoutChecks.FindMenuNode(app, "settings.back").Bounds.Top,
                "rate button fits between smoothing and back");
            Check(button.Node.AccessibleName.StartsWith("Match display"), "English display label");
            app.RunWhenInactive = true;
            foreach (int fps in new[] { 30, 60, 120 })
            {
                ClickMenu(app, input, "frame-rate");
                Check(app.Presentation.Requested.Rate == RenderRate.Cap(fps), "selected cap " + fps);
                Check(app.RunWhenInactive, "keep online background updates");
                Check(button.Node.AccessibleName.Contains($"{fps} FPS"), "show requested cap");
                app.Tick(TimeSpan.Zero);
                var before = app.Presentation.Statistics;
                for (int i = 0; i < 200; i++)
                    app.Tick(TimeSpan.FromMilliseconds(5));
                var after = app.Presentation.Statistics;
                Check(after.Draws - before.Draws == fps, "draw cadence " + fps);
                Check(after.Updates - before.Updates == LockstepClient.TickRate, "fixed simulation cadence");
            }
            app.SetActive(false);
            long updates = app.Presentation.Statistics.Updates;
            for (int i = 0; i < 25; i++) app.Tick(TimeSpan.FromMilliseconds(40));
            Check(app.Presentation.Statistics.Updates - updates == 25, "inactive online simulation");
        }

        using var restored = Create(registry, input, "zh-CN");
        Check(restored.Presentation.Requested.Rate == RenderRate.Cap(120), "restore requested cap");
        Click(restored, input, 275, 200);
        ClickMenu(restored, input, "settings");
        ClickMenu(restored, input, "frame-rate");
        Check(restored.Presentation.Requested.Rate == RenderRate.FollowDisplay && !restored.RunWhenInactive,
            "cycle to follow display without enabling background play");
        Check(LayoutChecks.FindMenuNode(restored, "frame-rate").Node.AccessibleName.StartsWith("跟随屏幕刷新率"),
            "Chinese display label");
        Console.WriteLine("Frame caps 30/60/120, 25 Hz simulation, background updates and menu persistence passed.");
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
