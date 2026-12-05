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

public class b2CircleContact : b2Contact
{
    public static new b2Contact Create(b2Shape shape1, b2Shape shape2, object allocator)
    {
        return new b2CircleContact(shape1, shape2);
    }

    public static new void Destroy(b2Contact contact, object allocator) { }

    public b2CircleContact(b2Shape shape1, b2Shape shape2)
        : base(shape1, shape2)
    {
        b2ManifoldPoint point = default;
        m_manifold = m_manifolds[0];

        m_manifold.pointCount = 0;
        point = m_manifold.points[0];
        point.normalImpulse = 0.0;
        point.tangentImpulse = 0.0;
    }

    private readonly b2ContactPoint s_evalCP = new b2ContactPoint();

    public override void Evaluate(b2ContactListener listener)
    {
        b2Vec2 v1 = default;
        b2Vec2 v2 = default;
        b2ManifoldPoint mp0 = default;
        b2Body b1 = default;
        b2Body b2 = default;
        b2ContactPoint cp = default;
        b2ManifoldPoint mp = default;
        b1 = m_shape1.m_body;
        b2 = m_shape2.m_body;

        m0.Set(m_manifold);

        b2Collision.b2CollideCircles(
            m_manifold,
            m_shape1 as b2CircleShape,
            b1.m_xf,
            m_shape2 as b2CircleShape,
            b2.m_xf
        );

        cp = s_evalCP;
        cp.shape1 = m_shape1;
        cp.shape2 = m_shape2;
        cp.friction = m_friction;
        cp.restitution = m_restitution;

        if (m_manifold.pointCount > 0)
        {
            m_manifoldCount = 1;
            mp = m_manifold.points[0];

            if (m0.pointCount == 0)
            {
                mp.normalImpulse = 0.0;
                mp.tangentImpulse = 0.0;

                if (listener != null)
                {
                    cp.position = b1.GetWorldPoint(mp.localPoint1);
                    v1 = b1.GetLinearVelocityFromLocalPoint(mp.localPoint1);
                    v2 = b2.GetLinearVelocityFromLocalPoint(mp.localPoint2);
                    cp.velocity.Set(v2.x - v1.x, v2.y - v1.y);
                    cp.normal.SetV(m_manifold.normal);
                    cp.separation = mp.separation;
                    cp.id.key = mp.id._key;
                    listener.Add(cp);
                }
            }
            else
            {
                mp0 = m0.points[0];
                mp.normalImpulse = mp0.normalImpulse;
                mp.tangentImpulse = mp0.tangentImpulse;

                if (listener != null)
                {
                    cp.position = b1.GetWorldPoint(mp.localPoint1);
                    v1 = b1.GetLinearVelocityFromLocalPoint(mp.localPoint1);
                    v2 = b2.GetLinearVelocityFromLocalPoint(mp.localPoint2);
                    cp.velocity.Set(v2.x - v1.x, v2.y - v1.y);
                    cp.normal.SetV(m_manifold.normal);
                    cp.separation = mp.separation;
                    cp.id.key = mp.id._key;
                    listener.Persist(cp);
                }
            }
        }
        else
        {
            m_manifoldCount = 0;
            if (m0.pointCount > 0 && listener != null)
            {
                mp0 = m0.points[0];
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
    }

    public override b2Manifold[] GetManifolds()
    {
        return m_manifolds;
    }

    private b2Manifold[] m_manifolds = [new b2Manifold()];

    public b2Manifold m_manifold;

    private b2Manifold m0 = new b2Manifold();
}
