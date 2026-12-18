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

public class b2TimeOfImpact
{
    private readonly b2Distance query = new();
    private readonly b2Vec2 p1 = new(), p2 = new();
    private readonly b2XForm xf1 = new(), xf2 = new();
    private static readonly Fix Tolerance = 0.05 * b2Settings.b2_toiSlop;
    private static readonly Fix FarDistance = 2 * b2Settings.b2_toiSlop;
    private static readonly Fix FarTarget = 1.5 * b2Settings.b2_toiSlop;
    private static readonly Fix NearOffset = 0.5 * b2Settings.b2_toiSlop;
    private static readonly Fix ProgressFactor = 1 + 100 * Fix.Epsilon;

    public static Fix TimeOfImpact(b2Shape shape1, b2Sweep sweep1, b2Shape shape2, b2Sweep sweep2) =>
        new b2TimeOfImpact().Compute(shape1, sweep1, shape2, sweep2);

    // Advance conservatively using the relative speed along the separating normal.
    internal Fix Compute(b2Shape shape1, b2Sweep sweep1, b2Shape shape2, b2Sweep sweep2)
    {
        const int maxIterations = 20;
        Fix t0 = sweep1.t0;
        Fix relativeX = (sweep1.c.x - sweep1.c0.x) - (sweep2.c.x - sweep2.c0.x);
        Fix relativeY = (sweep1.c.y - sweep1.c0.y) - (sweep2.c.y - sweep2.c0.y);

        // A centered circle's support points are independent of its rotation.
        // Its angular speed still contributes to the conservative velocity bound.
        bool centered1 = IsCenteredCircle(shape1, sweep1);
        bool centered2 = IsCenteredCircle(shape2, sweep2);
        Fix angularBound1 = FixMath.Abs(sweep1.a - sweep1.a0) * shape1.m_sweepRadius;
        Fix angularBound2 = FixMath.Abs(sweep2.a - sweep2.a0) * shape2.m_sweepRadius;
        Fix alpha = Fix.Zero, targetDistance = Fix.Zero;

        for (int iter = 0; ; ++iter)
        {
            Fix t = iter == 0 ? t0 : (1 - alpha) * t0 + alpha;
            sweep1.GetXForm(xf1, t, centered1);
            sweep2.GetXForm(xf2, t, centered2);

            Fix distance = query.Compute(p1, p2, shape1, xf1, shape2, xf2);
            if (iter == 0)
                targetDistance = distance > FarDistance ? FarTarget : FixMath.Max(Tolerance, distance - NearOffset);

            Fix gap = distance - targetDistance;
            if (gap < Tolerance || iter == maxIterations)
                break;

            Fix normalX = p2.x - p1.x;
            Fix normalY = p2.y - p1.y;
            Fix length = FixMath.Sqrt(normalX * normalX + normalY * normalY);
            normalX /= length;
            normalY /= length;

            Fix approach = normalX * relativeX + normalY * relativeY + angularBound1 + angularBound2;
            if (approach == 0)
                return Fix.One;

            Fix newAlpha = alpha + gap / approach;
            if (newAlpha < 0 || newAlpha > 1)
                return Fix.One;
            if (newAlpha < ProgressFactor * alpha)
                break;

            alpha = newAlpha;
        }

        return alpha;
    }

    private static bool IsCenteredCircle(b2Shape shape, b2Sweep sweep) =>
        shape is b2CircleShape circle && circle.m_localPosition.x == 0 && circle.m_localPosition.y == 0 &&
        sweep.localCenter.x == 0 && sweep.localCenter.y == 0;
}
