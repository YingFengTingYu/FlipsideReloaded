using System.Numerics;
using System.Runtime.CompilerServices;

namespace Flipside.Game.Racing;

/// <summary>Signed 128-bit fixed point with deterministic integer arithmetic.</summary>
internal static class FixedNumbers
{
    public const int FractionalBits = 52;
    private const long Pi = 14148475504056881;
    private const long HalfPi = 7074237752028440;
    private const long TwoPi = 28296951008113761;
    private const long Ln2 = 3121657384082680;
    private const long AtanThreshold = 1865452045155277;
    private const int MagnitudeBits = 127 - FractionalBits;
    private const ulong Scale = 1ul << FractionalBits;
    private const ulong Mask = Scale - 1;
    public static readonly Int128 Unit = (Int128)Scale;
    public static readonly Int128 NaN = Int128.MinValue;
    public static readonly Int128 NegativeInfinity = Int128.MinValue + 1;
    public static readonly Int128 PositiveInfinity = Int128.MaxValue;
    public static readonly Int128 MaxFinite = Int128.MaxValue - 1;
    private static readonly UInt128 MaximumMagnitude = (UInt128)MaxFinite;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsFinite(Int128 raw) => raw > NegativeInfinity && raw < PositiveInfinity;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long Multiply64(long a, long b, out long low) => IntPtr.Size == sizeof(long)
        ? Math.BigMul(a, b, out low)
        : MultiplyByParts(a, b, out low);

    // On a 32-bit runtime use four word products, without widening both
    // inputs to emulated Int128. Only the upper halves are signed.
    internal static long MultiplyByParts(long a, long b, out long low)
    {
        ulong bottom = (ulong)(uint)a * (uint)b;
        long first = (a >> 32) * (uint)b + (long)(bottom >> 32);
        long second = (b >> 32) * (uint)a + (uint)first;
        low = (second << 32) | (uint)bottom;
        return (a >> 32) * (b >> 32) + (first >> 32) + (second >> 32);
    }

    public static double ToDouble(Int128 raw)
    {
        if (raw == NaN) return double.NaN;
        if (raw == NegativeInfinity) return double.NegativeInfinity;
        if (raw == PositiveInfinity) return double.PositiveInfinity;
        return (double)raw / Scale;
    }

