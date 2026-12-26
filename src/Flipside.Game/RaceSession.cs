using Flipside.Content;
using Flipside.Game.Racing;

namespace Flipside.Game;

public sealed partial class RaceSession : IDisposable
{
    private readonly RaceContext game;
    private const int StepsPerTick = 5;
    private static readonly Fix Step = (Fix)1 / 125;
    public int Track { get; }
    public int TotalLaps => game.level.totalLaps;
    public bool Demo => game.demoGame;
    public int PlayerViews => game.Cameras.Length;
    public int Frame => game.frameNumber;
    public bool Finished => game.CompletedAt >= 0;
    public int Winner => game.Winner;
    public bool PlayerWon => Winner == 0;
    public int CarCount => game.cars.Count;
    public int LevelScore => (int)game.levelScore();

    public RaceSession(int track, bool multiplayer, uint seed = 1, bool demo = false, int laps = 3)
    {
        if (track is < 0 or >= MatchLimits.TrackCount)
            throw new ArgumentOutOfRangeException(nameof(track));
        if (laps is < MatchLimits.MinimumLaps or > MatchLimits.MaximumLaps)
            throw new ArgumentOutOfRangeException(nameof(laps));
        Track = track;
        game = new RaceContext(TrackContent.Read(track), track, laps, multiplayer, demo, seed);
    }

    public void Tick(byte p1, byte p2)
    {
        if (Finished)
            return;
        CapturePreviousMotion();
        game.FirstControls = p1;
        game.SecondControls = p2;
        game.frameNumber++;
        game.introTime = Demo ? 120 : Math.Min(Frame, 120);
        if (!Demo && Frame is 20 or 50 or 80 or 110)
        {
            string label = Frame switch
            {
                20 => "three",
                50 => "two",
                80 => "one",
                _ => "start",
            };
            game.overlay.doOverlay(label);
            game.overlay2.doOverlay(label);
            game.PlaySound(Frame == 110 ? nameof(FlipsideResources.SoundGo) : nameof(FlipsideResources.SoundCountdown));
        }
        for (int i = 0; i < StepsPerTick; i++)
        {
            game.world.Step(Step, 2);
            game.level.Advance();
        }
        game.UpdateRankings();
    }

    public RaceView View(int player)
    {
        var car = game.cars[player];
        var camera = game.Cameras[player];
        var overlay = player == 0 ? game.overlay : game.overlay2;
        int elapsed = (car.finished ? (int)car.finishFrameNumber : Frame) - 120;
        return new(
            camera.scrollX,
            camera.scrollY,
            (int)car.lap,
            (int)car.rank,
            Math.Max(0, elapsed),
            overlay.Text,
            Frame - overlay.Frame
        );
    }

    public (double X, double Y, double Angle, double ForwardSpeed, double CruiseSpeed) InspectCar(
        int index
    )
    {
        var car = game.cars[index];
        var position = car.axle.GetPosition();
        return (
            (double)position.x,
            (double)position.y,
            (double)car.axle.GetAngle(),
            (double)car.forwardSpeed(),
            (double)car.cruiseSpeed
        );
    }

    internal Car Driver(int seat) => game.cars[seat];

    internal (int Bodies, int Joints, int Actors) ObjectCounts =>
        (game.world.m_bodyCount, game.world.m_jointCount, game.level.activeList.Count);

    public string? InstructionAt(int x, int y) => game.level.DirectionAt(x, y);

    internal bool InCountdown => !Demo && Frame < RaceContext.IntroDuration;

    // Inspect the constructed track, so presentation never has to parse level codes.
    internal HashSet<string> TrackSounds()
    {
        var cues = new HashSet<string>(StringComparer.Ordinal);
        foreach (var actor in game.level.activeList)
        {
            switch (actor)
            {
                case AcceleratorBlock: cues.Add(nameof(FlipsideResources.SoundAccelerator)); break;
                case ForceBlock: cues.Add(nameof(FlipsideResources.SoundForceBlock)); break;
                case LaserEmitterBlock: cues.Add(nameof(FlipsideResources.SoundLaser)); break;
                case Button:
                    cues.Add(nameof(FlipsideResources.SoundButtonOn));
                    cues.Add(nameof(FlipsideResources.SoundButtonOff));
                    break;
            }
        }
        return cues;
    }

    public void DrainAudio(Action<string> play)
    {
        foreach (string cue in game.Sounds)
            play(cue);
        game.Sounds.Clear();
    }

    public void Dispose() => game.Sounds.Clear();
}
