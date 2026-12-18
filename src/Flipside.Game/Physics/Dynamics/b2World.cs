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

public class b2World
{
    public b2World(b2AABB worldAABB, b2Vec2 gravity, bool doSleep)
    {
        b2BodyDef bd = default;
        m_destructionListener = null;
        m_boundaryListener = null;
        m_contactFilter = b2ContactFilter.b2_defaultFilter;
        m_contactListener = null;
        m_debugDraw = null;

        m_bodyList = null;
        m_contactList = null;
        m_jointList = null;

        m_bodyCount = 0;
        m_contactCount = 0;
        m_jointCount = 0;

        m_positionCorrection = true;
        m_warmStarting = true;
        m_continuousPhysics = true;

        m_allowSleep = doSleep;
        m_gravity = gravity;

        m_lock = false;

        m_inv_dt0 = 0.0;

        m_contactManager.m_world = this;

        m_broadPhase = new b2BroadPhase(worldAABB, m_contactManager);

        bd = new b2BodyDef();
        m_groundBody = CreateBody(bd);
    }

    public void SetDestructionListener(b2DestructionListener listener)
    {
        m_destructionListener = listener;
    }

    public void SetBoundaryListener(b2BoundaryListener listener)
    {
        m_boundaryListener = listener;
    }

    public void SetContactFilter(b2ContactFilter filter)
    {
        m_contactFilter = filter;
    }

    public void SetContactListener(b2ContactListener listener)
    {
        m_contactListener = listener;
    }

    public void SetDebugDraw(b2DebugDraw debugDraw)
    {
        m_debugDraw = debugDraw;
    }

    public void Validate()
    {
        m_broadPhase.Validate();
    }

    public int GetProxyCount()
    {
        return m_broadPhase.m_proxyCount;
    }

    public int GetPairCount()
    {
        return m_broadPhase.m_pairManager.m_pairCount;
    }

    public b2Body CreateBody(b2BodyDef def)
    {
        b2Body b = default;
        if (m_lock == true)
        {
            return null;
        }

        b = new b2Body(def, this);

        b.m_prev = null;
        b.m_next = m_bodyList;
        if (m_bodyList != null)
        {
            m_bodyList.m_prev = b;
        }
        m_bodyList = b;
        ++m_bodyCount;

        return b;
    }

    public void DestroyBody(b2Body b)
    {
        b2JointEdge jn = default;
        b2JointEdge jn0 = default;
        b2Shape s = default;
        b2Shape s0 = default;
        if (m_lock == true)
        {
            return;
        }

        jn = b.m_jointList;
        while (jn != null)
        {
            jn0 = jn;
            jn = jn.next;

            if (m_destructionListener != null)
            {
                m_destructionListener.SayGoodbyeJoint(jn0.joint);
            }

            DestroyJoint(jn0.joint);
        }

        s = b.m_shapeList;
        while (s != null)
        {
            s0 = s;
            s = s.m_next;

            if (m_destructionListener != null)
            {
                m_destructionListener.SayGoodbyeShape(s0);
            }

            s0.DestroyProxy(m_broadPhase);
            b2Shape.Destroy(s0, m_blockAllocator);
        }

        if (b.m_prev != null)
        {
            b.m_prev.m_next = b.m_next;
        }

        if (b.m_next != null)
        {
            b.m_next.m_prev = b.m_prev;
        }

        if (b == m_bodyList)
        {
            m_bodyList = b.m_next;
        }

        --m_bodyCount;
    }

    public b2Joint CreateJoint(b2JointDef def)
    {
        b2Joint j = default;
        b2Body b = default;
        b2Shape s = default;
        j = b2Joint.Create(def, m_blockAllocator);

        j.m_prev = null;
        j.m_next = m_jointList;
        if (m_jointList != null)
        {
            m_jointList.m_prev = j;
        }
        m_jointList = j;
        ++m_jointCount;

        j.m_node1.joint = j;
        j.m_node1.other = j.m_body2;
        j.m_node1.prev = null;
        j.m_node1.next = j.m_body1.m_jointList;
        if (j.m_body1.m_jointList != null)
            j.m_body1.m_jointList.prev = j.m_node1;
        j.m_body1.m_jointList = j.m_node1;

        j.m_node2.joint = j;
        j.m_node2.other = j.m_body1;
        j.m_node2.prev = null;
        j.m_node2.next = j.m_body2.m_jointList;
        if (j.m_body2.m_jointList != null)
            j.m_body2.m_jointList.prev = j.m_node2;
        j.m_body2.m_jointList = j.m_node2;

        if (def.collideConnected == false)
        {
            b = def.body1.m_shapeCount < def.body2.m_shapeCount ? def.body1 : def.body2;
            for (s = b.m_shapeList; s != null; s = s.m_next)
            {
                s.RefilterProxy(m_broadPhase, b.m_xf);
            }
        }

        return j;
    }

