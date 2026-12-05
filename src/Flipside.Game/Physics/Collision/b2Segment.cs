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

public class b2Segment
{
    public bool TestSegment(Fix[] lambda, b2Vec2 normal, b2Segment segment, Fix maxLambda)
    {
        b2Vec2 s;
        Fix rX;
        Fix rY;
        Fix dX;
        Fix dY;
        Fix nX;
        Fix nY;
        Fix k_slop;
        Fix denom;
        Fix bX;
        Fix bY;
        Fix a;
        Fix mu2;
        Fix nLen;

        s = segment.p1;

        rX = segment.p2.x - s.x;
        rY = segment.p2.y - s.y;

        dX = p2.x - p1.x;
        dY = p2.y - p1.y;

        nX = dY;
        nY = -dX;

        k_slop = 100.0 * Fix.Epsilon;

        denom = -(rX * nX + rY * nY);

        if (denom > k_slop)
        {
            bX = s.x - p1.x;
            bY = s.y - p1.y;

            a = (bX * nX + bY * nY);

            if (0.0 <= a && a <= maxLambda * denom)
            {
                mu2 = -rX * bY + rY * bX;

                if (-k_slop * denom <= mu2 && mu2 <= denom * (1.0 + k_slop))
                {
                    a /= denom;

                    nLen = FixMath.Sqrt(nX * nX + nY * nY);
                    nX /= nLen;
                    nY /= nLen;

                    lambda[0] = a;

                    normal.Set(nX, nY);
                    return true;
                }
            }
        }

        return false;
    }

    public b2Vec2 p1 = new b2Vec2();
    public b2Vec2 p2 = new b2Vec2();
}
