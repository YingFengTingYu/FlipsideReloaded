using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Flipside.Game;
using Flipside.Game.Racing;

internal static class CourseReplayChecks
{
    private const uint Seed = 37;
    private const int Laps = 3;
    private const int MaxFrames = 28_000;
    private static readonly FieldInfo ContextField =
        typeof(RaceSession).GetField("game", BindingFlags.Instance | BindingFlags.NonPublic)!;

    public static void Run(string[] args)
    {
        bool record = args.FirstOrDefault() == "--record";
        if (record && args.Length < 2)
            throw new ArgumentException("Specify a recording directory.");
        string directory = record ? Path.GetFullPath(args[1]) : Path.Combine(AppContext.BaseDirectory, "Fixtures");
        int firstTrack = record ? 2 : 0;
        string? prefixDirectory = null;
        if (record && args.Length > 3 && args[2] == "--prefix")
        {
            prefixDirectory = Path.GetFullPath(args[3]);
            firstTrack = 4;
        }
        string[] requested = args[firstTrack..];
        int[] tracks = requested.Length == 0 ? Enumerable.Range(2, 14).ToArray() : requested.Select(int.Parse).ToArray();
        if (tracks.Any(track => track is < 2 or > 15) || tracks.Length != tracks.Distinct().Count())
            throw new ArgumentException("Choose distinct tracks from 2 through 15.");
        if (record)
            Directory.CreateDirectory(directory);
        var failures = new ConcurrentQueue<Exception>();
        Parallel.ForEach(tracks, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) }, track =>
        {
            string name = Path.Combine(directory, $"track{track:D2}-dual");
            try
            {
                if (record)
                    Record(track, name, prefixDirectory is null
                        ? []
                        : File.ReadAllBytes(Path.Combine(prefixDirectory, $"track{track:D2}-dual.inputs")));
                else
                    Verify(track, name);
            }
            catch (Exception error)
            {
                var failure = new InvalidOperationException($"Track {track} failed its fixed-point full race.", error);
                failures.Enqueue(failure);
                Console.Error.WriteLine($"{failure.Message} {error.Message}");
            }
        });
        if (!failures.IsEmpty)
            throw new AggregateException(failures);
    }

    private static void Record(int track, string name, byte[] prefix)
    {
        if (prefix.Length % 2 != 0 || prefix.Length / 2 >= MaxFrames)
            throw new InvalidDataException("Invalid recording prefix length.");
        using var race = Create(track);
        var context = (RaceContext)ContextField.GetValue(race)!;
        using var inputs = new MemoryStream();
        using var fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var first = new ExternalDriver(race, context, 0);
        var second = new ExternalDriver(race, context, 1);
        while (!race.Finished && race.Frame < MaxFrames)
        {
            byte p1 = first.Read(), p2 = second.Read();
            int index = race.Frame * 2;
            if (index < prefix.Length)
            {
                p1 = prefix[index];
                p2 = prefix[index + 1];
            }
            inputs.WriteByte(p1);
            inputs.WriteByte(p2);
            race.Tick(p1, p2);
            AppendFrame(fingerprint, race);
            race.DrainAudio(static _ => { });
        }
        if (!race.Finished)
        {
            File.WriteAllBytes(name + ".unfinished", inputs.ToArray());
            string telemetry = string.Join(" | ", Enumerable.Range(0, race.CarCount).Select(seat =>
            {
                var driver = race.Driver(seat);
                return $"car {seat}: lap {driver.lap}, gate {driver.nextGate.index}, pos {driver.Position().x:F}/{driver.Position().y:F}, AI {driver.aiInstruction}";
            }));
            throw new InvalidOperationException($"No finish at frame {race.Frame}: {telemetry}");
        }

        byte[] recording = inputs.ToArray();
        CourseResult result = Result(race, fingerprint);
        File.WriteAllBytes(name + ".inputs", recording);
        File.WriteAllText(name + ".json", JsonSerializer.Serialize(result) + Environment.NewLine);
        Console.WriteLine($"Recorded track {track}, {result.Frames} ticks, winning seat {result.Winner + 1}.");
    }

    private static void Verify(int track, string name)
    {
        byte[] inputs = File.ReadAllBytes(name + ".inputs");
        var expected = JsonSerializer.Deserialize<CourseResult>(File.ReadAllText(name + ".json"));
        if (inputs.Length != expected.Frames * 2 || expected.Seed != Seed || expected.Laps != Laps)
            throw new InvalidDataException("The recording does not match its frame count, seed or race length.");

        using var race = Create(track);
        using var fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int i = 0; i < inputs.Length; i += 2)
        {
            if (race.Finished)
                throw new InvalidDataException($"The race completed before the recording at tick {race.Frame}.");
            race.Tick(inputs[i], inputs[i + 1]);
            AppendFrame(fingerprint, race);
            race.DrainAudio(static _ => { });
        }

        CourseResult actual = Result(race, fingerprint);
        if (!race.Finished || actual != expected)
            throw new InvalidDataException($"Expected {expected}; replay produced {actual} (finished: {race.Finished}).");
        Console.WriteLine($"PASS track {track}, {actual.Frames} ticks, winning seat {actual.Winner + 1}, state {actual.FinalState}.");
    }

    private static RaceSession Create(int track) => new(track, true, Seed, laps: Laps);

    private static CourseResult Result(RaceSession race, IncrementalHash hash) =>
        new(Seed, Laps, race.Frame, race.Winner, race.LevelScore, race.Checksum().ToString("X8"),
            Convert.ToHexString(hash.GetHashAndReset()));

    private static void AppendFrame(IncrementalHash hash, RaceSession race)
    {
        for (int seat = 0; seat < race.CarCount; seat++)
        {
            Car car = race.Driver(seat);
            AppendBody(car.axle);
            AppendBody(car.leftWheel);
            AppendBody(car.rightWheel);
            Append(car.lap.Raw);
            Append(car.rank.Raw);
            Append(car.nextGate.index.Raw);
        }

        void AppendBody(b2Body body)
        {
            b2Vec2 p = body.GetPosition(), v = body.GetLinearVelocity();
            Append(p.x.Raw);
            Append(p.y.Raw);
            Append(body.GetAngle().Raw);
            Append(v.x.Raw);
            Append(v.y.Raw);
            Append(body.GetAngularVelocity().Raw);
        }

        void Append(Int128 raw)
        {
            Span<byte> bytes = stackalloc byte[16];
            BinaryPrimitives.WriteInt128LittleEndian(bytes, raw);
            hash.AppendData(bytes);
        }
    }

    private readonly record struct CourseResult(uint Seed, int Laps, int Frames, int Winner, int Score,
        string FinalState, string TrajectorySha256);

    // The fixture generator follows the track's authored AI cues and saves ordinary player input bytes.
    // Replay verification consumes those bytes without running this generator.
    private sealed class ExternalDriver(RaceSession race, RaceContext context, int seat)
    {
        private string direction = "r";
        private Fix lap = Fix.Zero;
        private Gate? gate;
        private int lastGateFrame;
        private int escapeUntil;
        private byte escapeControl;
        private uint random = 0x9e3779b9u ^ ((uint)race.Track << 8) ^ (uint)seat;

        public byte Read()
        {
            Car car = race.Driver(seat);
            b2Vec2 position = car.Position();
            int column = (int)FixMath.Floor(position.x / 2);
            int row = (int)FixMath.Floor(position.y / 2);
            string? tile = race.InstructionAt(column, row);
            // Maintain approach speed toward track five's first moving deck.
            if (race.Track == 5 && column is >= 16 and <= 19 && row == 7 && tile == "rs")
                tile = "r";
            if (tile is not (null or "" or "be" or "bd"))
                direction = tile;
            if (gate != car.nextGate || lap != car.lap)
            {
                gate = car.nextGate;
                lap = car.lap;
                lastGateFrame = race.Frame;
                escapeUntil = 0;
            }
            if (race.Frame - lastGateFrame > 420 + 30 * seat)
            {
                if (race.Frame < escapeUntil)
                    return escapeControl;

                uint roll = NextRandom();
                if (roll % 3 == 0)
                {
                    escapeUntil = race.Frame + 13 + (int)(roll >> 8 & 31);
                    escapeControl = (byte)((roll & 1) + 1 + ((roll & 4) != 0 ? 4 : 0));
                    return escapeControl;
                }

                // Allow the normal route to resume between recovery inputs.
                lastGateFrame = race.Frame - 300;
            }
            string instruction = (direction == "i" || direction.StartsWith("i ", StringComparison.Ordinal)) ? Inherit(car) : direction;

            return instruction switch
            {
                "r" => 2,
                "l" => 1,
                "rf" => car.forwardSpeed() > car.cruiseSpeed / 2 ? (byte)2 : (byte)1,
                "lf" => car.forwardSpeed() < -car.cruiseSpeed / 2 ? (byte)1 : (byte)2,
                "ls" => car.wheelSpin > -8 ? (byte)1 : (byte)2,
                "rs" => car.wheelSpin < 8 ? (byte)2 : (byte)1,
                "j" => 4,
                "jl" => car.forwardSpeed() < 0 ? (byte)4 : (byte)2,
                "jr" => car.forwardSpeed() > 0 ? (byte)4 : (byte)1,
                _ => 0,
            };
        }

        private uint NextRandom()
        {
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            return random;
        }

        private string Inherit(Car car)
        {
            string old = car.aiInstruction;
            try
            {
                car.aiInstruction = "i r";
                foreach (ActiveObject actor in context.level.activeList)
                    if (actor.transmitsAI && actor.inheritedAI(car))
                        break;
                return car.aiInstruction[2..];
            }
            finally
            {
                car.aiInstruction = old;
            }
        }
    }
}
