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

// Adapted to C# and fixed-point arithmetic from Box2DFlash 2.0.1.
// Upstream mirror: https://github.com/jwagner/box2d2-js/tree/master/flash/Box2D
#nullable disable warnings

namespace Flipside.Game.Racing;

public class b2Distance
{
    private static readonly Fix RelativeTolerance = 0.01;
    private static readonly Fix PointTolerance = 100 * Fix.Epsilon;
    // One simplex per world. Only coordinates are retained between queries, never shapes.
    private readonly b2Vec2[] p1s = [new(), new(), new()];
    private readonly b2Vec2[] p2s = [new(), new(), new()];
    private readonly b2Vec2[] points = [new(), new(), new()];
    private readonly b2Vec2 w1 = new(), w2 = new();
    private readonly b2Point point = new();

    public static int ProcessTwo(b2Vec2 x1, b2Vec2 x2, b2Vec2[] p1s, b2Vec2[] p2s, b2Vec2[] points)
    {
        b2Vec2 points_0;
        b2Vec2 points_1;
        b2Vec2 p1s_0;
        b2Vec2 p1s_1;
        b2Vec2 p2s_0;
        b2Vec2 p2s_1;
        Fix rX;
        Fix rY;
        Fix dX;
        Fix dY;
        Fix length;
        Fix lambda;

        points_0 = points[0];
        points_1 = points[1];
        p1s_0 = p1s[0];
        p1s_1 = p1s[1];
        p2s_0 = p2s[0];
        p2s_1 = p2s[1];

        rX = -points_1.x;
        rY = -points_1.y;

        dX = points_0.x - points_1.x;
        dY = points_0.y - points_1.y;

        length = FixMath.Sqrt(dX * dX + dY * dY);
        dX /= length;
        dY /= length;

        lambda = rX * dX + rY * dY;
        if (lambda <= 0.0 || length < Fix.Epsilon)
        {
            x1.SetV(p1s_1);

            x2.SetV(p2s_1);

            p1s_0.SetV(p1s_1);

            p2s_0.SetV(p2s_1);
            points_0.SetV(points_1);
            return 1;
        }

        lambda /= length;

        x1.x = p1s_1.x + lambda * (p1s_0.x - p1s_1.x);
        x1.y = p1s_1.y + lambda * (p1s_0.y - p1s_1.y);

        x2.x = p2s_1.x + lambda * (p2s_0.x - p2s_1.x);
        x2.y = p2s_1.y + lambda * (p2s_0.y - p2s_1.y);
        return 2;
    }

