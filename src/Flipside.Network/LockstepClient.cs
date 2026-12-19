using System.Net.WebSockets;
using System.Threading.Channels;

namespace Flipside.Network;

/// <summary>A two-seat race connection. Poll state and confirmed inputs from the game loop.</summary>
public sealed class LockstepClient : IDisposable
{
    public const int TickRate = 25;
    public const string DefaultEndpoint = "ws://127.0.0.1:5088/race";
    public const int MaximumRoomLength = Wire.RoomLength;

    private readonly object gate = new();
    private readonly CancellationTokenSource lifetime = new(TimeSpan.FromSeconds(10));
    private readonly Channel<Packet> outgoing = Channel.CreateBounded<Packet>(32);
    private readonly Channel<ConfirmedFrame> confirmed = Channel.CreateBounded<ConfirmedFrame>(Wire.FrameQueueCapacity);
    private LockstepState state;
    private LockstepErrorCode errorCode;
    private int errorTick = -1;
    private int localSeat = -1;
    private RaceSetup setup;
    private int nextInput;
    private int nextConfirmed;
    private int nextChecksum = TickRate - 1;
    private int lastRead = -1;
    private int resultTick = -1;
    private byte resultWinner;
    private RoomScore score;
    private bool rematchRequested;

    private LockstepClient() { }

    public LockstepState State { get { lock (gate) return state; } }
    public string? Error { get { lock (gate) return errorCode == LockstepErrorCode.None ? null : Wire.Describe(errorCode, errorTick); } }
    public LockstepErrorCode ErrorCode { get { lock (gate) return errorCode; } }
    public int ErrorTick { get { lock (gate) return errorTick; } }
    public int LocalSeat { get { lock (gate) return localSeat; } }
#if FLIPSIDE_PS4_ONLINE_TEST
    public int NextReplayTick { get { lock (gate) return nextInput; } }
#endif
    public RoomScore Score { get { lock (gate) return score; } }
    public bool RematchRequested { get { lock (gate) return rematchRequested; } }
    /// <summary>Shared race settings, available from PreparingRace onward.</summary>
    public RaceSetup Setup { get { lock (gate) return setup; } }

    public static bool IsValidRoom(string? room) => Wire.IsValidRoom(room);

    /// <param name="endpoint">The relay WebSocket URL, including its path.</param>
    /// <param name="room">A case-insensitive room code.</param>
    /// <param name="hostSetup">The shared settings when creating a room. Omit to join an existing one.</param>
    public static LockstepClient Connect(Uri endpoint, string room, RaceSetup? hostSetup = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!endpoint.IsAbsoluteUri || (endpoint.Scheme is not ("ws" or "wss")) || endpoint.Fragment.Length != 0)
            throw new ArgumentException("Use a WebSocket URL with a ws:// or wss:// scheme.", nameof(endpoint));
        if (!Wire.IsValidRoom(room))
            throw new ArgumentException("Use 1–24 letters, digits, hyphens, or underscores for the room code.", nameof(room));
        if (hostSetup is { ValidationError: not LockstepErrorCode.None } settings)
            throw new ArgumentOutOfRangeException(nameof(hostSetup), Wire.Describe(settings.ValidationError, -1));

