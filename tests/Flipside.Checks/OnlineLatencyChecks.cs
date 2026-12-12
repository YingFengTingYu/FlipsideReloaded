using WindEngine.Input;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Flipside.Network;
using Flipside.Server;
using WindEngine;

internal static partial class OnlineChecks
{
    private const int LinkSeed = 40193;
    private const int LinkJitter = 12;
    private const int FirstMeasuredFrame = 130;
    private const int FinalMeasuredFrame = 365;

    internal static async Task MeasureLatency()
    {
        await using var service = RelayApplication.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"]);
        await service.StartAsync();
        Uri relay = new UriBuilder(service.Urls.Single()) { Scheme = "ws", Path = "/race" }.Uri;
        Console.WriteLine($"25 Hz app ticks, real WebSocket relay, {LinkSeed} jitter seed, uniform ±{LinkJitter} ms per direction on delayed links.");
        Console.WriteLine("RTT is added by the proxy. Confirm = proxy sends the input's ordered Frame to the local WebSocket. Draw = completion of the first software Application.Tick that steps that frame. A stall is a gap >80 ms between draws that advance the race.");
        try
        {
            foreach (int nominalRtt in new[] { 0, 50, 100, 200 })
            {
                var deliveries = new ConcurrentDictionary<(int Seat, bool Upstream, int Tick), DeliverySample>();
                await using var proxy = await DelayedRelay.Start(relay, nominalRtt, nominalRtt == 0 ? 0 : LinkJitter, LinkSeed,
                    (seat, upstream, packet, arrived, sent) =>
                    {
                        if ((upstream && packet.Kind == PacketKind.Input) || (!upstream && packet.Kind == PacketKind.Frame))
                            deliveries[(seat, upstream, packet.Tick)] = new DeliverySample(packet.First, arrived, sent);
                    });
                RunLinkScenario(proxy.Endpoint, nominalRtt, deliveries);
            }
        }
        finally
        {
            await service.StopAsync();
        }
    }

    private static void RunLinkScenario(Uri endpoint, int nominalRtt, ConcurrentDictionary<(int, bool, int), DeliverySample> deliveries)
    {
        using var host = new Peer(275, 200);
        using var guest = new Peer(275, 200);
        host.SetLatencyViewport();
        guest.SetLatencyViewport();
        host.PrepareLatency(new UriBuilder(endpoint) { Query = "seat=0" }.Uri);
        guest.PrepareLatency(new UriBuilder(endpoint) { Query = "seat=1" }.Uri);
        host.Connect(hosting: true);
        var timeout = Stopwatch.StartNew();
        while (host.Connection?.State != LockstepState.WaitingForOpponent)
        {
            if (timeout.Elapsed > TimeSpan.FromSeconds(8))
                throw new TimeoutException("The delayed host did not open a room.");
            host.Step();
            Thread.Sleep(1);
        }

        guest.Connect(hosting: false);
        var first = new LatencyPeer(host, 0);
        var second = new LatencyPeer(guest, 1);
        long interval = Stopwatch.Frequency / LockstepClient.TickRate;
        long scheduled = Stopwatch.GetTimestamp();
        int lateLoops = 0;
        while (!first.Done || !second.Done)
        {
            if (timeout.Elapsed > TimeSpan.FromSeconds(65))
                throw new TimeoutException($"The {nominalRtt} ms link stalled before {FinalMeasuredFrame} frames.");
            first.Advance();
            second.Advance();
            scheduled += interval;
            long now = Stopwatch.GetTimestamp();
            if (scheduled < now - interval)
            {
                lateLoops++;
                scheduled = now;
            }
            while (now < scheduled)
            {
                TimeSpan remaining = Stopwatch.GetElapsedTime(now, scheduled);
                if (remaining.TotalMilliseconds > 2)
                    Thread.Sleep(remaining - TimeSpan.FromMilliseconds(1));
                else
                    Thread.SpinWait(32);
                now = Stopwatch.GetTimestamp();
            }
        }

        Console.WriteLine($"RTT +{nominalRtt} ms, scheduler missed a whole 40 ms slot {lateLoops} times.");
        first.Report(deliveries);
        second.Report(deliveries);
    }

    private readonly record struct DeliverySample(int Input, long Arrived, long Sent);

    private sealed class LatencyPeer(Peer peer, int seat)
    {
        private static readonly FieldInfo nextInput = typeof(LockstepClient).GetField("nextInput", BindingFlags.NonPublic | BindingFlags.Instance)!;
        private static readonly FieldInfo lastRead = typeof(LockstepClient).GetField("lastRead", BindingFlags.NonPublic | BindingFlags.Instance)!;
        private readonly List<Probe> probes = [];
        private readonly List<double> frameGaps = [];
        private int lastFrame;
        private int nextProbe = FirstMeasuredFrame + 1;
        private long measureStart;
        private long lastDraw;
        private int firstFrame;
        private int combinedTicks;
        private Probe? pending;