    public static int ProcessThree(
        b2Vec2 x1,
        b2Vec2 x2,
        b2Vec2[] p1s,
        b2Vec2[] p2s,
        b2Vec2[] points
    )
    {
        b2Vec2 points_0;
        b2Vec2 points_1;
        b2Vec2 points_2;
        b2Vec2 p1s_0;
        b2Vec2 p1s_1;
        b2Vec2 p1s_2;
        b2Vec2 p2s_0;
        b2Vec2 p2s_1;
        b2Vec2 p2s_2;
        Fix aX;
        Fix aY;
        Fix bX;
        Fix bY;
        Fix cX;
        Fix cY;
        Fix abX;
        Fix abY;
        Fix acX;
        Fix acY;
        Fix bcX;
        Fix bcY;
        Fix tn;
        Fix td;
        Fix un;
        Fix ud;
        Fix n;
        Fix vc;
        Fix lambda;
        Fix va;
        Fix vb;
        Fix denom;
        Fix u;
        Fix v;
        Fix w;

        points_0 = points[0];
        points_1 = points[1];
        points_2 = points[2];
        p1s_0 = p1s[0];
        p1s_1 = p1s[1];
        p1s_2 = p1s[2];
        p2s_0 = p2s[0];
        p2s_1 = p2s[1];
        p2s_2 = p2s[2];

        aX = points_0.x;
        aY = points_0.y;

        bX = points_1.x;
        bY = points_1.y;

        cX = points_2.x;
        cY = points_2.y;

        abX = bX - aX;
        abY = bY - aY;

        acX = cX - aX;
        acY = cY - aY;

        bcX = cX - bX;
        bcY = cY - bY;

        tn = -(aX * acX + aY * acY);
        td = (cX * acX + cY * acY);

        un = -(bX * bcX + bY * bcY);
        ud = (cX * bcX + cY * bcY);

        if (td <= 0.0 && ud <= 0.0)
        {
            x1.SetV(p1s_2);

            x2.SetV(p2s_2);

            p1s_0.SetV(p1s_2);

            p2s_0.SetV(p2s_2);
            points_0.SetV(points_2);
            return 1;
        }

        n = abX * acY - abY * acX;

        vc = n * (aX * bY - aY * bX);

        va = n * (bX * cY - bY * cX);
        if (va <= 0.0 && un >= 0.0 && ud >= 0.0 && (un + ud) > 0.0)
        {
            lambda = un / (un + ud);

            x1.x = p1s_1.x + lambda * (p1s_2.x - p1s_1.x);
            x1.y = p1s_1.y + lambda * (p1s_2.y - p1s_1.y);

            x2.x = p2s_1.x + lambda * (p2s_2.x - p2s_1.x);
            x2.y = p2s_1.y + lambda * (p2s_2.y - p2s_1.y);

            p1s_0.SetV(p1s_2);

            p2s_0.SetV(p2s_2);

            points_0.SetV(points_2);
            return 2;
        }

        vb = n * (cX * aY - cY * aX);
        if (vb <= 0.0 && tn >= 0.0 && td >= 0.0 && (tn + td) > 0.0)
        {
            lambda = tn / (tn + td);

            x1.x = p1s_0.x + lambda * (p1s_2.x - p1s_0.x);
            x1.y = p1s_0.y + lambda * (p1s_2.y - p1s_0.y);

            x2.x = p2s_0.x + lambda * (p2s_2.x - p2s_0.x);
            x2.y = p2s_0.y + lambda * (p2s_2.y - p2s_0.y);

            p1s_1.SetV(p1s_2);

            p2s_1.SetV(p2s_2);

            points_1.SetV(points_2);
            return 2;
        }

        denom = va + vb + vc;

        denom = 1.0 / denom;

        u = va * denom;

        v = vb * denom;

        w = 1.0 - u - v;

        x1.x = u * p1s_0.x + v * p1s_1.x + w * p1s_2.x;
        x1.y = u * p1s_0.y + v * p1s_1.y + w * p1s_2.y;

        x2.x = u * p2s_0.x + v * p2s_1.x + w * p2s_2.x;
        x2.y = u * p2s_0.y + v * p2s_1.y + w * p2s_2.y;
        return 3;
    }

    public static bool InPoints(b2Vec2 w, b2Vec2[] points, int pointCount)
    {
        Fix k_tolerance;
        int i;
        b2Vec2 points_i;
        Fix dX;
        Fix dY;
        Fix mX;
        Fix mY;

        k_tolerance = PointTolerance;
        for (i = 0; i < pointCount; ++i)
        {
            points_i = points[i];

            dX = FixMath.Abs(w.x - points_i.x);
            dY = FixMath.Abs(w.y - points_i.y);

            mX = FixMath.Max(FixMath.Abs(w.x), FixMath.Abs(points_i.x));
            mY = FixMath.Max(FixMath.Abs(w.y), FixMath.Abs(points_i.y));

            if (dX < k_tolerance * (mX + 1.0) && dY < k_tolerance * (mY + 1.0))
            {
                return true;
            }
        }

        return false;
    }

    // GJK computes both the convex separation and its witness point on each shape.
    public static Fix DistanceGeneric(
        b2Vec2 x1,
        b2Vec2 x2,
        IB2SupportMap shape1,
        b2XForm xf1,
        IB2SupportMap shape2,
        b2XForm xf2
    ) => new b2Distance().ComputeGeneric(x1, x2, shape1, xf1, shape2, xf2);

