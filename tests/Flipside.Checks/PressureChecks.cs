using System.Reflection;
using Flipside.Client;
using Flipside.Client.Presentation;
using WindEngine.Graphics.Rendering;

internal static class PressureChecks
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        using var app = OpeningChecks.Create();
        var bank = (AssetBank)typeof(FlipsideApp).GetField("assets", Fields)!.GetValue(app)!;
        int Pixels(string name) => (int)typeof(AssetBank).GetField(name, Fields)!.GetValue(bank)!;
        int Cropped() => Pixels("cachedPixelCount");
        int Pages() => Pixels("readbackPixelCount");
        void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
        void Fill()
        {
            const string intro = "com.nitrome.game.NitromeIntro";
            for (int i = 0; i < bank.FrameCount(intro) && Cropped() < 5 * 1024 * 1024; i++)
                Check(bank.GetSourcePixels(bank.SampleFrame(intro, i), app.Render.GraphicsDriver) != null,
                    "Unable to sample intro sprite.");
        }

        bank.BeginSpriteFrame("intro", null);
        Fill();
        var before = app.Diagnostics.CaptureSnapshot();
        var initial = AtlasSnapshot.Measure(before, null);
        int normal = Cropped();
        Check(normal > 4 * 1024 * 1024 && Pages() > 0, $"Expected warm CPU caches, got {normal} cropped pixels.");
        // The headless driver stores pixels on the CPU, even for fully loaded pages.
        Check(initial.Bytes == 0 && initial.Pages.Length == 0 && initial.BytesDelta is null,
            "CPU textures were counted as device allocations.");

        app.Resources.SetMemoryPressure(GraphicsMemoryPressure.High);
        bank.BeginSpriteFrame("intro", null);
        int high = Cropped();
        Check(high <= 4 * 1024 * 1024 && high > 0 && Pages() == 0, "High pressure failed to trim CPU caches.");
        Fill();
        Check(Cropped() <= 4 * 1024 * 1024, "New sprites bypassed the reduced cache limit.");
        app.Resources.SetMemoryPressure(GraphicsMemoryPressure.OverBudget);
        bank.BeginSpriteFrame("intro", null);
        int over = Cropped();
        Check(over <= 2 * 1024 * 1024 && over > 0 && Pages() == 0, "Over-budget trim failed.");

        app.Render.Memory.Trim();
        long restorations = app.Render.Memory.RestorationCount;
        var after = app.Diagnostics.CaptureSnapshot();
        var trimmed = AtlasSnapshot.Measure(after, before);
        Check(trimmed.Bytes == 0 && trimmed.BytesDelta == 0,
            $"Bad residency delta, before {initial.Bytes}, after {trimmed.Bytes}, delta {trimmed.BytesDelta}.");
        Check(after.Resources.Any(r => r.IsLoaded && !r.IsTextureResident && r.Id.Name.StartsWith("SpriteAtlasPage")),
            "Expected a loaded atlas with no device copy.");
        Check(app.Render.Memory.RestorationCount == restorations, "Measuring residency uploaded an evicted page.");

        app.Resources.SetMemoryPressure(GraphicsMemoryPressure.Normal);
        bank.BeginSpriteFrame("intro", null);
        Fill();
        Check(Cropped() > 4 * 1024 * 1024, "Normal cache capacity was not restored.");
        var restored = AtlasSnapshot.Measure(app.Diagnostics.CaptureSnapshot(), after);
        Check(restored.BytesDelta == 0 && Pages() > 0, "Using sprites did not restore the readback cache.");
        Console.WriteLine($"PASS cropped pixels {normal} -> {high} -> {over}, atlas bytes {initial.Bytes} -> {trimmed.Bytes} -> {restored.Bytes}.");
    }
}
