using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.WebSockets;
using Flipside.Network;
using Flipside.Server;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

await using var service = args.Length == 0
    ? RelayApplication.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"])
    : null;
Uri endpoint;
if (service is not null)
{
    await service.StartAsync();
    var addresses = service.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
    endpoint = new UriBuilder(addresses.Addresses.Single()) { Scheme = "ws", Path = "/race" }.Uri;
}
else
{
    endpoint = new Uri(args[0]);
}

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
CancellationToken cancellation = deadline.Token;
var settings = new RaceSetup(0x9AF08B4D, 2, 4);
try
{
    await CheckVersionAsync();
    await CheckInvalidSetupAsync();
    await CheckEarlyInputAsync();
    await CheckAgreementAsync();
    await CheckDisagreementAsync();
    await CheckWinnerDisagreementAsync();
    await CheckDisconnectAsync(beforeReady: true);
    await CheckDisconnectAsync(beforeReady: false);
    await CheckStallAsync();
    Console.WriteLine("All network checks passed.");
}
finally
{
    if (service is not null)
        await service.StopAsync();
}

async Task CheckVersionAsync()
{
    using var socket = new ClientWebSocket();
    await socket.ConnectAsync(endpoint, cancellation);
    byte[] packet = new byte[Wire.PacketCapacity];
    int length = Wire.WriteHello(packet, NewRoomCode(), settings);
    BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Wire.Version - 1);
    await socket.SendAsync(packet.AsMemory(0, 2), WebSocketMessageType.Binary, false, cancellation);
    await socket.SendAsync(packet.AsMemory(2, length - 2), WebSocketMessageType.Binary, true, cancellation);
    length = await Wire.ReceiveAsync(socket, packet, cancellation);
    Require(Packet.TryRead(packet.AsSpan(0, length), out var rejection) &&
        rejection == Packet.End(LockstepErrorCode.VersionMismatch), "Version mismatch was not rejected.");
    Console.WriteLine($"Rejected protocol version {Wire.Version - 1} across a fragmented handshake.");
}

async Task CheckInvalidSetupAsync()
{
    for (int number = 0; number <= 15; number++)
    {
        byte index = RaceSetup.TrackIndex(number);
        Require(index == (number == 0 ? 15 : number - 1) && RaceSetup.TrackNumber(index) == number,
            $"Track {number} has an incompatible wire index.");
        Require(new RaceSetup(0, index, RaceSetup.MaximumLaps).ValidationError == LockstepErrorCode.None,
            $"Track {number} and maximum laps were rejected.");
    }
    Require(new RaceSetup(0, 0, RaceSetup.MinimumLaps).ValidationError == LockstepErrorCode.None,
        "The first official track and minimum laps were rejected.");
    foreach (var (setup, reason) in new[]
    {
        (settings with { Track = RaceSetup.TrackCount }, LockstepErrorCode.InvalidTrack),
        (settings with { Laps = 0 }, LockstepErrorCode.InvalidLapCount),
        (settings with { Laps = RaceSetup.MaximumLaps + 1 }, LockstepErrorCode.InvalidLapCount),
    })
    {
        string room = NewRoomCode();
        try
        {
            using var invalid = LockstepClient.Connect(endpoint, room, setup);
            throw new InvalidOperationException("The client accepted invalid host settings.");
        }
        catch (ArgumentOutOfRangeException error)
        {
            Require(error.Message.StartsWith(Wire.Describe(reason, -1), StringComparison.Ordinal), "The client reported the wrong setup rejection.");
        }

        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(endpoint, cancellation);
        var buffer = new byte[Wire.PacketCapacity];
        int length = Wire.WriteHello(buffer, room, setup);
        await socket.SendAsync(buffer.AsMemory(0, length), WebSocketMessageType.Binary, true, cancellation);
        length = await Wire.ReceiveAsync(socket, buffer, cancellation);
        Require(Packet.TryRead(buffer.AsSpan(0, length), out var packet) && packet == Packet.End(reason),
            "The relay did not reject invalid settings at room creation.");
        using var join = LockstepClient.Connect(endpoint, room);
        await CheckClosedAsync(join, LockstepErrorCode.RoomMissing);
    }
    Console.WriteLine("Client and relay agreed on official tracks 0 through 15 and laps 1 through 9. Invalid requests created no rooms.");
}