    private Fix ComputeGeneric(b2Vec2 x1, b2Vec2 x2, IB2SupportMap shape1, b2XForm xf1,
        IB2SupportMap shape2, b2XForm xf2)
    {
        b2Vec2 tVec;
        int pointCount;
        Fix vSqr;
        int maxIterations;
        int iter;
        Fix vX;
        Fix vY;
        Fix wX;
        Fix wY;
        Fix vw;
        Fix maxSqr;
        int i;

        pointCount = 0;

        FirstVertex(shape1, xf1, x1);
        FirstVertex(shape2, xf2, x2);

        vSqr = 0.0;
        maxIterations = 20;
        for (iter = 0; iter < maxIterations; ++iter)
        {
            vX = x2.x - x1.x;
            vY = x2.y - x1.y;

            shape1.Support(xf1, vX, vY, w1);
            shape2.Support(xf2, -vX, -vY, w2);

            vSqr = (vX * vX + vY * vY);

            wX = w2.x - w1.x;
            wY = w2.y - w1.y;

            vw = (vX * wX + vY * wY);

            if (vSqr - vw <= RelativeTolerance * vSqr)
            {
                if (pointCount == 0)
                {
                    x1.SetV(w1);

                    x2.SetV(w2);
                }
                g_GJK_Iterations = iter;
                return FixMath.Sqrt(vSqr);
            }

            p1s[pointCount].SetV(w1);
            p2s[pointCount].SetV(w2);
            points[pointCount].Set(wX, wY);
            if (pointCount == 0)
            {
                x1.SetV(w1);
                x2.SetV(w2);
                pointCount = 1;
            }
            else if (pointCount == 1)
                pointCount = ProcessTwo(x1, x2, p1s, p2s, points);
            else
                pointCount = ProcessThree(x1, x2, p1s, p2s, points);

            if (pointCount == 3)
            {
                g_GJK_Iterations = iter;
                return 0.0;
            }

            maxSqr = -Fix.MaxValue;
            for (i = 0; i < pointCount; ++i)
            {
                tVec = points[i];
                maxSqr = b2Math.b2Max(maxSqr, (tVec.x * tVec.x + tVec.y * tVec.y));
            }

            if (vSqr <= PointTolerance * maxSqr)
            {
                g_GJK_Iterations = iter;

                vX = x2.x - x1.x;
                vY = x2.y - x1.y;

                vSqr = (vX * vX + vY * vY);
                return FixMath.Sqrt(vSqr);
            }
        }

        g_GJK_Iterations = maxIterations;
        return FixMath.Sqrt(vSqr);

        static void FirstVertex(IB2SupportMap shape, b2XForm transform, b2Vec2 destination)
        {
            if (shape is b2PolygonShape polygon)
                polygon.GetFirstVertex(transform, destination);
            else
                destination.SetV(shape.GetFirstVertex(transform));
        }
    }

    public static Fix DistanceCC(
        b2Vec2 x1,
        b2Vec2 x2,
        b2CircleShape circle1,
        b2XForm xf1,
        b2CircleShape circle2,
        b2XForm xf2
    )
    {
        Fix p1X;
        Fix p1Y;
        Fix p2X;
        Fix p2Y;
        Fix dX;
        Fix dY;
        Fix dSqr;
        Fix r1;
        Fix r2;
        Fix r;
        Fix dLen;
        Fix distance;

        circle1.WorldCenter(xf1, out p1X, out p1Y);
        circle2.WorldCenter(xf2, out p2X, out p2Y);
        dX = p2X - p1X;
        dY = p2Y - p1Y;
        dSqr = (dX * dX + dY * dY);
        r1 = circle1.m_radius - b2Settings.b2_toiSlop;
        r2 = circle2.m_radius - b2Settings.b2_toiSlop;
        r = r1 + r2;
        if (dSqr > r * r)
        {
            dLen = FixMath.Sqrt(dSqr);
            dX /= dLen;
            dY /= dLen;
            distance = dLen - r;

            x1.x = p1X + r1 * dX;
            x1.y = p1Y + r1 * dY;

            x2.x = p2X - r2 * dX;
            x2.y = p2Y - r2 * dY;
            return distance;
        }
        else if (dSqr > Fix.Epsilon * Fix.Epsilon)
        {
            dLen = FixMath.Sqrt(dSqr);
            dX /= dLen;
            dY /= dLen;

            x1.x = p1X + r1 * dX;
            x1.y = p1Y + r1 * dY;

            x2.x = x1.x;
            x2.y = x1.y;
            return 0.0;
        }

        x1.x = p1X;
        x1.y = p1Y;

        x2.x = x1.x;
        x2.y = x1.y;
        return 0.0;
    }