    public void DestroyJoint(b2Joint j)
    {
        bool collideConnected = default;
        b2Body body1 = default;
        b2Body body2 = default;
        b2Body b = default;
        b2Shape s = default;
        collideConnected = j.m_collideConnected;

        if (j.m_prev != null)
        {
            j.m_prev.m_next = j.m_next;
        }

        if (j.m_next != null)
        {
            j.m_next.m_prev = j.m_prev;
        }

        if (j == m_jointList)
        {
            m_jointList = j.m_next;
        }

        body1 = j.m_body1;
        body2 = j.m_body2;

        body1.WakeUp();
        body2.WakeUp();

        if (j.m_node1.prev != null)
        {
            j.m_node1.prev.next = j.m_node1.next;
        }

        if (j.m_node1.next != null)
        {
            j.m_node1.next.prev = j.m_node1.prev;
        }

        if (j.m_node1 == body1.m_jointList)
        {
            body1.m_jointList = j.m_node1.next;
        }

        j.m_node1.prev = null;
        j.m_node1.next = null;

        if (j.m_node2.prev != null)
        {
            j.m_node2.prev.next = j.m_node2.next;
        }

        if (j.m_node2.next != null)
        {
            j.m_node2.next.prev = j.m_node2.prev;
        }

        if (j.m_node2 == body2.m_jointList)
        {
            body2.m_jointList = j.m_node2.next;
        }

        j.m_node2.prev = null;
        j.m_node2.next = null;

        b2Joint.Destroy(j, m_blockAllocator);

        --m_jointCount;

        if (collideConnected == false)
        {
            b = body1.m_shapeCount < body2.m_shapeCount ? body1 : body2;
            for (s = b.m_shapeList; s != null; s = s.m_next)
            {
                s.RefilterProxy(m_broadPhase, b.m_xf);
            }
        }
    }

    public void Refilter(b2Shape shape)
    {
        shape.RefilterProxy(m_broadPhase, shape.m_body.m_xf);
    }

    public void SetWarmStarting(bool flag)
    {
        m_warmStarting = flag;
    }

    public void SetPositionCorrection(bool flag)
    {
        m_positionCorrection = flag;
    }

    public void SetContinuousPhysics(bool flag)
    {
        m_continuousPhysics = flag;
    }

    public int GetBodyCount()
    {
        return m_bodyCount;
    }

    public int GetJointCount()
    {
        return m_jointCount;
    }

    public int GetContactCount()
    {
        return m_contactCount;
    }

    public void SetGravity(b2Vec2 gravity)
    {
        m_gravity = gravity;
    }

    public b2Body GetGroundBody()
    {
        return m_groundBody;
    }

    private readonly b2Island m_island = new(0, 0, 0, null, null);
    private readonly b2Island m_toiIsland = new(0, 0, 0, null, null);
    private readonly b2TimeOfImpact m_impact = new();
    internal readonly b2Collision m_collision = new();
    private readonly b2TimeStep m_step = new(), m_subStep = new();
    private b2Body[] m_solverStack = [];

    public void Step(Fix dt, int iterations)
    {
        b2TimeStep step = m_step;
        m_lock = true;

        step.maxIterations = iterations;
        if (dt != step.dt)
        {
            step.dt = dt;
            step.inv_dt = dt > 0 ? Fix.One / dt : Fix.Zero;
        }

        step.dtRatio = m_inv_dt0 * dt;

        step.positionCorrection = m_positionCorrection;
        step.warmStarting = m_warmStarting;

        m_contactManager.Collide();

        if (step.dt > 0.0)
        {
            Solve(step);
        }

        if (m_continuousPhysics && step.dt > 0.0)
        {
            SolveTOI(step);
        }

        DrawDebugData();

        m_inv_dt0 = step.inv_dt;
        m_lock = false;
    }

