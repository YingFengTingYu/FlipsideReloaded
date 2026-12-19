using Flipside.Client;
using WindEngine.Graphics.Gnm;
using WindEngine.Graphics.Rendering;
using WindEngine.Platforms.PS4;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            int frameLimit = 0;
            if (args.Length != 0 && (args.Length != 2 || args[0] != "--frames" ||
                !int.TryParse(args[1], out frameLimit) || frameLimit <= 0))
            {
                Console.Error.WriteLine("Usage: Flipside.PS4 [--frames N]");
                return 2;
            }
            int frames = 0;
            var options = new PS4HostOptions
            {
                LogicalWidth = FlipsideApp.Width,
                LogicalHeight = FlipsideApp.Height,
                GraphicsBackend = GraphicsBackend.Gnm,
                StorageDirectory = "/data/Flipside",
#if FLIPSIDE_PS4_REPLAY
                MuteAudio = true,
#else
                MuteAudio = frameLimit > 0,
#endif
#if FLIPSIDE_PS4_READBACK
                BeforePresent = graphics =>
                {
                    frames++;
                    Capture(graphics);
                },
#else
                BeforePresent = frameLimit > 0 ? _ => frames++ : null,
#endif
            };
            using (var host = new PS4Host(services => new FlipsideApp(services)
            {
                ShowTouchControls = false,
                FrameLimit = frameLimit,
#if FLIPSIDE_PS4_GNM_EFFECTS
                RequireRaceGpuEffects = true,
#else
                EnableRaceGpuEffects = false,
#endif
#if FLIPSIDE_PS4_READBACK
                ReplayTrace = TraceReplay,
#endif
            }, options))
            {
                Console.WriteLine($"[PS4] ready {host.Graphics.BackBufferWidth}x{host.Graphics.BackBufferHeight}");
                host.Run();
#if FLIPSIDE_PS4_REPLAY
                Console.WriteLine($"[PS4] audio submitted={host.AudioFramesSubmitted} mixed={host.NonSilentAudioFrames}");
#endif
            }
            Console.WriteLine("[PS4] host disposed");
            if (frameLimit > 0)
            {
                Console.WriteLine($"[PS4] frames={frames}");
                if (frames != frameLimit) return 3;
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"[PS4] {error}");
            return 1;
        }
    }

#if FLIPSIDE_PS4_READBACK
    private static string? capture;
    private static bool titleCaptured;
    private static int delay;

    private static void TraceReplay(string message)
    {
        Console.Error.WriteLine(message);
        if (!titleCaptured && message.StartsWith("[REPLAY] draw=title ", StringComparison.Ordinal))
        {
            titleCaptured = true;
            capture = "title";
            delay = 6;
        }
        if (message.StartsWith("[REPLAY] tick=250 ", StringComparison.Ordinal))
        {
            capture = "race";
            delay = 0;
        }
    }

    private static void Capture(GnmGraphicsDriver graphics)
    {
        if (capture is null || delay-- > 0) return;
        int[] pixels = new int[graphics.BackBufferWidth * graphics.BackBufferHeight];
        graphics.ReadBackBuffer(pixels);
        using var output = File.Create($"/temp/flipside-{capture}.rgba");
        output.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixels.AsSpan()));
        Console.WriteLine($"[PS4] captured {capture} pixels={pixels.Length}");
        capture = null;
    }
#endif
}