async Task CheckEarlyInputAsync()
{
    string room = NewRoomCode();
    using var host = LockstepClient.Connect(endpoint, room, settings);
    await UntilAsync(() => host.State == LockstepState.WaitingForOpponent);

    using var guest = new ClientWebSocket();
    await guest.ConnectAsync(endpoint, cancellation);
    byte[] buffer = new byte[Wire.PacketCapacity];
    int count = Wire.WriteHello(buffer, room, null);
    await guest.SendAsync(buffer.AsMemory(0, count), WebSocketMessageType.Binary, true, cancellation);
    Require((await ReadGuestPacketAsync()).Kind == PacketKind.Welcome, "Guest did not receive a welcome.");
    Require((await ReadGuestPacketAsync()).Kind == PacketKind.Prepare, "Guest did not receive the setup.");
    await UntilAsync(() => host.State == LockstepState.PreparingRace);
    Require(host.TrySendReady(), "Host could not report readiness.");
    count = new Packet(PacketKind.Input, First: 1).Write(buffer);
    await guest.SendAsync(buffer.AsMemory(0, count), WebSocketMessageType.Binary, true, cancellation);
    Require(await ReadGuestPacketAsync() == Packet.End(LockstepErrorCode.InvalidPacket), "The relay accepted input from a peer still loading.");
    await CheckClosedAsync(host, LockstepErrorCode.InvalidPacket);
    Console.WriteLine("Rejected an operation frame sent before both peers were ready.");

    async Task<Packet> ReadGuestPacketAsync()
    {
        int length = await Wire.ReceiveAsync(guest, buffer, cancellation);
        if (!Packet.TryRead(buffer.AsSpan(0, length), out var packet))
            throw new InvalidDataException("Guest received an invalid packet.");
        return packet;
    }
}

async Task CheckAgreementAsync()
{
    string room = NewRoomCode();
    using (var stray = LockstepClient.Connect(endpoint, room))
        await CheckClosedAsync(stray, LockstepErrorCode.RoomMissing);

    using var host = LockstepClient.Connect(endpoint, room, settings);
    await UntilAsync(() => host.State == LockstepState.WaitingForOpponent);
    Require(host.LocalSeat == 0 && !host.TrySendInput(1), "The host lobby was not ready.");
    using (var duplicate = LockstepClient.Connect(endpoint, room.ToUpperInvariant(), settings))
        await CheckClosedAsync(duplicate, LockstepErrorCode.RoomExists);

    using var guest = LockstepClient.Connect(endpoint, room.ToUpperInvariant());
    await WaitForPreparationAsync(host, guest);
    using (var third = LockstepClient.Connect(endpoint, room))
        await CheckClosedAsync(third, LockstepErrorCode.RoomFull);

    Require(!host.TrySendInput(1) && !guest.TrySendInput(1), "A client accepted input while loading.");
    Require(host.TrySendReady(), "Could not report the host ready.");
    Require(!host.TrySendReady(), "The client reported readiness twice.");
    await Task.Delay(TimeSpan.FromSeconds(21), cancellation);
    Require(host.State == LockstepState.WaitingForReady && guest.State == LockstepState.PreparingRace,
        "The room expired or started while the guest was loading.");
    Require(!host.TrySendInput(1) && !host.TryReadFrame(out _) && !guest.TryReadFrame(out _), "The race advanced before the second report.");
    Require(guest.TrySendReady(), "Could not report the guest ready.");
    await UntilAsync(() => host.State == LockstepState.Racing && guest.State == LockstepState.Racing);
    Console.WriteLine("Kept the room alive through 21 seconds of uneven loading and started after both peers were ready.");

    const int tickCount = 50;
    for (int tick = 0; tick < Wire.InputWindow; tick++)
        Require(host.TrySendInput(InputOne(tick)), "Host could not fill the input window.");
    Require(!host.TrySendInput(0), "Host exceeded the bounded input window.");
    await Task.Delay(180, cancellation);
    Require(!host.TryReadFrame(out _) && !guest.TryReadFrame(out _), "The relay confirmed a tick with only one input.");

    var elapsed = Stopwatch.StartNew();
    for (int tick = 0; tick < Wire.InputWindow; tick++)
        Require(guest.TrySendInput(InputTwo(tick)), "Guest could not fill the input window.");

    uint digest = settings.Seed;
    for (int tick = 0; tick < tickCount; tick++)
    {
        ConfirmedFrame frame = await NextPairAsync(host, guest, tick);
        digest = unchecked((digest * 16777619) ^ (uint)(frame.PlayerOneInput | frame.PlayerTwoInput << 8));
        if ((tick + 1) % LockstepClient.TickRate == 0)
        {
            Require(host.TrySendChecksum(tick, digest), "Could not report host checksum.");
            Require(guest.TrySendChecksum(tick, digest), "Could not report guest checksum.");
        }

        int nextInput = tick + Wire.InputWindow;
        if (nextInput < tickCount)
            SendBoth(host, guest, nextInput);
    }
    elapsed.Stop();
    Require(elapsed.Elapsed >= TimeSpan.FromSeconds(1.8), "The relay confirmed the race faster than the 25 Hz limit.");

    Require(!host.TrySendResult(tickCount - 1, digest, 2), "The client accepted an invalid winner seat.");
    Require(host.TrySendResult(tickCount - 1, digest, 0), "Could not report host result.");
    Require(!host.TrySendInput(0), "A finished client could continue sending input.");
    await Task.Delay(150, cancellation);
    Require(host.State == LockstepState.Racing, "One result incorrectly ended the race.");
    Require(guest.TrySendResult(tickCount - 1, digest, 0), "Could not report guest result.");
    await UntilAsync(() => host.State == LockstepState.Finished && guest.State == LockstepState.Finished);
    Require(host.Error is null && guest.Error is null, "The verified finish reported an error.");
    Require(host.Score == new RoomScore(1, 0) && host.Score == guest.Score, "Both peers did not receive the first room win.");
    Console.WriteLine($"Confirmed {tickCount} ordered two-seat frames in {elapsed.Elapsed.TotalSeconds:F2}s and verified the shared result.");

    Require(host.TrySendRematch() && !host.TrySendRematch(), "A player submitted a rematch more than once.");
    await Task.Delay(100, cancellation);
    Require(host.State == LockstepState.Finished && guest.State == LockstepState.Finished, "The relay began a rematch with one vote.");
    Require(guest.TrySendRematch(), "The guest could not request a rematch.");
    await WaitForRaceAsync(host, guest);
    Require(host.Score == new RoomScore(1, 0) && guest.Score == host.Score, "The rematch reset the room score.");
    SendBoth(host, guest, 0);
    await NextPairAsync(host, guest, 0);
    Require(host.TrySendResult(0, 103, 1) && guest.TrySendResult(0, 103, 1), "Could not report the rematch result.");
    await UntilAsync(() => host.State == LockstepState.Finished && guest.State == LockstepState.Finished);
    Require(host.Score == new RoomScore(1, 1) && host.Score == guest.Score, "The rematch winner was not added to the room score.");
    guest.Dispose();
    await CheckClosedAsync(host, LockstepErrorCode.PeerLeft);
    using var replacement = LockstepClient.Connect(endpoint, room, settings);
    await UntilAsync(() => replacement.State == LockstepState.WaitingForOpponent);
    Require(replacement.Score == default, "A new room reused the score of the previous room code.");
    Console.WriteLine("Both players approved a rematch, received the same 1–1 score and started a recreated room at 0–0.");
}

