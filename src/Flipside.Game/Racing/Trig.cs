namespace Flipside.Game.Racing;

internal static class Trig
{
    private static readonly Fix[] Sines = Build(FixMath.Sin),
        Cosines = Build(FixMath.Cos);

    private static Fix[] Build(Func<Fix, Fix> trig)
    {
        var values = new Fix[361];
        for (int degrees = 0; degrees < values.Length; degrees++)
            values[degrees] = trig(degrees * FixMath.PI / 180);
        return values;
    }

    private static int Index(Fix degrees)
    {
        degrees %= 360;
        return (int)(degrees < 0 ? degrees + 360 : degrees);
    }

    public static Fix getSin(Fix degrees) => Sines[Index(degrees)];

    public static Fix getCos(Fix degrees) => Cosines[Index(degrees)];
}