    public int Query(b2AABB aabb, b2Shape[] shapes, int maxCount)
    {
        return m_broadPhase.QueryAABB(aabb, shapes, maxCount);
    }

    public b2Body GetBodyList()
    {
        return m_bodyList;
    }

    public b2Joint GetJointList()
    {
        return m_jointList;
    }

    public void Solve(b2TimeStep step)
    {
        b2Body b = default;
        b2Island island = default;
        b2Contact c = default;
        b2Joint j = default;
        b2Body[] stack = default;
        b2Body seed = default;
        int stackCount = default;
        b2Body other = default;
        b2ContactEdge cn = default;
        b2JointEdge jn = default;
        int i = default;
        bool inRange = default;
        m_positionIterationCount = 0;

        island = m_island;
        island.Prepare(
            m_bodyCount,
            m_contactCount,
            m_jointCount,
            m_stackAllocator,
            m_contactListener
        );

        for (b = m_bodyList; b != null; b = b.m_next)
        {
            b.m_flags &= ~b2Body.e_islandFlag;
        }
        for (c = m_contactList; c != null; c = c.m_next)
        {
            c.m_flags &= ~b2Contact.e_islandFlag;
        }
        for (j = m_jointList; j != null; j = j.m_next)
        {
            j.m_islandFlag = false;
        }

        stack = GetSolverStack();
        for (seed = m_bodyList; seed != null; seed = seed.m_next)
        {
            if (
                (seed.m_flags & (b2Body.e_islandFlag | b2Body.e_sleepFlag | b2Body.e_frozenFlag))
                != 0
            )
            {
                continue;
            }

            if (seed.IsStatic())
            {
                continue;
            }

            island.Clear();
            stackCount = 0;
            stack[stackCount++] = seed;
            seed.m_flags |= b2Body.e_islandFlag;

            while (stackCount > 0)
            {
                b = stack[--stackCount];
                stack[stackCount] = null;
                island.AddBody(b);

                b.m_flags &= ~b2Body.e_sleepFlag;

                if (b.IsStatic())
                {
                    continue;
                }

                for (cn = b.m_contactList; cn != null; cn = cn.next)
                {
                    if (
                        (cn.contact.m_flags & (b2Contact.e_islandFlag | b2Contact.e_nonSolidFlag))
                        != 0
                    )
                    {
                        continue;
                    }

                    if (cn.contact.m_manifoldCount == 0)
                    {
                        continue;
                    }

                    island.AddContact(cn.contact);
                    cn.contact.m_flags |= b2Contact.e_islandFlag;

                    other = cn.other;

                    if ((other.m_flags & b2Body.e_islandFlag) != 0)
                    {
                        continue;
                    }

                    stack[stackCount++] = other;
                    other.m_flags |= b2Body.e_islandFlag;
                }

                for (jn = b.m_jointList; jn != null; jn = jn.next)
                {
                    if (jn.joint.m_islandFlag == true)
                    {
                        continue;
                    }

                    island.AddJoint(jn.joint);
                    jn.joint.m_islandFlag = true;

                    other = jn.other;
                    if ((other.m_flags & b2Body.e_islandFlag) != 0)
                    {
                        continue;
                    }

                    stack[stackCount++] = other;
                    other.m_flags |= b2Body.e_islandFlag;
                }
            }

            island.Solve(step, m_gravity, m_positionCorrection, m_allowSleep);

            if (island.m_positionIterationCount > m_positionIterationCount)
            {
                m_positionIterationCount = island.m_positionIterationCount;
            }

            for (i = 0; i < island.m_bodyCount; ++i)
            {
                b = island.m_bodies[i];
                if (b.IsStatic())
                {
                    b.m_flags &= ~b2Body.e_islandFlag;
                }
            }
        }

        for (b = m_bodyList; b != null; b = b.m_next)
        {
            if ((b.m_flags & (b2Body.e_sleepFlag | b2Body.e_frozenFlag)) != 0)
            {
                continue;
            }

            if (b.IsStatic())
            {
                continue;
            }

            inRange = b.SynchronizeShapes();

            if (inRange == false && m_boundaryListener != null)
            {
                m_boundaryListener.Violation(b);
            }
        }

        m_broadPhase.Commit();
        island.Clear();
    }

