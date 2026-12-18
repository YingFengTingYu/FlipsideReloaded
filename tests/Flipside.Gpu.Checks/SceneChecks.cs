using WindEngine.Resources.Loaders;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Reflection;
using System.Runtime.InteropServices;
using Flipside.Client.Presentation;
using Flipside.Game;
using StbImageWriteSharp;
using WindEngine;
using WindEngine.Resources;

internal static class SceneChecks
{
    private const int Width = RaceRenderer.Width;
    private const int Height = RaceRenderer.Height;
    private static readonly Rgba Clear = new(0, 0, 0, 0);
    private static readonly Pixel Full = new(48, 48);
    private static readonly Pixel Partial = new(108, 48);
    private static readonly Pixel Dark = new(168, 48);
    private static readonly Pixel Threshold = new(228, 48);
    private static readonly Pixel Qualified = new(288, 48);
    private static readonly Pixel Lighten = new(48, 108);
    private static readonly Pixel White = new(108, 108);
    private static readonly Pixel ScreenWhite = new(168, 108);
    private static readonly Pixel Tilted = new(228, 108);
    private static readonly Pixel Outside = new(370, 95);

    internal static SceneAssets Open(RenderContext render, bool allowPackageReads)
    {
        var content = new FixtureContent(allowPackageReads);
        var resources = new ResourceManager(content.OpenResource);
        AssetBank? bank = null;
        ResourceLease<RenderEffectDefinition>? effect = null;
        try
        {
            resources.Register(new BinaryResourceLoader());
            resources.Register(new ImageResourceLoader(render));
            resources.Register(new RenderEffectResourceLoader());
            bank = AssetBank.Open(resources, audio: null, catalogName: "GpuChecks.catalog");
            effect = resources.Get<RenderEffectDefinition>(new ResourceId("flipside", "RaceSpriteEffects")).Load();
            foreach (var mode in new[] { "standalone", "atlas" })
            foreach (string sprite in Commands(mode, enableEffects: true).Select(command => command.Sprite).Distinct())
                bank.SampleFrame(sprite);
            content.AssetsLoaded = true;
            return new SceneAssets(resources, content, effect, bank, new RaceRenderer(bank));
        }
        catch (Exception error)
        {
            var cleanup = new DisposalBatch();
            cleanup.Dispose(effect);
            cleanup.Dispose(bank);
            cleanup.Dispose(resources);
            cleanup.Dispose(content);
            throw DisposalBatch.Preserve(error, () => cleanup.ThrowIfFailed("Could not release visual fixtures."));
        }
    }

    internal static void Run(RenderContext referenceRender, SceneAssets referenceAssets, RenderContext gpu, SceneAssets gpuAssets,
        bool expectSoftwareEffects, string? screenshots)
    {
        var referenceReads = (ReadbackGuard)referenceRender.GraphicsDriver;
        var gpuReads = (ReadbackGuard)gpu.GraphicsDriver;
        var gpuStandalone = CheckMode("standalone", referenceRender, referenceAssets, gpu, gpuAssets, expectSoftwareEffects, screenshots);
        var standaloneReads = gpuAssets.Content.FrameReads;
        var gpuAtlas = CheckMode("atlas", referenceRender, referenceAssets, gpu, gpuAssets, expectSoftwareEffects, screenshots);
        Compare("standalone/atlas effect result", gpuStandalone, gpuAtlas, tolerance: 2);
        Require(gpuReads.Measurements == 6, "The inspection did not read all six result targets.");
        Require(referenceReads.SourceReads == 0 && referenceReads.Measurements == 6 && referenceAssets.Content.FrameReads == 9,
            "The WARP reference must measure six frames and load each of eight standalone pages and the atlas only once.");
        Require(gpuReads.SourceReads == 0, "The renderer read back a source image from the graphics driver.");
        if (expectSoftwareEffects)
        {
            Require(standaloneReads == 8 && gpuAssets.Content.FrameReads - standaloneReads == 1,
                "Software effects did not share a single content read for the atlas page.");
            Console.WriteLine($"Software effects read {standaloneReads} standalone textures and one atlas page from Wind content, 0 native sources.");
        }
        else
        {
            Require(gpuAssets.Content.FrameReads == 0, "The GPU renderer reopened content during a frame.");
            Console.WriteLine($"GPU inspected {gpuReads.Measurements} result targets with 0 source readbacks and 0 content opens during rendering.");
        }
        CheckWidePanes(referenceRender, referenceAssets, gpu, gpuAssets, expectSoftwareEffects);
        CheckTallPanes(referenceRender, referenceAssets, gpu, gpuAssets, expectSoftwareEffects);
        CheckOverlappingLights(referenceRender, referenceAssets, gpu, gpuAssets);
        if (!expectSoftwareEffects)
            CheckScaledPaneEdges(gpu, gpuAssets.Effect);
    }

