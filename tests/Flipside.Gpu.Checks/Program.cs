using WindEngine.Input;
using WindEngine.App;
using WindEngine.Graphics.Direct3D11;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Rendering;
using System.Diagnostics;
using WindEngine;
using WindEngine.Platforms.Windows;

Trace.Listeners.Add(new ConsoleTraceListener());
GraphicsBackend backend = GraphicsBackend.Direct3D11;
if (args.Length > 0 && args[0].StartsWith("--backend=", StringComparison.OrdinalIgnoreCase))
{
    bool valid = Enum.TryParse(args[0]["--backend=".Length..], ignoreCase: true, out backend);
    if (!valid || backend is not (GraphicsBackend.Direct3D11 or GraphicsBackend.Direct3D12 or GraphicsBackend.OpenGL or GraphicsBackend.Vulkan))
        throw new ArgumentException("Select Direct3D11, Direct3D12, OpenGL, or Vulkan.");
    args = args[1..];
}
bool forceSoftwareEffects = args.Length > 0 && args[0] == "--software-effects";
if (forceSoftwareEffects)
    args = args[1..];
if (args.Length > 1 || args.Length == 1 && args[0].StartsWith("--", StringComparison.Ordinal))
    throw new ArgumentException("Usage: Flipside.Gpu.Checks [--backend=Direct3D11] [--software-effects] [screenshot-directory]");
string? screenshots = args.Length == 0 ? null : Path.GetFullPath(args[0]);
if (screenshots is not null)
    Directory.CreateDirectory(screenshots);

string storage = Path.Combine(Path.GetTempPath(), "Flipside.Gpu.Checks");
using var host = new WindowsHost(new WindowOptions(
    "WindEngine GPU effect check", storage)
{
    Width = 550,
    Height = 400,
    Backend = backend,
    EnableAudio = false
});
host.Run(services =>
{
    var driver = new ReadbackGuard(services.Graphics, disableEffects: forceSoftwareEffects);
    return new VisualChecksApp(services with { Graphics = driver }, services.Graphics, backend, forceSoftwareEffects, screenshots);
});

internal sealed class VisualChecksApp(AppHostServices services, IGraphicsDriver nativeDriver, GraphicsBackend requested,
    bool expectSoftwareEffects, string? screenshots) : Application(services)
{
    protected override void OnInitialize()
    {
        string expected = requested switch
        {
            GraphicsBackend.Direct3D11 => "d3d11",
            GraphicsBackend.Direct3D12 => "d3d12",
            GraphicsBackend.OpenGL => "opengl",
            GraphicsBackend.Vulkan => "vulkan",
            _ => throw new ArgumentOutOfRangeException(nameof(requested)),
        };
        if (Render.RenderDevice.RenderEffectBackend != expected || !nativeDriver.SupportsRenderEffects)
            throw new InvalidOperationException($"The Windows host did not provide an effect-capable {requested} device.");
        string featureLevel = nativeDriver is D3D11GraphicsDriver d3d11 ? $" feature level {d3d11.SelectedFeatureLevel}" : "";
        string effectImplementation = expectSoftwareEffects ? "software effects" : "GPU effects";
        Console.WriteLine($"Testing WindowsHost {requested}{featureLevel} with {effectImplementation}.");

        using var referenceRender = new RenderContext(new ReadbackGuard(TestGraphics.Create(new TestDisplay()), disableEffects: true));
        using var referenceAssets = SceneChecks.Open(referenceRender, allowPackageReads: true);
        using var gpuAssets = SceneChecks.Open(Render, allowPackageReads: expectSoftwareEffects);
        try
        {
            SceneChecks.Run(referenceRender, referenceAssets, Render, gpuAssets, expectSoftwareEffects, screenshots);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            throw;
        }
        RequestExit();
    }

    protected override void OnDraw(DrawingContext graphics, double interpolation) { }
}

internal sealed class TestDisplay : IGraphicsDriverHost
{
    public nint WindowHandle => 0;
    public int BackBufferWidth => 550;
    public int BackBufferHeight => 400;
    public int DisplayWidth => 550;
    public int DisplayHeight => 400;
    public bool IsFullScreen => false;
    public bool IsRenderThread => true;
    public void InvokeOnRenderThread(Action action) => action();
    public T InvokeOnRenderThread<T>(Func<T> action) => action();
    public void SetCursorFromPng(ReadOnlyMemory<byte> bytes, int width, int height, MouseCursorType type) { }
    public void SetPreferredWindowSize(int width, int height) { }
    public void SetFullScreen(bool fullScreen) { }
    public void ToggleFullScreen() { }
}
