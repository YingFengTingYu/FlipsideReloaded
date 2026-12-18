namespace Flipside.Game.Racing;

// Keep the original quarter-window samples and checksum order as the ring wraps.
internal sealed class AngleHistory(int capacity, int degrees)
{
    private readonly Fix[] angles = new Fix[capacity];
    private readonly Fix tolerance = degrees * FixMath.PI / 180;
    private int start, count;

    public bool IsStalled(Fix angle)
    {
        if (count < angles.Length)
            angles[count++] = angle;
        else
        {
            angles[start] = angle;
            if (++start == angles.Length)
                start = 0;
        }

        if (count < angles.Length)
            return false;
        for (int sample = 1; sample <= 4; sample++)
        {
            int offset = Math.Max(1, sample * count / 4) - 1;
            if (!(FixMath.Abs(angles[start] - angles[(start + offset) % count]) < tolerance))
                return false;
        }
        return true;
    }

    public void WriteState(ref RaceSession.RaceHash hash)
    {
        for (int i = start; i < count; i++)
            hash.Add(angles[i]);
        for (int i = 0; i < start; i++)
            hash.Add(angles[i]);
    }
}
