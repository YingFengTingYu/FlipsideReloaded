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
        b2ManifoldPoint point = default;
        m_manifold = m_manifolds[0];

        b2Settings.b2Assert(m_shape1.m_type == b2Shape.e_polygonShape);
        b2Settings.b2Assert(m_shape2.m_type == b2Shape.e_circleShape);
        m_manifold.pointCount = 0;
        point = m_manifold.points[0];
        point.normalImpulse = 0.0;
        point.tangentImpulse = 0.0;
    }

    private readonly b2ContactPoint s_evalCP = new b2ContactPoint();

    public override void Evaluate(b2ContactListener listener)
    {
        int i = default;
        b2Vec2 v1 = default;
        b2Vec2 v2 = default;
        b2ManifoldPoint mp0 = default;
        b2Body b1 = default;
        b2Body b2 = default;
        bool[] persisted = default;
        b2ContactPoint cp = default;
        b2ManifoldPoint mp = default;
        bool found = default;
        uint idKey = default;
        int j = default;
        b1 = m_shape1.m_body;
        b2 = m_shape2.m_body;

        m0.Set(m_manifold);

        b2Collision.b2CollidePolygonAndCircle(
            m_manifold,
            m_shape1 as b2PolygonShape,
            b1.m_xf,
            m_shape2 as b2CircleShape,
            b2.m_xf
        );

        persisted = [false, false];

        cp = s_evalCP;
        cp.shape1 = m_shape1;
        cp.shape2 = m_shape2;
        cp.friction = m_friction;
        cp.restitution = m_restitution;

        if (m_manifold.pointCount > 0)
        {
            for (i = 0; i < m_manifold.pointCount; ++i)
            {
                mp = m_manifold.points[i];
                mp.normalImpulse = 0.0;
                mp.tangentImpulse = 0.0;
                found = false;
                idKey = mp.id._key;

                for (j = 0; j < m0.pointCount; ++j)
                {
                    if (persisted[j] == true)
                    {
                        continue;
                    }

                    mp0 = m0.points[j];

                    if (mp0.id._key == idKey)
                    {
                        persisted[j] = true;
                        mp.normalImpulse = mp0.normalImpulse;
                        mp.tangentImpulse = mp0.tangentImpulse;

                        found = true;

                        if (listener != null)
                        {
                            cp.position = b1.GetWorldPoint(mp.localPoint1);
                            v1 = b1.GetLinearVelocityFromLocalPoint(mp.localPoint1);
                            v2 = b2.GetLinearVelocityFromLocalPoint(mp.localPoint2);
                            cp.velocity.Set(v2.x - v1.x, v2.y - v1.y);
                            cp.normal.SetV(m_manifold.normal);
                            cp.separation = mp.separation;
                            cp.id.key = idKey;
                            listener.Persist(cp);
                        }
                        break;
                    }
                }

                if (found == false && listener != null)
                {
                    cp.position = b1.GetWorldPoint(mp.localPoint1);
                    v1 = b1.GetLinearVelocityFromLocalPoint(mp.localPoint1);
                    v2 = b2.GetLinearVelocityFromLocalPoint(mp.localPoint2);
                    cp.velocity.Set(v2.x - v1.x, v2.y - v1.y);
                    cp.normal.SetV(m_manifold.normal);
                    cp.separation = mp.separation;
                    cp.id.key = idKey;
                    listener.Add(cp);
                }
            }

            m_manifoldCount = 1;
        }
        else
        {
            m_manifoldCount = 0;
        }

        if (listener == null)
        {
            return;
        }

        for (i = 0; i < m0.pointCount; ++i)
        {
            if (persisted[i])
            {
                continue;
            }

            mp0 = m0.points[i];
            cp.position = b1.GetWorldPoint(mp0.localPoint1);
            v1 = b1.GetLinearVelocityFromLocalPoint(mp0.localPoint1);
            v2 = b2.GetLinearVelocityFromLocalPoint(mp0.localPoint2);
            cp.velocity.Set(v2.x - v1.x, v2.y - v1.y);
            cp.normal.SetV(m0.normal);
            cp.separation = mp0.separation;
            cp.id.key = mp0.id._key;
            listener.Remove(cp);
        }
    }

    public override b2Manifold[] GetManifolds()
    {
        return m_manifolds;
    }

    private b2Manifold[] m_manifolds = [new b2Manifold()];

    public b2Manifold m_manifold;

    private b2Manifold m0 = new b2Manifold();
}
