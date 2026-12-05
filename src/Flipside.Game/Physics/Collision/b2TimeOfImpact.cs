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
    // Advance conservatively using the relative speed along the separating normal.
    public static Fix TimeOfImpact(b2Shape shape1, b2Sweep sweep1, b2Shape shape2, b2Sweep sweep2)
    {
        Fix math1;
        Fix math2;
        Fix r1;
        Fix r2;
        Fix t0;
        Fix v1X;
        Fix v1Y;
        Fix v2X;
        Fix v2Y;
        Fix omega1;
        Fix omega2;
        Fix alpha;
        var p1 = new b2Vec2();
        var p2 = new b2Vec2();
        int k_maxIterations;
        int iter;
        Fix normalX;
        Fix normalY;
        Fix distance;
        Fix targetDistance;
        Fix t;
        var xf1 = new b2XForm();
        var xf2 = new b2XForm();
        Fix nLen;
        Fix approachVelocityBound;
        Fix dAlpha;
        Fix newAlpha;

        r1 = shape1.m_sweepRadius;
        r2 = shape2.m_sweepRadius;

        t0 = sweep1.t0;

        v1X = sweep1.c.x - sweep1.c0.x;
        v1Y = sweep1.c.y - sweep1.c0.y;

        v2X = sweep2.c.x - sweep2.c0.x;
        v2Y = sweep2.c.y - sweep2.c0.y;
        omega1 = sweep1.a - sweep1.a0;
        omega2 = sweep2.a - sweep2.a0;

        alpha = 0.0;

        k_maxIterations = 20;
        iter = 0;

        normalX = 0.0;
        normalY = 0.0;
        distance = 0.0;
        targetDistance = 0.0;
        for (; ; )
        {
            t = (1.0 - alpha) * t0 + alpha;

            sweep1.GetXForm(xf1, t);
            sweep2.GetXForm(xf2, t);

            distance = b2Distance.Distance(p1, p2, shape1, xf1, shape2, xf2);

            if (iter == 0)
            {
                if (distance > 2.0 * b2Settings.b2_toiSlop)
                {
                    targetDistance = 1.5 * b2Settings.b2_toiSlop;
                }
                else
                {
                    math1 = 0.05 * b2Settings.b2_toiSlop;
                    math2 = distance - 0.5 * b2Settings.b2_toiSlop;
                    targetDistance = math1 > math2 ? math1 : math2;
                }
            }

            if (distance - targetDistance < 0.05 * b2Settings.b2_toiSlop || iter == k_maxIterations)
            {
                break;
            }

            normalX = p2.x - p1.x;
            normalY = p2.y - p1.y;

            nLen = FixMath.Sqrt(normalX * normalX + normalY * normalY);
            normalX /= nLen;
            normalY /= nLen;

            approachVelocityBound =
                (normalX * (v1X - v2X) + normalY * (v1Y - v2Y))
                + (omega1 < 0 ? -omega1 : omega1) * r1
                + (omega2 < 0 ? -omega2 : omega2) * r2;

            if (approachVelocityBound == 0)
            {
                alpha = 1.0;
                break;
            }

            dAlpha = (distance - targetDistance) / approachVelocityBound;

            newAlpha = alpha + dAlpha;

            if (newAlpha < 0.0 || 1.0 < newAlpha)
            {
                alpha = 1.0;
                break;
            }

            if (newAlpha < (1.0 + 100.0 * Fix.Epsilon) * alpha)
            {
                break;
            }

            alpha = newAlpha;

            ++iter;
        }

        return alpha;
    }
}
