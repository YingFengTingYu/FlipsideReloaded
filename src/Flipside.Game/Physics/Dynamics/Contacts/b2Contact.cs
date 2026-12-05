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

public abstract class b2Contact
{
    static b2Contact() => InitializeRegisters();

    public abstract b2Manifold[] GetManifolds();

    public int GetManifoldCount()
    {
        return m_manifoldCount;
    }

    public bool IsSolid()
    {
        return (m_flags & e_nonSolidFlag) == 0;
    }

    public b2Contact GetNext()
    {
        return m_next;
    }

    public b2Shape GetShape1()
    {
        return m_shape1;
    }

    public b2Shape GetShape2()
    {
        return m_shape2;
    }

    public const uint e_nonSolidFlag = 0x0001;

    public const uint e_slowFlag = 0x0002;

    public const uint e_islandFlag = 0x0004;

    public const uint e_toiFlag = 0x0008;

    private static void AddType(
        Func<b2Shape, b2Shape, object, b2Contact> createFcn,
        Action<b2Contact, object> destroyFcn,
        int type1,
        int type2
    )
    {
        s_registers[type1][type2].createFcn = createFcn;
        s_registers[type1][type2].destroyFcn = destroyFcn;
        s_registers[type1][type2].primary = true;

        if (type1 != type2)
        {
            s_registers[type2][type1].createFcn = createFcn;
            s_registers[type2][type1].destroyFcn = destroyFcn;
            s_registers[type2][type1].primary = false;
        }
    }

    private static void InitializeRegisters()
    {
        int i = default;
        int j = default;
        s_registers = new b2ContactRegister[b2Shape.e_shapeTypeCount][];
        for (i = 0; i < b2Shape.e_shapeTypeCount; i++)
        {
            s_registers[i] = new b2ContactRegister[b2Shape.e_shapeTypeCount];
            for (j = 0; j < b2Shape.e_shapeTypeCount; j++)
            {
                s_registers[i][j] = new b2ContactRegister();
            }
        }

        AddType(
            b2CircleContact.Create,
            b2CircleContact.Destroy,
            b2Shape.e_circleShape,
            b2Shape.e_circleShape
        );
        AddType(
            b2PolyAndCircleContact.Create,
            b2PolyAndCircleContact.Destroy,
            b2Shape.e_polygonShape,
            b2Shape.e_circleShape
        );
        AddType(
            b2PolygonContact.Create,
            b2PolygonContact.Destroy,
            b2Shape.e_polygonShape,
            b2Shape.e_polygonShape
        );
    }

    public static b2Contact Create(b2Shape shape1, b2Shape shape2, object allocator)
    {
        int type1 = default;
        int type2 = default;
        b2ContactRegister reg = default;
        Func<b2Shape, b2Shape, object, b2Contact> createFcn = default;
        b2Contact c = default;
        int i = default;
        b2Manifold m = default;
        type1 = shape1.m_type;
        type2 = shape2.m_type;

        reg = s_registers[type1][type2];
        createFcn = reg.createFcn;
        if (createFcn != null)
        {
            if (reg.primary)
            {
                return createFcn(shape1, shape2, allocator);
            }
            else
            {
                c = createFcn(shape2, shape1, allocator);
                for (i = 0; i < c.m_manifoldCount; ++i)
                {
                    m = c.GetManifolds()[i];
                    m.normal = m.normal.Negative();
                }
                return c;
            }
        }
        else
        {
            return null;
        }
    }

    public static void Destroy(b2Contact contact, object allocator)
    {
        int type1 = default;
        int type2 = default;
        b2ContactRegister reg = default;
        Action<b2Contact, object> destroyFcn = default;
        if (contact.m_manifoldCount > 0)
        {
            contact.m_shape1.m_body.WakeUp();
            contact.m_shape2.m_body.WakeUp();
        }

        type1 = contact.m_shape1.m_type;
        type2 = contact.m_shape2.m_type;

        reg = s_registers[type1][type2];
        destroyFcn = reg.destroyFcn;
        destroyFcn(contact, allocator);
    }

    public b2Contact(b2Shape s1 = null, b2Shape s2 = null)
    {
        m_flags = 0;

        if (s1 == null || s2 == null)
        {
            m_shape1 = null;
            m_shape2 = null;
            return;
        }

        if (s1.IsSensor() || s2.IsSensor())
        {
            m_flags |= e_nonSolidFlag;
        }

        m_shape1 = s1;
        m_shape2 = s2;

        m_manifoldCount = 0;

        m_friction = FixMath.Sqrt(m_shape1.m_friction * m_shape2.m_friction);
        m_restitution = b2Math.b2Max(m_shape1.m_restitution, m_shape2.m_restitution);

        m_prev = null;
        m_next = null;

        m_node1.contact = null;
        m_node1.prev = null;
        m_node1.next = null;
        m_node1.other = null;

        m_node2.contact = null;
        m_node2.prev = null;
        m_node2.next = null;
        m_node2.other = null;
    }

    public void Update(b2ContactListener listener)
    {
        int oldCount = default;
        int newCount = default;
        b2Body body1 = default;
        b2Body body2 = default;
        oldCount = m_manifoldCount;

        Evaluate(listener);

        newCount = m_manifoldCount;

        body1 = m_shape1.m_body;
        body2 = m_shape2.m_body;

        if (newCount == 0 && oldCount > 0)
        {
            body1.WakeUp();
            body2.WakeUp();
        }

        if (body1.IsStatic() || body1.IsBullet() || body2.IsStatic() || body2.IsBullet())
        {
            m_flags &= ~e_slowFlag;
        }
        else
        {
            m_flags |= e_slowFlag;
        }
    }

    public virtual void Evaluate(b2ContactListener listener) { }

    private static b2ContactRegister[][] s_registers;

    public uint m_flags;

    public b2Contact m_prev;

    public b2Contact m_next;

    public b2ContactEdge m_node1 = new b2ContactEdge();

    public b2ContactEdge m_node2 = new b2ContactEdge();

    public b2Shape m_shape1;

    public b2Shape m_shape2;

    public int m_manifoldCount;

    public Fix m_friction = Fix.NaN;

    public Fix m_restitution = Fix.NaN;

    public Fix m_toi = Fix.NaN;
}
