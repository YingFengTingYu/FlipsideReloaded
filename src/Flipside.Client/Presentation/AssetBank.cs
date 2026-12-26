using Flipside.Content;
using WindEngine.Assets.Catalog;
using WindEngine.Audio;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using WindEngine;
using WindEngine.Assets;
using WindEngine.Resources;
using WindEngine.Resources.Loading;
using WindEngine.Textures;

namespace Flipside.Client.Presentation;

/// <summary>A sprite image and its top-left position relative to its registration point.</summary>
public readonly record struct SpriteFrame(Image Image, float OffsetX, float OffsetY)
{
    private readonly Image? image = Image;
    private readonly AssetBank? bank;
    internal string? ImageResource { get; init; }

    internal SpriteFrame(AssetBank bank, string resource, float x, float y) : this(null!, x, y)
    {
        this.bank = bank;
        ImageResource = resource;
    }

    public Image Image
    {
        get => image ?? (bank is null ? null! : bank.GetSpriteImage(ImageResource!));
        init => image = value;
    }

    /// <summary>Draw at the registration point. Positive rotation is clockwise, in radians.</summary>
    public void Draw(DrawingContext graphics, float x, float y, float rotation = 0, float opacity = 1, float scale = 1) =>
        Draw(graphics, x, y, rotation, opacity, scale, scale);

    public void Draw(DrawingContext graphics, float x, float y, float rotation, float opacity, float scaleX, float scaleY)
    {
        if (!(opacity > 0) || scaleX == 0 || scaleY == 0 || !float.IsFinite(scaleX) || !float.IsFinite(scaleY) ||
            !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(rotation))
        {
            return;
        }

        Transform2D transform = SpriteTransform(x, y, rotation, scaleX, scaleY);
        var tint = new Color(255, 255, 255, (int)MathF.Round(MathF.Min(opacity, 1) * 255));
        Draw(graphics, transform, tint);
    }

    internal static Transform2D SpriteTransform(float x, float y, float rotation, float scaleX, float scaleY)
    {
        if (rotation == 0)
            return new(scaleX, 0, x, 0, scaleY, y, 0, 0, 1);
        var (sin, cos) = MathF.SinCos(rotation);
        return new(cos * scaleX, -sin * scaleY, x, sin * scaleX, cos * scaleY, y, 0, 0, 1);
    }

    /// <summary>Map sprite-local coordinates to the logical viewport and apply an RGBA tint.</summary>
    public void Draw(DrawingContext graphics, Transform2D transform, Color tint)
    {
        if (tint.Alpha <= 0 || transform.M00 * transform.M11 == transform.M01 * transform.M10)
        {
            return;
        }
        Image texture = Image;
        float centerX = OffsetX + texture.Width * 0.5f;
        float centerY = OffsetY + texture.Height * 0.5f;
        transform.M02 += graphics.TransX + transform.M00 * centerX + transform.M01 * centerY;
        transform.M12 += graphics.TransY + transform.M10 * centerX + transform.M11 * centerY;
        graphics.BltMatrix(texture, ref transform, graphics.ClippingRectangle, tint, graphics.DrawMode,
            new Rect(0, 0, texture.Width, texture.Height));
    }
}

public sealed class AssetBank : IDisposable
{
    public const string PackageName = "flipside";
    public const string CatalogName = "Flipside.catalog";
    internal static ResourceId Id(string name) => new(PackageName, name);