    public void SolveTOI(b2TimeStep step)
    {
        b2Body b = default;
        b2Shape s1 = default;
        b2Shape s2 = default;
        b2Body b1 = default;
        b2Body b2 = default;
        b2ContactEdge cn = default;
        b2Island island = default;
        b2Body[] stack = default;
        b2Contact c = default;
        b2Contact minContact = default;
        Fix minTOI = Fix.NaN;
        Fix toi = Fix.NaN;
        Fix t0 = Fix.NaN;
        b2Body seed = default;
        int stackCount = default;
        b2Body other = default;
        b2TimeStep subStep = default;
        int i = default;
        bool inRange = default;
        island = m_toiIsland;
        island.Prepare(
            m_bodyCount,
            b2Settings.b2_maxTOIContactsPerIsland,
            0,
            m_stackAllocator,
            m_contactListener
        );
        stack = GetSolverStack();

        for (b = m_bodyList; b != null; b = b.m_next)
        {
            b.m_flags &= ~b2Body.e_islandFlag;
            b.m_sweep.t0 = 0.0;
        }

        for (c = m_contactList; c != null; c = c.m_next)
        {
            c.m_flags &= ~(b2Contact.e_toiFlag | b2Contact.e_islandFlag);
        }

        for (; ; )
        {
            minContact = null;
            minTOI = 1.0;

            for (c = m_contactList; c != null; c = c.m_next)
            {
                if ((c.m_flags & (b2Contact.e_slowFlag | b2Contact.e_nonSolidFlag)) != 0)
                {
                    continue;
                }

                toi = 1.0;
                if ((c.m_flags & b2Contact.e_toiFlag) != 0)
                {
                    toi = c.m_toi;
                }
                else
                {
                    s1 = c.m_shape1;
                    s2 = c.m_shape2;
                    b1 = s1.m_body;
                    b2 = s2.m_body;

                    if ((b1.IsStatic() || b1.IsSleeping()) && (b2.IsStatic() || b2.IsSleeping()))
                    {
                        continue;
                    }

                    t0 = b1.m_sweep.t0;

                    if (b1.m_sweep.t0 < b2.m_sweep.t0)
                    {
                        t0 = b2.m_sweep.t0;
                        b1.m_sweep.Advance(t0);
                    }
                    else if (b2.m_sweep.t0 < b1.m_sweep.t0)
                    {
                        t0 = b1.m_sweep.t0;
                        b2.m_sweep.Advance(t0);
                    }

                    toi = m_impact.Compute(
                        c.m_shape1,
                        b1.m_sweep,
                        c.m_shape2,
                        b2.m_sweep
                    );

                    if (toi > 0.0 && toi < 1.0)
                    {
                        toi = (1.0 - toi) * t0 + toi;
                        if (toi > 1)
                            toi = 1;
                    }

                    c.m_toi = toi;
                    c.m_flags |= b2Contact.e_toiFlag;
                }

                if (Fix.Epsilon < toi && toi < minTOI && !IsCoincidentImpact(c, minContact, minTOI.Raw - toi.Raw))
                {
                    minContact = c;
                    minTOI = toi;
                }
            }

            if (minContact == null || 1.0 - 100.0 * Fix.Epsilon < minTOI)
            {
                break;
            }

            s1 = minContact.m_shape1;
            s2 = minContact.m_shape2;
            b1 = s1.m_body;
            b2 = s2.m_body;
            b1.Advance(minTOI);
            b2.Advance(minTOI);

            minContact.Update(m_contactListener);
            minContact.m_flags &= ~b2Contact.e_toiFlag;

            if (minContact.m_manifoldCount == 0)
            {
                continue;
            }

            seed = b1;
            if (seed.IsStatic())
            {
                seed = b2;
            }

            island.Clear();
            stackCount = 0;
            stack[stackCount++] = seed;
            seed.m_flags |= b2Body.e_islandFlag;

            while (stackCount > 0)
            {
                b = stack[--stackCount];
                stack[stackCount] = null;
                island.AddBody(b);

                b.m_flags &= ~b2Body.e_sleepFlag;

                if (b.IsStatic())
                {
                    continue;
                }

                for (cn = b.m_contactList; cn != null; cn = cn.next)
                {
                    if (island.m_contactCount == island.m_contactCapacity)
                    {
                        continue;
                    }

                    if (
                        (
                            cn.contact.m_flags
                            & (
                                b2Contact.e_islandFlag
                                | b2Contact.e_slowFlag
                                | b2Contact.e_nonSolidFlag
                            )
                        ) != 0
                    )
                    {
                        continue;
                    }

                    if (cn.contact.m_manifoldCount == 0)
                    {
                        continue;
                    }

                    island.AddContact(cn.contact);
                    cn.contact.m_flags |= b2Contact.e_islandFlag;

                    other = cn.other;

                    if ((other.m_flags & b2Body.e_islandFlag) != 0)
                    {
                        continue;
                    }

                    if (other.IsStatic() == false)
                    {
                        other.Advance(minTOI);
                        other.WakeUp();
                    }

                    stack[stackCount++] = other;
                    other.m_flags |= b2Body.e_islandFlag;
                }
            }

            subStep = m_subStep;
            subStep.dt = (1.0 - minTOI) * step.dt;

            subStep.inv_dt = 1.0 / subStep.dt;
            subStep.maxIterations = step.maxIterations;

            island.SolveTOI(subStep);

            for (i = 0; i < island.m_bodyCount; ++i)
            {
                b = island.m_bodies[i];
                b.m_flags &= ~b2Body.e_islandFlag;

                if ((b.m_flags & (b2Body.e_sleepFlag | b2Body.e_frozenFlag)) != 0)
                {
                    continue;
                }

                if (b.IsStatic())
                {
                    continue;
                }

                inRange = b.SynchronizeShapes();

                if (inRange == false && m_boundaryListener != null)
                {
                    m_boundaryListener.Violation(b);
                }

                for (cn = b.m_contactList; cn != null; cn = cn.next)
                {
                    cn.contact.m_flags &= ~b2Contact.e_toiFlag;
                }
            }

            for (i = 0; i < island.m_contactCount; ++i)
            {
                c = island.m_contacts[i];
                c.m_flags &= ~(b2Contact.e_toiFlag | b2Contact.e_islandFlag);
            }

            m_broadPhase.Commit();
        }

        island.Clear();
    }

