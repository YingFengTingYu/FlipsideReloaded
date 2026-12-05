using System.Runtime.InteropServices;
using Flipside.Game.Racing;

namespace Flipside.Game;

/// <summary>A title-demo frame that can be drawn at any viewport size without accessing the simulation.</summary>
public sealed record TitleRaceFrame(
    int LevelWidth, int TargetX, int SkylineY, int OriginalX, RaceDraw[] Original, RaceDraw[] World,
    int ForegroundStart, int TrailsStart, int TrailsCount, int LevelHeight = 0, int TargetY = 0, int OriginalY = 0);

public sealed partial class RaceSession
{
    public TitleRaceFrame CaptureTitleFrame()
    {
        if (Track != 0 || !Demo)
            throw new InvalidOperationException("A title frame requires the demo race.");

        int levelWidth = game.level.gridWidth * 64;
        int levelHeight = game.level.gridHeight * 64;
        var drawing = PrepareDrawing(0, levelWidth, levelHeight, includeTrails: false);
        // A viewport the size of the level has zero scroll on both axes.
        var world = CollectionsMarshal.AsSpan(drawing.Camera.Commands)[drawing.SkylineEnd..drawing.WorldEnd].ToArray();
        var original = PrepareDrawing(0, RaceCamera.OriginalWidth);
        var camera = original.Camera;
        return new(levelWidth, camera.TargetScrollX, SkylineY(camera.scrollY, RaceCamera.OriginalHeight), camera.scrollX,
            camera.Commands.ToArray(), world, drawing.TrailsStart - drawing.SkylineEnd,
            original.TrailsStart, original.TrailsEnd - original.TrailsStart, levelHeight, camera.TargetScrollY, camera.scrollY);
    }

    public static IReadOnlyList<RaceDraw> DrawTitleFrame(TitleRaceFrame frame, int width, List<RaceDraw> output,
        int height = RaceCamera.OriginalHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (width == RaceCamera.OriginalWidth && height == RaceCamera.OriginalHeight)
            return frame.Original;

        int scrollX = RaceCamera.VisualScrollX(frame.LevelWidth, frame.TargetX, width);
        int scrollY = height == RaceCamera.OriginalHeight || frame.LevelHeight == 0 ? frame.OriginalY
            : RaceCamera.ProjectScroll(frame.LevelHeight, frame.TargetY, RaceCamera.OriginalHeight, height);
        int skylineY = frame.LevelHeight > 0 ? SkylineY(frame.LevelHeight, scrollY, false, height)
            : frame.SkylineY + height - RaceCamera.OriginalHeight;
        output.Clear();
        var skyline = DrawBackdrops(output, width, height, false, SkylineX(0, scrollX), skylineY);
        AddWorldCommands(frame.World.AsSpan(0, frame.ForegroundStart), scrollX, scrollY, width, height, output);
        // The retained trail commands use the original camera as their origin.
        AddWorldCommands(frame.Original.AsSpan(frame.TrailsStart, frame.TrailsCount),
            scrollX - frame.OriginalX, scrollY - frame.OriginalY, width, height, output);
        AddWorldCommands(frame.World.AsSpan(frame.ForegroundStart), scrollX, scrollY, width, height, output);
        DrawSkylineLights(output, skyline, width, height, false);
        return output;
    }

    private static void AddWorldCommands(ReadOnlySpan<RaceDraw> commands, int scrollX, int scrollY,
        int width, int height, List<RaceDraw> output)
    {
        foreach (ref readonly RaceDraw part in commands)
        {
            float x = part.X - scrollX;
            float y = part.Y - scrollY;
            if (part.IsLine)
            {
                float endX = part.EndX - scrollX;
                float endY = part.EndY - scrollY;
                float halfWidth = part.LineWidth * 0.5f;
                if (Math.Max(x, endX) + halfWidth > 0 && Math.Min(x, endX) - halfWidth < width &&
                    Math.Max(y, endY) + halfWidth > 0 && Math.Min(y, endY) - halfWidth < height)
                    output.Add(part with { X = x, Y = y, EndX = endX, EndY = endY });
            }
            else if (part.Sprite is { } sprite && InTitlePane(sprite, x, y, width, height))
                output.Add(part with { X = x, Y = y });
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