    private const int CpuPixelBudget = 8 * 1024 * 1024;
    private const int ReadbackPixelBudget = 4 * 1024 * 1024;
    private const int ScreenVariantLimit = 8;
    private static readonly long SweepInterval = Stopwatch.Frequency / 4;
    private static readonly long SceneGrace = Stopwatch.Frequency * 3 / 4;
    private static readonly long IdleGrace = Stopwatch.Frequency * 12;
    private readonly ResourceManager resources;
    private readonly AssetPackage package;
    private readonly Dictionary<string, AssetRecord> imageRecords;
    private readonly Dictionary<string, SourceFrame[]> sprites;
    private readonly Dictionary<string, ImageLease> images = new(StringComparer.Ordinal);
    private readonly List<string> expiredImages = [];
    private readonly Dictionary<Image, int> pageReferences = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, PixelEntry> sourcePixels = new(StringComparer.Ordinal);
    private readonly Dictionary<Image, LinkedListNode<PixelPage>> cpuPages = new(ReferenceEqualityComparer.Instance);
    private readonly LinkedList<PixelPage> pixelRecency = new();
    private readonly LinkedList<string> spriteRecency = new();
    private readonly HashSet<Image> unreadablePages = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(string Resource, uint White), DeviceImage> whiteningTextures = new();
    private readonly Queue<(string Resource, uint White)> screenVariants = new();
    private readonly List<DeviceImage> compositeTextures = [];
    private int nextCompositeTexture;
    private int cachedPixelCount;
    private int readbackPixelCount;
    private GraphicsMemoryPressure memoryPressure;
    private long lastReadbackFrame;
    private int SpritePixelBudget => memoryPressure switch
    {
        GraphicsMemoryPressure.High => CpuPixelBudget / 2,
        GraphicsMemoryPressure.OverBudget => CpuPixelBudget / 4,
        _ => CpuPixelBudget
    };
    private (string Name, int? Track) scene;
    private long frame;
    private long usageTime = Stopwatch.GetTimestamp();
    private long sceneChangedAt;
    private long nextSweep;
    private int sceneVersion;
    private bool disposed;

    private AssetBank(ResourceManager resources, AssetPackage package, JsonElement frames, AudioService? audio)
    {
        this.resources = resources;
        this.package = package;
        imageRecords = package.Catalog.Resources.Where(record => record.Type == "wind.image")
            .ToDictionary(record => record.Id, StringComparer.Ordinal);
        sprites = ReadSprites(frames);
        Audio = new AssetAudio(resources, audio);
    }

    public AssetAudio Audio { get; }

    internal void PreloadSprite(RacePreload preload, SpriteFrame frame)
    {
        if (frame.ImageResource is string name)
            preload.Add(resources.Get<Image>(Id(name)), ResourceLoadPriority.High);
    }

    internal ResourceLease<RenderEffectDefinition>? LoadRaceEffects()
    {
        ResourceRef<RenderEffectDefinition> effect;
        try
        {
            effect = resources.Get<RenderEffectDefinition>(Id(nameof(FlipsideResources.RaceSpriteEffects)));
        }
        catch (KeyNotFoundException)
        {
            // Fixture catalogs and older packages may only have the software assets.
            return null;
        }

        return effect.Load();
    }

    /// <summary>Mounts the game catalog from the host's installed WindEngine content.</summary>
    public static AssetBank Open(ResourceManager resources, AudioService? audio = null) =>
        Open(resources, audio, CatalogName);

    /// <summary>Mounts an alternate catalog that contains the same resource package.</summary>
    public static AssetBank Open(ResourceManager resources, AudioService? audio, string catalogName)
    {
        ArgumentNullException.ThrowIfNull(resources);
        AssetPackage package = resources.MountAssetCatalog(PackageName, catalogName);
        try
        {
            using var resource = resources.Get<BinaryResource>(Id(nameof(FlipsideResources.Sprites))).Load();
            using JsonDocument frames = JsonDocument.Parse(resource.Value.Bytes);
            return new AssetBank(resources, package, frames.RootElement, audio);
        }
        catch (Exception error)
        {
            throw DisposalBatch.Preserve(error, () => resources.Unmount(PackageName));
        }
    }

    public int FrameCount(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return FindFrames(name).Length;
    }

    private ReadOnlySpan<SourceFrame> FindFrames(string name)
    {
        if (sprites.TryGetValue(name, out var frames)) return frames;
        if (!imageRecords.TryGetValue(name, out var image) ||
            image.Properties is not { } properties || !properties.ContainsKey("atlas"))
            return [];

        // Read the Wind image offset before visibility testing, without loading
        // its page. Cache only images requested directly as single-frame sprites.
        int Offset(string key) => properties.TryGetValue(key, out var text)
            ? int.Parse(text, CultureInfo.InvariantCulture) : 0;
        frames = [new SourceFrame(name, Offset("offsetX"), Offset("offsetY"))];
        sprites.Add(name, frames);
        return frames;
    }

    /// <summary>Sample a sprite, wrapping the zero-based frame index.</summary>
    public SpriteFrame SampleFrame(string name, int frame = 0) => TrySampleFrame(name, frame, out var sprite)
        ? sprite : throw new KeyNotFoundException($"Sprite '{name}' has no frames.");

    public bool TrySampleFrame(string name, int frame, out SpriteFrame sprite)
    {
        if (!TryDescribeFrame(name, frame, out sprite))
            return false;
        _ = sprite.Image;
        return true;
    }

