using System.Globalization;

namespace Flipside.Game.Racing;

/// <summary>A signed Q76.52 value with deterministic arithmetic and explicit non-finite values.</summary>
public readonly struct Fix : IEquatable<Fix>, IComparable<Fix>
{
    public const int FractionalBits = FixedNumbers.FractionalBits;
    private const ulong FractionMask = (1ul << FractionalBits) - 1;

    public static readonly Fix Zero = default;
    public static readonly Fix One = FromRaw(FixedNumbers.Unit);
    public static readonly Fix Epsilon = FromRaw(1);
    public static readonly Fix MinValue = FromRaw(-FixedNumbers.MaxFinite);
    public static readonly Fix MaxValue = FromRaw(FixedNumbers.MaxFinite);
    public static readonly Fix NaN = FromRaw(FixedNumbers.NaN);
    public static readonly Fix PositiveInfinity = FromRaw(FixedNumbers.PositiveInfinity);
    public static readonly Fix NegativeInfinity = FromRaw(FixedNumbers.NegativeInfinity);

    private Fix(Int128 raw) => Raw = raw;

    public Int128 Raw { get; }
    public bool IsFinite => FixedNumbers.IsFinite(Raw);
    public bool IsNaN => Raw == FixedNumbers.NaN;
    public bool IsInfinity => Raw == FixedNumbers.PositiveInfinity || Raw == FixedNumbers.NegativeInfinity;

    public static Fix FromRaw(Int128 raw) => new(raw);

    public static implicit operator Fix(int value) => FromRaw(FixedNumbers.FromInteger(value));
    public static implicit operator Fix(uint value) => FromRaw(FixedNumbers.FromInteger(value));
    public static implicit operator Fix(double value) => FromRaw(FixedNumbers.FromDouble(value));

    /// <summary>Truncates toward zero, then wraps to 32 bits. Non-finite values convert to zero.</summary>
    public static explicit operator int(Fix value) => unchecked((int)(uint)value);

    /// <summary>Truncates toward zero, then wraps to 32 bits. Non-finite values convert to zero.</summary>
    public static explicit operator uint(Fix value) => FixedNumbers.TruncateToUInt32(value.Raw);

    public static explicit operator float(Fix value) => (float)FixedNumbers.ToDouble(value.Raw);
    public static explicit operator double(Fix value) => FixedNumbers.ToDouble(value.Raw);

    public static Fix operator +(Fix left, Fix right) => FromRaw(FixedNumbers.Add(left.Raw, right.Raw));
    public static Fix operator -(Fix left, Fix right) => FromRaw(FixedNumbers.Subtract(left.Raw, right.Raw));
    public static Fix operator *(Fix left, Fix right) => FromRaw(FixedNumbers.Multiply(left.Raw, right.Raw));
    public static Fix operator /(Fix left, Fix right) => FromRaw(FixedNumbers.Divide(left.Raw, right.Raw));
    public static Fix operator %(Fix left, Fix right) => FromRaw(FixedNumbers.Remainder(left.Raw, right.Raw));
    public static Fix operator +(Fix value) => value;
    public static Fix operator -(Fix value) => FromRaw(FixedNumbers.Negate(value.Raw));
    public static Fix operator ++(Fix value) => value + One;
    public static Fix operator --(Fix value) => value - One;

    public static bool operator ==(Fix left, Fix right) => left.Raw == right.Raw && !left.IsNaN;
    public static bool operator !=(Fix left, Fix right) => !(left == right);

    public static bool operator <(Fix left, Fix right) =>
        FixedNumbers.TryCompare(left.Raw, right.Raw, out int order) && order < 0;

    public static bool operator <=(Fix left, Fix right) =>
        FixedNumbers.TryCompare(left.Raw, right.Raw, out int order) && order <= 0;

    public static bool operator >(Fix left, Fix right) =>
        FixedNumbers.TryCompare(left.Raw, right.Raw, out int order) && order > 0;

    public static bool operator >=(Fix left, Fix right) =>
        FixedNumbers.TryCompare(left.Raw, right.Raw, out int order) && order >= 0;

    /// <summary>Sorts NaN before all other values, following the .NET floating-point comparison contract.</summary>
    public int CompareTo(Fix other) => Raw.CompareTo(other.Raw);

    /// <summary>NaN values compare equal for collection keys, following the .NET floating-point equality contract.</summary>
    public bool Equals(Fix other) => Raw == other.Raw;
    public override bool Equals(object? obj) => obj is Fix other && Equals(other);
    public override int GetHashCode() => Raw.GetHashCode();

    /// <summary>Returns an exact decimal representation using invariant culture.</summary>
    public override string ToString()
    {
        if (!IsFinite)
            return FixedNumbers.ToDouble(Raw).ToString(CultureInfo.InvariantCulture);

        string sign = Raw < 0 ? "-" : "";
        UInt128 magnitude = (UInt128)Int128.Abs(Raw);
        UInt128 whole = magnitude >> FractionalBits;
        ulong fraction = (ulong)(magnitude & FractionMask);
        if (fraction == 0)
            return string.Create(CultureInfo.InvariantCulture, $"{sign}{whole}");

        // A denominator of 2^52 terminates after at most 52 base-ten digits.
        Span<char> digits = stackalloc char[FractionalBits];
        int written = 0;
        while (fraction != 0)
        {
            fraction *= 10;
            digits[written++] = (char)('0' + (fraction >> FractionalBits));
            fraction &= FractionMask;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{sign}{whole}.{digits[..written]}");
    }
}
