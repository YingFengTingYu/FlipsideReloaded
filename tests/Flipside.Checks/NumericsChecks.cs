using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using Flipside.Game.Racing;

internal static class NumericsChecks
{
    public static void Run()
    {
        CheckSpecialValues();
        CheckMath();
        CheckWordBoundaries();
        CheckWordProducts();
        CheckDivisionRounding();
        CheckWideArithmetic();
        CheckBox2D();
        Console.WriteLine("PASS Q76.52 bounds, rounding, invariant formatting, and deterministic Box2D motion.");
    }

    private static void CheckSpecialValues()
    {
        Fix nan = Fix.NaN;
        Fix otherNaN = Fix.FromRaw(nan.Raw);
        Require(Fix.FractionalBits == 52 && Fix.One.Raw == (Int128)1 << 52, "Fixed-point scale");
        Require(Fix.Zero == default && Fix.Epsilon.Raw == 1, "Zero and epsilon");
        Require(Fix.MinValue.Raw == -Fix.MaxValue.Raw, "Symmetric finite bounds");
        Require(Fix.MinValue.IsFinite && Fix.PositiveInfinity.IsInfinity && !nan.IsFinite, "Classification");
        Require(nan != otherNaN && nan.Equals(otherNaN), "NaN comparison and collection equality");
        Require(!(nan < 0) && !(nan <= 0) && !(nan > 0) && !(nan >= 0), "Unordered NaN");
        Require(nan.CompareTo(Fix.NegativeInfinity) < 0, "NaN sort order");
        Require((Fix.MaxValue + 1) == Fix.PositiveInfinity, "Positive overflow");
        Require((Fix.MinValue - 1) == Fix.NegativeInfinity, "Negative overflow");
        Require((Fix.PositiveInfinity + Fix.NegativeInfinity).IsNaN, "Opposite infinities");
        Require((Fix.Zero / Fix.Zero).IsNaN && Fix.One / Fix.Zero == Fix.PositiveInfinity, "Zero division");
        Require(Fix.One % Fix.PositiveInfinity == Fix.One, "Remainder by infinity");
        Require((Fix.PositiveInfinity % Fix.One).IsNaN, "Remainder of infinity");
        Require((Fix.Epsilon * 0.5).Raw == 0 && (3 * Fix.Epsilon * 0.5).Raw == 2, "Multiply ties to even");
        Require((Fix.Epsilon / 2).Raw == 0 && (3 * Fix.Epsilon / 2).Raw == 2, "Divide ties to even");
        Require((int)(Fix)(-3.75) == -3 && (uint)(Fix)(-1.75) == uint.MaxValue, "Integer truncation and wrap");
        Require((int)(Fix)int.MinValue == int.MinValue && (uint)(Fix)uint.MaxValue == uint.MaxValue, "Integer round trips");
        Require((int)Fix.PositiveInfinity == 0 && float.IsNegativeInfinity((float)Fix.NegativeInfinity), "Non-finite casts");
        Require(double.IsNaN((double)nan), "Double NaN");
        Fix counter = -1;
        Require(counter++ == -1 && counter == 0 && --counter == -1, "Increment and decrement");

        CultureInfo savedCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Require(((Fix)(-12.375)).ToString() == "-12.375", "Invariant fraction");
            Require(Fix.PositiveInfinity.ToString() == "Infinity" && nan.ToString() == "NaN", "Invariant specials");
            Require(
                Fix.Epsilon.ToString() == "0.0000000000000002220446049250313080847263336181640625",
                "Exact epsilon formatting"
            );
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
        }
    }

    private static void CheckMath()
    {
        Require(FixMath.PI.Raw == 14_148_475_504_056_880, "Fixed-point conversion of Math.PI");
        Require(FixMath.Floor(-2.375) == -3 && FixMath.Ceiling(-2.375) == -2, "Negative floor and ceiling");
        Require(FixMath.Round(-2.5) == -2 && FixMath.Round(2.5) == 3, "Round half toward positive infinity");
        Require(FixMath.Abs(Fix.NegativeInfinity) == Fix.PositiveInfinity, "Absolute infinity");
        Require(FixMath.Min(22, -1) == -1 && FixMath.Max(22, -1) == 22, "Finite Min and Max");
        Require(FixMath.Min(1, Fix.NaN).IsNaN && FixMath.Max(Fix.NaN, 1).IsNaN, "NaN extrema");
        Require(FixMath.Sqrt(-1).IsNaN && FixMath.Log(0) == Fix.NegativeInfinity, "Invalid domains");
        Require(FixMath.Pow(Fix.NaN, 0) == Fix.One, "Zero exponent");

        Near(FixMath.Sqrt(7), Math.Sqrt(7), "Square root");
        Near(FixMath.Sin(0.82), Math.Sin(0.82), "Sine");
        Near(FixMath.Cos(-0.3), Math.Cos(-0.3), "Cosine");
        Near(FixMath.Tan(0.7), Math.Tan(0.7), "Tangent");
        Near(FixMath.Asin(0.7), Math.Asin(0.7), "Arcsine");
        Near(FixMath.Acos(-0.7), Math.Acos(-0.7), "Arccosine");
        Near(FixMath.Atan(-3), Math.Atan(-3), "Arctangent");
        Near(FixMath.Atan2(-4.25, -2), Math.Atan2(-4.25, -2), "Atan2 quadrant");
        Near(FixMath.Exp(1.75), Math.Exp(1.75), "Exponential");
        Near(FixMath.Log(12), Math.Log(12), "Logarithm");
        Near(FixMath.Pow(3, -1.25), Math.Pow(3, -1.25), "Fractional exponent");
        Require(FixMath.Pow(-2, 9) == -512, "Integer exponent");
    }

    private static void CheckWideArithmetic()
    {
        const int sampleCount = 2048;
        BigInteger scale = BigInteger.One << Fix.FractionalBits;
        BigInteger max = (BigInteger)Fix.MaxValue.Raw;
        var random = new Random(86252);
        Span<byte> bytes = stackalloc byte[16];
        for (int i = 0; i < sampleCount; i++)
        {
            random.NextBytes(bytes);
            BigInteger left = (BigInteger)(BinaryPrimitives.ReadInt128LittleEndian(bytes) >> (i % 100));
            random.NextBytes(bytes);
            BigInteger right = (BigInteger)(BinaryPrimitives.ReadInt128LittleEndian(bytes) >> (i * 29 % 110));
            Fix a = Fix.FromRaw((Int128)left);
            Fix b = Fix.FromRaw((Int128)right);
            if (!a.IsFinite || !b.IsFinite)
                continue;

            Require((a + b).Raw == Clamp(left + right, max), "Wide addition");
            Require((a - b).Raw == Clamp(left - right, max), "Wide subtraction");
            Require((a * b).Raw == Clamp(RoundEven(left * right, scale), max), "Wide multiplication");
            CheckRoot(FixMath.Abs(a));
            if (right != 0)
            {
                Require((a / b).Raw == Clamp(RoundEven(left * scale, right), max), "Wide division");
                Require((a % b).Raw == (Int128)(left % right), "Wide remainder");
            }

            CheckText(a, scale);
        }
        CheckText(Fix.MinValue, scale);
        CheckText(Fix.MaxValue, scale);
        Console.WriteLine($"Compared {sampleCount} seeded fixed-point pairs with an independent BigInteger reference.");
    }

    private static void CheckWordBoundaries()
    {
        Int128 unit = Fix.One.Raw;
        Int128[] values =
        [
            Fix.MinValue.Raw, -(Int128)ulong.MaxValue - 1, -((Int128)1 << 63) - 1, long.MinValue,
            long.MinValue + 1, -unit, -unit / 2, -3, -1, 0, 1, 3, unit / 2, unit, 2 * unit,
            16 * unit, 4095 * unit, long.MaxValue, (Int128)long.MaxValue + 1, ulong.MaxValue,
            (Int128)ulong.MaxValue + 1, Fix.MaxValue.Raw
        ];
        BigInteger max = (BigInteger)Fix.MaxValue.Raw;
        var rotation = new b2Mat22();
        foreach (Int128 x in values)
        {
            var a = Fix.FromRaw(x);
            Require(a.Raw == x && (-a).Raw == -x, "Raw word round trip and negation");
            Require((uint)a == unchecked((uint)(x / unit)), "Truncation across word boundary");
            Require((double)a == (double)x / (double)unit, "Conversion across word boundary");
            Require(FixMath.Floor(a).Raw == Clamp((BigInteger)x & -(BigInteger)unit, max), "Floor across words");
            Require(FixMath.Ceiling(a).Raw == Clamp(-(-(BigInteger)x & -(BigInteger)unit), max), "Ceiling across words");
            rotation.Set(a);
            rotation.SetZero();
            rotation.Set(a);
            Require(rotation.col1.x == FixMath.Cos(a) && rotation.col1.y == FixMath.Sin(a) &&
                rotation.col2.x == -rotation.col1.y && rotation.col2.y == rotation.col1.x,
                "Cached rotation changed the rounded trigonometric values.");
            CheckRoot(FixMath.Abs(a));
            foreach (Int128 y in values)
            {
                var b = Fix.FromRaw(y);
                Require((a < b) == (x < y) && (a >= b) == (x >= y), "Signed ordering across words");
                Require((a + b).Raw == Clamp((BigInteger)x + y, max), "Carry into high word");
                Require((a - b).Raw == Clamp((BigInteger)x - y, max), "Borrow from high word");
                Require((a * b).Raw == Clamp(RoundEven((BigInteger)x * y, unit), max), "Signed product rounding");
                if (y != 0)
                    Require((a / b).Raw == Clamp(RoundEven((BigInteger)x * unit, y), max), "Signed division rounding");
            }
        }
        Require((-Fix.NaN).IsNaN && -Fix.PositiveInfinity == Fix.NegativeInfinity, "Non-finite negation");
        rotation.Set(Fix.PositiveInfinity);
        Require(rotation.col1.x.IsNaN && rotation.col1.y.IsNaN, "Non-finite rotation");
    }

    private static void CheckWordProducts()
    {
        // Exercise the portable partial products even when this test runs on x64.
        long[] edges = [long.MinValue, long.MinValue + uint.MaxValue, int.MinValue,
            -1, 0, 1, int.MaxValue, uint.MaxValue, long.MaxValue];
        foreach (long a in edges)
        foreach (long b in edges)
            Check(a, b);

        var random = new Random(6432);
        for (int i = 0; i < 8192; ++i)
            Check(random.NextInt64(long.MinValue, long.MaxValue), random.NextInt64(long.MinValue, long.MaxValue));

        static void Check(long a, long b)
        {
            long high = FixedNumbers.MultiplyByParts(a, b, out long low);
            Require(((Int128)high << 64 | (ulong)low) == (Int128)a * b, "Signed partial products");
        }
    }

    private static void CheckDivisionRounding()
    {
        var random = new Random(52431);
        for (int i = 0; i < 8192; i++)
        {
            long numerator = random.NextInt64(long.MinValue, long.MaxValue) >> (i % 26);
            long denominator = random.NextInt64(long.MinValue, long.MaxValue) >> (i % 36);
            if (denominator != 0)
                Check(numerator, denominator);
        }
        // Exact half units, including quotients too large for a double to represent all low bits.
        foreach (long divisor in new[] { 2L, -2L, 6L, -6L })
        foreach (long term in new[] { 1L, -3L, (1L << 55) + 1, -(1L << 56) + 3 })
            Check(term * Math.Abs(divisor / 2), divisor << Fix.FractionalBits);

        static void Check(long x, long y)
        {
            Int128 expected = (Int128)RoundEven((BigInteger)x << Fix.FractionalBits, y);
            Require((Fix.FromRaw(x) / Fix.FromRaw(y)).Raw == expected, "Fixed-point quotient correction");
        }
    }

    private static void CheckRoot(Fix value)
    {
        BigInteger scaled = (BigInteger)value.Raw << Fix.FractionalBits;
        BigInteger root = (BigInteger)FixMath.Sqrt(value).Raw;
        BigInteger difference = scaled - root * root;
        Require(scaled.IsZero ? root.IsZero : -root < difference && difference <= root, "Nearest integer square root");
    }

    private static void CheckBox2D()
    {
        var vector = new b2Vec2(3, 4);
        var rotation = new b2Mat22(FixMath.PI / 2);
        vector.MulM(rotation);
        Near(vector.x, -4, "Quarter-turn X");
        Near(vector.y, 3, "Quarter-turn Y");
        vector.MulTM(rotation);
        Near(vector.x, 3, "Inverse rotation X");
        Near(vector.y, 4, "Inverse rotation Y");

        var first = CreateDropWorld();
        var second = CreateDropWorld();
        Fix step = Fix.One / 60;
        for (int tick = 1; tick <= 120; tick++)
        {
            first.World.Step(step, 10);
            second.World.Step(step, 10);
            var position = first.Ball.GetPosition();
            var repeated = second.Ball.GetPosition();
            Require(position.x.Raw == repeated.x.Raw && position.y.Raw == repeated.y.Raw, $"Box2D reproducibility at tick {tick}");
            if (tick == 12)
            {
                // Semi-implicit Euler updates velocity before integrating position.
                double expectedY = 3 - 10 * 12 * 13 / (2d * 60 * 60);
                Near(position.x, 0.4, "Free-fall horizontal position");
                Near(position.y, expectedY, "Free-fall vertical position");
                Near(first.Ball.GetLinearVelocity().y, -2, "Free-fall vertical speed");
            }
        }

        Require(first.World.GetContactCount() > 0, "Floor contact");
        Near(first.Ball.GetPosition().y, 0.5, "Resting height against floor", 0.02);
        Near(first.Ball.GetLinearVelocity().y, 0, "Resting speed", 0.02);
    }

    private static (b2World World, b2Body Ball) CreateDropWorld()
    {
        var bounds = new b2AABB { lowerBound = new b2Vec2(-50, -50), upperBound = new b2Vec2(50, 50) };
        var world = new b2World(bounds, new b2Vec2(0, -10), doSleep: false);
        var floor = world.CreateBody(new b2BodyDef { position = new b2Vec2(0, -0.5) });
        var floorShape = new b2PolygonDef { friction = 0.3 };
        floorShape.SetAsBox(15, 0.5);
        floor.CreateShape(floorShape);

        var ball = world.CreateBody(new b2BodyDef { position = new b2Vec2(0, 3) });
        ball.CreateShape(new b2CircleDef { radius = 0.5, density = 1, friction = 0.3 });
        ball.SetMassFromShapes();
        ball.SetLinearVelocity(new b2Vec2(2, 0));
        return (world, ball);
    }

    private static BigInteger RoundEven(BigInteger numerator, BigInteger denominator)
    {
        bool negative = numerator.Sign != denominator.Sign;
        denominator = BigInteger.Abs(denominator);
        BigInteger quotient = BigInteger.DivRem(BigInteger.Abs(numerator), denominator, out var remainder);
        int order = (remainder * 2).CompareTo(denominator);
        if (order > 0 || (order == 0 && !quotient.IsEven))
            quotient++;
        return negative ? -quotient : quotient;
    }

    private static Int128 Clamp(BigInteger raw, BigInteger max) =>
        raw > max ? Fix.PositiveInfinity.Raw
        : raw < -max ? Fix.NegativeInfinity.Raw
        : (Int128)raw;

    private static void CheckText(Fix value, BigInteger scale)
    {
        string text = value.ToString();
        int dot = text.IndexOf('.');
        var denominator = dot < 0 ? BigInteger.One : BigInteger.Pow(10, text.Length - dot - 1);
        var numerator = BigInteger.Parse(dot < 0 ? text : text.Remove(dot, 1), CultureInfo.InvariantCulture);
        Require(numerator * scale == (BigInteger)value.Raw * denominator, "Exact decimal formatting");
    }

    private static void Near(Fix number, double expected, string detail, double tolerance = 1e-12)
    {
        double actual = (double)number;
        Require(double.Abs(actual - expected) <= tolerance, $"{detail}: expected {expected}, got {actual}");
    }

    private static void Require(bool condition, string detail)
    {
        if (!condition)
            throw new InvalidOperationException(detail);
    }
}
