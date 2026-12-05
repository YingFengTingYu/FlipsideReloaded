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

public class b2Manifold
{
    public b2Manifold()
    {
        int i;

        points = new b2ManifoldPoint[b2Settings.b2_maxManifoldPoints];
        for (i = 0; i < b2Settings.b2_maxManifoldPoints; i++)
        {
            points[i] = new b2ManifoldPoint();
        }
        normal = new b2Vec2();
    }

    public void Reset()
    {
        int i;

        for (i = 0; i < b2Settings.b2_maxManifoldPoints; i++)
        {
            (points[i] as b2ManifoldPoint).Reset();
        }
        normal.SetZero();
        pointCount = 0;
    }

    public void Set(b2Manifold m)
    {
        int i;

        pointCount = m.pointCount;
        for (i = 0; i < b2Settings.b2_maxManifoldPoints; i++)
        {
            (points[i] as b2ManifoldPoint).Set(m.points[i]);
        }
        normal.SetV(m.normal);
    }

    public b2ManifoldPoint[] points;
    public b2Vec2 normal;
    public int pointCount = 0;
}