    // Let the race renderer test visibility before acquiring a texture lease.
    // Public sampling still loads the frame immediately, including for preloaders.
    internal bool TryDescribeFrame(string name, int frame, out SpriteFrame sprite)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var frames = FindFrames(name);
        if (frames.IsEmpty)
        {
            sprite = default;
            return false;
        }

        frame %= frames.Length;
        if (frame < 0)
        {
            frame += frames.Length;
        }
        SourceFrame source = frames[frame];
        sprite = new SpriteFrame(this, source.Image, source.X, source.Y);
        return true;
    }

    internal (int Width, int Height) SpriteSize(SpriteFrame frame)
    {
        if (frame.ImageResource is { } id && imageRecords.TryGetValue(id, out AssetRecord? record) &&
            record.Properties is { } properties && properties.ContainsKey("atlas") &&
            properties.TryGetValue("width", out string? w) && properties.TryGetValue("height", out string? h) &&
            int.TryParse(w, NumberStyles.Integer, CultureInfo.InvariantCulture, out int width) && width > 0 &&
            int.TryParse(h, NumberStyles.Integer, CultureInfo.InvariantCulture, out int height) && height > 0)
            return (width, height);

        Image image = frame.Image;
        return (image.Width, image.Height);
    }

    internal Image GetSpriteImage(string resource)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!images.TryGetValue(resource, out ImageLease? entry))
        {
            ResourceLease<Image> lease = resources.Get<Image>(Id(resource)).Load();
            Image texture = lease.Value;
            Image page = FindPixelPage(texture, out _, out _);
            entry = new ImageLease(lease, texture, page);
            images.Add(resource, entry);
            pageReferences[page] = pageReferences.GetValueOrDefault(page) + 1;
        }
        if (entry.LastFrame != frame)
        {
            entry.LastFrame = frame;
            entry.LastUsedAt = usageTime;
            entry.SceneVersion = sceneVersion;
        }
        return entry.Texture;
    }

    /// <summary>Releases inactive sprite leases at a frame boundary, after the previous UI draw.</summary>
    internal void BeginSpriteFrame(string sceneName, int? track)
    {
        frame++;
        usageTime = Stopwatch.GetTimestamp();
        var nextScene = (sceneName, track);
        if (scene != nextScene)
        {
            scene = nextScene;
            sceneChangedAt = usageTime;
            sceneVersion++;
        }
        var pressure = resources.MemoryPressure;
        bool increased = pressure > memoryPressure;
        memoryPressure = pressure;
        bool constrained = pressure != GraphicsMemoryPressure.Normal;
        if (increased)
            TrimSpritePixels(SpritePixelBudget);
        // A readback page can be 16 MiB. Cropped sprites never reference its array.
        // Reuse the page during continuous software composition to avoid per-frame allocations.
        if (constrained && cpuPages.Count != 0 && (increased || frame - lastReadbackFrame > 1))
        {
            cpuPages.Clear();
            pixelRecency.Clear();
            readbackPixelCount = 0;
        }
        if (!increased && usageTime < nextSweep)
            return;
        nextSweep = usageTime + SweepInterval;

        bool sceneSettled = usageTime - sceneChangedAt >= SceneGrace;
        long idleLimit = pressure switch
        {
            GraphicsMemoryPressure.High => IdleGrace / 4,
            GraphicsMemoryPressure.OverBudget => SceneGrace,
            _ => IdleGrace
        };
        foreach (var (resource, entry) in images)
        {
            // Protect the prior draw and allow brief transitions to reuse warm leases.
            if (frame - entry.LastFrame <= 1)
                continue;
            long age = usageTime - entry.LastUsedAt;
            if (age >= idleLimit ||
                (entry.SceneVersion != sceneVersion && (constrained || (sceneSettled && age >= SceneGrace))))
                expiredImages.Add(resource);
        }
        // Older runtimes invalidate a dictionary enumerator on removal.
        if (expiredImages.Count == 0)
            return;
        var cleanup = new DisposalBatch();
        foreach (string resource in expiredImages)
            RetireSprite(resource, images[resource], cleanup);
        expiredImages.Clear();
        cleanup.ThrowIfFailed("Failed to release inactive sprite resources.");
    }

    private void RetireSprite(string resource, ImageLease entry, DisposalBatch cleanup)
    {
        images.Remove(resource);
        if (sourcePixels.Remove(resource, out PixelEntry pixels) && pixels.OwnedNode is { } node)
        {
            spriteRecency.Remove(node);
            cachedPixelCount -= pixels.Sprite.Width * pixels.Sprite.Height;
        }
        // Each resource has one additive delta and at most ScreenVariantLimit
        // tinted copies. Use the existing queue instead of scanning all textures.
        if (whiteningTextures.Remove((resource, 0), out var delta))
            cleanup.Dispose(delta);
        int variants = screenVariants.Count;
        for (int i = 0; i < variants; i++)
        {
            var variant = screenVariants.Dequeue();
            if (variant.Resource != resource)
                screenVariants.Enqueue(variant);
            else if (whiteningTextures.Remove(variant, out var texture))
                cleanup.Dispose(texture);
        }
        if (pageReferences[entry.Page] == 1)
        {
            pageReferences.Remove(entry.Page);
            unreadablePages.Remove(entry.Page);
            if (cpuPages.Remove(entry.Page, out LinkedListNode<PixelPage>? page))
            {
                pixelRecency.Remove(page);
                readbackPixelCount -= page.Value.Pixels.Length;
            }
        }
        else
            pageReferences[entry.Page]--;
        cleanup.Dispose(entry.Lease);
    }

    internal SpritePixels? GetSourcePixels(SpriteFrame sprite, IGraphicsDriver driver)
    {
        if (sprite.ImageResource is not string resource)
            return null;

        if (sourcePixels.TryGetValue(resource, out PixelEntry cached))
        {
            if (cached.OwnedNode is { } node && !ReferenceEquals(spriteRecency.First, node))
            {
                spriteRecency.Remove(node);
                spriteRecency.AddFirst(node);
            }
            return cached.Sprite;
        }

        Image texture = sprite.Image;
        Image source = FindPixelPage(texture, out int x, out int y);
        int width = texture.Width;
        int height = texture.Height;
        // Dynamic CPU images can change between draws. Never cache their opacity or a writable array.
        if (source.GetRenderSource() is MemoryImage memory)
            return new SpritePixels(width, height, memory, memory.PixelWidth, x, y);

        if (ReadPixelPage(resource, source, driver) is not { } page)
            return null;

        // Crop hardware-backed sprites so evicting a full readback releases its
        // array. These smaller copies stay warm across frames and atlas pages.
        int[] cropped = new int[checked(width * height)];
        for (int row = 0; row < height; row++)
            page.Pixels.AsSpan((y + row) * page.Stride + x, width).CopyTo(cropped.AsSpan(row * width));
        if (page.SwapRedBlue)
            SpritePixels.ConvertFromUpload(cropped);
        SpritePixels owned = new(width, height, cropped, width, 0, 0);
        if (cropped.Length <= SpritePixelBudget)
        {
            TrimSpritePixels(SpritePixelBudget - cropped.Length);
            sourcePixels.Add(resource, new PixelEntry(owned, spriteRecency.AddFirst(resource)));
            cachedPixelCount += cropped.Length;
        }
        return owned;
    }

    private void TrimSpritePixels(int limit)
    {
        while (spriteRecency.Last is { } oldest && cachedPixelCount > limit)
        {
            SpritePixels retired = sourcePixels[oldest.Value].Sprite;
            cachedPixelCount -= retired.Width * retired.Height;
            sourcePixels.Remove(oldest.Value);
            spriteRecency.RemoveLast();
        }
    }

    private static Image FindPixelPage(Image source, out int x, out int y)
    {
        x = source.TextureX;
        y = source.TextureY;
        while (source is ImageView { ParentImage: { } parent }) source = parent;
        return source;
    }

    private PixelPage? ReadPixelPage(string resource, Image source, IGraphicsDriver driver)
    {
        if (unreadablePages.Contains(source))
            return null;

        lastReadbackFrame = frame;
        if (cpuPages.TryGetValue(source, out LinkedListNode<PixelPage>? cached))
        {
            if (!ReferenceEquals(pixelRecency.First, cached))
            {
                pixelRecency.Remove(cached);
                pixelRecency.AddFirst(cached);
            }
            return cached.Value;
        }

        int width = source.PixelWidth;
        int height = source.PixelHeight;
        int count = checked(width * height);
        int[]? pixels = null;
        while (pixelRecency.Last is { } oldest && readbackPixelCount > ReadbackPixelBudget - count)
        {
            // Sprite pixels are cropped copies, so the evicted page has no live views.
            if (oldest.Value.Pixels.Length == count)
                pixels = oldest.Value.Pixels;
            readbackPixelCount -= oldest.Value.Pixels.Length;
            cpuPages.Remove(oldest.Value.Image);
            pixelRecency.RemoveLast();
        }

        pixels ??= new int[count];
        if (!TryReadImmutablePage(resource, width, height, pixels, out bool swapRedBlue))
        {
            try
            {
                driver.GetImageData(source, pixels);
            }
            catch (NotSupportedException)
            {
                unreadablePages.Add(source);
                return null;
            }
            swapRedBlue = true;
        }

        var page = new PixelPage(source, width, pixels, swapRedBlue);
        cpuPages.Add(source, pixelRecency.AddFirst(page));
        readbackPixelCount += count;
        return page;
    }

    private bool TryReadImmutablePage(string resource, int width, int height, int[] pixels, out bool swapRedBlue)
    {
        swapRedBlue = false;
        if (!imageRecords.TryGetValue(resource, out AssetRecord? record))
            return false;

        while (record.Properties?.TryGetValue("atlas", out string? atlas) == true)
        {
            ResourceId owner = ResourceId.Resolve(PackageName, atlas);
            if (owner.Package != PackageName || !imageRecords.TryGetValue(owner.Name, out record))
                return false;
        }

        AssetTextureInfo? texture = record.Texture;
        if (texture is not { Alpha: "premultiplied", Encoding: "rgba8888" or "bgra8888", Mips.Count: > 0 })
            return false;

        AssetMip mip = texture.Mips[0];
        if (width > mip.Width || height > mip.Height)
            throw new InvalidDataException($"Image '{record.Id}' has a texture smaller than its logical page.");

        // These are the same packed texels Wind uses to upload the Image. Reading
        // them from the bundle lets software composition leave GPU frame state alone.
        var descriptor = new ResourceDescriptor(Id(record.Id), record.Type,
            record.Version, record.Group, record.Id, record.Properties);
        using ResourcePayload payload = package.Acquire(descriptor, ResourcePayloadUsage.Transient);
        var data = payload.Bytes.Slice(checked((int)mip.Offset), mip.Length);
        swapRedBlue = texture.Encoding == "rgba8888";
        // Keep the original channel order until a sprite is sampled. The
        // common tightly packed page only needs a single contiguous copy.
        if (BitConverter.IsLittleEndian && mip.RowPitch == width * 4 &&
            data.Length / 4 >= pixels.Length && MemoryMarshal.TryGetArray(data, out var bytes))
        {
            System.Buffer.BlockCopy(bytes.Array!, bytes.Offset, pixels, 0, pixels.Length * 4);
            return true;
        }
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = data.Span.Slice(y * mip.RowPitch, width * 4);
            Span<int> target = pixels.AsSpan(y * width, width);
            for (int x = 0; x < width; x++)
                target[x] = BinaryPrimitives.ReadInt32LittleEndian(row.Slice(x * 4, 4));
        }
        return true;
    }

    internal bool TryGetWhiteningFrame(SpriteFrame source, DrawingContext graphics, uint screenWhite, out SpriteFrame whitening)
    {
        whitening = default;
        if (source.ImageResource is not string resource)
            return false;

        var key = (resource, screenWhite);
        if (!whiteningTextures.TryGetValue(key, out DeviceImage? texture))
        {
            IGraphicsDriver driver = graphics.Context.GraphicsDriver;
            if (GetSourcePixels(source, driver) is not SpritePixels pixels)
                return false;

            // Screen blending needs the whitened source in a single draw. Bound those variants.
            if (screenWhite > 0 && screenVariants.Count == ScreenVariantLimit)
            {
                graphics.Context.FlushDraws();
                var retired = screenVariants.Dequeue();
                if (whiteningTextures.Remove(retired, out DeviceImage? oldTexture))
                    oldTexture.Dispose();
            }

            texture = driver.CreateImage(pixels.Width, pixels.Height);
            try
            {
                driver.SetImageData(texture, pixels.CreateWhiteningUpload(screenWhite));
                whiteningTextures.Add(key, texture);
                if (screenWhite > 0)
                    screenVariants.Enqueue(key);
            }
            catch
            {
                texture.Dispose();
                throw;
            }
        }

        whitening = new SpriteFrame(texture, source.OffsetX, source.OffsetY);
        return true;
    }

    internal void BeginCompositeDraw() => nextCompositeTexture = 0;

    internal void DrawCompositeRegion(DrawingContext graphics, Rect region, byte[] paddedPixels)
    {
        if (nextCompositeTexture == 0 && compositeTextures.Count > 0)
            graphics.Context.FlushDraws();

        int width = region.Width + 2;
        int height = region.Height + 2;
        int index = nextCompositeTexture++;
        IGraphicsDriver driver = graphics.Context.GraphicsDriver;
        DeviceImage texture;
        if (index < compositeTextures.Count)
        {
            texture = compositeTextures[index];
            if (texture.Width < width || texture.Height < height)
            {
                DeviceImage grown = driver.CreateImage(
                    TextureSize(Math.Max(texture.Width, width)), TextureSize(Math.Max(texture.Height, height)));
                compositeTextures[index] = grown;
                texture.Dispose();
                texture = grown;
            }
        }
        else
        {
            texture = driver.CreateImage(TextureSize(width), TextureSize(height));
            compositeTextures.Add(texture);
        }

        driver.SetImageData(texture, new Rect(0, 0, width, height), paddedPixels);
        var transform = Transform2D.Identity;
        transform.M02 = graphics.TransX + region.X + region.Width * 0.5f;
        transform.M12 = graphics.TransY + region.Y + region.Height * 0.5f;
        graphics.BltMatrix(texture, ref transform, graphics.ClippingRectangle, Color.White, DrawMode.Normal,
            new Rect(1, 1, region.Width, region.Height));
    }

    private static int TextureSize(int dimension) => (int)BitOperations.RoundUpToPowerOf2((uint)dimension);

    public void Draw(DrawingContext graphics, string name, float x, float y, int frame = 0,
        float rotation = 0, float opacity = 1, float scale = 1)
    {
        SampleFrame(name, frame).Draw(graphics, x, y, rotation, opacity, scale);
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        var cleanup = new DisposalBatch();
        cleanup.Dispose(Audio);
        foreach (DeviceImage texture in whiteningTextures.Values)
            cleanup.Dispose(texture);
        whiteningTextures.Clear();
        screenVariants.Clear();
        foreach (DeviceImage texture in compositeTextures)
            cleanup.Dispose(texture);
        compositeTextures.Clear();
        sourcePixels.Clear();
        cpuPages.Clear();
        pixelRecency.Clear();
        spriteRecency.Clear();
        unreadablePages.Clear();
        foreach (var image in images.Values)
        {
            cleanup.Dispose(image.Lease);
        }
        images.Clear();
        pageReferences.Clear();
        cleanup.Run(() => resources.Unmount(PackageName));
        cleanup.ThrowIfFailed("Failed to release the game content catalog.");
    }

    private readonly record struct SourceFrame(string Image, float X, float Y);
    private readonly record struct PixelEntry(SpritePixels Sprite, LinkedListNode<string>? OwnedNode);
    private sealed record PixelPage(Image Image, int Stride, int[] Pixels, bool SwapRedBlue);
    private sealed class ImageLease(ResourceLease<Image> lease, Image texture, Image page)
    {
        public ResourceLease<Image> Lease { get; } = lease;
        public Image Texture { get; } = texture;
        public Image Page { get; } = page;
        public long LastFrame { get; set; } = -1;
        public long LastUsedAt { get; set; }
        public int SceneVersion { get; set; }
    }

    private Dictionary<string, SourceFrame[]> ReadSprites(JsonElement definitions)
    {
        var names = new Dictionary<string, SourceFrame[]>(StringComparer.Ordinal);
        foreach (JsonProperty sprite in definitions.EnumerateObject())
        {
            var frames = new SourceFrame[sprite.Value.GetArrayLength()];
            int i = 0;
            foreach (JsonElement frame in sprite.Value.EnumerateArray())
            {
                if (frame.GetArrayLength() != 3 ||
                    frame[0].GetString() is not string image || !imageRecords.ContainsKey(image) ||
                    !frame[1].TryGetSingle(out float x) || !float.IsFinite(x) ||
                    !frame[2].TryGetSingle(out float y) || !float.IsFinite(y))
                {
                    throw new InvalidDataException($"Invalid frame '{sprite.Name}' [{i}] in sprites.json: {frame}.");
                }

                frames[i++] = new SourceFrame(image, x, y);
            }
            names.Add(sprite.Name, frames);
        }
        return names;
    }
}
