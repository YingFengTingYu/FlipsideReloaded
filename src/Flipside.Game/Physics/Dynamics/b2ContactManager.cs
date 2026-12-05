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

public class b2ContactManager : b2PairCallback
{
    public b2ContactManager()
    {
        m_world = null;
        m_destroyImmediate = false;
    }

    public override object PairAdded(object proxyUserData1, object proxyUserData2)
    {
        b2Shape shape1 = default;
        b2Shape shape2 = default;
        b2Body body1 = default;
        b2Body body2 = default;
        b2Contact c = default;
        shape1 = proxyUserData1 as b2Shape;
        shape2 = proxyUserData2 as b2Shape;

        body1 = shape1.m_body;
        body2 = shape2.m_body;

        if (body1.IsStatic() && body2.IsStatic())
        {
            return m_nullContact;
        }

        if (shape1.m_body == shape2.m_body)
        {
            return m_nullContact;
        }

        if (body2.IsConnected(body1))
        {
            return m_nullContact;
        }

        if (
            m_world.m_contactFilter != null
            && m_world.m_contactFilter.ShouldCollide(shape1, shape2) == false
        )
        {
            return m_nullContact;
        }

        c = b2Contact.Create(shape1, shape2, m_world.m_blockAllocator);

        if (c == null)
        {
            return m_nullContact;
        }

        shape1 = c.m_shape1;
        shape2 = c.m_shape2;
        body1 = shape1.m_body;
        body2 = shape2.m_body;

        c.m_prev = null;
        c.m_next = m_world.m_contactList;
        if (m_world.m_contactList != null)
        {
            m_world.m_contactList.m_prev = c;
        }
        m_world.m_contactList = c;

        c.m_node1.contact = c;
        c.m_node1.other = body2;

        c.m_node1.prev = null;
        c.m_node1.next = body1.m_contactList;
        if (body1.m_contactList != null)
        {
            body1.m_contactList.prev = c.m_node1;
        }
        body1.m_contactList = c.m_node1;

        c.m_node2.contact = c;
        c.m_node2.other = body1;

        c.m_node2.prev = null;
        c.m_node2.next = body2.m_contactList;
        if (body2.m_contactList != null)
        {
            body2.m_contactList.prev = c.m_node2;
        }
        body2.m_contactList = c.m_node2;

        ++m_world.m_contactCount;
        return c;
    }

    public override void PairRemoved(
        object proxyUserData1,
        object proxyUserData2,
        object pairUserData
    )
    {
        b2Contact c = default;
        if (pairUserData == null)
        {
            return;
        }

        c = pairUserData as b2Contact;
        if (c == m_nullContact)
        {
            return;
        }

        Destroy(c);
    }

    private readonly b2ContactPoint s_evalCP = new b2ContactPoint();

    public void Destroy(b2Contact c)
    {
        b2Shape shape1 = default;
        b2Shape shape2 = default;
        int manifoldCount = default;
        b2Body b1 = default;
        b2Body b2 = default;
        b2Manifold[] manifolds = default;
        b2ContactPoint cp = default;
        int i = default;
        b2Manifold manifold = default;
        int j = default;
        b2ManifoldPoint mp = default;
        b2Vec2 v1 = default;
        b2Vec2 v2 = default;
        b2Body body1 = default;
        b2Body body2 = default;
        shape1 = c.m_shape1;
        shape2 = c.m_shape2;

        manifoldCount = c.m_manifoldCount;
        if (manifoldCount > 0 && m_world.m_contactListener != null)
        {
            b1 = shape1.m_body;
            b2 = shape2.m_body;

            manifolds = c.GetManifolds();
            cp = s_evalCP;
            cp.shape1 = c.m_shape1;
            cp.shape2 = c.m_shape2;
            cp.friction = c.m_friction;
            cp.restitution = c.m_restitution;

            for (i = 0; i < manifoldCount; ++i)
            {
                manifold = manifolds[i];
                cp.normal.SetV(manifold.normal);

                for (j = 0; j < manifold.pointCount; ++j)
                {
                    mp = manifold.points[j];
                    cp.position = b1.GetWorldPoint(mp.localPoint1);
                    v1 = b1.GetLinearVelocityFromLocalPoint(mp.localPoint1);
                    v2 = b2.GetLinearVelocityFromLocalPoint(mp.localPoint2);
                    cp.velocity.Set(v2.x - v1.x, v2.y - v1.y);
                    cp.separation = mp.separation;
                    cp.id.key = mp.id._key;
                    m_world.m_contactListener.RemoveDestroyedPoint(cp);
                }
            }
        }

        if (c.m_prev != null)
        {
            c.m_prev.m_next = c.m_next;
        }

        if (c.m_next != null)
        {
            c.m_next.m_prev = c.m_prev;
        }

        if (c == m_world.m_contactList)
        {
            m_world.m_contactList = c.m_next;
        }

        body1 = shape1.m_body;
        body2 = shape2.m_body;

        if (c.m_node1.prev != null)
        {
            c.m_node1.prev.next = c.m_node1.next;
        }

        if (c.m_node1.next != null)
        {
            c.m_node1.next.prev = c.m_node1.prev;
        }

        if (c.m_node1 == body1.m_contactList)
        {
            body1.m_contactList = c.m_node1.next;
        }

        if (c.m_node2.prev != null)
        {
            c.m_node2.prev.next = c.m_node2.next;
        }

        if (c.m_node2.next != null)
        {
            c.m_node2.next.prev = c.m_node2.prev;
        }

        if (c.m_node2 == body2.m_contactList)
        {
            body2.m_contactList = c.m_node2.next;
        }

        b2Contact.Destroy(c, m_world.m_blockAllocator);
        --m_world.m_contactCount;
    }

    public void Collide()
    {
        b2Contact c = default;
        b2Body body1 = default;
        b2Body body2 = default;
        for (c = m_world.m_contactList; c != null; c = c.m_next)
        {
            body1 = c.m_shape1.m_body;
            body2 = c.m_shape2.m_body;
            if (body1.IsSleeping() && body2.IsSleeping())
            {
                continue;
            }

            c.Update(m_world.m_contactListener);
        }
    }

    public b2World m_world;

    public b2NullContact m_nullContact = new b2NullContact();

    public bool m_destroyImmediate;
}