    private static void CheckOverlappingLights(RenderContext referenceRender, SceneAssets referenceAssets,
        RenderContext gpu, SceneAssets gpuAssets)
    {
        List<RaceDraw> commands =
        [
            new("atlas-bright", 36, Full.Y),
            new("atlas-threshold", 60, Full.Y),
            new("atlas-dark", Dark.X, Dark.Y),
            // Only the first lamp makes the second one's center bright enough.
            new("atlas-lamp", 43, Full.Y, LightRadius: 3),
            new("atlas-lamp", Dark.X, Dark.Y, LightRadius: 3),
            new("atlas-lamp", 49, Full.Y, LightRadius: 1),
            // Lighten overwrites the staged sprite. The next count spans two bytes (17 x 17).
            new("atlas-base", 8, 8),
            new("atlas-overlay", 8, 8, Lighten: true),
            new("atlas-bright", Partial.X, Partial.Y),
            new("atlas-lamp", Partial.X, Partial.Y, LightRadius: 8),
            new("atlas-lamp", Dark.X, Dark.Y, LightRadius: 3),
        ];
        // Fill more than one row of measurement slots with unequal counts.
        string[] backgrounds = ["atlas-half", "atlas-dark", "atlas-bright"];
        for (int i = 0; i < 18; i++)
            commands.Add(new(backgrounds[i % 3], 16 + i * 30, 150));
        for (int i = 0; i < 18; i++)
            commands.Add(new("atlas-lamp", 16 + i * 30, 150, LightRadius: 4));
        int[] expected = Draw(referenceRender, referenceAssets.Renderer, commands);
        int[] actual = Draw(gpu, gpuAssets.Renderer, commands);
        Require(At(expected, new Pixel(54, Full.Y)).R > 150, "The second light did not see the first light.");
        Require(At(expected, new Pixel(Partial.X + 6, Partial.Y)).G > 180, "The full 17 x 17 count was lost.");
        Compare("Ordered lights and reused staging texture", expected, actual, tolerance: 4);
    }

    private static void CheckScaledPaneEdges(RenderContext render, RenderEffectDefinition definition)
    {
        var driver = (ReadbackGuard)render.GraphicsDriver;
        using DeviceImage source = driver.CreateRenderTarget(4, 4);
        using DeviceImage target = driver.CreateRenderTarget(6, 6);
        DrawingContext sourceGraphics = render.CreateGraphics(source);
        DrawingContext destination = render.CreateGraphics(target);
        try
        {
            Color foreground = new(47, 135, 201);
            driver.BeginFrame(0, RenderSortMode.Deferred, RenderRasterizerMode.Default, null);
            try
            {
                sourceGraphics.Clear(new Color(255, 0, 0));
                sourceGraphics.SetColor(foreground);
                sourceGraphics.FillRect(0, 0, 2, 2);
                destination.Clear(Color.Transparent);
                RenderEffect effect = destination.GetEffect(definition);
                effect.SetCurrentTechnique("Present");
                effect.SetVector4("PaneSize", 2, 2, source.TextureWidth, source.TextureHeight);
                var transform = Transform2D.Identity;
                transform.M00 = transform.M11 = 2;
                transform.M02 = transform.M12 = 3;
                using var state = new RenderEffectAutoState(destination, effect);
                destination.BltMatrix(source, ref transform, destination.ClippingRectangle, Color.White, DrawMode.Normal,
                    new Rect(0, 0, 2, 2));
            }
            finally
            {
                driver.EndFrame();
            }

            int[] pixels = new int[36];
            driver.ReadMeasurement(target, pixels);
            var expected = new Rgba(foreground.Red, foreground.Green, foreground.Blue, 255);
            for (int y = 0; y < 6; y++)
            for (int x = 0; x < 6; x++)
            {
                Rgba want = x is > 0 and < 5 && y is > 0 and < 5 ? expected : Clear;
                Rgba actual = Rgba.Read(pixels[y * 6 + x]);
                Require(actual == want, $"Scaled pane sampled outside its logical edge at ({x}, {y}): {actual}.");
            }
            Console.WriteLine("Scaled pane edges preserve all 16 pixels without sampling unused scene capacity.");
        }
        finally
        {
            destination.PrepareForReuse();
            sourceGraphics.PrepareForReuse();
            render.RenderDevice.BindTargets(RenderTargetBinding.Screen);
        }
    }

