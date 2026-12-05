/*
* Copyright (c) 2006-2007 Erin Catto http://www.gphysics.com
*
* This software is provided 'as-is', without any express or implied
* warranty.  In no event will the authors be held liable for any damages
* arising from the use of this software.
* Permission is granted to anyone to use this software for any purpose,
* including commercial applications, and to alter it and redistribute it
* freely, subject to the following restrictions:
* 1. The origin of this software must not be misrepresented; you must not
* claim that you wrote the original software. If you use this software
* in a product, an acknowledgment in the product documentation would be
* appreciated but is not required.
* 2. Altered source versions must be plainly marked as such, and must not be
* misrepresented as being the original software.
* 3. This notice may not be removed or altered from any source distribution.
*/

// Adapted for C# and fixed-point arithmetic from Box2DFlashAS3 2.0.1.
#nullable disable

namespace Flipside.Game.Racing;

public class b2Math
{
    public static bool b2IsValid(Fix x)
    {
        return x.IsFinite;
    }

    public static Fix b2Dot(b2Vec2 a, b2Vec2 b)
    {
        return a.x * b.x + a.y * b.y;
    }

    public static Fix b2CrossVV(b2Vec2 a, b2Vec2 b)
    {
        return a.x * b.y - a.y * b.x;
    }

    public static b2Vec2 b2CrossVF(b2Vec2 a, Fix s)
    {
        b2Vec2 v = default;
        v = new b2Vec2(s * a.y, -s * a.x);
        return v;
    }

    public static b2Vec2 b2CrossFV(Fix s, b2Vec2 a)
    {
        b2Vec2 v = default;
        v = new b2Vec2(-s * a.y, s * a.x);
        return v;
    }

    public static b2Vec2 b2MulMV(b2Mat22 A, b2Vec2 v)
    {
        b2Vec2 u = default;
        u = new b2Vec2(A.col1.x * v.x + A.col2.x * v.y, A.col1.y * v.x + A.col2.y * v.y);
        return u;
    }

    public static b2Vec2 b2MulTMV(b2Mat22 A, b2Vec2 v)
    {
        b2Vec2 u = default;
        u = new b2Vec2(b2Dot(v, A.col1), b2Dot(v, A.col2));
        return u;
    }

    public static b2Vec2 b2MulX(b2XForm T, b2Vec2 v)
    {
        b2Vec2 a = default;
        a = b2MulMV(T.R, v);
        a.x += T.position.x;
        a.y += T.position.y;

        return a;
    }

    public static b2Vec2 b2MulXT(b2XForm T, b2Vec2 v)
    {
        b2Vec2 a = default;
        Fix tX = Fix.NaN;
        a = SubtractVV(v, T.position);

        tX = (a.x * T.R.col1.x + a.y * T.R.col1.y);
        a.y = (a.x * T.R.col2.x + a.y * T.R.col2.y);
        a.x = tX;
        return a;
    }

    public static b2Vec2 AddVV(b2Vec2 a, b2Vec2 b)
    {
        b2Vec2 v = default;
        v = new b2Vec2(a.x + b.x, a.y + b.y);
        return v;
    }

    public static b2Vec2 SubtractVV(b2Vec2 a, b2Vec2 b)
    {
        b2Vec2 v = default;
        v = new b2Vec2(a.x - b.x, a.y - b.y);
        return v;
    }

    public static Fix b2Distance(b2Vec2 a, b2Vec2 b)
    {
        Fix cX = Fix.NaN;
        Fix cY = Fix.NaN;
        cX = a.x - b.x;
        cY = a.y - b.y;
        return FixMath.Sqrt(cX * cX + cY * cY);
    }

    public static Fix b2DistanceSquared(b2Vec2 a, b2Vec2 b)
    {
        Fix cX = Fix.NaN;
        Fix cY = Fix.NaN;
        cX = a.x - b.x;
        cY = a.y - b.y;
        return (cX * cX + cY * cY);
    }

    public static b2Vec2 MulFV(Fix s, b2Vec2 a)
    {
        b2Vec2 v = default;
        v = new b2Vec2(s * a.x, s * a.y);
        return v;
    }

