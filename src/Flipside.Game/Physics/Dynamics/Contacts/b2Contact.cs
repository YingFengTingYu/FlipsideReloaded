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
        var reg = s_registers[shape1.m_type][shape2.m_type];
        if (reg.createFcn == null)
            return null;
        if (!reg.primary)
            (shape1, shape2) = (shape2, shape1);

        if (allocator is Pool pool && pool.Take(shape1, shape2) is { } contact)
        {
            contact.Initialize(shape1, shape2);
            return contact;
        }
        return reg.createFcn(shape1, shape2, allocator);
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
        if (allocator is Pool pool)
            pool.Return(contact);
    }

    // A race owns its free lists. Keep the normal public world independent of
    // pooling, since callers may retain references to detached contacts.
    internal sealed class Pool
    {
        private const int LimitPerType = 64;
        private readonly Stack<b2Contact>[] free = new Stack<b2Contact>[b2Shape.e_shapeTypeCount * b2Shape.e_shapeTypeCount];

        private static int Index(b2Shape first, b2Shape second) =>
            first.m_type * b2Shape.e_shapeTypeCount + second.m_type;

        internal b2Contact Take(b2Shape first, b2Shape second)
        {
            var stack = free[Index(first, second)];
            return stack is { Count: > 0 } ? stack.Pop() : null;
        }

        internal void Return(b2Contact contact)
        {
            var stack = free[Index(contact.m_shape1, contact.m_shape2)] ??= new Stack<b2Contact>();
            if (stack.Count >= LimitPerType)
                return;

            contact.m_shape1 = contact.m_shape2 = null;
            contact.s_evalCP.shape1 = contact.s_evalCP.shape2 = null;
            contact.m_next = contact.m_prev = null;
            foreach (var manifold in contact.GetManifolds())
                manifold.Reset();
            Clear(contact.m_node1);
            Clear(contact.m_node2);
            stack.Push(contact);

            static void Clear(b2ContactEdge edge)
            {
                edge.contact = null;
                edge.other = null;
                edge.prev = edge.next = null;
            }
        }
    }

    public b2Contact(b2Shape s1 = null, b2Shape s2 = null)
    {
        if (s1 != null && s2 != null)
            Initialize(s1, s2);
    }

    private void Initialize(b2Shape s1, b2Shape s2)
    {
        m_flags = s1.IsSensor() || s2.IsSensor() ? e_nonSolidFlag : 0;
        m_shape1 = s1;
        m_shape2 = s2;
        m_manifoldCount = 0;
        m_toi = Fix.NaN;
        m_friction = FixMath.Sqrt(m_shape1.m_friction * m_shape2.m_friction);
        m_restitution = b2Math.b2Max(m_shape1.m_restitution, m_shape2.m_restitution);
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

    // A manifold has at most two points. Each old impulse may be used only once.
    protected void MatchPoints(b2Manifold current, b2Manifold previous, b2ContactPoint callback,
        b2ContactListener listener)
    {
        int persisted = 0;
        for (int i = 0; i < current.pointCount; i++)
        {
            var point = current.points[i];
            bool found = false;
            for (int j = 0; j < previous.pointCount; j++)
            {
                var old = previous.points[j];
                if ((persisted & (1 << j)) != 0 || old.id._key != point.id._key)
                    continue;
                persisted |= 1 << j;
                point.normalImpulse = old.normalImpulse;
                point.tangentImpulse = old.tangentImpulse;
                found = true;
                break;
            }
            if (!found)
                point.normalImpulse = point.tangentImpulse = Fix.Zero;
            if (listener != null)
            {
                callback.Set(this, current, point, listener);
                if (found) listener.Persist(callback);
                else listener.Add(callback);
            }
        }

        m_manifoldCount = current.pointCount > 0 ? 1 : 0;
        if (listener == null)
            return;
        for (int i = 0; i < previous.pointCount; i++)
        {
            if ((persisted & (1 << i)) != 0)
                continue;
            callback.Set(this, previous, previous.points[i], listener);
            listener.Remove(callback);
        }
    }

    private static b2ContactRegister[][] s_registers;
    protected readonly b2ContactPoint s_evalCP = new();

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
