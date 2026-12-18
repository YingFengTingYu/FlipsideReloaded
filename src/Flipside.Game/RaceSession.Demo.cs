using System.Runtime.InteropServices;
using Flipside.Game.Racing;

namespace Flipside.Game;

/// <summary>A title-demo frame that can be drawn at any viewport size without accessing the simulation.</summary>
public sealed record TitleRaceFrame(
    int LevelWidth, int TargetX, int SkylineY, int OriginalX, RaceDraw[] Original, RaceDraw[] World,
    int ForegroundStart, int TrailsStart, int TrailsCount, int LevelHeight = 0, int TargetY = 0, int OriginalY = 0)
{
    // Only live frames have motion data. The embedded opening precedes the first camera update.
    internal readonly record struct Car(Range Parts, int Respawns, Range Trail, Range SecondTrail);
    internal Car[] Cars { get; init; } = [];
    internal int OriginalCount { get; init; } = Original.Length;
    internal int WorldCount { get; init; } = World.Length;
}

public sealed partial class RaceSession
{
    public TitleRaceFrame CaptureTitleFrame() => CaptureTitleFrame(null);

    // Only the menu producer recycles retired snapshots. Public captures keep
    // independent, exact-length arrays and can be retained indefinitely.
    internal TitleRaceFrame CaptureTitleFrame(TitleRaceFrame? retired)
    {
        if (Track != 0 || !Demo)
            throw new InvalidOperationException("A title frame requires the demo race.");

        int levelWidth = game.level.gridWidth * 64;
        int levelHeight = game.level.gridHeight * 64;
        var drawing = PrepareDrawing(0, levelWidth, levelHeight, includeTrails: false);
        // A viewport the size of the level has zero scroll on both axes.
        var world = CollectionsMarshal.AsSpan(drawing.Camera.Commands)[drawing.SkylineEnd..drawing.WorldEnd];
        var original = PrepareDrawing(0, RaceCamera.OriginalWidth);
        var camera = original.Camera;
        var cars = retired?.Cars.Length == CarCount ? retired.Cars : new TitleRaceFrame.Car[CarCount];
        for (int i = 0; i < cars.Length; i++)
        {
            var car = drawing.Cars[i];
            int start = car.Parts.Start - drawing.SkylineEnd;
            cars[i] = new(start..(start + car.Parts.Count), car.Respawns,
                original.Trails[2 * i].Range, original.Trails[2 * i + 1].Range);
        }
        return new(levelWidth, camera.TargetScrollX, SkylineY(camera.scrollY, RaceCamera.OriginalHeight), camera.scrollX,
            Capture(CollectionsMarshal.AsSpan(camera.Commands), retired?.Original), Capture(world, retired?.World),
            drawing.TrailsStart - drawing.SkylineEnd,
            original.TrailsStart, original.TrailsEnd - original.TrailsStart, levelHeight, camera.TargetScrollY, camera.scrollY)
            { Cars = cars, OriginalCount = camera.Commands.Count, WorldCount = world.Length };

        static RaceDraw[] Capture(ReadOnlySpan<RaceDraw> commands, RaceDraw[]? storage)
        {
            if (storage is null)
                return commands.ToArray();
            if (storage.Length < commands.Length)
                storage = new RaceDraw[Math.Max(commands.Length, storage.Length * 5 / 4)];
            commands.CopyTo(storage);
            return storage;
        }
    }