    private static void CheckWidePanes(RenderContext referenceRender, SceneAssets referenceAssets, RenderContext gpu,
        SceneAssets gpuAssets, bool expectSoftwareEffects)
    {
        var guard = (ReadbackGuard)gpu.GraphicsDriver;
        int initialTargets = guard.RenderTargetsCreated;
        int initialReads = gpuAssets.Content.FrameReads;
        int[] widths = [1431, 1432, 1433, 1434, 550, 1436, 1419, 1471];
        const int margin = 10;
        foreach (int width in widths)
        {
            RaceDraw[] primary =
            [
                new("atlas-bright", 1, Full.Y),
                new("atlas-lamp", 1, Full.Y, LightRadius: 4),
                new("atlas-bright", width - 2, Full.Y),
                new("atlas-lamp", width - 2, Full.Y, LightRadius: 4),
                new("atlas-base", width - 3, Lighten.Y),
                new("atlas-overlay", width - 3, Lighten.Y, Lighten: true),
                new("atlas-ink", 3, White.Y, White: 1),
            ];
            RaceDraw[] secondary =
            [
                new("atlas-lamp", width - 2, Full.Y, LightRadius: 4),
                new("atlas-overlay", width - 3, Lighten.Y, Lighten: true),
            ];
            int targetWidth = width + 2 * margin;
            var reference = Draw(referenceRender, referenceAssets.Renderer, primary, secondary, width, margin);
            var hardware = Draw(gpu, gpuAssets.Renderer, primary, secondary, width, margin);
            Rgba CheckPixel(int x, int y)
            {
                int index = y * targetWidth + x;
                Rgba want = Rgba.Read(reference[index]);
                Rgba actual = Rgba.Read(hardware[index]);
                Require(want.Difference(actual) <= 4, $"Wide pane {width}, ({x}, {y}): expected {want}, received {actual}.");
                return actual;
            }

            Require(CheckPixel(margin, Full.Y).G > 180 && CheckPixel(margin + width - 1, Full.Y).G > 180,
                $"Wide pane {width}: clipped lights did not reach both visible edges.");
            Require(CheckPixel(margin + width - 2, Lighten.Y).Difference(new Rgba(141, 142, 135, 255)) <= 4,
                $"Wide pane {width}: Lighten did not reach the right edge.");
            Require(CheckPixel(margin + 1, White.Y).Difference(new Rgba(172, 172, 172, 172)) <= 2,
                $"Wide pane {width}: white flash escaped its translated viewport.");
            Require(CheckPixel(margin + width - 2, RaceRenderer.SecondPaneY + Full.Y) == Clear &&
                CheckPixel(margin + width - 2, RaceRenderer.SecondPaneY + Lighten.Y) is { A: > 100 and < 150 },
                $"Wide pane {width}: split panes shared a backdrop.");
            var divider = new Rgba(0, 0, 0, 255);
            Require(CheckPixel(margin, RaceRenderer.SplitHeight) == divider &&
                CheckPixel(margin + width - 1, RaceRenderer.SplitHeight) == divider &&
                CheckPixel(margin - 1, Full.Y) == Clear && CheckPixel(margin + width, Full.Y) == Clear,
                $"Wide pane {width}: translated clip or divider was truncated.");

            for (int i = 0; i < hardware.Length; i++)
            {
                if (Rgba.Read(reference[i]).Difference(Rgba.Read(hardware[i])) > 4)
                    throw new InvalidOperationException($"Wide pane {width}: mismatch at ({i % targetWidth}, {i / targetWidth}).");
            }
        }

        int effectTargets = guard.RenderTargetsCreated - initialTargets - widths.Length;
        Require(expectSoftwareEffects ? effectTargets == 0 : effectTargets is > 0 and <= 4,
            $"Width changes allocated {effectTargets} effect targets.");
        Require(guard.SourceReads == 0 && gpuAssets.Content.FrameReads == initialReads,
            "The resized renderer reopened a source after preparing its initial panes.");
        Console.WriteLine($"Wide split panes: {widths.Length} width changes, {effectTargets} new effect targets, no source reads.");
    }

