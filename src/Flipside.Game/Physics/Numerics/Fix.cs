using System.Globalization;
using System.Runtime.CompilerServices;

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

    // Keep the full two's-complement value. Most physics operands fit in one signed
    // word, even on runtimes where Int128 operators are implemented in managed code.
    private readonly ulong low;
    private readonly long high;
    private Fix(long high, ulong low) => (this.high, this.low) = (high, low);
    private Fix(long raw) : this(raw >> 63, (ulong)raw) { }
    private bool FitsInt64 => high == (long)low >> 63;

    public Int128 Raw => (Int128)(((UInt128)(ulong)high << 64) | low);
    public bool IsFinite => !IsNaN && !IsInfinity;
    public bool IsNaN => high == long.MinValue && low == 0;
    public bool IsInfinity => (high == long.MaxValue && low == ulong.MaxValue) || (high == long.MinValue && low == 1);

    public static Fix FromRaw(Int128 raw) => new((long)(raw >> 64), (ulong)(UInt128)raw);

    internal Fix Floor() => high is long.MinValue or long.MaxValue
        ? FromRaw(FixedNumbers.Floor(Raw)) : new(high, low & ~FractionMask);

    internal Fix Sqrt() => high == 0
        ? new(FixedNumbers.SqrtWord(low)) : FromRaw(FixedNumbers.Sqrt(Raw));

    internal void SinCos(out Fix sin, out Fix cos)
    {
        if (!IsFinite)
        {
            sin = cos = NaN;
            return;
        }
        long angle = FitsInt64 ? FixedNumbers.AngleRemainder((long)low) : FixedNumbers.AngleRemainder(Raw);
        FixedNumbers.SinCos(angle, out long s, out long c);
        sin = new(s);
        cos = new(c);
    }

    public static implicit operator Fix(int value) => new(value >> (64 - FractionalBits), (ulong)value << FractionalBits);
    public static implicit operator Fix(uint value) => new(value >> (64 - FractionalBits), (ulong)value << FractionalBits);
    public static implicit operator Fix(double value) => value == 0 ? Zero : value == 1 ? One : FromRaw(FixedNumbers.FromDouble(value));

    /// <summary>Truncates toward zero, then wraps to 32 bits. Non-finite values convert to zero.</summary>
    public static explicit operator int(Fix value) => unchecked((int)(uint)value);

    /// <summary>Truncates toward zero, then wraps to 32 bits. Non-finite values convert to zero.</summary>
    public static explicit operator uint(Fix value)
    {
        if (!value.IsFinite) return 0;
        uint whole = (uint)(value.low >> FractionalBits) | (uint)value.high << (64 - FractionalBits);
        return value.high < 0 && (value.low & FractionMask) != 0 ? unchecked(whole + 1) : whole;
    }

    public static explicit operator float(Fix value) => (float)(double)value;
    public static explicit operator double(Fix value) => value.FitsInt64
        ? (double)(long)value.low / (1L << FractionalBits) : FixedNumbers.ToDouble(value.Raw);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Fix operator +(Fix left, Fix right)
    {
        if (left.high is < -1 or > 0 || right.high is < -1 or > 0)
            return FromRaw(FixedNumbers.Add(left.Raw, right.Raw));
        ulong sum = unchecked(left.low + right.low);
        return new(left.high + right.high + (sum < left.low ? 1 : 0), sum);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Fix operator -(Fix left, Fix right)
    {
        if (left.high is < -1 or > 0 || right.high is < -1 or > 0)
            return FromRaw(FixedNumbers.Subtract(left.Raw, right.Raw));
        ulong difference = unchecked(left.low - right.low);
        return new(left.high - right.high - (left.low < right.low ? 1 : 0), difference);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Fix operator *(Fix left, Fix right)
    {
        if (!left.FitsInt64 || !right.FitsInt64)
            return FromRaw(FixedNumbers.Multiply(left.Raw, right.Raw));
        if (left.low == 0 || right.low == 0)
            return Zero;

        // The arithmetic shift gives the floor for either sign. Round up at
        // more than half a unit, or on an odd tie, carrying into the high word.
        long upper = FixedNumbers.Multiply64((long)left.low, (long)right.low, out long lower);
        ulong result = ((ulong)upper << (64 - FractionalBits)) | ((ulong)lower >> FractionalBits);
        long high = upper >> FractionalBits;
        ulong remainder = (ulong)lower & FractionMask;
        const ulong half = 1ul << (FractionalBits - 1);
        if (remainder > half || (remainder == half && (result & 1) != 0))
        {
            result = unchecked(result + 1);
            if (result == 0) high++;
        }
        return new(high, result);
    }

    public static Fix operator /(Fix left, Fix right)
    {
        if (left.FitsInt64 && right.low != 0)
        {
            if (right.high == 0 && (right.low & FractionMask) == 0)
                return right == One ? left : new(FixedNumbers.RoundSmall((long)left.low, (int)(right.low >> FractionalBits)));
            if (right.FitsInt64 && FixedNumbers.TryDivideSmall((long)left.low, (long)right.low, out long raw))
                return new(raw);
        }
        return FromRaw(FixedNumbers.Divide(left.Raw, right.Raw));
    }

    public static Fix operator %(Fix left, Fix right) => FromRaw(FixedNumbers.Remainder(left.Raw, right.Raw));
    public static Fix operator +(Fix value) => value;
    // Infinities are symmetric. Unchecked negation leaves the NaN bit pattern unchanged.
    public static Fix operator -(Fix value) =>
        new(value.low == 0 ? unchecked(-value.high) : ~value.high, unchecked(0ul - value.low));
    public static Fix operator ++(Fix value) => value + One;
    public static Fix operator --(Fix value) => value - One;

    public static bool operator ==(Fix left, Fix right) => left.Equals(right) && !left.IsNaN;
    public static bool operator !=(Fix left, Fix right) => !(left == right);

    // NaN has the smallest signed raw value, so only the lower operand needs testing.
    public static bool operator <(Fix left, Fix right) =>
        !left.IsNaN && (left.high == right.high ? left.low < right.low : left.high < right.high);

    public static bool operator <=(Fix left, Fix right) =>
        !left.IsNaN && (left.high == right.high ? left.low <= right.low : left.high < right.high);

    public static bool operator >(Fix left, Fix right) => right < left;
    public static bool operator >=(Fix left, Fix right) => right <= left;

    /// <summary>Sorts NaN before all other values, following the .NET floating-point comparison contract.</summary>
    public int CompareTo(Fix other) => Raw.CompareTo(other.Raw);

    /// <summary>NaN values compare equal for collection keys, following the .NET floating-point equality contract.</summary>
    public bool Equals(Fix other) => low == other.low && high == other.high;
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