async Task CheckDisagreementAsync()
{
    string room = NewRoomCode();
    using var host = LockstepClient.Connect(endpoint, room, settings);
    await UntilAsync(() => host.State == LockstepState.WaitingForOpponent);
    using var guest = LockstepClient.Connect(endpoint, room);
    await WaitForRaceAsync(host, guest);
    for (int tick = 0; tick < LockstepClient.TickRate; tick++)
    {
        SendBoth(host, guest, tick);
        await NextPairAsync(host, guest, tick);
    }

    const int checkpoint = LockstepClient.TickRate - 1;
    Require(host.TrySendChecksum(checkpoint, 100), "Could not submit the host digest.");
    Require(guest.TrySendChecksum(checkpoint, 101), "Could not submit the guest digest.");
    await CheckClosedAsync(host, LockstepErrorCode.OutOfSync, checkpoint);
    await CheckClosedAsync(guest, LockstepErrorCode.OutOfSync, checkpoint);
    Console.WriteLine("Detected a checkpoint mismatch and ended both connections.");
}

async Task CheckWinnerDisagreementAsync()
{
    string room = NewRoomCode();
    using var host = LockstepClient.Connect(endpoint, room, settings);
    await UntilAsync(() => host.State == LockstepState.WaitingForOpponent);
    using var guest = LockstepClient.Connect(endpoint, room);
    await WaitForRaceAsync(host, guest);
    SendBoth(host, guest, 0);
    await NextPairAsync(host, guest, 0);
    Require(host.TrySendResult(0, 100, 0) && guest.TrySendResult(0, 100, 1), "Could not submit the two winner reports.");
    await CheckClosedAsync(host, LockstepErrorCode.OutOfSync, 0);
    await CheckClosedAsync(guest, LockstepErrorCode.OutOfSync, 0);
    Require(host.Score == default && guest.Score == default, "A disputed win changed the score.");
    Console.WriteLine("Rejected a disputed winner even with matching final tick and checksum.");
}

