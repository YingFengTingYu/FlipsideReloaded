namespace Flipside.Game.Racing;

internal sealed class LightTrail
{
    // Trails are presentation-only. Store the world pixels once and project
    // them for each camera without moving the older samples on every push.
    private readonly Queue<(float X, float Y, float Opacity)> points = new(64);
    private uint color;
    public Fix length = 50;

    public void SetColor(Fix value) => color = (uint)value;

    public void Push(Fix x, Fix y, Fix alpha)
    {
        points.Enqueue(((float)x * 32, (float)y * 32, (float)FixMath.Max(0, FixMath.Min(alpha, 1))));
        // The original fractional length keeps the last partially visible segment.
        int remove = (int)(points.Count - length);
        while (remove-- > 0)
            points.Dequeue();
    }

    public void Draw(RaceCamera view)
    {
        if (length <= 0)
            return;
        float px = 0,
            py = 0;
        float visibleLength = (float)length;
        int i = 0;
        foreach (var (worldX, worldY, opacity) in points)
        {
            float x = worldX - view.scrollX,
                y = worldY - view.scrollY;
            if (i > 0)
                view.Add(
                    new(
                        "",
                        px,
                        py,
                        Opacity: Math.Min(1, i * opacity / visibleLength),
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
            i++;
        }
    }
}
