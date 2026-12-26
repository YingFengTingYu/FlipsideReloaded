using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;

namespace Flipside.Network;

public readonly record struct RaceSetup(uint Seed, byte Track, byte Laps)
{
    public const int TrackCount = MatchLimits.TrackCount;
    public const int MinimumLaps = MatchLimits.MinimumLaps;
    public const int MaximumLaps = MatchLimits.MaximumLaps;

    // Keep save and wire indices 0–14 assigned to tracks 1–15. The title circuit uses slot 15.
    public static int TrackNumber(int index)
    {
        if ((uint)index >= TrackCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        return index == TrackCount - 1 ? 0 : index + 1;
    }

    public static byte TrackIndex(int number)
    {
        if ((uint)number >= TrackCount)
            throw new ArgumentOutOfRangeException(nameof(number));
        return (byte)(number == 0 ? TrackCount - 1 : number - 1);
    }

    public LockstepErrorCode ValidationError => Track >= TrackCount ? LockstepErrorCode.InvalidTrack
        : Laps is < MinimumLaps or > MaximumLaps ? LockstepErrorCode.InvalidLapCount : LockstepErrorCode.None;
}

public readonly record struct RoomScore(int PlayerOneWins, int PlayerTwoWins)
{
    internal RoomScore WithWin(byte seat) => seat == 0
        ? this with { PlayerOneWins = checked(PlayerOneWins + 1) }
        : this with { PlayerTwoWins = checked(PlayerTwoWins + 1) };
}

public readonly record struct ConfirmedFrame(int Tick, byte PlayerOneInput, byte PlayerTwoInput);

public enum LockstepState
{
    Connecting,
    WaitingForOpponent,
    PreparingRace,
    WaitingForReady,
    Racing,
    Finished,
    Closed,
}

internal enum PacketKind : byte
{
    Host = 1,
    Join,
    Welcome,
    Prepare,
    Input,
    Frame,
    Checksum,
    Result,
    End,
    Ready,
    Start,
    RoundFinished,
    Rematch,
}

public enum LockstepErrorCode : byte
{
    None = 0,
    PeerLeft = 2,
    RoomExists,
    RoomMissing,
    RoomFull,
    VersionMismatch,
    InvalidPacket,
    Stalled,
    OutOfSync,
    ServerFull,
    SlowPeer,
    LobbyExpired,
    ChecksumMissing,
    ResultMissing,
    PreparationExpired,
    InvalidTrack,
    InvalidLapCount,
    RematchExpired,
    InvalidRelayPacket,
    RelayClosed,
    ConnectFailed,
    RaceTimedOut,
    PreparationTimedOut,
    RelayTimedOut,
    FrameQueueFull,
}

// The packet kind determines which fields are sent. RoundFinished uses Value and Extra for the two win counts.
internal readonly record struct Packet(PacketKind Kind, int Tick = 0, uint Value = 0, byte First = 0, byte Second = 0, uint Extra = 0)
{
    internal static Packet End(LockstepErrorCode reason, int tick = -1) => new(PacketKind.End, tick, First: (byte)reason);

    internal RaceSetup Setup => new(Value, First, Second);
    internal RoomScore Score => new((int)Value, (int)Extra);

    internal int Write(Span<byte> target)
    {
        target[0] = (byte)Kind;
        switch (Kind)
        {
            case PacketKind.Welcome:
                BinaryPrimitives.WriteUInt16LittleEndian(target[1..], Wire.Version);
                target[3] = First;
                return 4;
            case PacketKind.Prepare:
                BinaryPrimitives.WriteUInt32LittleEndian(target[1..], Value);
                target[5] = First;
                target[6] = Second;
                return 7;
            case PacketKind.Ready:
            case PacketKind.Start:
            case PacketKind.Rematch:
                return 1;
            case PacketKind.Input:
            case PacketKind.End:
                BinaryPrimitives.WriteInt32LittleEndian(target[1..], Tick);
                target[5] = First;
                return 6;
            case PacketKind.Frame:
                BinaryPrimitives.WriteInt32LittleEndian(target[1..], Tick);
                target[5] = First;
                target[6] = Second;
                return 7;
            case PacketKind.Checksum:
                BinaryPrimitives.WriteInt32LittleEndian(target[1..], Tick);
                BinaryPrimitives.WriteUInt32LittleEndian(target[5..], Value);
                return 9;
            case PacketKind.Result:
                BinaryPrimitives.WriteInt32LittleEndian(target[1..], Tick);
                BinaryPrimitives.WriteUInt32LittleEndian(target[5..], Value);
                target[9] = First;
                return 10;
            case PacketKind.RoundFinished:
                BinaryPrimitives.WriteInt32LittleEndian(target[1..], Tick);
                BinaryPrimitives.WriteUInt32LittleEndian(target[5..], Value);
                BinaryPrimitives.WriteUInt32LittleEndian(target[9..], Extra);
                return 13;
            default:
                throw new InvalidOperationException("Unexpected relay packet.");
        }
    }

    internal static bool TryRead(ReadOnlySpan<byte> source, out Packet packet)
    {
        packet = default;
        if (source.IsEmpty)
            return false;

        var kind = (PacketKind)source[0];
        switch (kind)
        {
            case PacketKind.Welcome when source.Length == 4:
                packet = new(kind, Value: BinaryPrimitives.ReadUInt16LittleEndian(source[1..]), First: source[3]);
                return true;
            case PacketKind.Prepare when source.Length == 7:
                packet = new(kind, Value: BinaryPrimitives.ReadUInt32LittleEndian(source[1..]), First: source[5], Second: source[6]);
                return true;
            case PacketKind.Ready or PacketKind.Start or PacketKind.Rematch when source.Length == 1:
                packet = new(kind);
                return true;
            case PacketKind.Input or PacketKind.End when source.Length == 6:
                packet = new(kind, BinaryPrimitives.ReadInt32LittleEndian(source[1..]), First: source[5]);
                return true;
            case PacketKind.Frame when source.Length == 7:
                packet = new(kind, BinaryPrimitives.ReadInt32LittleEndian(source[1..]), First: source[5], Second: source[6]);
                return true;
            case PacketKind.Checksum when source.Length == 9:
                packet = new(kind, BinaryPrimitives.ReadInt32LittleEndian(source[1..]), BinaryPrimitives.ReadUInt32LittleEndian(source[5..]));
                return true;
            case PacketKind.Result when source.Length == 10 && source[9] <= 1:
                packet = new(kind, BinaryPrimitives.ReadInt32LittleEndian(source[1..]), BinaryPrimitives.ReadUInt32LittleEndian(source[5..]), First: source[9]);
                return true;
            case PacketKind.RoundFinished when source.Length == 13:
                packet = new(kind, BinaryPrimitives.ReadInt32LittleEndian(source[1..]), BinaryPrimitives.ReadUInt32LittleEndian(source[5..]),
                    Extra: BinaryPrimitives.ReadUInt32LittleEndian(source[9..]));
                return true;
            default:
                return false;
        }
    }
}

internal static class Wire
{
    // Bump this version whenever clients change deterministic gameplay or packet semantics.
    internal const ushort Version = 4;
    internal const int RoomLength = 24;
    internal const int PacketCapacity = 3 + 6 + RoomLength;
    internal const int InputWindow = 12;
    internal const int ChecksumWindow = 8;
    internal const int FrameQueueCapacity = 64;

    internal static bool IsValidRoom(string? room)
    {
        if (room is null || room.Length is 0 or > RoomLength)
            return false;
        foreach (char value in room)
        {
            if (value is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_'))
                return false;
        }
        return true;
    }

    internal static int WriteHello(Span<byte> target, string room, RaceSetup? setup)
    {
        target[0] = (byte)(setup.HasValue ? PacketKind.Host : PacketKind.Join);
        BinaryPrimitives.WriteUInt16LittleEndian(target[1..], Version);
        int offset = 3;
        if (setup is { } settings)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target[3..], settings.Seed);
            target[7] = settings.Track;
            target[8] = settings.Laps;
            offset = 9;
        }
        return offset + Encoding.ASCII.GetBytes(room.AsSpan(), target[offset..]);
    }

    internal static LockstepErrorCode? ReadHello(ReadOnlySpan<byte> source, out string room, out RaceSetup? setup)
    {
        room = "";
        setup = null;
        if (source.Length < 4 || (PacketKind)source[0] is not (PacketKind.Host or PacketKind.Join))
            return LockstepErrorCode.InvalidPacket;
        if (BinaryPrimitives.ReadUInt16LittleEndian(source[1..]) != Version)
            return LockstepErrorCode.VersionMismatch;

        int offset = 3;
        if ((PacketKind)source[0] == PacketKind.Host)
        {
            if (source.Length < 10)
                return LockstepErrorCode.InvalidPacket;
            var settings = new RaceSetup(BinaryPrimitives.ReadUInt32LittleEndian(source[3..]), source[7], source[8]);
            if (settings.ValidationError is not LockstepErrorCode.None)
                return settings.ValidationError;
            setup = settings;
            offset = 9;
        }

        room = Encoding.ASCII.GetString(source[offset..]);
        return IsValidRoom(room) ? null : LockstepErrorCode.InvalidPacket;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    internal static async ValueTask<int> ReceiveAsync(WebSocket socket, Memory<byte> buffer, CancellationToken cancellation)
    {
        int length = 0;
        for (int fragment = 0; fragment < 16; fragment++)
        {
            var result = await socket.ReceiveAsync(buffer[length..], cancellation).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
                return 0;
            if (result.MessageType != WebSocketMessageType.Binary)
                break;

            length += result.Count;
            if (result.EndOfMessage && length > 0)
                return length;
            if (length == buffer.Length || result.EndOfMessage)
                break;
        }
        throw new InvalidDataException("Expected one bounded binary relay packet.");
    }

    internal static string Describe(LockstepErrorCode reason, int tick) => reason switch
    {
        LockstepErrorCode.PeerLeft => "The other player left the room.",
        LockstepErrorCode.RoomExists => "That room already exists.",
        LockstepErrorCode.RoomMissing => "That room does not exist.",
        LockstepErrorCode.RoomFull => "That room already has two players.",
        LockstepErrorCode.VersionMismatch => "The relay and game use different protocol versions.",
        LockstepErrorCode.Stalled => $"The race stopped receiving both players' inputs at tick {tick}.",
        LockstepErrorCode.OutOfSync => $"The players' simulations disagreed at tick {tick}.",
        LockstepErrorCode.ServerFull => "The relay is at capacity.",
        LockstepErrorCode.SlowPeer => "A player could not receive race updates quickly enough.",
        LockstepErrorCode.LobbyExpired => "The room closed after waiting for a second player.",
        LockstepErrorCode.ChecksumMissing => $"A player did not verify the simulation at tick {tick}.",
        LockstepErrorCode.ResultMissing => $"A player did not verify the race result at tick {tick}.",
        LockstepErrorCode.PreparationExpired => "The room closed before both players finished loading the race.",
        LockstepErrorCode.InvalidTrack => $"Choose one of the {RaceSetup.TrackCount} race tracks.",
        LockstepErrorCode.InvalidLapCount => $"Choose between {RaceSetup.MinimumLaps} and {RaceSetup.MaximumLaps} laps.",
        LockstepErrorCode.RematchExpired => "The room closed while waiting for a rematch.",
        LockstepErrorCode.InvalidRelayPacket => "The relay sent an invalid or out-of-order packet.",
        LockstepErrorCode.RelayClosed => "Lost the connection to the relay.",
        LockstepErrorCode.ConnectFailed => "Could not connect to the race relay.",
        LockstepErrorCode.RaceTimedOut => "Timed out waiting for confirmed race frames.",
        LockstepErrorCode.PreparationTimedOut => "Timed out waiting for both players to finish loading the race.",
        LockstepErrorCode.RelayTimedOut => "Timed out waiting for the relay.",
        LockstepErrorCode.FrameQueueFull => "The game stopped consuming race frames.",
        _ => "The relay received an invalid packet.",
    };
}
