using System.Diagnostics;
using Flipside.Network;

namespace Flipside.Server;

internal sealed class RoomRelay(IHostApplicationLifetime hostLifetime) : BackgroundService
{
    private const int MaximumRooms = 128;
    private const int MaximumConnections = 256;
    private readonly object gate = new();
    private readonly Dictionary<string, Room> rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim connections = new(MaximumConnections, MaximumConnections);

    internal async Task AcceptAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        if (!connections.Wait(0))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        try
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
            using var peer = new RelayPeer(socket, context.RequestAborted, hostLifetime.ApplicationStopping);
            await peer.RunAsync(this).ConfigureAwait(false);
        }
        finally
        {
            connections.Release();
        }
    }

    internal LockstepErrorCode? Enter(RelayPeer peer, string name, RaceSetup? setup)
    {
        lock (gate)
        {
            if (setup is { } settings)
            {
                if (rooms.ContainsKey(name))
                    return LockstepErrorCode.RoomExists;
                if (rooms.Count >= MaximumRooms)
                    return LockstepErrorCode.ServerFull;

                var room = new Room(name, settings, peer);
                rooms.Add(name, room);
                return null;
            }

            if (!rooms.TryGetValue(name, out Room? existing))
                return LockstepErrorCode.RoomMissing;
            return existing.Join(peer) ? null : LockstepErrorCode.RoomFull;
        }
    }

    internal bool Receive(RelayPeer peer, Packet packet)
    {
        lock (gate)
        {
            Room room = peer.Room!;
            if (room.Closed)
                return false;

            room.Receive(peer.Seat, packet);
            if (!room.Closed)
                return true;

            rooms.Remove(room.Name);
            return false;
        }
    }

    internal void Leave(RelayPeer peer, LockstepErrorCode reason)
    {
        lock (gate)
        {
            if (peer.Room is not { Closed: false } room)
                return;

            room.End(reason);
            rooms.Remove(room.Name);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1d / LockstepClient.TickRate));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                lock (gate)
                {
                    long now = Stopwatch.GetTimestamp();
                    foreach (var room in rooms.Values)
                    {
                        room.Advance(now);
                        // Dictionary.Remove preserves active enumerators on .NET.
                        if (room.Closed)
                            rooms.Remove(room.Name);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