        internal bool Done => lastFrame >= FinalMeasuredFrame;

        internal void Advance()
        {
            LockstepClient connection = peer.Connection ?? throw new InvalidOperationException($"Seat {seat + 1} dropped its connection.");
            if (connection.State == LockstepState.Closed)
                throw new InvalidOperationException(connection.Error);

            int before = (int)nextInput.GetValue(connection)!;
            long now = Stopwatch.GetTimestamp();
            if (peer.State == "race" && pending is null && lastFrame >= nextProbe && lastFrame < FinalMeasuredFrame - 12)
            {
                KeyCode key = probes.Count % 2 == seat ? KeyCode.Right : KeyCode.Left;
                peer.Input.Enqueue(InputEvent.Keyboard(new InputKeyboardState([key])));
                pending = new Probe(key == KeyCode.Right ? 2 : 1, now);
                nextProbe = lastFrame + 21;
            }

            peer.Step();
            long drawn = Stopwatch.GetTimestamp();
            if (pending is { } input)
            {
                if (input.Tick < 0 && (int)nextInput.GetValue(connection)! > before)
                    input.Tick = before;
                if (input.Tick >= 0 && (int)lastRead.GetValue(connection)! >= input.Tick)
                {
                    input.Drawn = drawn;
                    probes.Add(input);
                    pending = null;
                }
            }

            if (Done || peer.Session is not { } race || race.Frame == lastFrame)
                return;
            if (race.Frame >= FirstMeasuredFrame)
            {
                if (measureStart == 0)
                {
                    measureStart = drawn;
                    firstFrame = race.Frame;
                }
                else
                {
                    frameGaps.Add(Stopwatch.GetElapsedTime(lastDraw, drawn).TotalMilliseconds);
                    combinedTicks += race.Frame - lastFrame - 1;
                }
                lastDraw = drawn;
            }
            lastFrame = race.Frame;
        }

        internal void Report(ConcurrentDictionary<(int, bool, int), DeliverySample> deliveries)
        {
            if (probes.Count < 7)
                throw new InvalidOperationException($"Only {probes.Count} key probes were measured for seat {seat + 1}.");
            var delivered = new List<double>();
            var draws = new List<double>();
            var upDelays = new List<double>();
            var downDelays = new List<double>();
            foreach (Probe probe in probes)
            {
                if (!deliveries.TryGetValue((seat, true, probe.Tick), out var send) || send.Input != probe.Input
                    || !deliveries.TryGetValue((seat, false, probe.Tick), out var receive))
                    throw new InvalidOperationException($"Probe {probe.Tick} did not match the sampled key and confirmation for seat {seat + 1}.");
                delivered.Add(Stopwatch.GetElapsedTime(probe.Injected, receive.Sent).TotalMilliseconds);
                draws.Add(Stopwatch.GetElapsedTime(probe.Injected, probe.Drawn).TotalMilliseconds);
                upDelays.Add(Stopwatch.GetElapsedTime(send.Arrived, send.Sent).TotalMilliseconds);
                downDelays.Add(Stopwatch.GetElapsedTime(receive.Arrived, receive.Sent).TotalMilliseconds);
            }
            double hz = (lastFrame - firstFrame) / Stopwatch.GetElapsedTime(measureStart, lastDraw).TotalSeconds;
            Console.WriteLine($"  seat {seat + 1}, n={probes.Count}, confirm {Summary(delivered)}, draw {Summary(draws)}, injected up/down p50 {Percentile(upDelays, .5):F1}/{Percentile(downDelays, .5):F1} ms.");
            Console.WriteLine($"  seat {seat + 1}, {hz:F2} ticks/s, draw gap {Summary(frameGaps)}, {frameGaps.Count(gap => gap > 80)} stalls >80 ms, {combinedTicks} ticks combined into a draw.");
        }

        private static string Summary(List<double> values) => $"p50/p95/max {Percentile(values, .50):F1}/{Percentile(values, .95):F1}/{values.Max():F1} ms";

        private static double Percentile(List<double> values, double fraction) => values.Order().ElementAt((int)Math.Ceiling(values.Count * fraction) - 1);

        private sealed class Probe(int input, long injected)
        {
            internal int Input { get; } = input;
            internal long Injected { get; } = injected;
            internal int Tick { get; set; } = -1;
            internal long Drawn { get; set; }
        }
    }
}