    public static b2Mat22 AddMM(b2Mat22 A, b2Mat22 B)
    {
        b2Mat22 C = default;
        C = new b2Mat22(0, AddVV(A.col1, B.col1), AddVV(A.col2, B.col2));
        return C;
    }

    public static b2Mat22 b2MulMM(b2Mat22 A, b2Mat22 B)
    {
        b2Mat22 C = default;
        C = new b2Mat22(0, b2MulMV(A, B.col1), b2MulMV(A, B.col2));
        return C;
    }

    public static b2Mat22 b2MulTMM(b2Mat22 A, b2Mat22 B)
    {
        b2Vec2 c1 = default;
        b2Vec2 c2 = default;
        b2Mat22 C = default;
        c1 = new b2Vec2(b2Dot(A.col1, B.col1), b2Dot(A.col2, B.col1));
        c2 = new b2Vec2(b2Dot(A.col1, B.col2), b2Dot(A.col2, B.col2));
        C = new b2Mat22(0, c1, c2);
        return C;
    }

    public static Fix b2Abs(Fix a)
    {
        return a > 0.0 ? a : -a;
    }

    public static b2Vec2 b2AbsV(b2Vec2 a)
    {
        b2Vec2 b = default;
        b = new b2Vec2(b2Abs(a.x), b2Abs(a.y));
        return b;
    }

    public static b2Mat22 b2AbsM(b2Mat22 A)
    {
        b2Mat22 B = default;
        B = new b2Mat22(0, b2AbsV(A.col1), b2AbsV(A.col2));
        return B;
    }

    public static Fix b2Min(Fix a, Fix b)
    {
        return a < b ? a : b;
    }

    public static b2Vec2 b2MinV(b2Vec2 a, b2Vec2 b)
    {
        b2Vec2 c = default;
        c = new b2Vec2(b2Min(a.x, b.x), b2Min(a.y, b.y));
        return c;
    }

    public static Fix b2Max(Fix a, Fix b)
    {
        return a > b ? a : b;
    }

    public static b2Vec2 b2MaxV(b2Vec2 a, b2Vec2 b)
    {
        b2Vec2 c = default;
        c = new b2Vec2(b2Max(a.x, b.x), b2Max(a.y, b.y));
        return c;
    }

    public static Fix b2Clamp(Fix a, Fix low, Fix high)
    {
        return b2Max(low, b2Min(a, high));
    }

    public static b2Vec2 b2ClampV(b2Vec2 a, b2Vec2 low, b2Vec2 high)
    {
        return b2MaxV(low, b2MinV(a, high));
    }

    public static void b2Swap<T>(T[] a, T[] b)
    {
        T tmp = default;
        tmp = a[0];
        a[0] = b[0];
        b[0] = tmp;
    }

    public static Fix b2Random(Random random)
    {
        return (Fix)random.NextDouble() * 2 - 1;
    }

    public static Fix b2RandomRange(Random random, Fix lo, Fix hi)
    {
        Fix r = Fix.NaN;
        r = (Fix)random.NextDouble();
        r = (hi - lo) * r + lo;
        return r;
    }

    public static uint b2NextPowerOfTwo(uint x)
    {
        x |= (x >> 1) & 0x7FFFFFFF;
        x |= (x >> 2) & 0x3FFFFFFF;
        x |= (x >> 4) & 0x0FFFFFFF;
        x |= (x >> 8) & 0x00FFFFFF;
        x |= (x >> 16) & 0x0000FFFF;
        return x + 1;
    }

    public static bool b2IsPowerOfTwo(uint x)
    {
        bool result = default;
        result = x > 0 && (x & (x - 1)) == 0;
        return result;
    }

    public static b2Vec2 b2Vec2_zero => new b2Vec2(0.0, 0.0);

    public static b2Mat22 b2Mat22_identity =>
        new b2Mat22(0, new b2Vec2(1.0, 0.0), new b2Vec2(0.0, 1.0));

    public static b2XForm b2XForm_identity => new b2XForm(b2Vec2_zero, b2Mat22_identity);
}
