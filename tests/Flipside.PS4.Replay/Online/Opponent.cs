using System.Diagnostics;
using Flipside.Client;
using Flipside.Game;
using Flipside.Network;
using Flipside.Server;
using Microsoft.AspNetCore.Builder;
using WindEngine;
using WindEngine.App.Storage;

TrackContent.LoadInstalled();
await Opponent.Run(args);

// A Windows player and the production relay. The guest is either the real PS4
// game or, for a reference run, the same FlipsideApp driven by the desktop host.
internal static class Opponent
{
    private const string Room = "PS4-check";

    public static async Task Run(string[] args)
    {
        if (args.Length is < 1 or > 2 || !int.TryParse(args[0], out int rounds) || rounds is < 0 or > 12 ||
            rounds == 0 && args.Length != 2)
            throw new ArgumentException("Usage: Flipside.PS4.Opponent rounds [ready-file]. Use zero for a normal PS4 host.");
        CheckOptions();
        byte[] inputs = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "track1-dual.inputs"));
        await using var relay = RelayApplication.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"]);
        int upgraded = 0;
        var connecting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        relay.Use(async (context, next) =>
        {
            if (context.Request.Path == "/race") connecting.TrySetResult();
            await next();
            if (context.Request.Path == "/race" && context.Response.StatusCode == 101)
                Interlocked.Increment(ref upgraded);
        });
        await relay.StartAsync();
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(4 + rounds * 8));
        try
        {
            var endpoint = new UriBuilder(relay.Urls.Single()) { Scheme = "ws", Path = "/race" }.Uri;
            if (endpoint.Host != "127.0.0.1") throw new InvalidOperationException("Use a loopback server.");
            if (rounds == 0)
            {
                PublishEndpoint();
                await connecting.Task.WaitAsync(stop.Token);
                await Task.Delay(250, stop.Token); // Wait for the host's room packet after HTTP upgrade.
                await JoinNormalPlayer(endpoint, args[1], stop.Token);
                VerifyUpgrades();
                return;
            }
            using var host = LockstepClient.Connect(endpoint, Room, new RaceSetup(37, 0, 3));
            Task? desktop = null;
            WaitFor(LockstepState.WaitingForOpponent);
            PublishEndpoint();
#if FLIPSIDE_PS4_ONLINE_TEST
            if (args.Length == 1) desktop = Task.Run(() => PlayDesktop(endpoint, stop.Token));
#else
            if (args.Length == 1) throw new ArgumentException("Supply a ready file or enable FlipsidePS4OnlineTest.");
#endif
            for (int round = 1; round <= rounds + 1; round++)
            {
                WaitFor(LockstepState.PreparingRace);
                if (host.LocalSeat != 0 || host.Setup != new RaceSetup(37, 0, 3))
                    throw new InvalidDataException("Unexpected host seat or setup.");
                using var race = new RaceSession(1, true, 37, laps: 3);
                if (!host.TrySendReady()) throw new InvalidOperationException("Cannot report ready.");
                WaitFor(LockstepState.Racing);
                int limit = round <= rounds ? 2660 : 50;
                int sent = 0;
                var timer = Stopwatch.StartNew();
                while (race.Frame < limit)
                {
                    CheckHealth();
                    while (sent < limit && sent - race.Frame < 2 && host.TrySendInput(inputs[2 * sent]))
                        sent++;
                    while (host.TryReadFrame(out var frame))
                    {
                        if (frame.Tick != race.Frame || frame.PlayerOneInput != inputs[2 * frame.Tick] ||
                            frame.PlayerTwoInput != inputs[2 * frame.Tick + 1])
                            throw new InvalidDataException($"Invalid host input at tick {race.Frame}.");
                        race.Tick(frame.PlayerOneInput, frame.PlayerTwoInput);
                        if (race.Finished != (race.Frame == 2660)) throw new InvalidDataException("Unexpected finish.");
                        if (race.Frame % LockstepClient.TickRate == 0)
                        {
                            uint hash = race.Checksum();
                            if (!host.TrySendChecksum(frame.Tick, hash)) throw new InvalidOperationException("Cannot report hash.");
                            Console.WriteLine($"[HOST] checkpoint {round} {race.Frame} {hash:X8}");
                        }
                    }
                    Thread.Sleep(2);
                }
                if (round > rounds)
                {
                    // Leave two beats of the recording in the rematch, then close the
                    // real socket. Give player two time to drain both confirmations.
                    await Task.Delay(1000, stop.Token);
                    CheckHealth();
                    host.Dispose();
                    Console.WriteLine($"[HOST] disconnected after {race.Frame} rematch frames");
                    break;
                }
                if (race.Winner != 0 || race.LevelScore != 1331 || race.Checksum() != 0x239D3D68 ||
                    !host.TrySendResult(race.Frame - 1, race.Checksum(), race.Winner))
                    throw new InvalidDataException("Unexpected finish or final report.");
                WaitFor(LockstepState.Finished);
                if (host.Score != new RoomScore(round, 0) || !host.TrySendRematch())
                    throw new InvalidDataException("The relay did not confirm matching results.");
                Console.WriteLine($"[HOST] finish={race.Frame} hash={race.Checksum():X8} wins={round}-0 ms={timer.ElapsedMilliseconds}");
            }
            if (desktop is not null) await desktop;
            VerifyUpgrades();

            void PublishEndpoint()
            {
                Console.WriteLine($"[RELAY] ready {endpoint} room={Room}");
                if (args.Length == 1) return;
                File.WriteAllText(args[1] + ".tmp", endpoint.AbsoluteUri);
                File.Move(args[1] + ".tmp", args[1]);
            }

            void VerifyUpgrades()
            {
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref upgraded) == 2, TimeSpan.FromSeconds(10)))
                    throw new InvalidDataException($"Expected two HTTP 101 responses, saw {upgraded}.");
                Console.WriteLine($"[RELAY] PASS upgrades={upgraded} rounds={rounds}");
            }

            void CheckHealth()
            {
                stop.Token.ThrowIfCancellationRequested();
                if (desktop?.IsFaulted == true) desktop.GetAwaiter().GetResult();
                if (host.State == LockstepState.Closed) throw new InvalidOperationException($"Host closed: {host.Error}");
            }

            void WaitFor(LockstepState state)
            {
                while (host.State != state)
                {
                    CheckHealth();
                    Thread.Sleep(5);
                }
            }
        }
        finally
        {
            stop.Cancel();
            await relay.StopAsync();
        }
    }

    private static async Task JoinNormalPlayer(Uri endpoint, string ready, CancellationToken token)
    {
        using var guest = LockstepClient.Connect(endpoint, Room);
        WaitFor(LockstepState.PreparingRace);
        if (guest.LocalSeat != 1 || guest.Setup is not { Track: 1, Laps: 3 })
            throw new InvalidDataException("The regular player did not host track 2.");
        using var race = new RaceSession(2, true, guest.Setup.Seed, laps: 3);
        if (!guest.TrySendReady()) throw new InvalidOperationException("Cannot begin the host check.");
        WaitFor(LockstepState.Racing);
        File.WriteAllText(ready + ".race", "racing");
        int sent = 0, left = 0, right = 0, jump = 0;
        // Exceed the eight-checkpoint relay window. Progress requires matching hashes.
        const int limit = 250;
        while (race.Frame < limit)
        {
            CheckGuest();
            while (sent < limit && sent - race.Frame < 2 && guest.TrySendInput(2)) sent++;
            while (guest.TryReadFrame(out var frame))
            {
                if (frame.Tick != race.Frame || frame.PlayerTwoInput != 2)
                    throw new InvalidDataException("Unexpected opponent frame.");
                if ((frame.PlayerOneInput & 1) != 0) left++;
                if ((frame.PlayerOneInput & 2) != 0) right++;
                if ((frame.PlayerOneInput & 4) != 0) jump++;
                race.Tick(frame.PlayerOneInput, frame.PlayerTwoInput);
                if (race.Frame % LockstepClient.TickRate == 0 && !guest.TrySendChecksum(frame.Tick, race.Checksum()))
                    throw new InvalidOperationException("Cannot report live guest checksum.");
            }
            Thread.Sleep(2);
        }
        await Task.Delay(500, token);
        CheckGuest();
        Console.WriteLine($"[PLAYER] track=2 frames={race.Frame} left={left} right={right} jump={jump}");
        if (left == 0 || right == 0 || jump == 0)
            throw new InvalidDataException("Not all three PS4 controller actions reached the relay.");

        void CheckGuest()
        {
            token.ThrowIfCancellationRequested();
            if (guest.State == LockstepState.Closed) throw new InvalidOperationException($"Guest closed: {guest.Error}");
        }

        void WaitFor(LockstepState state)
        {
            while (guest.State != state)
            {
                CheckGuest();
                Thread.Sleep(5);
            }
        }
    }