        var client = new LockstepClient();
        _ = client.RunAsync(endpoint, room, hostSetup);
        return client;
    }

    /// <summary>Report that local race initialization is complete. Wait for Racing before sending inputs.</summary>
    public bool TrySendReady()
    {
        lock (gate)
        {
            if (state != LockstepState.PreparingRace || !outgoing.Writer.TryWrite(new(PacketKind.Ready)))
                return false;

            state = LockstepState.WaitingForReady;
            return true;
        }
    }

    /// <summary>Queue an input for the next local tick. Retry when the pending input window has room.</summary>
    public bool TrySendInput(byte input)
    {
        lock (gate)
        {
            if (state != LockstepState.Racing || resultTick >= 0 || nextInput - nextConfirmed >= Wire.InputWindow)
                return false;
            if (!outgoing.Writer.TryWrite(new(PacketKind.Input, nextInput, First: input)))
                return false;

            nextInput++;
            return true;
        }
    }

    /// <summary>Read the next server-confirmed tick with both seat inputs in fixed order.</summary>
    public bool TryReadFrame(out ConfirmedFrame frame)
    {
        lock (gate)
        {
            if (!confirmed.Reader.TryRead(out frame))
                return false;

            lastRead = frame.Tick;
            return true;
        }
    }

    /// <summary>Report the post-step checksum after ticks 24, 49, 74, and each successive second.</summary>
    public bool TrySendChecksum(int tick, uint checksum)
    {
        lock (gate)
        {
            if (state != LockstepState.Racing || resultTick >= 0 || tick != nextChecksum || tick > lastRead)
                return false;
            if (!outgoing.Writer.TryWrite(new(PacketKind.Checksum, tick, checksum)))
                return false;

            nextChecksum += TickRate;
            return true;
        }
    }

    /// <summary>Report the deterministic final tick and stop sampling inputs. Both peers must report.</summary>
    public bool TrySendResult(int tick, uint checksum, int winnerSeat)
    {
        lock (gate)
        {
            if (state != LockstepState.Racing || resultTick >= 0 || tick < 0 || tick > lastRead || tick >= nextChecksum || winnerSeat is not (0 or 1))
                return false;
            if (!outgoing.Writer.TryWrite(new(PacketKind.Result, tick, checksum, First: (byte)winnerSeat)))
                return false;

            resultTick = tick;
            resultWinner = (byte)winnerSeat;
            return true;
        }
    }

    /// <summary>Request another round with the same track and laps. Both players must agree.</summary>
    public bool TrySendRematch()
    {
        lock (gate)
        {
            if (state != LockstepState.Finished || rematchRequested || !outgoing.Writer.TryWrite(new(PacketKind.Rematch)))
                return false;

            rematchRequested = true;
            return true;
        }
    }

    public void Dispose() => Stop();

    private async Task RunAsync(Uri endpoint, string room, RaceSetup? hostSetup)
    {
        try
        {
            // Some AOT platforms report an unavailable transport during construction.
            // The caller polls State, so route that failure through the same close path.
            using var socket = new ClientWebSocket();
            CancellationToken token = lifetime.Token;
            await socket.ConnectAsync(endpoint, token).ConfigureAwait(false);
            byte[] buffer = new byte[Wire.PacketCapacity];
            int length = Wire.WriteHello(buffer, room, hostSetup);
            await socket.SendAsync(buffer.AsMemory(0, length), WebSocketMessageType.Binary, true, token).ConfigureAwait(false);

            Task sending = WriteAsync(socket, token);
            try
            {
                while ((length = await Wire.ReceiveAsync(socket, buffer, token).ConfigureAwait(false)) > 0)
                {
                    if (!Packet.TryRead(buffer.AsSpan(0, length), out Packet packet))
                    {
                        Stop(LockstepErrorCode.InvalidRelayPacket);
                        break;
                    }
                    if (!Handle(packet, hostSetup))
                        break;
                }
            }
            catch (Exception error) when (IsTransportFailure(error))
            {
                TransportFailed(error);
            }
            finally
            {
                Stop(LockstepErrorCode.RelayClosed);
                await sending.ConfigureAwait(false);
            }
        }
        catch (Exception error) when (IsTransportFailure(error))
        {
            TransportFailed(error);
        }
        finally
        {
            lock (gate)
                lifetime.Dispose();
        }
    }

    private async Task WriteAsync(ClientWebSocket socket, CancellationToken token)
    {
        byte[] buffer = new byte[Wire.PacketCapacity];
        try
        {
            while (await outgoing.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                while (outgoing.Reader.TryRead(out Packet packet))
                {
                    int length = packet.Write(buffer);
                    await socket.SendAsync(buffer.AsMemory(0, length), WebSocketMessageType.Binary, true, token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception error) when (IsTransportFailure(error))
        {
            TransportFailed(error);
        }
    }

    private bool Handle(Packet packet, RaceSetup? hostSetup)
    {
        lock (gate)
        {
            if (state == LockstepState.Closed)
                return false;

            switch (packet.Kind)
            {
                case PacketKind.Welcome when state == LockstepState.Connecting:
                    if (packet.Value != Wire.Version)
                        Stop(LockstepErrorCode.VersionMismatch);
                    else if (packet.First == (hostSetup.HasValue ? 0 : 1))
                    {
                        state = LockstepState.WaitingForOpponent;
                        localSeat = packet.First;
                        lifetime.CancelAfter(TimeSpan.FromMinutes(6));
                        return true;
                    }
                    break;

                case PacketKind.Prepare when state == LockstepState.WaitingForOpponent || state == LockstepState.Finished && rematchRequested:
                    RaceSetup? expected = state == LockstepState.Finished ? setup : hostSetup;
                    if (packet.Setup.ValidationError == LockstepErrorCode.None && (!expected.HasValue || packet.Setup == expected.Value))
                    {
                        ResetRound();
                        setup = packet.Setup;
                        state = LockstepState.PreparingRace;
                        lifetime.CancelAfter(TimeSpan.FromMinutes(6));
                        return true;
                    }
                    break;

                case PacketKind.Start when state == LockstepState.WaitingForReady:
                    state = LockstepState.Racing;
                    lifetime.CancelAfter(TimeSpan.FromSeconds(15));
                    return true;

                case PacketKind.Frame when state == LockstepState.Racing:
                    if (packet.Tick != nextConfirmed || packet.Tick >= nextInput)
                        break;
                    if (!confirmed.Writer.TryWrite(new(packet.Tick, packet.First, packet.Second)))
                    {
                        Stop(LockstepErrorCode.FrameQueueFull);
                        return false;
                    }

                    nextConfirmed++;
                    lifetime.CancelAfter(TimeSpan.FromSeconds(15));
                    return true;

                case PacketKind.RoundFinished when state == LockstepState.Racing && resultTick >= 0 && packet.Tick == resultTick:
                    if (packet.Score != score.WithWin(resultWinner))
                        break;
                    score = packet.Score;
                    state = LockstepState.Finished;
                    while (confirmed.Reader.TryRead(out _)) { }
                    lifetime.CancelAfter(TimeSpan.FromMinutes(6));
                    return true;
                case PacketKind.End when packet.First is >= (byte)LockstepErrorCode.PeerLeft and <= (byte)LockstepErrorCode.RematchExpired:
                    Stop((LockstepErrorCode)packet.First, packet.Tick);
                    return false;
            }

            Stop(LockstepErrorCode.InvalidRelayPacket);
            return false;
        }
    }

    private void ResetRound()
    {
        nextInput = 0;
        nextConfirmed = 0;
        nextChecksum = TickRate - 1;
        lastRead = -1;
        resultTick = -1;
        rematchRequested = false;
    }

    private void TransportFailed(Exception exception)
    {
        lock (gate)
        {
#if FLIPSIDE_PS4_ONLINE_TEST
            if (state != LockstepState.Closed)
                Console.Error.WriteLine($"[TRANSPORT] state={state} {exception}");
#endif
            LockstepErrorCode code = exception switch
            {
                InvalidDataException => LockstepErrorCode.InvalidRelayPacket,
                OperationCanceledException when state == LockstepState.Racing => LockstepErrorCode.RaceTimedOut,
                OperationCanceledException when state is LockstepState.PreparingRace or LockstepState.WaitingForReady =>
                    LockstepErrorCode.PreparationTimedOut,
                OperationCanceledException => LockstepErrorCode.RelayTimedOut,
                _ when state == LockstepState.Connecting => LockstepErrorCode.ConnectFailed,
                _ => LockstepErrorCode.RelayClosed,
            };
            Stop(code);
        }
    }

    private static bool IsTransportFailure(Exception error) =>
        error is WebSocketException or HttpRequestException or IOException or InvalidDataException or OperationCanceledException
            or ObjectDisposedException or PlatformNotSupportedException or System.Net.Sockets.SocketException;

    private void Stop(LockstepErrorCode code = LockstepErrorCode.None, int tick = -1)
    {
        lock (gate)
        {
            if (state == LockstepState.Closed)
                return;

            state = LockstepState.Closed;
            errorCode = code;
            errorTick = tick;
            outgoing.Writer.TryComplete();
            confirmed.Writer.TryComplete();
            lifetime.Cancel();
        }
    }
}