    private static void CheckTallPanes(RenderContext referenceRender, SceneAssets referenceAssets, RenderContext gpu,
        SceneAssets gpuAssets, bool expectSoftwareEffects)
    {
        var guard = (ReadbackGuard)gpu.GraphicsDriver;
        int initialTargets = guard.RenderTargetsCreated;
        int initialReads = gpuAssets.Content.FrameReads;
        int[] heights = [551, 801, 803, 579];
        foreach (int height in heights)
        {
            int bottom = height - 1;
            RaceDraw[] commands =
            [
                new("atlas-bright", Full.X, bottom),
                new("atlas-lamp", Full.X, bottom, LightRadius: 4),
                new("atlas-base", Lighten.X + 50, bottom - 22),
                new("atlas-overlay", Lighten.X + 50, bottom - 22, Lighten: true),
            ];
            var reference = Draw(referenceRender, referenceAssets.Renderer, commands, height: height);
            var hardware = Draw(gpu, gpuAssets.Renderer, commands, height: height);
            int edge = bottom * Width + Full.X;
            Require(Rgba.Read(hardware[edge]).G > 180, $"Tall pane {height}: the lamp did not reach the bottom row.");
            for (int i = 0; i < hardware.Length; i++)
            {
                if (Rgba.Read(reference[i]).Difference(Rgba.Read(hardware[i])) > 4)
                    throw new InvalidOperationException($"Tall pane {height}: mismatch at ({i % Width}, {i / Width}).");
            }
        }

        int effectTargets = guard.RenderTargetsCreated - initialTargets - heights.Length;
        Require(expectSoftwareEffects ? effectTargets == 0 : effectTargets is > 0 and <= 6,
            $"Height changes allocated {effectTargets} effect targets.");
        Require(guard.SourceReads == 0 && gpuAssets.Content.FrameReads == initialReads,
            "The tall pane reopened an effect source after preparing its initial panes.");
        Console.WriteLine("Tall panes: coverage and Lighten match the WARP reference at the lower edge after vertical resizing.");
    }