    public static IReadOnlyList<RaceDraw> DrawTitleFrame(TitleRaceFrame frame, int width, List<RaceDraw> output,
        int height = RaceCamera.OriginalHeight, TitleRaceFrame? previous = null, float interpolation = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (interpolation >= 1 || previous is null || previous.Cars.Length == 0 ||
            previous.Cars.Length != frame.Cars.Length || previous.Cars[0].Respawns != frame.Cars[0].Respawns)
            previous = null;
        if (previous is null && width == RaceCamera.OriginalWidth && height == RaceCamera.OriginalHeight)
        {
            if (frame.OriginalCount == frame.Original.Length)
                return frame.Original;
            output.Clear();
            output.AddRange(frame.Original.AsSpan(0, frame.OriginalCount));
            return output;
        }

        float alpha = Math.Clamp(interpolation, 0, 1);
        var (x, y, skyX, skyY) = TitleView(frame, width, height);
        if (previous is not null)
        {
            var before = TitleView(previous, width, height);
            float weight = 1 - alpha;
            x += (before.X - x) * weight;
            y += (before.Y - y) * weight;
            skyX += MathF.IEEERemainder(before.SkyX - skyX, SkylineWidth) * weight;
            skyY += (before.SkyY - skyY) * weight;
            if (skyX > 0)
                skyX -= SkylineWidth;
            else if (skyX < -SkylineWidth)
                skyX += SkylineWidth;
        }
        output.Clear();
        var skyline = DrawBackdrops(output, width, height, false, skyX, skyY);
        int worldStart = output.Count;
        output.AddRange(frame.World.AsSpan(0, frame.ForegroundStart));
        int trailsStart = output.Count;
        if (previous is null)
            output.AddRange(frame.Original.AsSpan(frame.TrailsStart, frame.TrailsCount));
        else
            BlendTitleCars(previous, frame, output, worldStart, alpha);
        int trailsEnd = output.Count;
        output.AddRange(frame.World.AsSpan(frame.ForegroundStart, frame.WorldCount - frame.ForegroundStart));

        // Project and cull in place after blending, so tiles can enter from either edge.
        var commands = CollectionsMarshal.AsSpan(output);
        int visible = worldStart;
        Project(commands[worldStart..trailsStart], x, y);
        Project(commands[trailsStart..trailsEnd], x - frame.OriginalX, y - frame.OriginalY);
        Project(commands[trailsEnd..], x, y);
        output.RemoveRange(visible, output.Count - visible);
        DrawSkylineLights(output, skyline, width, height, false);
        return output;

        void Project(ReadOnlySpan<RaceDraw> parts, float scrollX, float scrollY)
        {
            foreach (ref readonly RaceDraw part in parts)
            {
                float px = part.X - scrollX;
                float py = part.Y - scrollY;
                if (part.IsLine)
                {
                    float endX = part.EndX - scrollX;
                    float endY = part.EndY - scrollY;
                    float halfWidth = part.LineWidth * 0.5f;
                    if (Math.Max(px, endX) + halfWidth > 0 && Math.Min(px, endX) - halfWidth < width &&
                        Math.Max(py, endY) + halfWidth > 0 && Math.Min(py, endY) - halfWidth < height)
                        output[visible++] = part with { X = px, Y = py, EndX = endX, EndY = endY };
                }
                else if (part.Sprite is { } sprite && InTitlePane(sprite, px, py, width, height))
                    output[visible++] = part with { X = px, Y = py };
            }
        }
    }

    private static (float X, float Y, float SkyX, float SkyY) TitleView(TitleRaceFrame frame, int width, int height)
    {
        int scrollX = RaceCamera.VisualScrollX(frame.LevelWidth, frame.TargetX, width);
        int scrollY = height == RaceCamera.OriginalHeight || frame.LevelHeight == 0 ? frame.OriginalY
            : RaceCamera.ProjectScroll(frame.LevelHeight, frame.TargetY, RaceCamera.OriginalHeight, height);
        int skylineY = frame.LevelHeight > 0 ? SkylineY(frame.LevelHeight, scrollY, false, height)
            : frame.SkylineY + height - RaceCamera.OriginalHeight;
        return (scrollX, scrollY, SkylineX(0, scrollX), skylineY);
    }

    private static void BlendTitleCars(TitleRaceFrame previous, TitleRaceFrame frame, List<RaceDraw> output,
        int worldStart, float alpha)
    {
        // Parts are in world pixels. Both trails are retained relative to their original camera.
        var delta = ((float)(frame.OriginalX - previous.OriginalX), (float)(frame.OriginalY - previous.OriginalY));
        for (int i = 0; i < frame.Cars.Length; i++)
        {
            var before = previous.Cars[i];
            var now = frame.Cars[i];
            if (before.Respawns != now.Respawns)
            {
                output.AddRange(frame.Original.AsSpan(now.Trail));
                output.AddRange(frame.Original.AsSpan(now.SecondTrail));
                continue;
            }
            BlendParts(previous.World.AsSpan(before.Parts), frame.World.AsSpan(now.Parts),
                CollectionsMarshal.AsSpan(output)[worldStart..][now.Parts], 0, 0, 1 - alpha, matchBySlot: true);
            BlendTrail(previous.Original.AsSpan(before.Trail), frame.Original.AsSpan(now.Trail), output, delta, alpha);
            BlendTrail(previous.Original.AsSpan(before.SecondTrail), frame.Original.AsSpan(now.SecondTrail), output, delta, alpha);
        }
    }

    private static bool InTitlePane(string sprite, float x, float y, int width, int height)
    {
        // Include the widest authored overhang in each tile group, including slopes and snow banks.
        if (sprite.StartsWith("btile_", StringComparison.Ordinal))
            return x + 64 > 0 && x < width && y + 64 > 0 && y < height;
        if (sprite.StartsWith("tile_", StringComparison.Ordinal))
            return x + 128 > 0 && x - 64 < width && y + 128 > 0 && y - 64 < height;
        if (sprite.StartsWith("ftile_", StringComparison.Ordinal))
            return x + 142 > 0 && x - 76 < width && y + 142 > 0 && y - 77 < height;
        return true;
    }
}
