using WindEngine.Resources.Loaders;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Flipside.Game;
using Flipside.Game.Racing;
using WindEngine;
using WindEngine.Resources;

internal static class FlashSamples
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo ContextField = typeof(RaceSession).GetField("game", Fields)!;
    private static readonly FieldInfo OwnedBodies = typeof(ActiveObject).GetField("ownedBodies", Fields)!;

    public static void Run(string[] args)
    {
        if (args.Length < 5 || args[4] is not ("solo" or "dual"))
            throw new ArgumentException("Usage: flash-samples OUTPUT_DIR INPUT_DIR MAX_FRAMES STRIDE (solo|dual) [--diagnose FIRST LAST] [tracks...]");
        string output = Path.GetFullPath(args[0]);
        string inputs = Path.GetFullPath(args[1]);
        int frames = int.Parse(args[2]), stride = int.Parse(args[3]);
        bool dual = args[4] == "dual";
        if (frames < 1 || stride < 1)
            throw new ArgumentException("The frame count and stride must be positive.");
        int start = 5;
        (int First, int Last)? diagnose = null;
        if (args.Length > 5 && args[5] == "--diagnose")
        {
            if (!dual || args.Length < 8 || int.Parse(args[6]) < 121 || int.Parse(args[7]) < int.Parse(args[6]))
                throw new ArgumentException("Substep diagnostics require a dual race after the countdown.");
            diagnose = (int.Parse(args[6]), int.Parse(args[7]));
            start = 8;
        }
        int[] tracks = args.Length > start ? args[start..].Select(int.Parse).ToArray() : Enumerable.Range(1, 15).ToArray();

        Directory.CreateDirectory(output);
        using var resources = new ResourceManager();
        resources.Register(new BinaryResourceLoader());
        resources.MountAssetCatalog("flipside", "Flipside.catalog");

        foreach (int track in tracks)
        {
            using var level = resources.Get<BinaryResource>(new ResourceId("flipside", $"Level{track:D2}")).Load();
            Sample(track, dual, frames, stride, inputs, output, Sha(level.Value.Bytes.Span), diagnose);
        }
    }

    private static void Sample(int track, bool dual, int frames, int stride, string inputPath, string output, string levelSha,
        (int First, int Last)? diagnose)
    {
        string stem = Path.Combine(inputPath, track == 1 ? "track1-dual" : $"track{track:D2}-dual");
        byte[] inputs = File.ReadAllBytes(File.Exists(stem + ".inputs") ? stem + ".inputs" : stem + ".unfinished");
        if (!dual)
            for (int i = 1; i < inputs.Length; i += 2)
                inputs[i] = 0;
        int laps = 3;
        if (File.Exists(stem + ".json"))
        {
            using var metadata = JsonDocument.Parse(File.ReadAllText(stem + ".json"));
            laps = metadata.RootElement.GetProperty("Laps").GetInt32();
        }

        using var race = new RaceSession(track, dual, 37, laps: laps);
        var context = (RaceContext)ContextField.GetValue(race)!;
        var watched = SelectObstacles(context);
        var bodies = watched.Select(entry => new object[] { entry.Index, entry.Role, Body(entry.Body) }).ToArray();
        List<object[]> rows = [];
        List<object[]> checkpoints = [];
        Capture(0);
        int count = Math.Min(frames, inputs.Length / 2);
        for (int i = 0; i < count && !race.Finished; i++)
        {
            byte first = inputs[i * 2], second = inputs[i * 2 + 1];
            int next = race.Frame + 1;
            if (diagnose is { } range && range.First <= next && next <= range.Last)
                StepAndRecord(first, second);
            else
                race.Tick(first, second);
            race.DrainAudio(static _ => { });
            if (race.Frame % stride == 0 || i == count - 1 || race.Finished)
                Capture(first | second << 3);
        }

        var trace = new
        {
            runtime = "Flipside C# Q76.52",
            track,
            seed = 37,
            dual,
            levelSha256 = levelSha,
            inputsSha256 = Sha(inputs),
            randomState = context.RandomState,
            bodies,
            rows,
            checkpoints,
        };
        File.WriteAllText(Path.Combine(output, $"track{track:D2}.json"), JsonSerializer.Serialize(trace) + Environment.NewLine);
        Console.WriteLine($"C# track {track:D2}: {rows.Count} observations through frame {race.Frame}; {bodies.Length} watched obstacle bodies.");

        void StepAndRecord(byte first, byte second)
        {
            context.FirstControls = first;
            context.SecondControls = second;
            context.frameNumber++;
            for (int substep = 1; substep <= 5; substep++)
            {
                context.world.Step((Fix)1 / 125, 2);
                Checkpoint(substep, "physics");
                context.level.Advance();
                Checkpoint(substep, "actors");
            }
            context.UpdateRankings();
        }

        void Checkpoint(int substep, string phase)
        {
            Car car = race.Driver(1);
            b2Body[] parts = [car.axle, car.leftWheel, car.rightWheel];
            var contacts = new List<double?[]>();
            for (var contact = context.world.m_contactList; contact != null; contact = contact.m_next)
            {
                if (contact.m_manifoldCount == 0)
                    continue;
                b2Body first = contact.m_shape1.m_body, second = contact.m_shape2.m_body;
                int part = Array.IndexOf(parts, first);
                b2Body other = second;
                if (part < 0)
                {
                    part = Array.IndexOf(parts, second);
                    other = first;
                }
                if (part < 0)
                    continue;
                var m = contact.GetManifolds()[0];
                var p = m.points[0];
                b2Vec2 q = other.GetPosition();
                contacts.Add([part, Number(q.x), Number(q.y), Number(m.normal.x), Number(m.normal.y),
                    Number(p.normalImpulse), Number(p.tangentImpulse), Number(contact.m_toi)]);
            }
            checkpoints.Add([race.Frame, substep, phase, Body(car.axle), Number(car.axle.m_force.x)!, contacts]);
        }

        void Capture(int mask)
        {
            var cars = new object?[race.CarCount][];
            for (int seat = 0; seat < cars.Length; seat++)
            {
                Car car = race.Driver(seat);
                cars[seat] =
                [
                    Body(car.axle), Body(car.leftWheel), Body(car.rightWheel), Number(car.lap), Number(car.rank),
                    Number(car.nextGate.index), Number(car.leftAirTime), Number(car.rightAirTime),
                    Number(car.destructionTimer), car.aiInstruction,
                ];
            }
            rows.Add([race.Frame, mask, cars, watched.Select(entry => new object[] { entry.Index, Body(entry.Body) }).ToArray()]);
        }
    }

    private static List<(int Index, string Role, b2Body Body)> SelectObstacles(RaceContext context)
    {
        var numbers = new Dictionary<b2Body, int>();
        for (var body = context.world.GetBodyList(); body != null; body = body.GetNext())
            numbers.Add(body, numbers.Count);

        var watched = new List<(int Index, string Role, b2Body Body)>();
        var kinds = new HashSet<Type>();
        foreach (var actor in context.level.activeList)
        {
            if (actor is not (HangingPlatform or LiftBridge or RopeBridge or Catflap or Button or SlidingPlatform))
                continue;
            if (!kinds.Add(actor.GetType()))
                continue;
            var moving = ((List<b2Body>)OwnedBodies.GetValue(actor)!).Where(body => !body.IsStatic()).ToArray();
            if (moving.Length == 0)
                continue;
            string label = actor.GetType().Name;
            if (actor is RopeBridge)
            {
                b2Body plank = moving[moving.Length / 2];
                watched.Add((numbers[plank], label, plank));
            }
            else
            {
                foreach (b2Body body in moving.Take(2))
                    watched.Add((numbers[body], label, body));
            }
        }
        return watched;
    }

    private static double?[] Body(b2Body body)
    {
        b2Vec2 p = body.GetPosition(), v = body.GetLinearVelocity();
        return [Number(p.x), Number(p.y), Number(body.GetAngle()), Number(v.x), Number(v.y), Number(body.GetAngularVelocity())];
    }

    private static double? Number(Fix value) => value.IsFinite ? (double)value : null;
    private static string Sha(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
