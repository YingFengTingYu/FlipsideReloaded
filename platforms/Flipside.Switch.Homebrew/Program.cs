using WindEngine.Graphics.Rendering;
using Flipside.Client;
using WindEngine;
using WindEngine.Platforms.Switch.Homebrew;

internal static class Program
{
#if FLIPSIDE_SWITCH_DEKO3D
    private const GraphicsBackend Backend = GraphicsBackend.Deko3d;
#else
    private const GraphicsBackend Backend = GraphicsBackend.OpenGL;
#endif
#if FLIPSIDE_SWITCH_DEVICE_TEST
    private const string Storage = Backend == GraphicsBackend.Deko3d ? "/switch/Flipside-DK-FX" : "/switch/Flipside-GL-FX";
    private static readonly System.Diagnostics.Stopwatch Timer = System.Diagnostics.Stopwatch.StartNew();

    // Close the file after each checkpoint so a driver failure leaves evidence.
    private static void TraceReplay(string message)
    {
        Console.Error.WriteLine(message);
        File.AppendAllText(Storage + "/replay.log", $"{Timer.ElapsedMilliseconds}ms {message}\n");
    }
#else
    private const string Storage = "/switch/Flipside";
#endif

    private static int Main(string[] args)
    {
        try
        {
#if FLIPSIDE_SWITCH_DEVICE_TEST
            Directory.CreateDirectory(Storage);
            TraceReplay($"BEGIN backend={Backend} gpuEffects=requested seed=37 track=1 players=2");
#endif
            var output = SwitchOutput.Resolve(args, Storage);
            var options = new SwitchHostOptions("sdmc:" + Storage)
            {
                LogicalWidth = FlipsideApp.Width,
                LogicalHeight = FlipsideApp.Height,
                OutputWidth = output.Width,
                OutputHeight = output.Height,
                GraphicsBackend = Backend,
                SaveMode = SwitchSaveMode.DevelopmentSd
            };
            // The Eden replay uses sprite sampling unless GPU effects are explicitly requested.
#if NET11_0_OR_GREATER && !FLIPSIDE_SWITCH_GPU_EFFECTS
            const bool gpuEffects = false;
#else
            const bool gpuEffects = true;
#endif
            using (var host = new SwitchHost(services => new FlipsideApp(services)
            {
                EnableRaceGpuEffects = gpuEffects,
#if FLIPSIDE_SWITCH_DEVICE_TEST
                ReplayTrace = TraceReplay,
#endif
            }, options))
            {
#if FLIPSIDE_SWITCH_DEVICE_TEST
                TraceReplay("host.ready");
#endif
                host.Run();
            }
#if FLIPSIDE_SWITCH_DEVICE_TEST
            TraceReplay("host.disposed");
#endif
            return 0;
        }
        catch (Exception error)
        {
#if FLIPSIDE_SWITCH_DEVICE_TEST
            try { TraceReplay($"ERROR {error}"); }
            catch { Console.Error.WriteLine(error); }
#else
            Console.Error.WriteLine(error);
#endif
            return 1;
        }
    }
}
