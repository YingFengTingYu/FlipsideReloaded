#nullable disable
namespace Flipside.Game.Racing;

internal sealed class RaceContext
{
    public const int IntroDuration = 120;
    public readonly List<Car> cars = [];
    public readonly bool[] Buttons = new bool[4];
    public readonly RaceCamera[] Cameras;
    public readonly RaceOverlay overlay,
        overlay2;
    public readonly Level level;
    public readonly b2World world;
    public readonly bool multiplayerGame,
        demoGame;
    public Fix acceleratorLastSound,
        forceLastSound,
        forceLastFrame,
        forceDisabled;
    public Fix player1Score,
        player2Score,
        score;
    public int frameNumber,
        introTime,
        Winner,
        CompletedAt = -1;
    public byte FirstControls,
        SecondControls;
    public uint RandomState;
    public readonly List<string> Sounds = [];
    private readonly Car[] standings;
    private readonly Dictionary<string, string[]> blockFrames = new(StringComparer.Ordinal);

    // Force and accelerator blocks share two idle frames and six glow frames.
    public string[] BlockFrames(string sprite)
    {
        if (!blockFrames.TryGetValue(sprite, out var names))
        {
            names = new string[8];
            for (int i = 0; i < names.Length; i++)
                names[i] = $"{sprite}-{i + 1}";
            blockFrames.Add(sprite, names);
        }
        return names;
    }

    public RaceContext(
        System.Xml.Linq.XElement data,
        int track,
        int laps,
        bool multiplayer,
        bool demo,
        uint seed
    )
    {
        multiplayerGame = multiplayer;
        demoGame = demo;
        RandomState = seed == 0 ? 0x9e3779b9 : seed;
        int width = (int)data.Attribute("w"),
            height = (int)data.Attribute("h");
        var bounds = new b2AABB();
        bounds.lowerBound.Set(0, 0);
        bounds.upperBound.Set(width * 2, height * 2);
        world = new b2World(bounds, new b2Vec2(), true) { m_blockAllocator = new b2Contact.Pool() };
        world.SetContactListener(new ContactListener());
        int players = multiplayer && !demo ? 2 : 1;
        Cameras = Enumerable
            .Range(0, players)
            .Select(_ => new RaceCamera(width, height, players == 2))
            .ToArray();
        overlay = new RaceOverlay(this);
        overlay2 = new RaceOverlay(this);
        level = new Level(this, track, laps, width, height);
        level.Load(data);
        standings = new Car[cars.Count];
        introTime = demo ? IntroDuration : 0;
    }

    public Fix NextRandom()
    {
        uint state = RandomState;
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        RandomState = state;
        return Fix.FromRaw((Int128)state << (Fix.FractionalBits - 32));
    }

    public bool KeyDown(int code)
    {
        var controls = code >= 65 ? SecondControls : FirstControls;
        int bit = code switch
        {
            37 or 65 => 1,
            39 or 68 => 2,
            38 or 87 => 4,
            _ => 0,
        };
        return (controls & bit) != 0;
    }

    public void PlaySound(string cue) => Sounds.Add(cue);

    public bool onScreen(Fix x, Fix y)
    {
        foreach (var view in Cameras)
            if (
                x > view.scrollX - 50
                && x < view.scrollX + 600
                && y > view.scrollY - 50
                && y < view.scrollY + view.Height + 50
            )
                return true;
        return false;
    }

    public Fix levelScore() =>
        cars[0].rank == 1 && cars[0].finished
            ? FixMath.Max(0, FixMath.Round(2000 * (1 - cars[0].finishFrameNumber / 6000)))
            : 0;

    public void UpdateRankings()
    {
        cars.CopyTo(standings);
        Array.Sort(standings, CompareCars);
        for (int index = 0; index < standings.Length; index++)
            standings[index].rank = index + 1;
    }

    private static int CompareCars(Car a, Car b)
    {
        if (ReferenceEquals(a, b))
            return 0;
        if (a.finished && b.finished)
            return a.rank < b.rank ? -1 : 1;
        if (a.finished)
            return -1;
        if (b.finished)
            return 1;
        if (a.lap != b.lap)
            return a.lap < b.lap ? 1 : -1;
        if (a.nextGate.index != b.nextGate.index)
        {
            if (a.nextGate.isFirst)
                return -1;
            if (b.nextGate.isFirst)
                return 1;
            return a.nextGate.index < b.nextGate.index ? 1 : -1;
        }
        return a.nextGate.fromLast(a.Position()) < b.nextGate.fromLast(b.Position()) ? 1 : -1;
    }
}

internal sealed class RaceOverlay(RaceContext game)
{
    public string Text = "";
    public int Frame = -100;

    public void doOverlay(string text)
    {
        Text = text;
        Frame = game.frameNumber;
    }
}

internal sealed class BodyTags
{
    public ActiveObject activeObject;
    public Car car;
    public Tile tile;
    public Chunks chunk;
    public SpinningShape spinningShape;
    public AcceleratorBlock acceleratorBlock;
    public ForceBlock forceBlock;
    public bool contactMade,
        contactHeld,
        contactLost;
}

internal static class RaceMath
{
    public static int Sign(Fix x) =>
        x > 0 ? 1
        : x < 0 ? -1
        : 0;

    public static bool Truth(bool value) => value;

    public static bool Truth(Fix value) => value != 0 && !value.IsNaN;

    public static bool Truth(int value) => value != 0;

    public static bool Truth<T>(T value)
        where T : class => value != null && (value is not string text || text.Length != 0);

    public static bool IsNumeric(string text) =>
        double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out _);

    public static Fix MoveTowards(Fix from, Fix to, Fix step) =>
        from < to ? FixMath.Min(from + step, to) : FixMath.Max(from - step, to);

    public static string Slice(this string value, int start, int length = int.MaxValue) =>
        start >= value.Length ? "" : value.Substring(start, Math.Min(length, value.Length - start));
}