    // Witness interpolation can give coincident surfaces adjacent fixed-point impact times.
    // Keep list order for a single circle touching the same supporting plane.
    internal static bool IsCoincidentImpact(b2Contact candidate, b2Contact current, Int128 timeDifference)
    {
        if (current == null || timeDifference > 2 ||
            candidate.m_shape2 is not b2CircleShape || !ReferenceEquals(candidate.m_shape2, current.m_shape2) ||
            candidate.m_shape1 is not b2PolygonShape || current.m_shape1 is not b2PolygonShape ||
            !candidate.m_shape1.m_body.IsStatic() || !current.m_shape1.m_body.IsStatic() ||
            candidate.m_manifoldCount != 1 || current.m_manifoldCount != 1)
        {
            return false;
        }

        b2Manifold incoming = candidate.GetManifolds()[0];
        b2Manifold previous = current.GetManifolds()[0];
        return incoming.pointCount == 1 && previous.pointCount == 1 &&
            incoming.normal.x == previous.normal.x && incoming.normal.y == previous.normal.y &&
            incoming.points[0].separation == previous.points[0].separation;
    }

    private b2Body[] GetSolverStack()
    {
        if (m_solverStack.Length < m_bodyCount)
            m_solverStack = new b2Body[Math.Max(m_bodyCount, 2 * m_solverStack.Length)];
        return m_solverStack;
    }

    private static readonly b2Color s_jointColor = new b2Color(0.5, 0.8, 0.8);

