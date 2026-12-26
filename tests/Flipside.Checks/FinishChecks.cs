using Flipside.Game;

internal static class FinishChecks
{
    public static void Run(bool dual, int laps, string? recordInputs, Action<RaceSession>? verify = null)
    {
        using var session = new RaceSession(1, dual, 37, laps: laps);
        Drive(session, recordInputs);
        verify?.Invoke(session);
    }

    internal static void Drive(RaceSession session, string? recordInputs = null)
    {
        bool dual = session.PlayerViews == 2;
        using var recording = recordInputs == null ? null : File.Create(recordInputs);
        string[] direction = ["r", "r"];
        for (int tick = 0; tick < 4000 && !session.Finished; tick++)
        {
            byte first = Input(0),
                second = dual ? Input(1) : (byte)0;
            recording?.WriteByte(first);
            recording?.WriteByte(second);
            session.Tick(first, second);
        }
        if (!session.Finished)
            throw new Exception("The recorded drivers did not complete the circuit.");
        if (!dual && session.Frame - session.View(0).TimeFrames != 160)
            throw new Exception("Legacy single-player completion ticks differ from the HUD offset.");
        Console.WriteLine(
            $"Finished in {session.Frame} frames, winning seat {session.Winner + 1}, level score {session.LevelScore}, state {session.Checksum():X8}."
        );

        byte Input(int seat)
        {
            var pose = session.InspectCar(seat);
            var tile = session.InstructionAt(
                (int)Math.Floor(pose.X / 2),
                (int)Math.Floor(pose.Y / 2)
            );
            if (tile is "l" or "r" or "rf" or "lf")
                direction[seat] = tile;
            bool right = direction[seat] switch
            {
                "r" => true,
                "l" => false,
                // Reverse earlier on the title circuit's tight turn.
                "rf" => pose.ForwardSpeed > (session.Track == 0 ? pose.CruiseSpeed : pose.CruiseSpeed / 2),
                _ => pose.ForwardSpeed >= -pose.CruiseSpeed / 2,
            };
            return right ? (byte)2 : (byte)1;
        }
    }
}
