using System.Diagnostics;
using Flipside.Network;

namespace Flipside.Server;

// All room state and outgoing writes are serialized by RoomRelay.
internal sealed class Room
{
    private static readonly TimeSpan LobbyTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ProgressTimeout = TimeSpan.FromSeconds(10);
    private readonly RaceSetup setup;
    private readonly Player host;
    private Player? guest;
    private readonly ChecksumRow[] checksums = new ChecksumRow[Wire.ChecksumWindow];
    private long progress = Stopwatch.GetTimestamp();
    private bool started;
    private bool roundFinished;
    private RoomScore score;
    private int nextFrame;
    private int agreedThrough = -1;

    internal string Name { get; }
    internal bool Closed { get; private set; }

    internal Room(string name, RaceSetup setup, RelayPeer peer)
    {
        Name = name;
        this.setup = setup;
        host = new Player(peer);
        Welcome(peer, 0);
    }

    internal bool Join(RelayPeer peer)
    {
        if (guest is not null)
            return false;

        guest = new Player(peer);
        Welcome(peer, 1);
        Prepare();
        return true;
    }

    private void Prepare()
    {
        started = false;
        roundFinished = false;
        nextFrame = 0;
        agreedThrough = -1;
        Array.Clear(checksums);
        host.ResetRound();
        guest!.ResetRound();
        var prepare = new Packet(PacketKind.Prepare, Value: setup.Seed, First: setup.Track, Second: setup.Laps);
        host.Peer.TrySend(prepare);
        guest.Peer.TrySend(prepare);
        progress = Stopwatch.GetTimestamp();
    }

    private void Welcome(RelayPeer peer, byte seat)
    {
        peer.Room = this;
        peer.Seat = seat;
        peer.TrySend(new Packet(PacketKind.Welcome, First: seat));
    }

    internal void Advance(long now)
    {
        TimeSpan elapsed = Stopwatch.GetElapsedTime(progress, now);
        if (guest is null)
        {
            if (elapsed >= LobbyTimeout)
                End(LockstepErrorCode.LobbyExpired);
            return;
        }

        if (roundFinished)
        {
            if (elapsed >= LobbyTimeout)
                End(LockstepErrorCode.RematchExpired);
            return;
        }

        if (!started)
        {
            if (elapsed >= LobbyTimeout)
                End(LockstepErrorCode.PreparationExpired);
            return;
        }

        if ((host.Result ?? guest.Result) is { } result)
        {
            if (elapsed >= ProgressTimeout)
                End(LockstepErrorCode.ResultMissing, result.Tick);
            return;
        }

        if (elapsed >= ProgressTimeout)
        {
            End(LockstepErrorCode.Stalled, nextFrame);
            return;
        }

        if (host.NextInput <= nextFrame || guest.NextInput <= nextFrame)
            return;
        if (nextFrame - agreedThrough > Wire.ChecksumWindow * LockstepClient.TickRate)
        {
            End(LockstepErrorCode.ChecksumMissing, agreedThrough + LockstepClient.TickRate);
            return;
        }
        if (!host.Peer.CanSend || !guest.Peer.CanSend)
        {
            End(LockstepErrorCode.SlowPeer, nextFrame);
            return;
        }

        int index = nextFrame % Wire.InputWindow;
        var frame = new Packet(PacketKind.Frame, nextFrame, First: host.Inputs[index], Second: guest.Inputs[index]);
        host.Peer.TrySend(frame);
        guest.Peer.TrySend(frame);
        nextFrame++;
        progress = now;
    }

    internal void Receive(int seat, Packet packet)
    {
        if (guest is null)
        {
            End(LockstepErrorCode.InvalidPacket);
            return;
        }

        Player player = seat == 0 ? host : guest;
        Player opponent = seat == 0 ? guest : host;
        if (roundFinished)
        {
            if (packet.Kind != PacketKind.Rematch || player.WantsRematch)
            {
                End(LockstepErrorCode.InvalidPacket);
                return;
            }

            player.WantsRematch = true;
            if (opponent.WantsRematch)
                Prepare();
            return;
        }

        if (!started)
        {
            if (packet.Kind != PacketKind.Ready || player.Ready)
            {
                End(LockstepErrorCode.InvalidPacket);
                return;
            }

            player.Ready = true;
            if (opponent.Ready)
            {
                started = true;
                progress = Stopwatch.GetTimestamp();
                var start = new Packet(PacketKind.Start);
                host.Peer.TrySend(start);
                guest.Peer.TrySend(start);
            }
            return;
        }

        if (player.Result.HasValue)
        {
            End(LockstepErrorCode.InvalidPacket);
            return;
        }

        int tick = packet.Tick;
        switch (packet.Kind)
        {
            case PacketKind.Input when tick == player.NextInput && tick - nextFrame < Wire.InputWindow:
                player.Inputs[tick % Wire.InputWindow] = packet.First;
                player.NextInput++;
                return;

            case PacketKind.Checksum when tick == player.NextChecksum && tick < nextFrame:
                ReadChecksum(player, packet);
                return;

            case PacketKind.Result when tick >= 0 && tick < nextFrame && tick < player.NextChecksum:
                player.Result = packet;
                if (opponent.Result is { } other)
                {
                    if (other != packet)
                        End(LockstepErrorCode.OutOfSync, Math.Min(other.Tick, tick));
                    else
                        FinishRound(packet);
                }
                progress = Stopwatch.GetTimestamp();
                return;
        }
        End(LockstepErrorCode.InvalidPacket, tick);
    }

    private void FinishRound(Packet result)
    {
        if (!host.Peer.CanSend || !guest!.Peer.CanSend)
        {
            End(LockstepErrorCode.SlowPeer, result.Tick);
            return;
        }

        roundFinished = true;
        score = score.WithWin(result.First);
        var finish = new Packet(PacketKind.RoundFinished, result.Tick, (uint)score.PlayerOneWins, Extra: (uint)score.PlayerTwoWins);
        host.Peer.TrySend(finish);
        guest.Peer.TrySend(finish);
    }

    private void ReadChecksum(Player player, Packet packet)
    {
        int tick = packet.Tick;
        int index = (tick / LockstepClient.TickRate) % checksums.Length;
        ref ChecksumRow row = ref checksums[index];
        if (row.Pending)
        {
            if (row.Value != packet.Value)
            {
                End(LockstepErrorCode.OutOfSync, tick);
                return;
            }
            agreedThrough = tick;
            row = default;
        }
        else
        {
            row = new ChecksumRow(true, packet.Value);
        }
        player.NextChecksum += LockstepClient.TickRate;
    }

    internal void End(LockstepErrorCode reason, int tick = -1)
    {
        Closed = true;
        Packet packet = Packet.End(reason, tick);
        host.Peer.End(packet);
        guest?.Peer.End(packet);
    }

    private sealed class Player(RelayPeer peer)
    {
        internal readonly RelayPeer Peer = peer;
        internal readonly byte[] Inputs = new byte[Wire.InputWindow];
        internal bool Ready;
        internal bool WantsRematch;
        internal int NextInput;
        internal int NextChecksum = LockstepClient.TickRate - 1;
        internal Packet? Result;

        internal void ResetRound()
        {
            Ready = false;
            WantsRematch = false;
            NextInput = 0;
            NextChecksum = LockstepClient.TickRate - 1;
            Result = null;
        }
    }

    private readonly record struct ChecksumRow(bool Pending, uint Value);
}