    public static Fix DistancePC(
        b2Vec2 x1,
        b2Vec2 x2,
        b2PolygonShape polygon,
        b2XForm xf1,
        b2CircleShape circle,
        b2XForm xf2
    ) => new b2Distance().ComputePC(x1, x2, polygon, xf1, circle, xf2);

    private Fix ComputePC(b2Vec2 x1, b2Vec2 x2, b2PolygonShape polygon, b2XForm xf1,
        b2CircleShape circle, b2XForm xf2)
    {
        Fix distance;
        Fix r;
        Fix dX;
        Fix dY;
        Fix dLen;

        circle.WorldCenter(xf2, out point.p.x, out point.p.y);

        // b2Point stores world coordinates and ignores its transform.
        distance = ComputeGeneric(x1, x2, polygon, xf1, point, xf2);

        r = circle.m_radius - b2Settings.b2_toiSlop;

        if (distance > r)
        {
            distance -= r;

            dX = x2.x - x1.x;
            dY = x2.y - x1.y;

            dLen = FixMath.Sqrt(dX * dX + dY * dY);
            dX /= dLen;
            dY /= dLen;

            x2.x -= r * dX;
            x2.y -= r * dY;
        }
        else
        {
            distance = 0.0;

            x2.x = x1.x;
            x2.y = x1.y;
        }

        return distance;
    }

    public static Fix Distance(
        b2Vec2 x1,
        b2Vec2 x2,
        b2Shape shape1,
        b2XForm xf1,
        b2Shape shape2,
        b2XForm xf2
    ) => shape1 is b2CircleShape first && shape2 is b2CircleShape second
        ? DistanceCC(x1, x2, first, xf1, second, xf2)
        : new b2Distance().Compute(x1, x2, shape1, xf1, shape2, xf2);

    internal Fix Compute(b2Vec2 x1, b2Vec2 x2, b2Shape shape1, b2XForm xf1, b2Shape shape2, b2XForm xf2)
    {
        int type1 = shape1.m_type;
        int type2 = shape2.m_type;

        if (type1 == b2Shape.e_circleShape && type2 == b2Shape.e_circleShape)
        {
            return DistanceCC(x1, x2, (b2CircleShape)shape1, xf1, (b2CircleShape)shape2, xf2);
        }

        if (type1 == b2Shape.e_polygonShape && type2 == b2Shape.e_circleShape)
        {
            return ComputePC(x1, x2, (b2PolygonShape)shape1, xf1, (b2CircleShape)shape2, xf2);
        }

        if (type1 == b2Shape.e_circleShape && type2 == b2Shape.e_polygonShape)
        {
            return ComputePC(x2, x1, (b2PolygonShape)shape2, xf2, (b2CircleShape)shape1, xf1);
        }

        if (type1 == b2Shape.e_polygonShape && type2 == b2Shape.e_polygonShape)
        {
            return ComputeGeneric(
                x1,
                x2,
                (b2PolygonShape)shape1,
                xf1,
                (b2PolygonShape)shape2,
                xf2
            );
        }

        return 0.0;
    }

    [ThreadStatic]
    public static int g_GJK_Iterations;
}
