#nullable disable
using System.Globalization;
using System.Xml.Linq;

namespace Flipside.Game.Racing;

internal sealed class Level(RaceContext game, int number, int laps, int width, int height)
{
    public int number { get; } = number;
    public int totalLaps { get; } = laps;
    public int gridWidth { get; } = width;
    public int gridHeight { get; } = height;
    public readonly Tile[,] tileGrid = new Tile[width, height],
        bgTileGrid = new Tile[width, height],
        fgTileGrid = new Tile[width, height];
    public readonly ActiveObject[,] activeGrid = new ActiveObject[width, height];
    public readonly string[,] instructionGrid = new string[width, height];
    public readonly List<ActiveObject> activeList = [];
    public readonly List<Gate> gates = [];
    public Gate startGate;
    public int FinishDelay;

    public bool Contains(int x, int y) => (uint)x < gridWidth && (uint)y < gridHeight;

    public Tile getTile(Fix x, Fix y) => Contains((int)x, (int)y) ? tileGrid[(int)x, (int)y] : null;

    public string DirectionAt(int x, int y) => Contains(x, y) ? instructionGrid[x, y] : null;

    public void Load(XElement source)
    {
        var terrain = Decode("t");
        PlaceTiles(Decode("bt"), bgTileGrid, "btile_");
        PlaceTiles(Decode("ft"), fgTileGrid, "ftile_");
        PlaceTiles(terrain, tileGrid, "tile_");
        for (int y = 0; y < gridHeight; y++)
        for (int x = 0; x < gridWidth; x++)
        {
            var tile = tileGrid[x, y];
            if (tile is null)
                continue;
            bool exposed = false;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (Contains(x + dx, y + dy) && tileGrid[x + dx, y + dy] is null)
                    exposed = true;
            if (exposed)
                tile.makeSolid(terrain[y * gridWidth + x]);
        }
        var gateCells = Decode("g");
        bool start = false;
        for (int i = 0; i < gateCells.Length; i++)
        {
            if (gateCells[i] == "o")
            {
                start = true;
                continue;
            }
            if (!int.TryParse(gateCells[i], out int id))
                continue;
            while (gates.Count <= id)
                gates.Add(null);
            var gate = gates[id] ??= new Gate(id);
            gate.setPosition(i % gridWidth, i / gridWidth, start);
            start = false;
        }
        var present = gates.Where(gate => gate != null).ToArray();
        if (present.Length != 0)
        {
            startGate = present[0];
            var previous = present[^1];
            foreach (var gate in present)
            {
                gate.lastGate = previous;
                previous.nextGate = gate;
                previous = gate;
            }
            startGate.isFirst = true;
            previous.isLast = true;
        }
        var actors = Decode("a");
        for (int i = 0; i < actors.Length; i++)
        {
            if (actors[i] == "-")
                continue;
            int type = int.Parse(actors[i], CultureInfo.InvariantCulture);
            if (type == 0 && game.multiplayerGame && game.cars.Count == 2)
                continue;
            activeList.Add(
                activeGrid[i % gridWidth, i / gridWidth] = Create(
                    type,
                    i % gridWidth,
                    i / gridWidth
                )
            );
        }
        var directions = Decode("i");
        for (int i = 0; i < directions.Length; i++)
            if (directions[i] != "-")
                instructionGrid[i % gridWidth, i / gridWidth] = directions[i];

        string[] Decode(string layer)
        {
            var cells = new List<string>(gridWidth * gridHeight);
            foreach (
                var token in (source.Element(layer)?.Value ?? "").Split(
                    ',',
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
                )
            )
            {
                int separator = token.IndexOf(':');
                string value = separator < 0 ? token : token[..separator].Trim();
                int count =
                    separator < 0
                        ? 1
                        : int.Parse(token.AsSpan(separator + 1), CultureInfo.InvariantCulture);
                for (int i = 0; i < count; i++)
                    cells.Add(value);
            }
            return cells.ToArray();
        }
    }

