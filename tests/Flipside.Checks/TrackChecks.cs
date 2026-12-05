using System.Text.Json;
using Flipside.Game;

internal static class TrackChecks
{
    public static void Run(string[] arguments)
    {
        var tracks = arguments.Length == 0 ? Enumerable.Range(0, 16) : arguments.Select(int.Parse);
        foreach (int track in tracks)
        {
            using var race = new RaceSession(track, true, 37);
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{track:D2}.json");
            using var expected = JsonDocument.Parse(File.ReadAllBytes(file));
            foreach (var checkpoint in expected.RootElement.EnumerateArray())
            {
                int frame = checkpoint.GetProperty("tick").GetInt32();
                while (race.Frame < frame)
                    race.Tick(2, 2);
                if (
                    race.ObjectCounts
                    != (
                        checkpoint.GetProperty("count").GetInt32(),
                        checkpoint.GetProperty("joints").GetInt32(),
                        checkpoint.GetProperty("actors").GetInt32()
                    )
                )
                    throw new InvalidDataException(
                        $"Track {track} has unexpected body, joint or actor counts at frame {frame}."
                    );
                int car = 0;
                foreach (var pose in checkpoint.GetProperty("poses").EnumerateArray())
                {
                    var result = race.InspectCar(car);
                    var view = race.View(car);
                    double error =
                        double.Hypot(
                            result.X - pose.GetProperty("x").GetDouble(),
                            result.Y - pose.GetProperty("y").GetDouble()
                        ) * 32;
                    if (
                        Math.Abs(result.ForwardSpeed - pose.GetProperty("speed").GetDouble())
                            > 0.000001
                        || error > 0.00001
                        || Math.Abs(result.Angle - pose.GetProperty("angle").GetDouble()) > 0.000001
                        || view.Lap != pose.GetProperty("lap").GetInt32()
                        || view.Rank != pose.GetProperty("rank").GetInt32()
                    )
                        throw new InvalidOperationException(
                            $"Track {track}, frame {frame}, seat {car + 1}, offset {error:G8} pixels, got {result}, {view}, expected {pose}."
                        );
                    car++;
                }
                var camera = checkpoint.GetProperty("view");
                if (
                    race.View(0).ScrollX != camera.GetProperty("ScrollX").GetInt32()
                    || race.View(0).ScrollY != camera.GetProperty("ScrollY").GetInt32()
                    || race.DrawList(0).Count != checkpoint.GetProperty("draws").GetInt32()
                )
                    throw new InvalidOperationException(
                        $"Track {track}, frame {frame}: unexpected camera/draw count {race.View(0)}, {race.DrawList(0).Count} vs {camera}, {checkpoint.GetProperty("draws")}."
                    );
            }
            Console.WriteLine(
                $"Track {track}: trajectories, ranks, camera and drawing checkpoints matched."
            );
        }
    }
}
