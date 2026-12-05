#nullable disable
using System.Numerics;

namespace Flipside.Game.Racing;

internal sealed class RaceCamera(int columns, int rows, bool split)
{
    public const int OriginalWidth = 550;
    public const int OriginalHeight = 400;
    public int Width { get; private set; } = OriginalWidth;
    public int Height { get; private set; } = split ? OriginalHeight / 2 : OriginalHeight;
    public int StageHeight => split ? OriginalHeight / 2 : OriginalHeight;
    public int TargetScrollX { get; private set; }
    public int TargetScrollY { get; private set; }
    public int scrollX,
        scrollY;
    public readonly List<RaceDraw> Commands = [];

    public void Add(RaceDraw command) => Commands.Add(command);

    public void ScrollTo(int x, int y)
    {
        TargetScrollX = x;
        TargetScrollY = y;
        scrollX = columns * 64 >= OriginalWidth ? Math.Clamp(x, 0, columns * 64 - OriginalWidth) : x;
        scrollY = rows * 64 >= StageHeight ? Math.Clamp(y, 0, rows * 64 - StageHeight) : y;
    }

    public int VisualScrollX(int targetScrollX, int width) => VisualScrollX(columns * 64, targetScrollX, width);

    public int VisualScrollY(int targetScrollY, int height) => ProjectScroll(rows * 64, targetScrollY, StageHeight, height);

    public static int VisualScrollX(int levelWidth, int targetScrollX, int width) =>
        ProjectScroll(levelWidth, targetScrollX, OriginalWidth, width);

    public static int ProjectScroll(int levelSize, int targetScroll, int stageSize, int paneSize)
    {
        int extent = levelSize - paneSize;
        return extent < 0
            ? extent / 2
            : Math.Clamp(targetScroll + stageSize / 2 - paneSize / 2, 0, extent);
    }

    public void SetVisualWindow(RaceCamera original, int width, int height)
    {
        Width = width;
        Height = height;
        scrollX = width == OriginalWidth ? original.scrollX : VisualScrollX(original.TargetScrollX, width);
        scrollY = height == StageHeight ? original.scrollY : VisualScrollY(original.TargetScrollY, height);
    }

    public void blit(string sprite, Fix x, Fix y) => Add(new(sprite, (float)x, (float)y));

    public void drawRotated(
        string sprite,
        Fix x,
        Fix y,
        Fix angle,
        SpriteTint tint = null,
        string blend = ""
    ) =>
        Add(
            new(
                sprite,
                (float)x,
                (float)y,
                (float)angle,
                tint?.Alpha ?? 1,
                blend == "add",
                White: (tint?.RedOffset ?? 0) / 255,
                Screen: blend == "screen",
                Lighten: blend == "lighten"
            )
        );

    public void drawMatrix(string sprite, SpriteMatrix transform)
    {
        var m = transform.Value;
        float sx = MathF.Sqrt(m.M11 * m.M11 + m.M12 * m.M12);
        Add(
            new(
                sprite,
                m.M31,
                m.M32,
                MathF.Atan2(m.M12, m.M11),
                ScaleX: sx,
                ScaleY: sx == 0 ? 0 : m.GetDeterminant() / sx
            )
        );
    }
}

internal sealed class SpriteMatrix
{
    public Matrix3x2 Value = Matrix3x2.Identity;

    public void scale(Fix x, Fix y) => Value *= Matrix3x2.CreateScale((float)x, (float)y);

    public void rotate(Fix angle) => Value *= Matrix3x2.CreateRotation((float)angle);

    public void translate(Fix x, Fix y) => Value *= Matrix3x2.CreateTranslation((float)x, (float)y);
}

internal sealed class SpriteTint
{
    public float Alpha,
        RedOffset;
    private float red;

    public SpriteTint(Fix r, Fix g, Fix b, Fix alpha)
    {
        red = (float)r;
        Alpha = (float)alpha;
    }

    public static SpriteTint WhiteOut(Fix t)
    {
        Fix color = t > 0.5 ? (t - 0.5) * 2 : 0;
        var result = new SpriteTint(color, color, color, t > 0.5 ? 1 : t * 2);
        result.RedOffset = (float)(255 - color * 255);
        return result;
    }

    public void concat(SpriteTint after)
    {
        if (after is null)
            return;
        RedOffset += red * after.RedOffset;
        red *= after.red;
        Alpha *= after.Alpha;
    }
}
