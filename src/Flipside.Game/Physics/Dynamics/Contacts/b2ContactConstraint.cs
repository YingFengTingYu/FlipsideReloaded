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

public class b2ContactConstraint
{
    public b2ContactConstraint()
    {
        int i = default;
        points = new b2ContactConstraintPoint[b2Settings.b2_maxManifoldPoints];
        for (i = 0; i < b2Settings.b2_maxManifoldPoints; i++)
        {
            points[i] = new b2ContactConstraintPoint();
        }
    }

    public b2ContactConstraintPoint[] points;

    public b2Vec2 normal = new b2Vec2();

    public b2Manifold manifold;

    public b2Body body1;

    public b2Body body2;

    public Fix friction = Fix.NaN;

    public Fix restitution = Fix.NaN;

    public int pointCount;
}
