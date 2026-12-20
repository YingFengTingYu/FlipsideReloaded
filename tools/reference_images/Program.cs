using WindEngine.App;
using WindEngine.Graphics.Direct3D11;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Flipside.Client.Presentation;
using Flipside.Game;
using StbImageWriteSharp;
using WindEngine;
using WindEngine.Resources;
using WindEngine.Platforms.Windows;

if (args.Length != 1)
    throw new ArgumentException("Capture expects the replay request JSON path.");
var request = JsonSerializer.Deserialize<CaptureRequest>(File.ReadAllText(args[0]))
    ?? throw new InvalidDataException("The replay request is empty.");
Directory.CreateDirectory(request.Output);
using var host = new WindowsHost(new WindowOptions("Flipside visual reference",
    request.Profile)
{
    Width = 550,
    Height = 400,
    Backend = GraphicsBackend.Direct3D11,
    EnableAudio = false
});
host.Run(services => new CaptureApp(services, request));

internal sealed record CaptureRequest(string Output, string Profile, uint Seed, CaptureTrack[] Tracks);
internal sealed record CaptureTrack(int Track, string Inputs, int Laps, int[] Frames);

internal sealed class CaptureApp(AppHostServices services, CaptureRequest request) : Application(services)
{
    private const int Width = RaceRenderer.Width;
    private const int Height = RaceRenderer.Height;
    private static readonly Type ViewportType = typeof(RaceRenderer).Assembly.GetType("Flipside.Client.Presentation.GameViewport", true)!;
    private static readonly object OriginalViewport = ViewportType.GetProperty("Original")!.GetValue(null)!;
    private static readonly MethodInfo DrawOriginal = typeof(RaceRenderer).GetMethod("Draw",
        BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(DrawingContext), typeof(RaceSession), ViewportType, typeof(float)], null)!;

    protected override void OnInitialize()
    {
        if (Render.GraphicsDriver is not D3D11GraphicsDriver hardware)
            throw new InvalidOperationException("The screenshot host did not create a native D3D11 device.");

        using var assets = AssetBank.Open(Resources);
        TrackContent.Load(Resources);
        using var renderer = new RaceRenderer(assets);
        foreach (CaptureTrack track in request.Tracks)
        {
            byte[] inputs = File.ReadAllBytes(track.Inputs);
            var snapshots = new List<object>();
            using var race = new RaceSession(track.Track, multiplayer: true, request.Seed, laps: track.Laps);
            int last = track.Frames.Max();
            if (last > inputs.Length / 2)
                throw new InvalidDataException($"Track {track.Track} has no input for tick {last}.");
            while (race.Frame <= last)
            {
                if (track.Frames.Contains(race.Frame))
                {
                    Save(renderer, race, $"track{track.Track:D2}-tick{race.Frame:D4}-csharp.png");
                    var positions = new double[2][];
                    for (int seat = 0; seat < 2; seat++)
                    {
                        var (x, y, angle, _, _) = race.InspectCar(seat);
                        positions[seat] = [x, y, angle];
                    }
                    int index = 2 * (race.Frame - 1);
                    int mask = index < 0 ? 0 : inputs[index] | inputs[index + 1] << 3;
                    snapshots.Add(new { frame = race.Frame, mask, positions });
                }
                if (race.Frame == last)
                    break;
                if (race.Finished)
                    throw new InvalidDataException($"Track {track.Track} ended before tick {last}.");
                int next = race.Frame * 2;
                race.Tick(inputs[next], inputs[next + 1]);
                race.DrainAudio(static _ => { });
            }
            using var level = Resources.Get<BinaryResource>(new ResourceId("flipside", $"Level{track.Track:D2}")).Load();
            var report = new
            {
                runtime = $"WindEngine D3D11 {hardware.SelectedFeatureLevel}",
                track = track.Track,
                seed = request.Seed,
                laps = track.Laps,
                gpuEffects = renderer.UsesGpuEffects,
                levelSha256 = Digest(level.Value.Bytes.Span),
                inputsSha256 = Digest(inputs),
                frames = snapshots,
            };
            File.WriteAllText(Path.Combine(request.Output, $"track{track.Track:D2}-csharp.json"), JsonSerializer.Serialize(report));
        }
        RequestExit();
    }

    private void Save(RaceRenderer renderer, RaceSession race, string name)
    {
        var driver = Render.GraphicsDriver;
        using DeviceImage target = driver.CreateRenderTarget(Width, Height);
        DrawingContext graphics = Render.CreateGraphics(target);
        try
        {
            driver.BeginFrame(0, RenderSortMode.Deferred, RenderRasterizerMode.Default, null);
            try
            {
                graphics.Clear(new Color(16, 20, 32));
                DrawOriginal.Invoke(renderer, [graphics, race, OriginalViewport, 1f]);
            }
            finally
            {
                driver.EndFrame();
            }
            var pixels = new int[Width * Height];
            driver.GetImageData(target, pixels);
            using var file = File.Create(Path.Combine(request.Output, name));
            new ImageWriter().WritePng(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(), Width, Height,
                ColorComponents.RedGreenBlueAlpha, file);
        }
        finally
        {
            graphics.PrepareForReuse();
            Render.RenderDevice.BindTargets(RenderTargetBinding.Screen);
        }
    }

    private static string Digest(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    protected override void OnDraw(DrawingContext graphics, double interpolation) { }
}
