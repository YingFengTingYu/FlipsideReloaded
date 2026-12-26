using Flipside.Game.Racing;

namespace Flipside.Game;

public sealed partial class RaceSession
{
    private const int SkylineWidth = 1781;
    private static readonly (int X, int Y, string Sprite, int Radius)[] Lights = MakeLights();
    private static readonly string[] LapLabels = Enumerable.Range(0, MatchLimits.MaximumLaps + 1)
        .Select(lap => lap.ToString()).ToArray();
    private static readonly string[] LapBanners = LapLabels.Select(label => "Lap " + label).ToArray();
    internal static string LapBanner(int lap) => LapBanners[lap];
    internal static string RankLabel(int rank) => rank switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => "4th" };
    internal const string StartBanner = "Go!", FinalLapBanner = "Final Lap", FinishBanner = "Finish";
    private readonly DrawingPane?[] originalDrawings = new DrawingPane?[2];
    private readonly DrawingPane?[] resizedDrawings = new DrawingPane?[2];

    private readonly record struct DrawSpan(int Start, int Count)
    {
        public Range Range => Start..(Start + Count);
    }

    private struct ActorSpans
    {
        public DrawSpan Back, Front;
    }

    private readonly record struct CarSpan(DrawSpan Parts, int Respawns);

    private sealed class DrawingPane(RaceCamera camera, int carCount, int actorCount)
    {
        public RaceCamera Camera { get; } = camera;
        public readonly CarSpan[] Cars = new CarSpan[carCount];
        public readonly ActorSpans[] Actors = new ActorSpans[actorCount];
        public readonly DrawSpan[] Trails = new DrawSpan[2 * carCount];
        public readonly List<RaceDraw> Interpolated = [];
        public int Frame = -1;
        public int Seconds = -1;
        public string ClockText = "";
        public bool HasTrails;
        public int SkylineStart, SkylineEnd, TrailsStart, TrailsEnd, WorldEnd, StatisticsStart, PromptStart;
        public float PreviousPromptX;
    }

    private readonly record struct Skyline(int FirstCommand, double Start, double End, float Y, float ShiftX, float ShiftY);

    /// <summary>
    /// Returns pane-local world commands followed by statistics and prompts in 550-wide HUD coordinates.
    /// </summary>
    /// <remarks>The command list can be reused by later draws. Copy it to retain a snapshot.</remarks>
    public (IReadOnlyList<RaceDraw> Commands, int StatisticsStart, int PromptStart) DrawLayers(
        int player, float interpolation = 1, int width = RaceCamera.OriginalWidth, int? height = null)
    {
        var drawing = PrepareDrawing(player, width, height);
        return motion is not null && interpolation < 1
            ? Interpolate(drawing, player, Math.Clamp(interpolation, 0, 1))
            : (drawing.Camera.Commands, drawing.StatisticsStart, drawing.PromptStart);
    }

    private static (int, int, string, int)[] MakeLights()
    {
        List<(int X, int Y, string Name, int Radius)> lights = [];
        foreach (int x in new[] { 128, 342, 553, 767 })
            lights.Add((x, 208, "smallLight", 1));
        foreach (int x in new[] { 235, 449, 659, 1024, 1233, 1442, 1651 })
            lights.Add((x, 307, "smallLight", 1));
        foreach (
            int x in new[]
            {
                1075,
                1096,
                1117,
                1143,
                1163,
                1183,
                1492,
                1513,
                1534,
                1560,
                1580,
                1600,
            }
        )
        foreach (int y in new[] { 122, 139, 156 })
            lights.Add((x, y, "largeLight", 3));
        return lights.ToArray();
    }

    public IReadOnlyList<RaceDraw> DrawList(int player) =>
        PrepareDrawing(player, RaceCamera.OriginalWidth).Camera.Commands;

    private static int SkylineX(int track, int scrollX)
    {
        int x = -(int)Math.Floor(scrollX / 4.0) + (track == 0 ? 100 : 300 - track * 200 % 1600);
        while (x > 0)
            x -= SkylineWidth;
        while (x < -SkylineWidth)
            x += SkylineWidth;
        return x;
    }

    private int SkylineY(int scrollY, int height) =>
        SkylineY(game.level.gridHeight * 64, scrollY, PlayerViews == 2, height);

    private static int SkylineY(int levelHeight, int scrollY, bool split, int height) =>
        (int)Math.Floor((levelHeight - RaceCamera.OriginalHeight - (long)scrollY) / 10.0)
        + height - RaceCamera.OriginalHeight + (split ? 100 : 0);

    private static Skyline DrawBackdrops(List<RaceDraw> result, int width, int height, bool split, float x, float y,
        float shiftX = 0, float shiftY = 0)
    {
        float scaleY = height / (split ? RaceCamera.OriginalHeight / 2f : RaceCamera.OriginalHeight);
        float backdropY = split ? -80 * scaleY : 0;
        // The 550-pixel sky has unequal edges. Mirror alternate copies so adjacent edges meet.
        for (long tile = 0; tile < width; tile += 2 * RaceCamera.OriginalWidth)
        {
            result.Add(new("backlayer", tile, backdropY, ScaleY: scaleY));
            if (tile + RaceCamera.OriginalWidth < width)
                result.Add(new("backlayer", tile + 2 * RaceCamera.OriginalWidth, backdropY, ScaleX: -1, ScaleY: scaleY));
        }

        bool original = width == RaceCamera.OriginalWidth;
        // Even the original pair of repeats must cover the left edge at both ends of the tick.
        int leftEdge = original ? 0 : -10;
        double start = x + Math.Max(0, shiftX) <= leftEdge ? x : x - SkylineWidth;
        double end = original ? start + 2.0 * SkylineWidth : width + 10L - (int)Math.Min(0, shiftX);
        int first = result.Count;
        for (double tile = start; tile < end; tile += SkylineWidth)
            result.Add(new("midlayer", (float)tile, y));
        return new(first, start, end, y, shiftX, shiftY);
    }

    private static void DrawSkylineLights(List<RaceDraw> result, Skyline skyline, int width, int height, bool split)
    {
        int lightBottom = height + (split ? 9 : 10);
        for (double copy = skyline.Start; copy < skyline.End; copy += SkylineWidth)
        foreach (var (x, y, sprite, radius) in Lights)
        {
            float lx = (float)(x + copy);
            float ly = y + skyline.Y;
            if (lx + Math.Max(0, skyline.ShiftX) >= -10 && lx + Math.Min(0, skyline.ShiftX) <= width + 10L
                && ly + Math.Max(0, skyline.ShiftY) >= -10 && ly + Math.Min(0, skyline.ShiftY) <= lightBottom)
                result.Add(new(sprite, lx, ly, LightRadius: radius, Screen: true));
        }
    }

    private DrawingPane PrepareDrawing(int player, int width, int? height = null, bool includeTrails = true)
    {
        if ((uint)player >= PlayerViews)
            throw new ArgumentOutOfRangeException(nameof(player));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        var original = game.Cameras[player];
        int paneHeight = height ?? original.StageHeight;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(paneHeight, nameof(height));
        bool originalWidth = width == RaceCamera.OriginalWidth;
        bool originalSize = originalWidth && paneHeight == original.StageHeight;
        var drawings = originalSize ? originalDrawings : resizedDrawings;
        var drawing = drawings[player] ??= new DrawingPane(
            originalSize ? original : new RaceCamera(game.level.gridWidth, game.level.gridHeight, PlayerViews == 2),
            CarCount, game.level.activeList.Count);
        var camera = drawing.Camera;
        if (drawing.Frame == Frame && camera.Width == width && camera.Height == paneHeight && drawing.HasTrails == includeTrails)
            return drawing;
        if (!originalSize)
            camera.SetVisualWindow(original, width, paneHeight);

        var result = camera.Commands;
        result.Clear();
        var view = View(player);
        int sx = camera.scrollX, sy = camera.scrollY;
        int bx = SkylineX(Track, sx), by = SkylineY(sy, paneHeight);
        int previousX = sx, previousY = sy;
        if (motion is { HasPrevious: true })
            (previousX, previousY) = PreviousScroll(player, camera);

        var skyline = DrawBackdrops(result, width, paneHeight, PlayerViews == 2, bx, by,
            MathF.IEEERemainder(SkylineX(Track, previousX) - bx, SkylineWidth), SkylineY(previousY, paneHeight) - by);
        drawing.SkylineStart = skyline.FirstCommand;
        drawing.SkylineEnd = result.Count;

        void Tiles(Tile[,] grid, int margin)
        {
            int firstX = Math.Max(0, (originalSize ? sx : Math.Min(sx, previousX)) / 64 - margin);
            int firstY = Math.Max(0, (originalSize ? sy : Math.Min(sy, previousY)) / 64 - margin);
            int lastX = originalWidth ? sx / 64 + 10 : (int)(((long)Math.Max(sx, previousX) + width + 63) / 64);
            int lastY = originalSize ? sy / 64 + 8 : (int)(((long)Math.Max(sy, previousY) + paneHeight + 63) / 64);
            lastX = Math.Min(grid.GetLength(0), lastX + margin);
            lastY = Math.Min(grid.GetLength(1), lastY + margin);
            for (int x = firstX; x < lastX; x++)
            for (int y = firstY; y < lastY; y++)
                if (grid[x, y] is { } tile)
                    result.Add(new(tile.tileName, x * 64 - sx, y * 64 - sy));
        }
        // The previous camera may still show a sliver of the neighbouring tile.
        Tiles(game.level.bgTileGrid, motion is null ? 0 : 1);
        var actors = game.level.activeList;
        for (int i = 0; i < actors.Count; i++)
        {
            int start = result.Count;
            actors[i].renderBack(camera);
            drawing.Actors[i].Back = new(start, result.Count - start);
        }
        Tiles(game.level.tileGrid, 2);
        for (int i = 0; i < actors.Count; i++)
        {
            int start = result.Count;
            var actor = actors[i];
            actor.render(camera);
            var parts = new DrawSpan(start, result.Count - start);
            if (actor is Car car)
                drawing.Cars[(int)car.index] = new(parts, car.RespawnCount);
            else
                drawing.Actors[i].Front = parts;
        }
        drawing.TrailsStart = result.Count;
        if (includeTrails)
            DrawTrails(camera, drawing.Trails);
        drawing.TrailsEnd = result.Count;
        // The largest snow banks extend up to 142 pixels from their registration point.
        Tiles(game.level.fgTileGrid, originalSize ? 1 : 3);
        drawing.WorldEnd = result.Count;
        DrawSkylineLights(result, skyline, width, paneHeight, PlayerViews == 2);
        int statisticsStart = result.Count;
        int promptStart = statisticsStart;
        if (!Demo)
        {
            result.Add(new("com.nitrome.flipside.PlayerStats", 0, 0));
            int seconds = view.TimeFrames / 25;
            if (seconds != drawing.Seconds)
            {
                drawing.Seconds = seconds;
                drawing.ClockText = $"{seconds / 60}:{seconds % 60:D2}";
            }
            void Label(string text, float x, float y, bool left = false) =>
                result.Add(new("Text_None_", x, y, Text: text, TextLeft: left));
            Label(drawing.ClockText, 78, 16);
            Label(LapLabels[Math.Clamp(view.Lap, 1, TotalLaps)], 200, 16, true);
            Label(LapLabels[TotalLaps], 241, 16, true);
            Label(RankLabel(view.Rank), 346, 16, true);
            promptStart = result.Count;
            if (view.OverlayAge < 29 && view.Overlay.Length > 0)
            {
                const string overlay = "Flipside_fla.overlaycontent_14-";
                var (sprite, title) = view.Overlay switch
                {
                    "three" => (overlay + "1", "3"),
                    "two" => (overlay + "11", "2"),
                    "one" => (overlay + "21", "1"),
                    "start" => (overlay + "31", StartBanner),
                    ['l', 'a', 'p', >= '2' and <= '9'] => (overlay + "41", LapBanner(view.Overlay[3] - '0')),
                    "finallap" => (overlay + "51", FinalLapBanner),
                    _ => (overlay + "61", FinishBanner),
                };
                int yc = PlayerViews == 2 ? (player == 0 ? 100 : 99) : 200;
                float x = PromptX(view.OverlayAge);
                drawing.PreviousPromptX = PromptX(Math.Max(0, view.OverlayAge - 1));
                result.Add(new(sprite, x, yc));
                Label(title, x, yc);
            }
        }
        drawing.StatisticsStart = statisticsStart;
        drawing.PromptStart = promptStart;
        drawing.HasTrails = includeTrails;
        drawing.Frame = Frame;
        return drawing;
    }

    private static float PromptX(int age) =>
        275 + (Math.Clamp(age, 4, 24) - age) * 87.5f;

    private void DrawTrails(RaceCamera camera, DrawSpan[] spans)
    {
        for (int i = 0; i < CarCount; i++)
        {
            Car car = game.cars[i];
            int start = camera.Commands.Count;
            car.lightTrail.Draw(camera);
            int second = camera.Commands.Count;
            spans[2 * i] = new(start, second - start);
            car.lightTrail2.Draw(camera);
            spans[2 * i + 1] = new(second, camera.Commands.Count - second);
        }
    }
}
