using Flipside.Client;
using System.Security.Cryptography;
using WindEngine.Generated;
using WindEngine.Graphics.Gnm;
using WindEngine.Graphics.Rendering;
using WindEngine.Platforms.PS4.Homebrew;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (!LaunchOptions.TryParse(args, out var launch))
            {
                Console.Error.WriteLine(LaunchOptions.Usage);
                return 2;
            }
            int frameLimit = launch.FrameLimit;
            if (launch.Online.HasValue)
            {
                // ClientWebSocket needs entropy for the handshake and masking keys.
                try { RandomNumberGenerator.Fill(stackalloc byte[1]); }
                catch (PlatformNotSupportedException)
                {
                    Console.Error.WriteLine("[PS4] Online races need secure randomness. For a trusted local shadPS4 test, use run-shadps4.ps1 -HostEntropy.");
                    return 4;
                }
            }
#if FLIPSIDE_PS4_ONLINE_TEST
            if (launch.Online is not { HostTrack: null, Endpoint.Host: "127.0.0.1" })
                throw new ArgumentException("Online test builds must join a local relay on 127.0.0.1.");
#endif
            int frames = 0;
            var options = new PS4HostOptions
            {
                LogicalWidth = FlipsideApp.Width,
                LogicalHeight = FlipsideApp.Height,
                OutputWidth = launch.FullHd ? 1920 : 1280,
                OutputHeight = launch.FullHd ? 1080 : 720,
                GraphicsBackend = GraphicsBackend.Gnm,
                StorageDirectory = "/data/" + AppInfo.Id,
                // The system slot only allows ASCII letters, digits, hyphens and underscores.
                SaveDataSlot = launch.SaveData ? AppInfo.Id.Replace('.', '_') : null,
                EnableKeyboard = launch.Hid,
                EnableMouse = launch.Hid,
                EnableSoftwareKeyboard = launch.Ime,
                MapTouchpadToScreen = launch.Touchpad,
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
            using (var host = new PS4Host(services => new FlipsideApp(
#if FLIPSIDE_PS4_ONLINE_TEST
                services with { Input = new FlipsideApp.RecordedPad() },
#else
                services,
#endif
                AppInfo.DisplayVersion)
            {
                ShowTouchControls = launch.Touchpad,
                FrameLimit = frameLimit,
                StartOnline = launch.Online,
                UseGamepadRoomCodes = true,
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