    public void DrawJoint(b2Joint joint)
    {
        b2Body b1 = default;
        b2Body b2 = default;
        b2XForm xf1 = default;
        b2XForm xf2 = default;
        b2Vec2 x1 = default;
        b2Vec2 x2 = default;
        b2Vec2 p1 = default;
        b2Vec2 p2 = default;
        b2Color color = default;
        b2PulleyJoint pulley = default;
        b2Vec2 s1 = default;
        b2Vec2 s2 = default;
        b1 = joint.m_body1;
        b2 = joint.m_body2;
        xf1 = b1.m_xf;
        xf2 = b2.m_xf;
        x1 = xf1.position;
        x2 = xf2.position;
        p1 = joint.GetAnchor1();
        p2 = joint.GetAnchor2();

        color = s_jointColor;

        switch (joint.m_type)
        {
            case b2Joint.e_distanceJoint:
                m_debugDraw.DrawSegment(p1, p2, color);
                break;

            case b2Joint.e_pulleyJoint:
                {
                    pulley = (joint as b2PulleyJoint);
                    s1 = pulley.GetGroundAnchor1();
                    s2 = pulley.GetGroundAnchor2();
                    m_debugDraw.DrawSegment(s1, p1, color);
                    m_debugDraw.DrawSegment(s2, p2, color);
                    m_debugDraw.DrawSegment(s1, s2, color);
                }
                break;

            case b2Joint.e_mouseJoint:
                m_debugDraw.DrawSegment(p1, p2, color);
                break;

            default:
                if (b1 != m_groundBody)
                    m_debugDraw.DrawSegment(x1, p1, color);
                m_debugDraw.DrawSegment(p1, p2, color);
                if (b2 != m_groundBody)
                    m_debugDraw.DrawSegment(x2, p2, color);
                break;
        }
    }

    private static readonly b2Color s_coreColor = new b2Color(0.9, 0.6, 0.6);

    public void DrawShape(b2Shape shape, b2XForm xf, b2Color color, bool core)
    {
        b2Color coreColor = default;
        b2CircleShape circle = default;
        b2Vec2 center = default;
        Fix radius = Fix.NaN;
        b2Vec2 axis = default;
        int i = default;
        b2PolygonShape poly = default;
        int vertexCount = default;
        b2Vec2[] localVertices = default;
        b2Vec2[] vertices = default;
        b2Vec2[] localCoreVertices = default;
        coreColor = s_coreColor;

        switch (shape.m_type)
        {
            case b2Shape.e_circleShape:
                {
                    circle = (shape as b2CircleShape);

                    center = b2Math.b2MulX(xf, circle.m_localPosition);
                    radius = circle.m_radius;
                    axis = xf.R.col1;

                    m_debugDraw.DrawSolidCircle(center, radius, axis, color);

                    if (core)
                    {
                        m_debugDraw.DrawCircle(center, radius - b2Settings.b2_toiSlop, coreColor);
                    }
                }
                break;

            case b2Shape.e_polygonShape:
                {
                    poly = (shape as b2PolygonShape);
                    vertexCount = poly.GetVertexCount();
                    localVertices = poly.GetVertices();

                    vertices = new b2Vec2[vertexCount];

                    for (i = 0; i < vertexCount; ++i)
                    {
                        vertices[i] = b2Math.b2MulX(xf, localVertices[i]);
                    }

                    m_debugDraw.DrawSolidPolygon(vertices, vertexCount, color);

                    if (core)
                    {
                        localCoreVertices = poly.GetCoreVertices();
                        for (i = 0; i < vertexCount; ++i)
                        {
                            vertices[i] = b2Math.b2MulX(xf, localCoreVertices[i]);
                        }
                        m_debugDraw.DrawPolygon(vertices, vertexCount, coreColor);
                    }
                }
                break;
        }
    }

    private readonly b2XForm s_xf = new b2XForm();

