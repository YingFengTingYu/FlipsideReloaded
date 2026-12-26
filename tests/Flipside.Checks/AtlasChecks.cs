using WindEngine.Resources.Loaders;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Globalization;
using System.Text.Json;
using Flipside.Client.Presentation;
using Flipside.Game;
using StbImageSharp;
using WindEngine;
using WindEngine.Assets;
using WindEngine.Resources;

internal static class AtlasChecks
{
    public static void Run(string[] args)
    {
        if (args.Length > 1)
            throw new ArgumentException("Usage: Flipside.Checks atlas [assets path]");
        string root = Path.GetFullPath(args.Length == 1 ? args[0] : "assets");

        using var sprites = ReadJson(root, "sprites.json");
        foreach (string name in new[] { "#180", "#181", "#182", "#188", "#189" })
            CheckButtonBorders(root, sprites.RootElement, name, [0, 10]);
        CheckButtonBorders(root, sprites.RootElement, "#230", [0, 10, 20]);
        using var manifest = ReadJson(root, "flipside.pack.json");
        var sources = ReadAtlasSources(manifest.RootElement);
        var pngFiles = Directory.EnumerateFiles(root, "*.png", SearchOption.AllDirectories)
            .Select(path => PortablePath(Path.GetRelativePath(root, path)))
            .ToHashSet(StringComparer.Ordinal);

        using var render = new RenderContext(new HeadlessGraphicsDriver(new TestDisplay(1, 1)));
        using var resources = new ResourceManager();
        resources.Register(new BinaryResourceLoader());
        resources.Register(new ImageResourceLoader(render));
        using var bank = AssetBank.Open(resources);
        CheckOffscreenSprites(render, resources, bank);
        using var packed = resources.Get<BinaryResource>(Id("AssetIndex")).Load();
        using var index = JsonDocument.Parse(packed.Value.Bytes);
        JsonElement packedSprites = index.RootElement.GetProperty("sprites");

        // Inspect the installed catalog's descriptors without mounting another package.
        using var catalog = new AssetPackage(AssetBank.PackageName, AssetBank.CatalogName, resources.InstalledAssets);
        var descriptors = catalog.Descriptors.ToDictionary(descriptor => descriptor.Id.Name, StringComparer.Ordinal);
        var installedChildren = descriptors.Values
            .Where(descriptor => descriptor.Type == "wind.image" && descriptor.Properties.ContainsKey("atlas"))
            .Select(descriptor => descriptor.Id.Name)
            .ToHashSet(StringComparer.Ordinal);
        Require(installedChildren.SetEquals(sources.Keys), "Installed atlas children differ from the manifest.");
        Require(pngFiles.SetEquals(sources.Values.Select(source => source.Path)), "Atlas sources differ from the source PNG files.");

        var pages = new Dictionary<string, Page>(StringComparer.Ordinal);
        var loadedImages = new Dictionary<string, Image>(StringComparer.Ordinal);
        var pendingSprites = packedSprites.EnumerateObject()
            .ToDictionary(sprite => sprite.Name, sprite => sprite.Value, StringComparer.Ordinal);
        int frameCount = 0;
        int animationCount = 0;
        int spriteCount = 0;
        foreach (JsonProperty animation in sprites.RootElement.EnumerateObject())
        {
            string name = animation.Name;
            Require(pendingSprites.Remove(name, out JsonElement packedFrames), $"Missing or duplicate packed sprite '{name}'.");
            JsonElement frames = animation.Value;
            int count = frames.GetArrayLength();
            Require(count == packedFrames.GetArrayLength() && count == bank.FrameCount(name),
                $"Sprite '{name}' does not have its original frame count {count}.");
            spriteCount++;
            frameCount += count;
            if (count > 1)
                animationCount++;

            for (int i = 0; i < count; i++)
            {
                string description = $"Sprite '{name}' frame {i}";
                JsonElement source = frames[i];
                JsonElement entry = packedFrames[i];
                Require(entry.GetArrayLength() == 3, $"{description} must use [imageId, x, y].");
                string id = entry[0].GetString()!;
                Require(sources.TryGetValue(id, out var expected) && expected.Path == PortablePath(source[0].GetString()!),
                    $"{description} atlas image '{id}' differs from source '{source[0].GetString()}'.");
                Require(entry[1].GetDouble() == source[1].GetDouble() && entry[2].GetDouble() == source[2].GetDouble(),
                    $"{description} changed its registration point in the packed index.");
                SpriteFrame sampled = bank.SampleFrame(name, i);
                Require(sampled.OffsetX == source[1].GetSingle() && sampled.OffsetY == source[2].GetSingle(),
                    $"{description} changed its runtime registration point.");

                Image child = sampled.Image;
                if (loadedImages.TryGetValue(id, out Image? previous))
                {
                    Require(ReferenceEquals(child, previous), $"{description} did not reuse atlas image '{id}'.");
                    continue;
                }

                ResourceDescriptor descriptor = descriptors[id];
                string pageId = descriptor.Properties["atlas"];
                if (!pages.TryGetValue(pageId, out Page? page))
                {
                    using var lease = resources.Get<Image>(Id(pageId)).Load();
                    page = new Page(lease.Value);
                    pages.Add(pageId, page);
                }
                Require(ReferenceEquals(child, resources.Get<Image>(Id(id)).Value) &&
                        ReferenceEquals(child.ParentImage, page.Image) && page.Image.ParentImage is DeviceImage,
                    $"{description} is not a Wind subimage of '{pageId}'.");
                Require(child.S == Integer("x") && child.T == Integer("y") &&
                        child.Width == Integer("width") && child.Height == Integer("height") &&
                        child.PixelWidth == child.Width && child.PixelHeight == child.Height,
                    $"{description} does not match its catalog rectangle.");
                loadedImages.Add(id, child);
                page.Regions.Add(new Region(expected, child, id));

                int Integer(string property) => int.Parse(descriptor.Properties[property], CultureInfo.InvariantCulture);
            }

            if (count > 0)
                Require(bank.SampleFrame(name, count) == bank.SampleFrame(name) &&
                        bank.SampleFrame(name, -1) == bank.SampleFrame(name, count - 1),
                    $"Sprite '{name}' no longer wraps at the first and last frames.");
        }
        Require(pendingSprites.Count == 0, "The installed index contains extra sprite names.");
        Require(installedChildren.SetEquals(loadedImages.Keys), "The runtime index did not reference every atlas image.");
        Require(new HashSet<string>(pages.Keys, StringComparer.Ordinal).SetEquals(
                descriptors.Values
                    .Where(descriptor => descriptor.Type == "wind.image" && !descriptor.Properties.ContainsKey("atlas"))
                    .Select(descriptor => descriptor.Id.Name)),
            "The atlas did not account for every installed texture page.");

        var counts = new PixelCounts();
        foreach (var (id, page) in pages.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            CheckPage(root, id, page, render.GraphicsDriver, counts);
        Require(counts.Translucent > 0, "The premultiplied-alpha check did not cover any semitransparent source pixels.");

        Console.WriteLine($"PASS atlas: {loadedImages.Count:N0} unique PNGs, {pages.Count} pages, " +
            $"{spriteCount:N0} sprites ({animationCount:N0} animated), {frameCount:N0} frames " +
            $"({frameCount - loadedImages.Count:N0} shared image references).");
        Console.WriteLine($"Verified {counts.Source:N0} source pixels including {counts.Translucent:N0} semitransparent, " +
            $"{counts.Border:N0} extruded edge pixels and {counts.Unused:N0} transparent unused pixels.");
    }

    private static void CheckButtonBorders(string root, JsonElement sprites, string name, int[] frames)
    {
        foreach (int frame in frames)
        {
            string path = sprites.GetProperty(name)[frame][0].GetString()!;
            using var file = File.OpenRead(Path.Combine(root, path));
            var png = ImageResult.FromStream(file, ColorComponents.RedGreenBlueAlpha);
            int w = png.Width, h = png.Height;
            ReadOnlySpan<byte> white = [255, 255, 255, 255];
            ReadOnlySpan<byte> Pixel(int x, int y) => png.Data.AsSpan((y * w + x) * 4, 4);
            // Only the outside rows and columns are symmetric. The interior may contain labels.
            for (int y = 0; y < h; y++)
                Require(Pixel(0, y).SequenceEqual(Pixel(w - 1, y)), $"{name} frame {frame}: side gap at y={y}.");
            for (int x = 0; x < w; x++)
                Require(Pixel(x, 0).SequenceEqual(Pixel(x, h - 1)), $"{name} frame {frame}: top/bottom gap at x={x}.");
            Require(Pixel(0, h / 2).SequenceEqual(white) &&
                    Pixel(w / 2, 0).SequenceEqual(white), $"{name} frame {frame}: missing white border.");
        }
    }

    private static void CheckOffscreenSprites(RenderContext render, ResourceManager resources, AssetBank bank)
    {
        using var renderer = new RaceRenderer(bank);
        using var target = render.GraphicsDriver.CreateRenderTarget(RaceRenderer.Width, RaceRenderer.Height);
        var graphics = render.CreateGraphics(target);
        try
        {
            Draw([new("backlayer", RaceRenderer.Width + 5, 10), new("backlayer", -5, 10, ScaleX: -1),
                new("midlayer", -5000, 0, Rotation: 0.5f)]);
            Require(!LoadedImages(), "Offscreen commands loaded atlas pages.");
            Draw([new("backlayer", 1, 10, ScaleX: -1)]);
            Require(LoadedImages(), "The visible edge of a mirrored sprite did not load its atlas.");
        }
        finally
        {
            graphics.PrepareForReuse();
            render.RenderDevice.BindTargets(RenderTargetBinding.Screen);
        }

        bool LoadedImages() => resources.CaptureResidency(AssetBank.PackageName)
            .Any(r => r.Type == "wind.image" && r.LastLoadOrder > 0);

        void Draw(RaceDraw[] draws)
        {
            render.GraphicsDriver.BeginFrame(0, RenderSortMode.Deferred, RenderRasterizerMode.Default, null);
            try { renderer.Draw(graphics, draws); }
            finally { render.GraphicsDriver.EndFrame(); }
        }
    }

    private static Dictionary<string, Source> ReadAtlasSources(JsonElement manifest)
    {
        var sources = new Dictionary<string, Source>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var atlas in manifest.GetProperty("atlases").EnumerateArray())
        {
            int padding = atlas.TryGetProperty("padding", out var border) ? border.GetInt32() : 1;
            foreach (var entry in atlas.GetProperty("images").EnumerateArray())
            {
                string id = entry.GetProperty("id").GetString()!;
                string path = PortablePath(entry.GetProperty("source").GetString()!);
                Require(paths.Add(path), $"Duplicate atlas source '{path}'.");
                sources.Add(id, new Source(path, padding));
            }
        }
        return sources;
    }

