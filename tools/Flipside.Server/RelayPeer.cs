using System.Net.WebSockets;
using System.Threading.Channels;
using Flipside.Network;

namespace Flipside.Server;

internal sealed class RelayPeer : IDisposable
{
    private readonly WebSocket socket;
    private readonly CancellationTokenSource lifetime;
    private readonly Channel<Packet> outgoing = Channel.CreateBounded<Packet>(Wire.FrameQueueCapacity);
    private readonly byte[] incoming = new byte[Wire.PacketCapacity];
    private readonly byte[] sendBuffer = new byte[Wire.PacketCapacity];

    internal Room? Room { get; set; }
    internal int Seat { get; set; }
    internal bool CanSend => outgoing.Reader.Count < Wire.FrameQueueCapacity;

    internal RelayPeer(WebSocket socket, CancellationToken request, CancellationToken server)
    {
        this.socket = socket;
        lifetime = CancellationTokenSource.CreateLinkedTokenSource(request, server);
        lifetime.CancelAfter(TimeSpan.FromSeconds(5));
    }

    internal bool TrySend(Packet packet) => outgoing.Writer.TryWrite(packet);

    internal void End(Packet packet)
    {
        lifetime.CancelAfter(TimeSpan.FromSeconds(2));
        if (!TrySend(packet))
            lifetime.Cancel();
        outgoing.Writer.TryComplete();
    }

    internal async Task RunAsync(RoomRelay relay)
    {
        CancellationToken token = lifetime.Token;
        try
        {
            int length = await Wire.ReceiveAsync(socket, incoming, token).ConfigureAwait(false);
            if (length == 0)
                return;

            LockstepErrorCode? rejection = Wire.ReadHello(incoming.AsSpan(0, length), out string room, out RaceSetup? setup);
            lifetime.CancelAfter(Timeout.InfiniteTimeSpan);
            rejection ??= relay.Enter(this, room, setup);
            if (rejection is { } reason)
            {
                End(Packet.End(reason));
                await WriteAsync(token).ConfigureAwait(false);
                return;
            }

            await Task.WhenAll(ReadAsync(relay, token), WriteAsync(token)).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            End(Packet.End(LockstepErrorCode.InvalidPacket));
            await WriteAsync(token).ConfigureAwait(false);
        }
        catch (Exception error) when (IsSocketFailure(error)) { }
        finally
        {
            relay.Leave(this, LockstepErrorCode.PeerLeft);
        }
    }

    private async Task ReadAsync(RoomRelay relay, CancellationToken token)
    {
        LockstepErrorCode reason = LockstepErrorCode.PeerLeft;
        try
        {
            while (!token.IsCancellationRequested)
            {
                int length = await Wire.ReceiveAsync(socket, incoming, token).ConfigureAwait(false);
                if (length == 0)
                    return;
                if (!Packet.TryRead(incoming.AsSpan(0, length), out Packet packet))
                {
                    reason = LockstepErrorCode.InvalidPacket;
                    return;
                }
                if (!relay.Receive(this, packet))
                    return;
            }
        }
        catch (InvalidDataException)
        {
            reason = LockstepErrorCode.InvalidPacket;
        }
        catch (Exception error) when (IsSocketFailure(error)) { }
        finally
        {
            relay.Leave(this, reason);
        }
    }

    private async Task WriteAsync(CancellationToken token)
    {
        try
        {
            while (await outgoing.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                while (outgoing.Reader.TryRead(out Packet packet))
                {
                    int length = packet.Write(sendBuffer);
                    await socket.SendAsync(sendBuffer.AsMemory(0, length), WebSocketMessageType.Binary, true, token).ConfigureAwait(false);
                }
            }
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", token).ConfigureAwait(false);
        }
        catch (Exception error) when (IsSocketFailure(error))
        {
            lifetime.Cancel();
        }
    }

    private static bool IsSocketFailure(Exception error) =>
        error is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException;

    public void Dispose() => lifetime.Dispose();
}
