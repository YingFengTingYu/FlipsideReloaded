using Flipside.Network;
using WindEngine.App;
using WindEngine.Input;

namespace Flipside.Client;

// Test-only player two. Only the steering source is scripted. Race loading, WebSocket
// traffic, confirmed inputs, correction checks, results and disconnect all use the app.
public sealed partial class FlipsideApp
{
    private readonly byte[] onlineInputs = LoadOnlineInputs();
    private int onlineFrames, onlineWins, onlineResultsDrawn;
    private LockstepClient? lastConnection;
    public bool OnlineTestComplete { get; private set; }

    public sealed class RecordedPad : IInputSource
    {
        public int? MaximumTouchCount => 0;
        public InputKeyboardState GetKeyboardState() => InputKeyboardState.Empty;
        public InputMouseState GetMouseState() => default;
        public IReadOnlyList<InputTouch> GetTouchState() => [];
        public InputGamePadFrame GetGamePads() => Application.Current is FlipsideApp game ? game.SampleRecording() : default;
    }

    private InputGamePadFrame SampleRecording()
    {
        if (connection is not { } active)
        {
            if (screen == "online" && pendingConnection is null)
                CheckDisconnect(lastConnection?.ErrorCode ?? LockstepErrorCode.ConnectFailed);
            return default;
        }
        lastConnection = active;
        CheckOnlineResult();
        int tick = active.NextReplayTick;
        if (active.State is not (LockstepState.WaitingForReady or LockstepState.Racing) || tick >= onlineInputs.Length / 2)
            return default;
        byte input = onlineInputs[tick * 2 + 1];
        InputGamePadButtons buttons = 0;
        if ((input & 1) != 0) buttons |= InputGamePadButtons.DPadLeft;
        if ((input & 2) != 0) buttons |= InputGamePadButtons.DPadRight;
        if ((input & 4) != 0) buttons |= InputGamePadButtons.A;
        return new(new InputGamePadState(1, buttons, default) { Type = InputGamePadType.PlayStation });
    }

    private static byte[] LoadOnlineInputs()
    {
        using var stream = typeof(FlipsideApp).Assembly.GetManifestResourceStream("track1-dual.inputs")
            ?? throw new InvalidDataException("No input recording.");
        byte[] inputs = new byte[5320];
        stream.ReadExactly(inputs);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Unexpected recording length.");
        return inputs;
    }

    private void CheckOnlineFrame(LockstepClient active, ConfirmedFrame frame)
    {
        int tick = onlineFrames++;
        if (tick == 0)
        {
            if (active.LocalSeat != 1 || active.Setup != new RaceSetup(37, 0, 3))
                throw new InvalidDataException("Wrong seat or race rules.");
            onlineResultsDrawn = 0;
            Console.WriteLine($"[GUEST] round={onlineWins + 1} seat={active.LocalSeat} track=1 seed=37 laps=3");
        }
        if (frame.Tick != tick || frame.PlayerOneInput != onlineInputs[tick * 2] ||
            frame.PlayerTwoInput != onlineInputs[tick * 2 + 1] || race!.Frame != onlineFrames ||
            race.Finished != (onlineFrames == 2660))
            throw new InvalidDataException($"Unexpected relay frame or race progress at {tick}.");
        if (onlineFrames % LockstepClient.TickRate == 0)
            Console.WriteLine($"[GUEST] checkpoint {onlineWins + 1} {onlineFrames} {race.Checksum():X8}");
    }

    private void CheckOnlineResult()
    {
        if (screen is not ("p1win" or "p2win") || ++onlineResultsDrawn != 3) return;
        if (screen != "p1win" || onlineFrames != 2660 ||
            race is not { Winner: 0, LevelScore: 1331 } || race.Checksum() != 0x239D3D68 ||
            onlineScore != new RoomScore(onlineWins + 1, 0) || connection?.State != LockstepState.Finished)
            throw new InvalidDataException("Online result differs from the reference or the relay.");
        onlineWins++;
        Console.WriteLine($"[GUEST] finish={onlineFrames} hash=239D3D68 wins={onlineWins}-0 heap={GC.GetTotalMemory(true)}");
        onlineFrames = 0;
        QueueAction("online-rematch");
    }

    private void CheckDisconnect(LockstepErrorCode reason)
    {
        if (reason != LockstepErrorCode.PeerLeft || onlineWins == 0 || onlineFrames != 50 || screen != "online" ||
            !lobby.IsVisible || connection is not null || race is not null || onlineScore != default)
            throw new InvalidOperationException($"Unexpected disconnect {reason} after {onlineWins} rounds, {onlineFrames} frames.");
        Console.WriteLine($"[GUEST] PASS rounds={onlineWins} rematchFrames={onlineFrames} disconnect={reason} returned=lobby");
        OnlineTestComplete = true;
        RequestExit();
    }
}
