using System.Buffers.Binary;
using System.Security.Cryptography;
using Flipside.Game;
using Flipside.Game.Racing;

internal static class ReplayChecks
{
    public static void Run()
    {
        VerifyContactRemoval();
        var inputs = File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "track1-dual.inputs")
        );
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var race = new RaceSession(1, true, 37);
        for (int tick = 0; tick < inputs.Length / 2; tick++)
        {
            if (race.Finished)
                throw new InvalidDataException($"Replay ended early at tick {tick}.");
            race.Tick(inputs[tick * 2], inputs[tick * 2 + 1]);
            if (race.Frame == 176 && race.Driver(1).rightAirTime != 0)
                throw new InvalidDataException("Player two lost right-wheel contact earlier than the Adobe recording.");
            for (int seat = 0; seat < 2; seat++)
            {
                var car = race.Driver(seat);
                Record(car.axle);
                Record(car.leftWheel);
                Record(car.rightWheel);
                Append((int)car.lap);
                Append((int)car.rank);
            }
        }
        string fingerprint = Convert.ToHexString(digest.GetHashAndReset());
        if (
            !race.Finished
            || race.Frame != 2660
            || race.Winner != 0
            || race.LevelScore != 1331
            || race.Checksum() != 0x239D3D68u
            || fingerprint != "196218D4D164C7F9AE124D9036F47ACD4221264F4A2AD62F5C8B779312C87136"
        )
            throw new InvalidDataException(
                $"Replay differs at finish. Tick {race.Frame}, score {race.LevelScore}, SHA256 {fingerprint}."
            );
        Console.WriteLine(
            $"All 2660 ticks match the reference on both axles and four wheels. Final state {race.Checksum():X8}."
        );

        void Record(b2Body body)
        {
            var p = body.GetPosition();
            var v = body.GetLinearVelocity();
            Append(p.x.Raw);
            Append(p.y.Raw);
            Append(body.GetAngle().Raw);
            Append(v.x.Raw);
            Append(v.y.Raw);
            Append(body.GetAngularVelocity().Raw);
        }
        void Append(Int128 value)
        {
            Span<byte> bytes = stackalloc byte[16];
            BinaryPrimitives.WriteInt128LittleEndian(bytes, value);
            digest.AppendData(bytes);
        }
    }

    private static void VerifyContactRemoval()
    {
        var first = new b2CircleShape(new b2CircleDef());
        var second = new b2CircleShape(new b2CircleDef());
        var point = new b2ContactPoint { shape1 = first, shape2 = second };
        var standard = new ObservedPhysicsListener();
        standard.RemoveDestroyedPoint(point);
        var game = new ObservedRaceListener();
        game.Remove(point);
        if (standard.Seen != (first, second) || game.Seen != (first, second))
            throw new InvalidDataException("A regular contact-removal callback lost the second shape.");
        game.RemoveDestroyedPoint(point);
        if (game.Seen != (first, first) || point.shape2 != second)
            throw new InvalidDataException("The race did not reproduce the Adobe pair-destruction callback.");
    }

    private sealed class ObservedPhysicsListener : b2ContactListener
    {
        public (b2Shape, b2Shape) Seen;
        public override void Remove(b2ContactPoint point) => Seen = (point.shape1, point.shape2);
    }

    private sealed class ObservedRaceListener : ContactListener
    {
        public (b2Shape, b2Shape) Seen;
        public override void Remove(b2ContactPoint point) => Seen = (point.shape1, point.shape2);
    }
}