async Task CheckDisconnectAsync(bool beforeReady)
{
    string room = NewRoomCode();
    using var host = LockstepClient.Connect(endpoint, room, settings);
    await UntilAsync(() => host.State == LockstepState.WaitingForOpponent);
    using var guest = LockstepClient.Connect(endpoint, room);
    if (beforeReady)
    {
        await WaitForPreparationAsync(host, guest);
        Require(host.TrySendReady(), "Host could not report readiness before the guest left.");
    }
    else
    {
        await WaitForRaceAsync(host, guest);
    }
    guest.Dispose();
    await CheckClosedAsync(host, LockstepErrorCode.PeerLeft);

    using var replacement = LockstepClient.Connect(endpoint, room, settings);
    await UntilAsync(() => replacement.State == LockstepState.WaitingForOpponent);
    Console.WriteLine($"Reported peer disconnect {(beforeReady ? "during loading" : "during the race")} and released the room code.");
}

async Task CheckStallAsync()
{
    string room = NewRoomCode();
    using var host = LockstepClient.Connect(endpoint, room, settings);
    await UntilAsync(() => host.State == LockstepState.WaitingForOpponent);
    using var guest = LockstepClient.Connect(endpoint, room);
    await WaitForRaceAsync(host, guest);
    Require(host.TrySendInput(1), "Could not send input to the stalled room.");
    await CheckClosedAsync(host, LockstepErrorCode.Stalled, 0, 12);
    await CheckClosedAsync(guest, LockstepErrorCode.Stalled, 0);
    Require(!host.TryReadFrame(out _) && !guest.TryReadFrame(out _), "A stalled race produced an unconfirmed frame.");
    Console.WriteLine("Timed out a missing input without advancing either simulation.");
}

async Task CheckClosedAsync(LockstepClient client, LockstepErrorCode reason, int tick = -1, int seconds = 5)
{
    await UntilAsync(() => client.State == LockstepState.Closed, seconds);
    Require(client.Error == Wire.Describe(reason, tick), $"Wrong reason for closing the connection: {client.Error}");
}

async Task WaitForRaceAsync(LockstepClient host, LockstepClient guest)
{
    await WaitForPreparationAsync(host, guest);
    Require(guest.TrySendReady() && host.TrySendReady(), "Could not report both peers ready.");
    await UntilAsync(() => host.State == LockstepState.Racing && guest.State == LockstepState.Racing);
}

async Task WaitForPreparationAsync(LockstepClient host, LockstepClient guest)
{
    await UntilAsync(() => host.State == LockstepState.PreparingRace && guest.State == LockstepState.PreparingRace);
    Require(host.LocalSeat == 0 && guest.LocalSeat == 1, "Seats were not in host/guest order.");
    Require(host.Setup == settings && guest.Setup == settings, "Players received different race settings.");
}

async Task<ConfirmedFrame> NextPairAsync(LockstepClient host, LockstepClient guest, int tick)
{
    ConfirmedFrame one = default;
    ConfirmedFrame two = default;
    await UntilAsync(() => host.TryReadFrame(out one));
    await UntilAsync(() => guest.TryReadFrame(out two));
    Require(one == two && one == new ConfirmedFrame(tick, InputOne(tick), InputTwo(tick)), $"Wrong seat input or order at tick {tick}.");
    return one;
}

async Task UntilAsync(Func<bool> condition, int seconds = 5)
{
    var clock = Stopwatch.StartNew();
    while (!condition())
    {
        if (clock.Elapsed >= TimeSpan.FromSeconds(seconds))
            throw new TimeoutException("A network check did not reach the expected state.");
        await Task.Delay(5, cancellation);
    }
}

static void SendBoth(LockstepClient host, LockstepClient guest, int tick)
{
    Require(host.TrySendInput(InputOne(tick)), $"Could not submit host input for tick {tick}.");
    Require(guest.TrySendInput(InputTwo(tick)), $"Could not submit guest input for tick {tick}.");
}

static byte InputOne(int tick) => unchecked((byte)(tick * 7 + 1));
static byte InputTwo(int tick) => unchecked((byte)(255 - tick * 11));
static string NewRoomCode() => $"Race-{Guid.NewGuid():N}"[..16];

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