    private static int[] CheckMode(string mode, RenderContext referenceRender, SceneAssets referenceAssets, RenderContext gpu,
        SceneAssets gpuAssets, bool expectSoftwareEffects, string? screenshots)
    {
        VerifyTextureType(mode, referenceAssets.Bank);
        VerifyTextureType(mode, gpuAssets.Bank);

        var referenceControl = Draw(referenceRender, referenceAssets.Renderer, Commands(mode, enableEffects: false));
        var referenceEffect = Draw(referenceRender, referenceAssets.Renderer, Commands(mode, enableEffects: true));
        var gpuControl = Draw(gpu, gpuAssets.Renderer, Commands(mode, enableEffects: false));
        var gpuEffect = Draw(gpu, gpuAssets.Renderer, Commands(mode, enableEffects: true));
        Require(!referenceAssets.Renderer.UsesGpuEffects && gpuAssets.Renderer.UsesGpuEffects == !expectSoftwareEffects,
            "The renderers did not select the expected effect implementations.");
        string backend = gpu.RenderDevice.RenderEffectBackend;
        try
        {
            ValidateScene($"{mode}/warp", referenceControl, referenceEffect);
            Compare($"{mode} baseline", referenceControl, gpuControl, tolerance: 2);
            ValidateScene($"{mode}/{backend}", gpuControl, gpuEffect);
            Compare($"{mode} effects", referenceEffect, gpuEffect, tolerance: 4);
        }
        catch
        {
            if (screenshots is not null)
            {
                Save(Path.Combine(screenshots, $"{mode}-warp-failure-reference.png"), referenceEffect);
                Save(Path.Combine(screenshots, $"{mode}-{backend}-failure.png"), gpuEffect);
            }
            throw;
        }

        RaceDraw[] lower =
        [
            new(mode + "-lamp", Full.X, Full.Y, LightRadius: 4),
            new(mode + "-overlay", Lighten.X, Lighten.Y, Lighten: true),
        ];
        var referenceSplit = Draw(referenceRender, referenceAssets.Renderer, Commands(mode, enableEffects: true), lower);
        var gpuSplit = Draw(gpu, gpuAssets.Renderer, Commands(mode, enableEffects: true), lower);
        foreach (int[] image in new[] { referenceSplit, gpuSplit })
        {
            Require(At(image, Full with { Y = Full.Y + RaceRenderer.SecondPaneY }) == Clear,
                $"{mode}: light coverage leaked between panes.");
            Require(At(image, Lighten with { Y = Lighten.Y + RaceRenderer.SecondPaneY }) is { A: > 100 and < 150 },
                $"{mode}: lower Lighten did not behave like normal source-over on an empty pane.");
        }

        Compare($"{mode} split panes", referenceSplit, gpuSplit, tolerance: 4, includeLower: true);
        if (screenshots is not null)
        {
            Save(Path.Combine(screenshots, $"{mode}-warp.png"), referenceSplit);
            Save(Path.Combine(screenshots, $"{mode}-{backend}.png"), gpuSplit);
        }
        return gpuEffect;
    }

    private static void VerifyTextureType(string mode, AssetBank bank)
    {
        Image bright = bank.SampleFrame(mode + "-bright").Image;
        bool subimage = bright.S != 0 || bright.T != 0;
        Require(subimage == (mode == "atlas"), $"Expected {mode} texture coordinates, got ({bright.S}, {bright.T}).");
        Require(bright.Width == 24 && bright.Height == 24, "The texture changed its logical dimensions.");
    }

    private static RaceDraw[] Commands(string mode, bool enableEffects)
    {
        var commands = new List<RaceDraw>();
        foreach ((string texture, Pixel at) in new[]
        {
            ("bright", Full), ("half", Partial), ("dark", Dark), ("threshold", Threshold), ("qualified", Qualified),
        })
        {
            commands.Add(new(mode + "-" + texture, at.X, at.Y));
            if (enableEffects)
                commands.Add(new(mode + "-lamp", at.X, at.Y, LightRadius: 4));
        }

        commands.Add(new(mode + "-base", Lighten.X, Lighten.Y));
        commands.Add(new(mode + "-overlay", Lighten.X, Lighten.Y, Lighten: enableEffects));
        commands.Add(new(mode + "-ink", White.X, White.Y, White: enableEffects ? 1 : 0));
        commands.Add(new(mode + "-base", ScreenWhite.X, ScreenWhite.Y));
        commands.Add(new(mode + "-ink", ScreenWhite.X, ScreenWhite.Y,
            Opacity: .75f, Screen: true, White: enableEffects ? .62f : 0));
        commands.Add(new(mode + "-base", Tilted.X, Tilted.Y));
        commands.Add(new(mode + "-overlay", Tilted.X, Tilted.Y, Rotation: .34f,
            Opacity: .71f, ScaleX: -1.15f, ScaleY: .83f, White: enableEffects ? .35f : 0, Lighten: enableEffects));
        return [.. commands];
    }