    private static void CheckPage(string root, string id, Page page, IGraphicsDriver driver, PixelCounts counts)
    {
        int width = page.Image.Width;
        int height = page.Image.Height;
        var pixels = new int[checked(width * height)];
        var partition = new bool[pixels.Length];
        driver.GetImageData(page.Image, pixels);

        foreach (Region region in page.Regions)
        {
            using var file = File.OpenRead(Path.Combine(root, region.Source.Path));
            ImageResult png = ImageResult.FromStream(file, ColorComponents.RedGreenBlueAlpha);
            Image child = region.Image;
            Require(child.Width == png.Width && child.Height == png.Height,
                $"Atlas image '{region.Id}' changed source dimensions of '{region.Source.Path}'.");
            Require(child.S >= 0 && child.T >= 0 && child.S + child.PixelWidth <= width && child.T + child.PixelHeight <= height,
                $"Atlas image '{region.Id}' lies outside '{id}'.");

            int padding = region.Source.Padding;
            int left = Math.Max(0, child.S - padding);
            int top = Math.Max(0, child.T - padding);
            int right = Math.Min(width, child.S + child.PixelWidth + padding);
            int bottom = Math.Min(height, child.T + child.PixelHeight + padding);
            for (int y = top; y < bottom; y++)
            {
                int sy = Math.Clamp(y - child.T, 0, png.Height - 1);
                for (int x = left; x < right; x++)
                {
                    int at = y * width + x;
                    if (partition[at])
                        throw new InvalidOperationException($"Atlas image '{region.Id}' overlaps another region at {id} ({x},{y}).");
                    partition[at] = true;
                    int sx = Math.Clamp(x - child.S, 0, png.Width - 1);
                    int source = (sy * png.Width + sx) * 4;
                    int alpha = png.Data[source + 3];
                    int expected = alpha << 24 | Premultiply(png.Data[source + 2], alpha) << 16 |
                        Premultiply(png.Data[source + 1], alpha) << 8 | Premultiply(png.Data[source], alpha);
                    if (pixels[at] != expected)
                        throw new InvalidOperationException(
                            $"'{region.Source.Path}' pixel ({sx},{sy}) at {id} ({x},{y}): expected ABGR {expected:X8}, got {pixels[at]:X8}.");
                    if (x >= child.S && x < child.S + child.PixelWidth && y >= child.T && y < child.T + child.PixelHeight)
                    {
                        counts.Source++;
                        if (alpha is > 0 and < 255)
                            counts.Translucent++;
                    }
                    else
                    {
                        counts.Border++;
                    }
                }
            }
        }

        for (int at = 0; at < pixels.Length; at++)
        {
            if (partition[at])
                continue;
            if (pixels[at] != 0)
                throw new InvalidOperationException($"Unused {id} pixel ({at % width},{at / width}) is not transparent.");
            counts.Unused++;
        }

        Console.WriteLine($"  {id} {width}x{height}, {page.Regions.Count:N0} images");
    }

    private static int Premultiply(int value, int alpha) => (value * alpha + 127) / 255;
    private static string PortablePath(string path) => path.Replace('\\', '/');
    private static JsonDocument ReadJson(string root, string name) => JsonDocument.Parse(File.ReadAllText(Path.Combine(root, name)));
    private static ResourceId Id(string name) => new(AssetBank.PackageName, name);

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private readonly record struct Source(string Path, int Padding);
    private readonly record struct Region(Source Source, Image Image, string Id);

    private sealed class Page(Image image)
    {
        public Image Image { get; } = image;
        public List<Region> Regions { get; } = [];
    }

    private sealed class PixelCounts
    {
        public long Source;
        public long Border;
        public long Unused;
        public long Translucent;
    }
}
