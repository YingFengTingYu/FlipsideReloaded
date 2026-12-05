using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Flipside.Client;
using Flipside.Client.Presentation;
using WindEngine;
using WindEngine.Platforms.Windows;

if (args is ["--widescreen", ..])
{
    WidescreenCheck.Run(args[1..]);
    return;
}

bool requireRelease = args.Contains("--verify-released", StringComparer.Ordinal);
string storage = Path.Combine(Path.GetTempPath(), "Flipside.Residency.Checks", Guid.NewGuid().ToString("N"));
using var host = new WindowsHost(new WindowOptions("Flipside D3D11 atlas residency", storage, Width: 550,
    Height: 400, Backend: GraphicsBackend.Direct3D11, EnableAudio: false));
var script = new ResidencyScenario(requireRelease);
host.Run(services =>
{
    var app = new FlipsideApp(services with { Input = script }) { FrameLimit = 3600 };
    script.Attach(app);
    return app;
});
if (!script.Completed)
    throw new InvalidOperationException("The residency scenario did not complete.");

internal sealed class ResidencyScenario(bool requireRelease) : IInputSource
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly FieldInfo Screen = typeof(FlipsideApp).GetField("screen", Fields)!;
    private static readonly FieldInfo Bank = typeof(FlipsideApp).GetField("assets", Fields)!;
    private static readonly FieldInfo Images = typeof(AssetBank).GetField("images", Fields)!;
    private static readonly FieldInfo OwnedSpritePixels = typeof(AssetBank).GetField("cachedPixelCount", Fields)!;
    private static readonly FieldInfo ReadbackPixels = typeof(AssetBank).GetField("readbackPixelCount", Fields)!;
    private static readonly FieldInfo Entries = typeof(ResourceManager).GetField("entries", Fields)!;
    private static readonly Type EntryType = Entries.FieldType.GetGenericArguments()[1];
    private static readonly PropertyInfo Descriptor = EntryType.GetProperty("Descriptor", Fields)!;
    private static readonly FieldInfo LeaseCount = EntryType.GetField("Leases", Fields)!;
    private static readonly FieldInfo LoadOrder = EntryType.GetField("LoadOrder", Fields)!;
    private static readonly FieldInfo Asset = EntryType.GetField("Asset", Fields)!;
    private readonly Stopwatch timer = Stopwatch.StartNew();
    private readonly Queue<InputEvent> input = new();
    private readonly Dictionary<string, IReadOnlyDictionary<string, long>> pageOrders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlySet<string>> spriteIds = new(StringComparer.Ordinal);
    private IReadOnlySet<string> previousSpriteIds = new HashSet<string>(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, long> previousPages = new Dictionary<string, long>(StringComparer.Ordinal);
    private FlipsideApp app = null!;
    private TimeSpan enteredStep;
    private bool entered;
    private int step;
    private D3D11GraphicsDriver native = null!;

    public bool Completed { get; private set; }
    public int? MaximumTouchCount => 0;
    public bool SupportsOrderedInput => true;

    public void Attach(FlipsideApp value)
    {
        app = value;
        if (app.Render.GraphicsDriver is not D3D11GraphicsDriver driver ||
            app.Render.RenderDevice.RenderEffectBackend != "d3d11" || !driver.SupportsRenderEffects)
            throw new InvalidOperationException("The Windows host did not provide hardware Direct3D 11.");
        native = driver;
        Console.WriteLine($"Direct3D11 feature level {driver.SelectedFeatureLevel}, process {Environment.ProcessId}");
        Sample("cold-constructor");
    }

    public bool TryDequeueInputEvent(out InputEvent inputEvent)
    {
        if (input.Count == 0)
            Advance();
        return input.TryDequeue(out inputEvent);
    }

    private void Advance()
    {
        if (Completed)
            return;
        string current = (string)Screen.GetValue(app)!;
        if (timer.Elapsed > TimeSpan.FromSeconds(50))
            throw new TimeoutException($"Residency scenario stopped at step {step}, screen '{current}'.");

        switch (step)
        {
            case 0 when Hold(current, "mtv", 0):
                Sample("cold-before-first-frame");
                break;
            case 1 when Hold(current, "mtv", 1.8):
                Sample("intro-mtv");
                break;
            case 2 when Hold(current, "nitrome", 1.8):
                Sample("intro-nitrome");
                break;
            case 3 when Hold(current, "title", 2.4):
                Sample("menu-title");
                Click(275, 235);
                break;
            case 4 when Hold(current, "mode", 1.4):
                Sample("menu-mode");
                Click(390, 213);
                break;
            case 5 when Hold(current, "double", 1.4):
                Sample("menu-track");
                Click(103, 160);
                break;
            case 6 when Hold(current, "race", 0):
                input.Enqueue(InputEvent.Keyboard(new InputKeyboardState([KeyCode.Right, (KeyCode)'A'])));
                break;
            case 7 when Hold(current, "race", 6):
                Sample("race-driving");
                input.Enqueue(InputEvent.Keyboard(new InputKeyboardState([(KeyCode)'P'])));
                break;
            case 8 when Hold(current, "paused", 0.2):
                Sample("race-paused");
                input.Enqueue(InputEvent.Keyboard(InputKeyboardState.Empty));
                Click(275, 186);
                break;
            case 9 when Hold(current, "race", 0.2):
                Sample("race-resumed");
                input.Enqueue(InputEvent.Keyboard(new InputKeyboardState([(KeyCode)'P'])));
                break;
            case 10 when Hold(current, "paused", 0.2):
                input.Enqueue(InputEvent.Keyboard(InputKeyboardState.Empty));
                Click(275, 226);
                break;
            case 11 when Hold(current, "title", 3):
                Sample("menu-return");
                if (requireRelease)
                    VerifyRelease();
                break;
            case 12 when Hold(current, "title", 1):
                // Leave a stable window for the external WDDM sampler before disposal.
                Completed = true;
                app.RequestExit();
                break;
            default:
                return;
        }
        step++;
        entered = false;
    }

    private bool Hold(string actual, string expected, double seconds)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            entered = false;
            return false;
        }
        if (!entered)
        {
            enteredStep = timer.Elapsed;
            entered = true;
        }
        return timer.Elapsed - enteredStep >= TimeSpan.FromSeconds(seconds);
    }

    private void Click(int x, int y)
    {
        ScreenScales scale = app.Render.ScreenScales;
        var point = new InputPoint(x * scale.ScaleRatioX + scale.TranslationX, y * scale.ScaleRatioY + scale.TranslationY);
        input.Enqueue(InputEvent.Mouse(new InputMouseState(point, InputButtonState.Pressed, InputButtonState.Released, 0)));
        input.Enqueue(InputEvent.Mouse(new InputMouseState(point, InputButtonState.Released, InputButtonState.Released, 0)));
    }

    private void Sample(string stage)
    {
        int imageEntries = 0;
        int imageLeases = 0;
        int atlasLeases = 0;
        long atlasBytes = 0;
        var pages = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (object entry in ((IDictionary)Entries.GetValue(app.Resources)!).Values)
        {
            var descriptor = (ResourceDescriptor)Descriptor.GetValue(entry)!;
            int leases = (int)LeaseCount.GetValue(entry)!;
            if (leases == 0 || descriptor.Id.Package != AssetBank.PackageName || descriptor.Type != "wind.image")
                continue;

            imageEntries++;
            imageLeases += leases;
            if (descriptor.Id.Name.StartsWith("SpriteAtlasPage", StringComparison.Ordinal) &&
                Asset.GetValue(entry) is Image texture)
            {
                pages.Add(descriptor.Id.Name, (long)LoadOrder.GetValue(entry)!);
                atlasLeases += leases;
                atlasBytes += (long)texture.TextureWidth * texture.TextureHeight * 4;
            }
        }
        var bank = (AssetBank?)Bank.GetValue(app);
        var sprites = bank is not null
            ? ((IDictionary)Images.GetValue(bank)!).Keys.Cast<string>().ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        long cpuSpriteBytes = bank is not null ? 4L * (int)OwnedSpritePixels.GetValue(bank)! : 0;
        long cpuAtlasBytes = bank is not null ? 4L * (int)ReadbackPixels.GetValue(bank)! : 0;
        int retiredSprites = previousSpriteIds.Except(sprites).Count();
        int retiredPages = previousPages.Count(pair => !pages.TryGetValue(pair.Key, out long order) || order != pair.Value);
        spriteIds.Add(stage, sprites);
        pageOrders.Add(stage, pages);
        previousSpriteIds = sprites;
        previousPages = pages;
        (ulong? local, ulong? nonLocal) = DxgiUsage.Read(native);
        var result = new ResidencySample(stage, DateTimeOffset.UtcNow, timer.Elapsed.TotalSeconds,
            sprites.Count, imageEntries, imageLeases, atlasLeases, pages.Keys.ToArray(), atlasBytes, local, nonLocal,
            cpuSpriteBytes, cpuAtlasBytes, retiredSprites, retiredPages);
        Console.WriteLine(JsonSerializer.Serialize(result));
    }

    private void VerifyRelease()
    {
        var paused = pageOrders["race-paused"];
        var resumed = pageOrders["race-resumed"];
        var returned = pageOrders["menu-return"];
        if (!spriteIds["race-resumed"].Except(spriteIds["menu-return"]).Any() ||
            !resumed.Keys.Except(returned.Keys).Any())
            throw new InvalidOperationException("Returning to the menu did not release any race sprites or atlas pages.");
        if (paused.Any(pair => !resumed.TryGetValue(pair.Key, out long order) || order != pair.Value))
            throw new InvalidOperationException("A quick race pause and resume reloaded a resident atlas page.");
        if (!spriteIds["intro-nitrome"].Except(spriteIds["menu-title"]).Any() ||
            !pageOrders["intro-nitrome"].Keys.Except(pageOrders["menu-title"].Keys).Any())
            throw new InvalidOperationException("The title menu did not release any intro sprites or atlas pages.");
    }

    public InputGamePadState GetGamePadState() => default;
    public InputKeyboardState GetKeyboardState() => InputKeyboardState.Empty;
    public InputMouseState GetMouseState() => default;
    public IReadOnlyList<InputTouch> GetTouchState() => [];
    public void SetTouchDisplaySize(int width, int height) { }
}

internal sealed record ResidencySample(string Stage, DateTimeOffset Utc, double ElapsedSeconds, int SpriteLeases,
    int WindImageEntries, int WindImageLeases, int WindAtlasLeases, IReadOnlyList<string> AtlasPages,
    long AtlasRgbaBytes, ulong? DxgiLocalBytes, ulong? DxgiNonLocalBytes,
    long CpuOwnedSpriteBytes, long CpuCachedAtlasBytes,
    int RetiredSpriteLeasesSincePreviousSample, int RetiredAtlasPagesSincePreviousSample);