    private void PlaceTiles(string[] cells, Tile[,] grid, string prefix)
    {
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] == "-")
                continue;
            int x = i % gridWidth,
                y = i / gridWidth;
            var tile = grid[x, y] = new Tile(game, x, y);
            tile.makeSprite(cells[i], prefix);
        }
    }

    private ActiveObject Create(int kind, int x, int y)
    {
        return kind switch
        {
            0 => new Car(game, x, y),
            1 => new Box(game, x, y),
            2 => new BigCircle(game, x, y),
            3 => new Peg(game, x, y),
            4 => new Chunks(game, x, y),
            5 => new Catflap(game, x, y),
            6 => new LiftBridge(game, x, y),
            7 => new RopeBridge(game, x, y),
            8 => new Turnstile(game, x, y),
            9 => new WreckingBall(game, x, y),
            10 => Configure(new Catcher(game, x, y), actor => actor.setup(false)),
            11 => Configure(new Catcher(game, x, y), actor => actor.setup(true)),
            12 => Configure(new HangingPlatform(game, x, y), actor => actor.setup(false)),
            13 => Configure(new HangingPlatform(game, x, y), actor => actor.setup(true)),
            14 => Configure(new Seesaw(game, x, y), actor => actor.setup(false)),
            15 => Configure(new Seesaw(game, x, y), actor => actor.setup(true)),
            16 => Configure(new SpinningShape(game, x, y), actor => actor.setup(0, true)),
            17 => Configure(new SpinningShape(game, x, y), actor => actor.setup(0, false)),
            18 => Configure(new SpinningShape(game, x, y), actor => actor.setup(1, true)),
            19 => Configure(new SpinningShape(game, x, y), actor => actor.setup(1, false)),
            20 => Configure(new SpinningShape(game, x, y), actor => actor.setup(2, true)),
            21 => Configure(new SpinningShape(game, x, y), actor => actor.setup(2, false)),
            22 => Configure(new SpinningShape(game, x, y), actor => actor.setup(3, true)),
            23 => Configure(new SpinningShape(game, x, y), actor => actor.setup(3, false)),
            24 => Configure(new AcceleratorBlock(game, x, y), actor => actor.setup(0, false)),
            25 => Configure(new AcceleratorBlock(game, x, y), actor => actor.setup(0, true)),
            26 => Configure(new AcceleratorBlock(game, x, y), actor => actor.setup(1, false)),
            27 => Configure(new AcceleratorBlock(game, x, y), actor => actor.setup(1, true)),
            28 => Configure(new AcceleratorBlock(game, x, y), actor => actor.setup(2, false)),
            29 => Configure(new AcceleratorBlock(game, x, y), actor => actor.setup(2, true)),
            30 => Configure(new AcceleratorBlock(game, x, y), actor => actor.setup(3, false)),
            31 => Configure(new AcceleratorBlock(game, x, y), actor => actor.setup(3, true)),
            32 => Configure(new ForceBlock(game, x, y), actor => actor.setup(0)),
            33 => Configure(new ForceBlock(game, x, y), actor => actor.setup(1)),
            34 => Configure(new ForceBlock(game, x, y), actor => actor.setup(2)),
            35 => Configure(new ForceBlock(game, x, y), actor => actor.setup(3)),
            36 => Configure(new ForceBlock(game, x, y), actor => actor.setup(4)),
            37 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(true, false, false, false)
            ),
            38 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(false, true, false, false)
            ),
            39 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(true, true, false, false)
            ),
            40 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(false, false, true, false)
            ),
            41 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(true, false, true, false)
            ),
            42 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(false, true, true, false)
            ),
            43 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(true, true, true, false)
            ),
            44 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(false, false, false, true)
            ),
            45 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(true, false, false, true)
            ),
            46 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(false, true, false, true)
            ),
            47 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(true, true, false, true)
            ),
            48 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(false, false, true, true)
            ),
            49 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(true, false, true, true)
            ),
            50 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(false, true, true, true)
            ),
            51 => Configure(new LaserEmitterBlock(game, x, y), actor =>
                actor.setup(true, true, true, true)
            ),
            52 => Configure(new Button(game, x, y), actor => actor.setup(1)),
            53 => Configure(new Button(game, x, y), actor => actor.setup(2)),
            54 => Configure(new Button(game, x, y), actor => actor.setup(3)),
            55 => Configure(new Trapdoor(game, x, y), actor => actor.setup(1, false)),
            56 => Configure(new Trapdoor(game, x, y), actor => actor.setup(2, false)),
            57 => Configure(new Trapdoor(game, x, y), actor => actor.setup(3, false)),
            58 => Configure(new Trapdoor(game, x, y), actor => actor.setup(1, true)),
            59 => Configure(new Trapdoor(game, x, y), actor => actor.setup(2, true)),
            60 => Configure(new Trapdoor(game, x, y), actor => actor.setup(3, true)),
            61 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(1, 0)),
            62 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(-1, 0)),
            63 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(2, 0)),
            64 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(-2, 0)),
            65 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(3, 0)),
            66 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(-3, 0)),
            67 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(5, 0)),
            68 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(-5, 0)),
            69 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(10, 0)),
            70 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(-10, 0)),
            71 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, 1)),
            72 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, -1)),
            73 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, 2)),
            74 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, -2)),
            75 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, 3)),
            76 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, -3)),
            77 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, 5)),
            78 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, -5)),
            79 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, 10)),
            80 => Configure(new SlidingPlatform(game, x, y), actor => actor.setup(0, -10)),
            _ => throw new InvalidDataException($"Unknown track actor {kind}."),
        };
        static T Configure<T>(T actor, Action<T> setup)
        {
            setup(actor);
            return actor;
        }
    }

    public void Advance()
    {
        foreach (var actor in activeList)
            actor.advance();
        for (int i = 0; i < game.Cameras.Length; i++)
        {
            var car = game.cars[i];
            if (!car.finished)
                game.Cameras[i]
                    .ScrollTo(
                        (int)FixMath.Floor(car.getCenterX() * 32) - 275,
                        (int)FixMath.Floor(car.getCenterY() * 32) - game.Cameras[i].Height / 2
                    );
        }
        if (
            game.cars[0].finished
            && (!game.multiplayerGame || game.cars[1].finished)
            && game.CompletedAt < 0
            && ++FinishDelay > 200
        )
        {
            game.Winner = game.cars[0].rank == 1 ? 0 : 1;
            game.CompletedAt = game.frameNumber;
        }
    }
}
