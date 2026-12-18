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

public class b2PolyAndCircleContact : b2Contact
{
    public static new b2Contact Create(b2Shape shape1, b2Shape shape2, object allocator)
    {
        return new b2PolyAndCircleContact(shape1, shape2);
    }

    public static new void Destroy(b2Contact contact, object allocator) { }

    public b2PolyAndCircleContact(b2Shape shape1, b2Shape shape2)
        : base(shape1, shape2)
    {
        m_manifold = m_manifolds[0];

        b2Settings.b2Assert(m_shape1.m_type == b2Shape.e_polygonShape);
        b2Settings.b2Assert(m_shape2.m_type == b2Shape.e_circleShape);
    }

    public override void Evaluate(b2ContactListener listener)
    {
        m0.Set(m_manifold);
        b2Collision.b2CollidePolygonAndCircle(
            m_manifold,
            (b2PolygonShape)m_shape1,
            m_shape1.m_body.m_xf,
            (b2CircleShape)m_shape2,
            m_shape2.m_body.m_xf
        );
        MatchPoints(m_manifold, m0, s_evalCP, listener);
    }

    public override b2Manifold[] GetManifolds()
    {
        return m_manifolds;
    }

    private b2Manifold[] m_manifolds = [new b2Manifold()];

    public b2Manifold m_manifold;

    private b2Manifold m0 = new b2Manifold();
}
