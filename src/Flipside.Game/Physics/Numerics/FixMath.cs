namespace Flipside.Game.Racing;

/// <summary>Mathematical functions evaluated using the shared Q76.52 arithmetic.</summary>
public static class FixMath
{
    public static readonly Fix PI = (Fix)Math.PI;

    public static Fix Floor(Fix value) => Fix.FromRaw(FixedNumbers.Floor(value.Raw));
    public static Fix Ceiling(Fix value) => Fix.FromRaw(FixedNumbers.Ceiling(value.Raw));

    /// <summary>Rounds to the nearest integer. Midpoints round toward positive infinity.</summary>
    public static Fix Round(Fix value) => Fix.FromRaw(FixedNumbers.Round(value.Raw));

    public static Fix Sqrt(Fix value) => Fix.FromRaw(FixedNumbers.Sqrt(value.Raw));

    public static Fix Sin(Fix value) => Fix.FromRaw(FixedNumbers.Sin(value.Raw));
    public static Fix Cos(Fix value) => Fix.FromRaw(FixedNumbers.Cos(value.Raw));
    public static Fix Tan(Fix value) => Fix.FromRaw(FixedNumbers.Tan(value.Raw));
    public static Fix Asin(Fix value) => Fix.FromRaw(FixedNumbers.Asin(value.Raw));
    public static Fix Acos(Fix value) => Fix.FromRaw(FixedNumbers.Acos(value.Raw));
    public static Fix Atan(Fix value) => Fix.FromRaw(FixedNumbers.Atan(value.Raw));
    public static Fix Atan2(Fix y, Fix x) => Fix.FromRaw(FixedNumbers.Atan2(y.Raw, x.Raw));

    public static Fix Exp(Fix value) => Fix.FromRaw(FixedNumbers.Exp(value.Raw));
    public static Fix Log(Fix value) => Fix.FromRaw(FixedNumbers.Log(value.Raw));
    public static Fix Pow(Fix value, Fix exponent) => Fix.FromRaw(FixedNumbers.Pow(value.Raw, exponent.Raw));

    public static Fix Abs(Fix value) => value.Raw < 0 ? -value : value;

    public static Fix Min(Fix left, Fix right) =>
        left.IsNaN || right.IsNaN ? Fix.NaN : left.Raw <= right.Raw ? left : right;

    public static Fix Max(Fix left, Fix right) =>
        left.IsNaN || right.IsNaN ? Fix.NaN : left.Raw >= right.Raw ? left : right;
}