    private static void ValidateScene(string name, int[] control, int[] effect)
    {
        Pixel fullEdge = Full with { X = Full.X + 6 };
        Pixel partialEdge = Partial with { X = Partial.X + 6 };
        Require(At(effect, fullEdge).Difference(At(control, fullEdge)) >= 20, $"{name}: full light did not reach its interior edge.");
        Require(At(effect, Partial).Difference(At(control, Partial)) >= 20, $"{name}: partially covered light did not appear.");
        Require(At(effect, partialEdge) == At(control, partialEdge), $"{name}: partial coverage failed to shrink the light.");
        Require(At(effect, Dark) == At(control, Dark), $"{name}: light appeared over an unqualified dark pixel.");
        Require(At(effect, Threshold) == At(control, Threshold), $"{name}: light appeared at the excluded red threshold.");
        Require(At(effect, Qualified).Difference(At(control, Qualified)) >= 20, $"{name}: light just above the threshold was lost.");

        Rgba lighten = At(effect, Lighten);
        Require(lighten.Difference(new Rgba(141, 142, 135, 255)) <= 3,
            $"{name}: Lighten failed its premultiplied overlap, received {lighten}.");
        Require(At(control, Lighten).Difference(lighten) >= 30, $"{name}: fallback normal blend passed as Lighten.");
        Require(At(effect, White).Difference(new Rgba(172, 172, 172, 172)) <= 2,
            $"{name}: full white flash failed to retain alpha.");
        Require(At(effect, ScreenWhite).Difference(At(control, ScreenWhite)) >= 20,
            $"{name}: screen white flash did not change the source.");
        Require(At(effect, Tilted).Difference(At(control, Tilted)) >= 15,
            $"{name}: rotated and reflected Lighten/white did not change the overlap.");
        Require(At(effect, Outside) == Clear, $"{name}: an untouched pixel changed.");
    }