    public static Int128 FromDouble(double number)
    {
        ulong bits = BitConverter.DoubleToUInt64Bits(number);
        bool negative = (bits >> 63) != 0;
        int exponent = (int)((bits >> 52) & 0x7ffu);
        ulong mantissa = bits & ((1ul << 52) - 1);
        if (exponent == 0x7ff) return mantissa == 0 ? Infinity(negative) : NaN;
        if (exponent == 0) return 0;
        if (exponent >= MagnitudeBits + 1023) return Infinity(negative);
        int shift = exponent - 1023 - 52 + FractionalBits;
        if (shift < -53) return 0;
        UInt128 significand = mantissa | (1ul << 52);
        return Finish(shift < 0 ? RoundShift(significand, -shift) : significand << shift, negative);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Int128 Add(Int128 left, Int128 right)
    {
        if (IsFinite(left) && IsFinite(right))
        {
            Int128 sum = unchecked(left + right);
            if (((left ^ sum) & (right ^ sum)) < 0) return Infinity(left < 0);
            return Clamp(sum);
        }
        if (left == NaN || right == NaN) return NaN;
        if (IsFinite(left)) return right;
        if (IsFinite(right) || left == right) return left;
        return NaN;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Int128 Negate(Int128 value)
    {
        if (value == NaN) return NaN;
        if (value == NegativeInfinity) return PositiveInfinity;
        if (value == PositiveInfinity) return NegativeInfinity;
        return -value;
    }

    public static Int128 Subtract(Int128 left, Int128 right) => Add(left, Negate(right));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Int128 Multiply(Int128 left, Int128 right)
    {
        if (!IsFinite(left) || !IsFinite(right))
            return left == NaN || right == NaN || left == 0 || right == 0
                ? NaN : Infinity((left < 0) != (right < 0));

        UInt128 a = Magnitude(left), b = Magnitude(right);
        bool negative = (left < 0) != (right < 0);
        if ((a >> 64) == 0 && (b >> 64) == 0)
        {
            UInt128 product = (UInt128)(ulong)a * (ulong)b;
            return Finish(RoundShift(product, FractionalBits), negative);
        }
        return MultiplyWide(a, b, negative);
    }

    private static Int128 MultiplyWide(UInt128 a, UInt128 b, bool negative)
    {
        ulong aLow = (ulong)a, aHigh = (ulong)(a >> 64);
        ulong bLow = (ulong)b, bHigh = (ulong)(b >> 64);
        UInt128 bottom = (UInt128)aLow * bLow;
        UInt128 crossA = (UInt128)aLow * bHigh;
        UInt128 crossB = (UInt128)aHigh * bLow;
        UInt128 middle = (bottom >> 64) + (ulong)crossA + (ulong)crossB;
        UInt128 lower = ((UInt128)(ulong)middle << 64) | (ulong)bottom;
        UInt128 upper = (UInt128)aHigh * bHigh + (crossA >> 64) + (crossB >> 64) + (middle >> 64);
        if (upper >= Scale) return Infinity(negative);

        UInt128 quotient = (lower >> FractionalBits) | (upper << (128 - FractionalBits));
        if (quotient > MaximumMagnitude) return Infinity(negative);
        ulong remainder = (ulong)lower & Mask;
        if (remainder > Scale / 2 || (remainder == Scale / 2 && (quotient & 1) != 0)) quotient++;
        return Finish(quotient, negative);
    }

    // Compute the full difference (high:low) - a*b, including the borrow.
    // A single signed word is sufficient only if its sign extends to the top.
    private static bool TryResidual(long high, ulong low, long a, long b, out long residue)
    {
        long upper = Multiply64(a, b, out long lower);
        residue = unchecked((long)low - lower);
        return high - upper - (low < (ulong)lower ? 1 : 0) == residue >> 63;
    }

    // The hardware quotient is only a starting point. Subtract its full
    // product from the 116-bit numerator and round the exact integer residue.
    // Wide quotients and residues go through the general division below.
    internal static bool TryDivideSmall(long numerator, long divisor, out long quotient)
    {
        double estimate = (double)numerator * Scale / divisor;
        const long limit = 1L << 62;
        quotient = 0;
        if (estimate < -limit || estimate > limit || divisor == long.MinValue)
            return false;

        quotient = (long)estimate;
        if (!TryResidual(numerator >> (64 - FractionalBits), (ulong)numerator << FractionalBits,
            quotient, divisor, out long residue) || residue == long.MinValue)
            return false;

        long magnitude = Math.Abs(divisor);
        if (Math.Abs(residue) >= magnitude)
        {
            long correction = residue / divisor;
            if (correction < -limit / 2 || correction > limit / 2)
                return false;
            quotient += correction;
            residue -= correction * divisor;
        }
        ulong twice = (ulong)Math.Abs(residue) * 2;
        if (twice > (ulong)magnitude || (twice == (ulong)magnitude && (quotient & 1) != 0))
            quotient += (residue ^ divisor) < 0 ? -1 : 1;
        return true;
    }

    public static Int128 Divide(Int128 left, Int128 right)
    {
        if (IsFinite(left) && IsFinite(right) && right != 0)
        {
            if (right == Unit || left == 0) return left;
            bool negative = (left < 0) != (right < 0);
            UInt128 a = Magnitude(left), b = Magnitude(right);
            if (a > (UInt128.MaxValue >> FractionalBits)) return DivideWide(a, b, negative);

            var (quotient, remainder) = UInt128.DivRem(a << FractionalBits, b);
            if (quotient > MaximumMagnitude) return Infinity(negative);
            UInt128 complement = b - remainder;
            if (remainder > complement || (remainder == complement && (quotient & 1) != 0)) quotient++;
            return Finish(quotient, negative);
        }

        if (left == NaN || right == NaN) return NaN;
        if (!IsFinite(right)) return IsFinite(left) ? 0 : NaN;
        if (left == 0 && right == 0) return NaN;
        return Infinity((left < 0) != (right < 0));
    }

    private static Int128 DivideWide(UInt128 left, UInt128 right, bool negative)
    {
        BigInteger denominator = right;
        BigInteger quotient = BigInteger.DivRem((BigInteger)left << FractionalBits, denominator, out var remainder);
        if (quotient > (BigInteger)MaximumMagnitude) return Infinity(negative);
        var complement = denominator - remainder;
        if (remainder > complement || (remainder == complement && !quotient.IsEven)) quotient++;
        return Finish((UInt128)quotient, negative);
    }

    public static Int128 Remainder(Int128 left, Int128 right)
    {
        if (!IsFinite(left) || right == 0 || right == NaN) return NaN;
        return IsFinite(right) ? left % right : left;
    }

    internal static Int128 Floor(Int128 value) => IsFinite(value) ? Clamp(value & ~(Int128)Mask) : value;

    internal static Int128 Round(Int128 value)
    {
        if (!IsFinite(value)) return value;
        Int128 integral = value & ~(Int128)Mask;
        if ((value & Mask) >= Scale / 2)
            return integral > MaxFinite - Unit ? PositiveInfinity : Clamp(integral + Unit);
        return Clamp(integral);
    }

    public static Int128 Sqrt(Int128 value)
    {
        if (value < 0) return NaN;
        if (value == PositiveInfinity) return value;
        UInt128 raw = (UInt128)value;
        if (raw <= ulong.MaxValue) return SqrtWord((ulong)raw);
        if (raw > (UInt128.MaxValue >> FractionalBits)) return SqrtWide(raw);
        return SqrtScaled(raw << FractionalBits);
    }

    internal static long SqrtWord(ulong raw)
    {
        if (raw == 0) return 0;
        // Only the estimate uses floating point. The nearest root is uniquely
        // defined by -r < scaled - r² <= r, regardless of the initial estimate.
        long r = (long)(Math.Sqrt(raw) * (1 << (FractionalBits / 2)));
        if (!TryResidual((long)(raw >> (64 - FractionalBits)), raw << FractionalBits, r, r, out long residue))
            return (long)SqrtScaled((UInt128)raw << FractionalBits);
        while (residue > r)
        {
            residue -= 2 * r + 1;
            r++;
        }
        while (residue <= -r)
        {
            residue += 2 * r - 1;
            r--;
        }
        return r;
    }

    private static Int128 SqrtScaled(UInt128 scaled)
    {
        UInt128 root = (UInt128)1 << ((Log2(scaled) + 2) / 2);
        while (true)
        {
            UInt128 next = (root + scaled / root) >> 1;
            if (next >= root) return (Int128)(scaled - root * root > root ? root + 1 : root);
            root = next;
        }
    }

    private static Int128 SqrtWide(UInt128 raw)
    {
        BigInteger scaled = (BigInteger)raw << FractionalBits;
        BigInteger root = BigInteger.One << ((int)(scaled.GetBitLength() + 1) / 2);
        while (true)
        {
            BigInteger next = (root + scaled / root) >> 1;
            if (next >= root) return (Int128)(scaled - root * root > root ? root + 1 : root);
            root = next;
        }
    }

    public static Int128 Sin(Int128 value)
    {
        if (!IsFinite(value)) return NaN;
        return SinReduced(AngleRemainder(value));
    }

    private static long SinReduced(long angle)
    {
        if (angle > Pi) angle -= TwoPi;
        if (angle < -Pi) angle += TwoPi;
        if (angle > HalfPi) angle = Pi - angle;
        if (angle < -HalfPi) angle = -Pi - angle;
        long sum = angle, term = angle, square = MultiplySmall(angle, angle);
        for (int i = 2; i <= 22; i += 2)
        {
            term = -RoundSmall(MultiplySmall(term, square), i * (i + 1));
            if (term == 0) break;
            sum += term;
        }
        return sum;
    }

    public static Int128 Cos(Int128 value) => IsFinite(value) ? SinReduced(AngleRemainder(value) + HalfPi) : NaN;

    private static readonly long CosineAtZero = SinReduced(HalfPi);

    internal static void SinCos(long remainder, out long sin, out long cos)
    {
        // Preserve the exact rounded series, including cos(0) = Unit - 1.
        sin = remainder == 0 ? 0 : SinReduced(remainder);
        cos = remainder == 0 ? CosineAtZero : SinReduced(remainder + HalfPi);
    }

    internal static long AngleRemainder(long value) => value > -TwoPi && value < TwoPi ? value : value % TwoPi;

    internal static long AngleRemainder(Int128 value)
    {
        long low = (long)value;
        return (Int128)low == value ? AngleRemainder(low) : (long)(value % TwoPi);
    }
    internal static Int128 Tan(Int128 value) => Divide(Sin(value), Cos(value));

    internal static Int128 Atan(Int128 value)
    {
        if (value == NaN) return NaN;
        if (value == PositiveInfinity) return HalfPi;
        if (value < 0) return -Atan(Negate(value));
        if (value > Unit) return HalfPi - Atan(Divide(Unit, value));
        if (value > AtanThreshold) return Pi / 4 + Atan(Divide(value - Unit, value + Unit));
        long sum = (long)value, term = sum, square = MultiplySmall(sum, sum);
        for (int i = 3; i <= 45; i += 2)
        {
            term = -MultiplySmall(term, square);
            if (term == 0) break;
            sum += RoundSmall(term, i);
        }
        return sum;
    }

    public static Int128 Atan2(Int128 y, Int128 x)
    {
        if (x == NaN || y == NaN) return NaN;
        if (x == 0) return y == 0 ? 0 : y > 0 ? HalfPi : -HalfPi;
        if (!IsFinite(y))
        {
            long quadrant = IsFinite(x) ? HalfPi : x > 0 ? Pi / 4 : Pi - Pi / 4;
            return y > 0 ? quadrant : -quadrant;
        }
        if (!IsFinite(x)) return x > 0 ? 0 : y >= 0 ? Pi : -Pi;
        Int128 vertical = Int128.Abs(y), horizontal = Int128.Abs(x);
        Int128 angle = vertical > horizontal ? HalfPi - Atan(Divide(horizontal, vertical))
            : Atan(Divide(vertical, horizontal));
        if (x < 0) angle = Pi - angle;
        return y < 0 ? -angle : angle;
    }

    internal static Int128 Asin(Int128 value) => value < -Unit || value > Unit
        ? NaN : Atan2(value, Sqrt(Unit - Multiply(value, value)));

    internal static Int128 Acos(Int128 value)
    {
        Int128 angle = Asin(value);
        return angle == NaN ? NaN : HalfPi - angle;
    }

    internal static Int128 Exp(Int128 value)
    {
        if (value == NaN) return NaN;
        if (value > (Int128)MagnitudeBits * Ln2) return PositiveInfinity;
        if (value < -(Int128)(FractionalBits + 1) * Ln2) return 0;
        int exponent = (int)(value / Ln2);
        long remainder = (long)(value - (Int128)exponent * Ln2);
        long sum = (long)Scale, term = sum;
        for (int i = 1; i <= 24; i++)
        {
            term = RoundSmall(MultiplySmall(term, remainder), i);
            if (term == 0) break;
            sum += term;
        }
        if (exponent < 0) return (Int128)RoundShift((UInt128)sum, -exponent);
        UInt128 unsigned = (UInt128)sum;
        return unsigned > (MaximumMagnitude >> exponent) ? PositiveInfinity : (Int128)(unsigned << exponent);
    }

    internal static Int128 Log(Int128 value)
    {
        if (value < 0) return NaN;
        if (value == 0) return NegativeInfinity;
        if (value == PositiveInfinity) return value;
        int exponent = Log2((UInt128)value) - FractionalBits;
        Int128 normalized = exponent < 0 ? value << -exponent : value >> exponent;
        long ratio = (long)Divide(normalized - Unit, normalized + Unit);
        long sum = ratio, term = ratio, square = MultiplySmall(ratio, ratio);
        for (int i = 3; i <= 43; i += 2)
        {
            term = MultiplySmall(term, square);
            if (term == 0) break;
            sum += RoundSmall(term, i);
        }
        return 2 * (Int128)sum + (Int128)exponent * Ln2;
    }

    internal static Int128 Pow(Int128 value, Int128 exponent)
    {
        if (exponent == 0) return Unit;
        if (value == NaN || exponent == NaN) return NaN;
        if (!IsFinite(exponent))
        {
            if (value == Unit || value == -Unit) return Unit;
            return (Magnitude(value) > Scale) == (exponent > 0) ? PositiveInfinity : 0;
        }
        if (!IsFinite(value))
            return exponent < 0 ? 0 : Infinity(value < 0 && (exponent & ((Unit << 1) - 1)) == Unit);
        if (value == 0) return exponent > 0 ? 0 : PositiveInfinity;
        if ((exponent & Mask) != 0) return Exp(Multiply(exponent, Log(value)));
        Int128 integer = exponent >> FractionalBits;
        if (integer < 0)
        {
            integer = -integer;
            value = Divide(Unit, value);
        }
        Int128 result = Unit;
        while (integer > 0)
        {
            if ((integer & 1) != 0) result = Multiply(result, value);
            integer >>= 1;
            if (integer > 0) value = Multiply(value, value);
        }
        return result;
    }

    private static int Log2(UInt128 value) => (value >> 64) != 0
        ? 64 + BitOperations.Log2((ulong)(value >> 64)) : BitOperations.Log2((ulong)value);

    // Polynomial terms are bounded to signed words. Round the signed product to
    // nearest even from its floor and low bits, with the same rounding as Multiply.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long MultiplySmall(long left, long right)
    {
        long upper = Multiply64(left, right, out long lower);
        long quotient = upper << (64 - FractionalBits) | (long)((ulong)lower >> FractionalBits);
        ulong remainder = (ulong)lower & Mask;
        return remainder > Scale / 2 || (remainder == Scale / 2 && (quotient & 1) != 0)
            ? quotient + 1 : quotient;
    }

    internal static long RoundSmall(long numerator, int divisor)
    {
        // Positive small divisors. Derive the remainder from the one quotient
        // even on runtimes that implement DivRem as two software divisions.
        long quotient = numerator / divisor;
        long remainder = numerator - quotient * divisor;
        long twice = Math.Abs(remainder) * 2;
        if (twice > divisor || (twice == divisor && (quotient & 1) != 0)) quotient += numerator < 0 ? -1 : 1;
        return quotient;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 RoundShift(UInt128 value, int shift)
    {
        UInt128 half = (UInt128)1 << (shift - 1);
        UInt128 remainder = value & ((half << 1) - 1);
        UInt128 quotient = value >> shift;
        return remainder > half || (remainder == half && (quotient & 1) != 0) ? quotient + 1 : quotient;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 Magnitude(Int128 value) => value < 0 ? (UInt128)(-value) : (UInt128)value;

    private static Int128 Infinity(bool negative) => negative ? NegativeInfinity : PositiveInfinity;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Int128 Finish(UInt128 magnitude, bool negative) => magnitude > MaximumMagnitude
        ? Infinity(negative) : negative ? -(Int128)magnitude : (Int128)magnitude;

    private static Int128 Clamp(Int128 value) => value <= NegativeInfinity ? NegativeInfinity
        : value >= PositiveInfinity ? PositiveInfinity : value;
}