#if FLIPSIDE_PS4_ONLINE_TEST
    private static void PlayDesktop(Uri endpoint, CancellationToken token)
    {
        if (!LaunchOptions.TryParse(["--join", endpoint.AbsoluteUri, Room], out var launch))
            throw new InvalidOperationException("PS4 launch parser rejected test arguments.");
        var storage = GameStorage.InDirectory(Path.Combine(AppContext.BaseDirectory, "desktop-data"));
        var driver = new HeadlessGraphicsDriver(new TestDisplay(550, 400));
        using var app = new FlipsideApp(new(driver, new FlipsideApp.RecordedPad(), new UserDataRegistry(storage.UserData), _ => { })
        {
            Storage = storage,
        }) { StartOnline = launch.Online, UseGamepadRoomCodes = true, ShowTouchControls = false, EnableRaceGpuEffects = false };
        app.Resize(550, 400, 550, 400);
        app.Initialize();
        while (!app.OnlineTestComplete)
        {
            token.ThrowIfCancellationRequested();
            app.Tick(TimeSpan.FromMilliseconds(40));
            Thread.Sleep(10);
        }
    }
#endif

    private static void CheckOptions()
    {
        const string url = "ws://127.0.0.1:5088/race";
        if (!LaunchOptions.TryParse([], out _) || !LaunchOptions.TryParse(["--frames", "180"], out var timed) ||
            timed.FrameLimit != 180 || !LaunchOptions.TryParse(["--host", url, Room, "15"], out var last) ||
            last.Online?.HostTrack != 14 || !LaunchOptions.TryParse(["--host", url, Room, "0"], out var title) ||
            title.Online?.HostTrack != 15 || !LaunchOptions.TryParse(["--host", url, Room], out var first) ||
            first.Online?.HostTrack != 0 || !LaunchOptions.TryParse(["--join", url, Room], out var guest) ||
            guest.Online is not { HostTrack: null, RoomCode: Room } ||
            !LaunchOptions.TryParse(["--ime"], out var software) || !software.Ime ||
            !LaunchOptions.TryParse(["--1080p", "--hid", "--savedata", "--touchpad", "--frames", "1200", "--host", url, Room], out var full) ||
            full is not { FullHd: true, Hid: true, Touchpad: true, SaveData: true, FrameLimit: 1200, Online.HostTrack: 0 })
            throw new InvalidOperationException("A supported PS4 launch option was rejected.");
        string[][] invalid =
        [
            ["--frames", "0"], ["--join", url, ""], ["--join", url, "room with spaces"],
            ["--join", url, Room, "1"], ["--host", url, Room, "-1"], ["--host", url, Room, "16"],
            ["--join", "http://127.0.0.1/race", Room], ["--join", "wss://127.0.0.1/race", Room],
            ["--host", "ws://name@127.0.0.1/race", Room], ["--join", url + "#fragment", Room],
            ["--1080p", "--1080p"], ["--frames", "1", "--frames", "2"], ["--hid", "--unknown"],
            ["--ime", "--hid"], ["--hid", "--ime"],
        ];
        if (invalid.Any(args => LaunchOptions.TryParse(args, out _)))
            throw new InvalidOperationException("An invalid PS4 launch option was accepted.");
        Console.WriteLine($"[DESKTOP] PASS launch arguments valid=8 invalid={invalid.Length}");
    }
}