    public void DrawDebugData()
    {
        uint flags = default;
        int i = default;
        b2Body b = default;
        b2Shape s = default;
        b2Joint j = default;
        b2BroadPhase bp = default;
        b2Vec2 invQ = default;
        b2Vec2 x1 = default;
        b2Vec2 x2 = default;
        b2Color color = default;
        b2XForm xf = default;
        b2AABB b1 = default;
        b2AABB b2 = default;
        b2Vec2[] vs = default;
        bool core = default;
        uint index = default;
        b2Pair pair = default;
        b2Proxy p1 = default;
        b2Proxy p2 = default;
        b2Vec2 worldLower = default;
        b2Vec2 worldUpper = default;
        b2Proxy p = default;
        b2PolygonShape poly = default;
        b2OBB obb = default;
        b2Vec2 h = default;
        b2Mat22 tMat = default;
        b2Vec2 tVec = default;
        Fix tX = Fix.NaN;
        if (m_debugDraw == null)
        {
            return;
        }

        m_debugDraw.m_sprite?.Clear();

        flags = m_debugDraw.GetFlags();

        invQ = new b2Vec2();
        x1 = new b2Vec2();
        x2 = new b2Vec2();
        color = new b2Color(0, 0, 0);

        b1 = new b2AABB();
        b2 = new b2AABB();
        vs = [new b2Vec2(), new b2Vec2(), new b2Vec2(), new b2Vec2()];

        if ((flags & b2DebugDraw.e_shapeBit) != 0)
        {
            core = (flags & b2DebugDraw.e_coreShapeBit) == b2DebugDraw.e_coreShapeBit;

            for (b = m_bodyList; b != null; b = b.m_next)
            {
                xf = b.m_xf;
                for (s = b.GetShapeList(); s != null; s = s.m_next)
                {
                    if (b.IsStatic())
                    {
                        DrawShape(s, xf, new b2Color(0.5, 0.9, 0.5), core);
                    }
                    else if (b.IsSleeping())
                    {
                        DrawShape(s, xf, new b2Color(0.5, 0.5, 0.9), core);
                    }
                    else
                    {
                        DrawShape(s, xf, new b2Color(0.9, 0.9, 0.9), core);
                    }
                }
            }
        }

        if ((flags & b2DebugDraw.e_jointBit) != 0)
        {
            for (j = m_jointList; j != null; j = j.m_next)
            {
                DrawJoint(j);
            }
        }

        if ((flags & b2DebugDraw.e_pairBit) != 0)
        {
            bp = m_broadPhase;

            invQ.Set(1.0 / bp.m_quantizationFactor.x, 1.0 / bp.m_quantizationFactor.y);

            color.Set(0.9, 0.9, 0.3);

            for (i = 0; i < b2Pair.b2_tableCapacity; ++i)
            {
                index = bp.m_pairManager.m_hashTable[i];
                while (index != b2Pair.b2_nullPair)
                {
                    pair = bp.m_pairManager.m_pairs[index];
                    p1 = bp.m_proxyPool[pair.proxyId1];
                    p2 = bp.m_proxyPool[pair.proxyId2];

                    b1.lowerBound.x =
                        bp.m_worldAABB.lowerBound.x
                        + invQ.x * bp.m_bounds[0][p1.lowerBounds[0]].value;
                    b1.lowerBound.y =
                        bp.m_worldAABB.lowerBound.y
                        + invQ.y * bp.m_bounds[1][p1.lowerBounds[1]].value;
                    b1.upperBound.x =
                        bp.m_worldAABB.lowerBound.x
                        + invQ.x * bp.m_bounds[0][p1.upperBounds[0]].value;
                    b1.upperBound.y =
                        bp.m_worldAABB.lowerBound.y
                        + invQ.y * bp.m_bounds[1][p1.upperBounds[1]].value;
                    b2.lowerBound.x =
                        bp.m_worldAABB.lowerBound.x
                        + invQ.x * bp.m_bounds[0][p2.lowerBounds[0]].value;
                    b2.lowerBound.y =
                        bp.m_worldAABB.lowerBound.y
                        + invQ.y * bp.m_bounds[1][p2.lowerBounds[1]].value;
                    b2.upperBound.x =
                        bp.m_worldAABB.lowerBound.x
                        + invQ.x * bp.m_bounds[0][p2.upperBounds[0]].value;
                    b2.upperBound.y =
                        bp.m_worldAABB.lowerBound.y
                        + invQ.y * bp.m_bounds[1][p2.upperBounds[1]].value;

                    x1.x = 0.5 * (b1.lowerBound.x + b1.upperBound.x);
                    x1.y = 0.5 * (b1.lowerBound.y + b1.upperBound.y);

                    x2.x = 0.5 * (b2.lowerBound.x + b2.upperBound.x);
                    x2.y = 0.5 * (b2.lowerBound.y + b2.upperBound.y);

                    m_debugDraw.DrawSegment(x1, x2, color);

                    index = pair.next;
                }
            }
        }

        if ((flags & b2DebugDraw.e_aabbBit) != 0)
        {
            bp = m_broadPhase;
            worldLower = bp.m_worldAABB.lowerBound;
            worldUpper = bp.m_worldAABB.upperBound;

            invQ.Set(1.0 / bp.m_quantizationFactor.x, 1.0 / bp.m_quantizationFactor.y);

            color.Set(0.9, 0.3, 0.9);
            for (i = 0; i < b2Settings.b2_maxProxies; ++i)
            {
                p = bp.m_proxyPool[i];
                if (p.IsValid() == false)
                {
                    continue;
                }

                b1.lowerBound.x = worldLower.x + invQ.x * bp.m_bounds[0][p.lowerBounds[0]].value;
                b1.lowerBound.y = worldLower.y + invQ.y * bp.m_bounds[1][p.lowerBounds[1]].value;
                b1.upperBound.x = worldLower.x + invQ.x * bp.m_bounds[0][p.upperBounds[0]].value;
                b1.upperBound.y = worldLower.y + invQ.y * bp.m_bounds[1][p.upperBounds[1]].value;

                vs[0].Set(b1.lowerBound.x, b1.lowerBound.y);
                vs[1].Set(b1.upperBound.x, b1.lowerBound.y);
                vs[2].Set(b1.upperBound.x, b1.upperBound.y);
                vs[3].Set(b1.lowerBound.x, b1.upperBound.y);

                m_debugDraw.DrawPolygon(vs, 4, color);
            }

            vs[0].Set(worldLower.x, worldLower.y);
            vs[1].Set(worldUpper.x, worldLower.y);
            vs[2].Set(worldUpper.x, worldUpper.y);
            vs[3].Set(worldLower.x, worldUpper.y);
            m_debugDraw.DrawPolygon(vs, 4, new b2Color(0.3, 0.9, 0.9));
        }

        if ((flags & b2DebugDraw.e_obbBit) != 0)
        {
            color.Set(0.5, 0.3, 0.5);

            for (b = m_bodyList; b != null; b = b.m_next)
            {
                xf = b.m_xf;
                for (s = b.GetShapeList(); s != null; s = s.m_next)
                {
                    if (s.m_type != b2Shape.e_polygonShape)
                    {
                        continue;
                    }

                    poly = (s as b2PolygonShape);
                    obb = poly.GetOBB();
                    h = obb.extents;

                    vs[0].Set(-h.x, -h.y);
                    vs[1].Set(h.x, -h.y);
                    vs[2].Set(h.x, h.y);
                    vs[3].Set(-h.x, h.y);

                    for (i = 0; i < 4; ++i)
                    {
                        tMat = obb.R;
                        tVec = vs[i];

                        tX = obb.center.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
                        vs[i].y = obb.center.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);
                        vs[i].x = tX;

                        tMat = xf.R;
                        tX = xf.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
                        vs[i].y = xf.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);
                        vs[i].x = tX;
                    }

                    m_debugDraw.DrawPolygon(vs, 4, color);
                }
            }
        }

        if ((flags & b2DebugDraw.e_centerOfMassBit) != 0)
        {
            for (b = m_bodyList; b != null; b = b.m_next)
            {
                xf = s_xf;
                xf.R = b.m_xf.R;
                xf.position = b.GetWorldCenter();
                m_debugDraw.DrawXForm(xf);
            }
        }
    }

    public object m_blockAllocator;

    public object m_stackAllocator;

    public bool m_lock;

    public b2BroadPhase m_broadPhase;

    public b2ContactManager m_contactManager = new b2ContactManager();

    public b2Body m_bodyList;

    public b2Joint m_jointList;

    public b2Contact m_contactList;

    public int m_bodyCount;

    public int m_contactCount;

    public int m_jointCount;

    public b2Vec2 m_gravity;

    public bool m_allowSleep;

    public b2Body m_groundBody;

    public b2DestructionListener m_destructionListener;

    public b2BoundaryListener m_boundaryListener;

    public b2ContactFilter m_contactFilter;

    public b2ContactListener m_contactListener;

    public b2DebugDraw m_debugDraw;

    public Fix m_inv_dt0 = Fix.NaN;

    public int m_positionIterationCount;

    public bool m_positionCorrection;

    public bool m_warmStarting;

    public bool m_continuousPhysics;
}
