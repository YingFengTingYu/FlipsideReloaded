using System.Diagnostics;
using Flipside.Game;
using Flipside.Network;

if (args.Length is < 3 or > 4 || args[2] is not ("host" or "join"))
    throw new ArgumentException(
        "Usage: Flipside.Peer.Checks ws://host:5088/race ROOM host|join [dual-race-inputs]"
    );

TrackContent.LoadInstalled();
byte[]? inputs = args.Length == 4 ? File.ReadAllBytes(args[3]) : null;
if (inputs is not null && (inputs.Length == 0 || inputs.Length % 2 != 0))
    throw new InvalidDataException("Race recording must contain one input byte per seat per tick.");
int frames = inputs?.Length / 2 ?? 260;
bool host = args[2] == "host";
using var connection = LockstepClient.Connect(
    new Uri(args[0]),
    args[1],
    host ? new RaceSetup(37, 0, 3) : null
);
RaceSession? race = null;
int sent = 0,
    played = 0;
var clock = Stopwatch.StartNew();
long nextInput = 0;
long inputPeriod = Stopwatch.Frequency / LockstepClient.TickRate;
try
{
    while (connection.Score == default)
    {
        if (clock.Elapsed > TimeSpan.FromSeconds(90 + frames / 12))
            throw new TimeoutException("Race fixture timed out");
        switch (connection.State)
        {
            case LockstepState.Closed:
                throw new InvalidOperationException(connection.Error);
            case LockstepState.PreparingRace:
                var setup = connection.Setup;
                race ??= new RaceSession(RaceSetup.TrackNumber(setup.Track), true, setup.Seed, laps: setup.Laps);
                connection.TrySendReady();
                break;
            case LockstepState.Racing:
                long now = Stopwatch.GetTimestamp();
                if (sent < frames && now >= nextInput)
                {
                    byte steering = inputs is null
                        ? SampleInput(sent, host)
                        : inputs[2 * sent + (host ? 0 : 1)];
                    if (connection.TrySendInput(steering))
                    {
                        sent++;
                        nextInput = now - nextInput >= inputPeriod ? now + inputPeriod : nextInput + inputPeriod;
                    }
                }
                while (connection.TryReadFrame(out var frame))
                {
                    if (frame.Tick != played)
                        throw new InvalidOperationException("Unexpected tick order.");
                    race!.Tick(frame.PlayerOneInput, frame.PlayerTwoInput);
                    if ((played + 1) % 25 == 0)
                    {
                        uint hash = race.Checksum();
                        if (!connection.TrySendChecksum(played, hash))
                            throw new InvalidOperationException("Failed to report checkpoint.");
                        Console.WriteLine($"{played + 1} {hash:X8}");
                    }
                    played++;
                    if (inputs is not null && race.Finished != (played == frames))
                        throw new InvalidOperationException(
                            $"Replay finish frame differs at tick {played}."
                        );
                    if (played == frames && !connection.TrySendResult(frame.Tick, race.Checksum(), race.Finished ? race.Winner : 0))
                        throw new InvalidOperationException("Failed to report final checkpoint.");
                }
                break;
        }
        Thread.Sleep(1);
    }
    Console.WriteLine($"PASS {played} {race!.Checksum():X8}");
}
finally
{
    race?.Dispose();
}

static byte SampleInput(int tick, bool host)
{
    byte steer = (byte)((host ? tick % 80 < 66 : tick % 110 < 33) ? 2 : 1);
    return tick % 61 == 11 ? (byte)(steer | 4) : steer;
}