    private static int[] Draw(RenderContext render, RaceRenderer renderer, IReadOnlyList<RaceDraw> primary,
        IReadOnlyList<RaceDraw>? secondary = null, int width = Width, int margin = 0, int height = Height)
    {
        var driver = (ReadbackGuard)render.GraphicsDriver;
        DeviceImage? target = null;
        DrawingContext? graphics = null;
        try
        {
            driver.BeginFrame(0, RenderSortMode.Deferred, RenderRasterizerMode.Default, null);
            try
            {
                target = driver.CreateRenderTarget(width + 2 * margin, height);
                graphics = render.CreateGraphics(target);
                graphics.Clear(new Color(0, 0, 0, 0));
                if (height != Height)
                {
                    int top = (Height - height) / 2;
                    graphics.Translate(0, -top);
                    typeof(RaceRenderer).GetMethod("DrawTitle", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(renderer, [graphics, primary, new Rect(0, top, width, height)]);
                }
                else if (width == Width && margin == 0)
                {
                    renderer.Draw(graphics, primary, secondary);
                }
                else
                {
                    int left = (Width - width) / 2;
                    graphics.Translate(margin - left, 0);
                    renderer.Draw(graphics, primary, secondary, left, width);
                }
            }
            finally
            {
                driver.EndFrame();
            }
            int[] pixels = new int[(width + 2 * margin) * height];
            driver.ReadMeasurement(target, pixels);
            return pixels;
        }
        finally
        {
            graphics?.PrepareForReuse();
            render.RenderDevice.BindTargets(RenderTargetBinding.Screen);
            target?.Dispose();
        }
    }

    private static void Compare(string name, int[] expected, int[] actual, int tolerance, bool includeLower = false)
    {
        Pixel[] interiors = [Full, Partial, Dark, Threshold, Qualified, Lighten, White, ScreenWhite, Tilted, Outside];
        int largest = 0;
        foreach (Pixel point in interiors)
        {
            CheckInterior(point);
            if (includeLower)
                CheckInterior(point with { Y = point.Y + RaceRenderer.SecondPaneY });
        }

        int changed = 0;
        int significant = 0;
        for (int i = 0; i < expected.Length; i++)
        {
            int delta = Rgba.Read(expected[i]).Difference(Rgba.Read(actual[i]));
            if (delta > 0)
                changed++;
            if (delta > tolerance)
            {
                significant++;
                if (!IsOnExpectedEdge(expected, i))
                    throw new InvalidOperationException($"{name}: pixel ({i % Width},{i / Width}) differed inside a flat region.");
            }
        }
        Require(significant <= 260, $"{name}: {significant} pixels exceeded the edge budget.");
        Console.WriteLine($"{name}: interior max {largest}, {changed} differing pixels, {significant} beyond ±{tolerance}.");

        void CheckInterior(Pixel point)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                Rgba a = At(expected, point with { Y = point.Y + dy });
                Rgba b = At(actual, point with { Y = point.Y + dy });
                int delta = a.Difference(b);
                largest = Math.Max(largest, delta);
                Require(delta <= tolerance, $"{name}: interior ({point.X},{point.Y + dy}) expected {a}, received {b}.");
            }
        }
    }

    private static Rgba At(int[] pixels, Pixel position) => Rgba.Read(pixels[position.Y * Width + position.X]);

    private static bool IsOnExpectedEdge(int[] pixels, int index)
    {
        int x = index % Width;
        return (x > 0 && pixels[index - 1] != pixels[index]) ||
            (x < Width - 1 && pixels[index + 1] != pixels[index]) ||
            (index >= Width && pixels[index - Width] != pixels[index]) ||
            (index < pixels.Length - Width && pixels[index + Width] != pixels[index]);
    }

    private static void Save(string path, int[] pixels)
    {
        byte[] rgba = MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int alpha = rgba[i + 3];
            if (alpha is 0 or 255)
                continue;
            for (int channel = 0; channel < 3; channel++)
                rgba[i + channel] = (byte)Math.Min(255, (rgba[i + channel] * 255 + alpha / 2) / alpha);
        }
        using var output = File.Create(path);
        new ImageWriter().WritePng(rgba, Width, Height, ColorComponents.RedGreenBlueAlpha, output);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private readonly record struct Pixel(int X, int Y);

    private readonly record struct Rgba(int R, int G, int B, int A)
    {
        public static Rgba Read(int packed) => new(packed & 255, packed >> 8 & 255, packed >> 16 & 255, (int)((uint)packed >> 24));
        public int Difference(Rgba other) => Math.Max(Math.Max(Math.Abs(R - other.R), Math.Abs(G - other.G)),
            Math.Max(Math.Abs(B - other.B), Math.Abs(A - other.A)));
    }

    internal sealed class FixtureContent(bool allowPackageReads) : IDisposable
    {
        private readonly ResourceManager fileResources = new();

        internal bool AssetsLoaded { get; set; }
        internal int FrameReads { get; private set; }

        internal Stream OpenResource(string path)
        {
            if (AssetsLoaded)
            {
                FrameReads++;
                if (!allowPackageReads)
                    throw new InvalidOperationException($"The effect renderer reopened content {path} after preloading.");
            }
            return fileResources.InstalledAssets.OpenRead(path["wind-assets/".Length..]);
        }

        public void Dispose() => fileResources.Dispose();
    }

    internal sealed class SceneAssets(ResourceManager resources, FixtureContent content, ResourceLease<RenderEffectDefinition> effect,
        AssetBank bank, RaceRenderer renderer) : IDisposable
    {
        public AssetBank Bank { get; } = bank;
        public RaceRenderer Renderer { get; } = renderer;
        public FixtureContent Content { get; } = content;
        public RenderEffectDefinition Effect => effect.Value;

        public void Dispose()
        {
            var cleanup = new DisposalBatch();
            cleanup.Dispose(Renderer);
            cleanup.Dispose(effect);
            cleanup.Dispose(Bank);
            cleanup.Dispose(resources);
            cleanup.Dispose(Content);
            cleanup.ThrowIfFailed("Could not release visual fixtures.");
        }
    }
}
