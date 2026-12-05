using System.Diagnostics;
using System.Net.WebSockets;
using System.Threading.Channels;
using Flipside.Network;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

/// <summary>Test-only ordered WebSocket forwarding with seeded one-way delivery delays.</summary>
internal sealed class DelayedRelay : IAsyncDisposable
{
    private readonly WebApplication app;
    private readonly Uri upstream;
    private readonly int rtt;
    private readonly int jitter;
    private readonly int seed;
    private readonly Action<int, bool, Packet, long, long>? forwarded;
    private int nextConnection;

    private DelayedRelay(Uri upstream, string listen, int rtt, int jitter, int seed,
        Action<int, bool, Packet, long, long>? forwarded)
    {
        this.upstream = upstream;
        this.rtt = rtt;
        this.jitter = jitter;
        this.seed = seed;
        this.forwarded = forwarded;
        app = WebApplication.CreateSlimBuilder(["--urls", listen, "--Logging:LogLevel:Default", "Warning"]).Build();
        app.UseWebSockets();
        app.Map("/race", Accept);
    }

    internal Uri Endpoint => new UriBuilder(app.Urls.Single()) { Scheme = "ws", Path = "/race" }.Uri;

    internal static async Task<DelayedRelay> Start(Uri upstream, int rtt, int jitter, int seed,
        Action<int, bool, Packet, long, long> forwarded)
    {
        var proxy = new DelayedRelay(upstream, "http://127.0.0.1:0", rtt, jitter, seed, forwarded);
        try
        {
            await proxy.app.StartAsync();
            return proxy;
        }
        catch
        {
            await proxy.DisposeAsync();
            throw;
        }
    }

    internal static async Task RunStandalone(string[] args)
    {
        if (args.Length != 5 || !Uri.TryCreate(args[0], UriKind.Absolute, out Uri? endpoint)
            || endpoint.Scheme is not ("ws" or "wss") || !int.TryParse(args[2], out int rtt) || rtt is < 0 or > 1000
            || !int.TryParse(args[3], out int jitter) || jitter < 0 || jitter > rtt / 2 || !int.TryParse(args[4], out int seed))
            throw new ArgumentException("Usage: online-proxy <ws-relay-url> <http-listen-url> <RTT-ms> <jitter-ms-per-way> <seed>");

        await using var proxy = new DelayedRelay(endpoint, args[1], rtt, jitter, seed, forwarded: null);
        await proxy.app.StartAsync();
        Console.WriteLine($"Proxy {proxy.Endpoint}, +{rtt} ms nominal RTT, ±{jitter} ms per way, seed {seed}.");
        await proxy.app.WaitForShutdownAsync();
    }

    private async Task Accept(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        int connection = Interlocked.Increment(ref nextConnection);
        int seat = int.TryParse(context.Request.Query["seat"], out int index) ? index : -1;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, app.Lifetime.ApplicationStopping);
        using var client = await context.WebSockets.AcceptWebSocketAsync();
        using var relay = new ClientWebSocket();
        try
        {
            await relay.ConnectAsync(upstream, cancel.Token);
            Task outbound = Pump(client, relay, upstreamDirection: true, unchecked(seed + 2 * connection), seat, cancel.Token);
            Task inbound = Pump(relay, client, upstreamDirection: false, unchecked(seed + 2 * connection + 1), seat, cancel.Token);
            await Task.WhenAny(outbound, inbound);
            await cancel.CancelAsync();
            await Task.WhenAll(outbound, inbound);
        }
        catch (Exception error) when (error is OperationCanceledException or WebSocketException or IOException) { }
    }

    private async Task Pump(WebSocket from, WebSocket to, bool upstreamDirection, int randomSeed, int seat, CancellationToken cancel)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var channel = Channel.CreateBounded<Delivery>(new BoundedChannelOptions(64) { SingleReader = true, SingleWriter = true });
        Task read = ReadMessages();
        try
        {
            await foreach (Delivery delivery in channel.Reader.ReadAllAsync(lifetime.Token))
            {
                TimeSpan delay = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), delivery.Due);
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, lifetime.Token);
                await to.SendAsync(delivery.Payload, WebSocketMessageType.Binary, true, lifetime.Token);
                if (forwarded is not null && Packet.TryRead(delivery.Payload.Span, out Packet packet))
                    forwarded(seat, upstreamDirection, packet, delivery.Arrived, Stopwatch.GetTimestamp());
            }
        }
        finally
        {
            await lifetime.CancelAsync();
            await read;
        }

        async Task ReadMessages()
        {
            var random = new Random(randomSeed);
            var buffer = new byte[Wire.PacketCapacity];
            long lastDue = 0;
            try
            {
                while (true)
                {
                    int length = await Wire.ReceiveAsync(from, buffer, lifetime.Token);
                    if (length == 0)
                        break;
                    long arrived = Stopwatch.GetTimestamp();
                    double oneWayMs = Math.Max(0, rtt / 2d + random.Next(-jitter, jitter + 1));
                    long due = Math.Max(lastDue, arrived + (long)(oneWayMs * Stopwatch.Frequency / 1000));
                    lastDue = due;
                    await channel.Writer.WriteAsync(new Delivery(buffer.AsMemory(0, length).ToArray(), arrived, due), lifetime.Token);
                }
                channel.Writer.TryComplete();
            }
            catch (Exception error)
            {
                channel.Writer.TryComplete(error);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }

    private readonly record struct Delivery(ReadOnlyMemory<byte> Payload, long Arrived, long Due);
}
