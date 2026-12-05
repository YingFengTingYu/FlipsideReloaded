namespace Flipside.Game.Racing;

internal sealed class LightTrail
{
    private readonly List<(b2Vec2 Position, Fix Opacity)> points = [];
    private uint color;
    public Fix length = 50;

    public void SetColor(Fix value) => color = (uint)value;

    public void pushXY(Fix x, Fix y, Fix alpha) => pushPosition(new b2Vec2(x, y), alpha);

    public void pushPosition(b2Vec2 position) => pushPosition(position, Fix.One);

    public void pushPosition(b2Vec2 position, Fix alpha)
    {
        points.Add((position, FixMath.Max(0, FixMath.Min(alpha, 1))));
        if (points.Count > length)
            points.RemoveRange(0, (int)(points.Count - length));
    }

    public void Draw(RaceCamera view)
    {
        if (length <= 0)
            return;
        float px = 0,
            py = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var (point, opacity) = points[i];
            float x = (float)point.x * 32 - view.scrollX,
                y = (float)point.y * 32 - view.scrollY;
            if (i > 0)
                view.Add(
                    new(
                        "",
                        px,
                        py,
                        Opacity: Math.Min(1, i * (float)opacity / (float)length),
                        IsLine: true,
                        EndX: x,
                        EndY: y,
                        Rgb: color,
                        LineWidth: 3,
                        Screen: true
                    )
                );
            px = x;
            py = y;
        }
    }
}
