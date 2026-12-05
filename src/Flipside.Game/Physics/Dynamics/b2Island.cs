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

public class b2Island
{
    public b2Island(
        int bodyCapacity,
        int contactCapacity,
        int jointCapacity,
        object allocator,
        b2ContactListener listener
    )
    {
        Prepare(bodyCapacity, contactCapacity, jointCapacity, allocator, listener);
    }

    internal void Prepare(
        int bodyCapacity,
        int contactCapacity,
        int jointCapacity,
        object allocator,
        b2ContactListener listener
    )
    {
        Clear();
        m_bodyCapacity = bodyCapacity;
        m_contactCapacity = contactCapacity;
        m_jointCapacity = jointCapacity;
        m_allocator = allocator;
        m_listener = listener;
        m_positionIterationCount = 0;

        if (m_bodies.Length < bodyCapacity)
            m_bodies = new b2Body[Math.Max(bodyCapacity, 2 * m_bodies.Length)];
        if (m_contacts.Length < contactCapacity)
            m_contacts = new b2Contact[Math.Max(contactCapacity, 2 * m_contacts.Length)];
        if (m_joints.Length < jointCapacity)
            m_joints = new b2Joint[Math.Max(jointCapacity, 2 * m_joints.Length)];
    }

    public void Clear()
    {
        Array.Clear(m_bodies, 0, m_bodyCount);
        Array.Clear(m_contacts, 0, m_contactCount);
        Array.Clear(m_joints, 0, m_jointCount);
        s_reportCR.shape1 = null;
        s_reportCR.shape2 = null;
        m_bodyCount = 0;
        m_contactCount = 0;
        m_jointCount = 0;
    }

    public void Solve(b2TimeStep step, b2Vec2 gravity, bool correctPositions, bool allowSleep)
    {
        int i = default;
        b2Body b = default;
        b2Joint joint = default;
        int j = default;
        bool contactsOkay = default;
        bool jointsOkay = default;
        bool jointOkay = default;
        Fix minSleepTime = Fix.NaN;
        Fix linTolSqr = Fix.NaN;
        Fix angTolSqr = Fix.NaN;
        for (i = 0; i < m_bodyCount; ++i)
        {
            b = m_bodies[i];

            if (b.IsStatic())
                continue;

            b.m_linearVelocity.x += step.dt * (gravity.x + b.m_invMass * b.m_force.x);
            b.m_linearVelocity.y += step.dt * (gravity.y + b.m_invMass * b.m_force.y);
            b.m_angularVelocity += step.dt * b.m_invI * b.m_torque;

            b.m_force.SetZero();
            b.m_torque = 0.0;

            b.m_linearVelocity.Multiply(
                b2Math.b2Clamp(1.0 - step.dt * b.m_linearDamping, 0.0, 1.0)
            );
            b.m_angularVelocity *= b2Math.b2Clamp(1.0 - step.dt * b.m_angularDamping, 0.0, 1.0);

            if ((b.m_linearVelocity.LengthSquared()) > b2Settings.b2_maxLinearVelocitySquared)
            {
                b.m_linearVelocity.Normalize();
                b.m_linearVelocity.x *= b2Settings.b2_maxLinearVelocity;
                b.m_linearVelocity.y *= b2Settings.b2_maxLinearVelocity;
            }

            if (b.m_angularVelocity * b.m_angularVelocity > b2Settings.b2_maxAngularVelocitySquared)
            {
                if (b.m_angularVelocity < 0.0)
                {
                    b.m_angularVelocity = -b2Settings.b2_maxAngularVelocity;
                }
                else
                {
                    b.m_angularVelocity = b2Settings.b2_maxAngularVelocity;
                }
            }
        }

        m_contactSolver.Prepare(step, m_contacts, m_contactCount, m_allocator);

        m_contactSolver.InitVelocityConstraints(step);

        for (i = 0; i < m_jointCount; ++i)
        {
            joint = m_joints[i];
            joint.InitVelocityConstraints(step);
        }

        for (i = 0; i < step.maxIterations; ++i)
        {
            m_contactSolver.SolveVelocityConstraints();

            for (j = 0; j < m_jointCount; ++j)
            {
                joint = m_joints[j];
                joint.SolveVelocityConstraints(step);
            }
        }

        m_contactSolver.FinalizeVelocityConstraints();

        for (i = 0; i < m_bodyCount; ++i)
        {
            b = m_bodies[i];

            if (b.IsStatic())
                continue;

            b.m_sweep.c0.SetV(b.m_sweep.c);
            b.m_sweep.a0 = b.m_sweep.a;

            b.m_sweep.c.x += step.dt * b.m_linearVelocity.x;
            b.m_sweep.c.y += step.dt * b.m_linearVelocity.y;
            b.m_sweep.a += step.dt * b.m_angularVelocity;

            b.SynchronizeTransform();
        }

        if (correctPositions)
        {
            for (i = 0; i < m_jointCount; ++i)
            {
                joint = m_joints[i];
                joint.InitPositionConstraints();
            }

            for (
                m_positionIterationCount = 0;
                m_positionIterationCount < step.maxIterations;
                ++m_positionIterationCount
            )
            {
                contactsOkay = m_contactSolver.SolvePositionConstraints(
                    b2Settings.b2_contactBaumgarte
                );

                jointsOkay = true;
                for (i = 0; i < m_jointCount; ++i)
                {
                    joint = m_joints[i];
                    jointOkay = joint.SolvePositionConstraints();
                    jointsOkay = jointsOkay && jointOkay;
                }

                if (contactsOkay && jointsOkay)
                {
                    break;
                }
            }
        }

        Report(m_contactSolver.m_constraints);
        m_contactSolver.ClearReferences();

        if (allowSleep)
        {
            minSleepTime = Fix.MaxValue;

            linTolSqr = b2Settings.b2_linearSleepTolerance * b2Settings.b2_linearSleepTolerance;
            angTolSqr = b2Settings.b2_angularSleepTolerance * b2Settings.b2_angularSleepTolerance;

            for (i = 0; i < m_bodyCount; ++i)
            {
                b = m_bodies[i];
                if (b.m_invMass == 0.0)
                {
                    continue;
                }

                if ((b.m_flags & b2Body.e_allowSleepFlag) == 0)
                {
                    b.m_sleepTime = 0.0;
                    minSleepTime = 0.0;
                }

                if (
                    (b.m_flags & b2Body.e_allowSleepFlag) == 0
                    || b.m_angularVelocity * b.m_angularVelocity > angTolSqr
                    || b2Math.b2Dot(b.m_linearVelocity, b.m_linearVelocity) > linTolSqr
                )
                {
                    b.m_sleepTime = 0.0;
                    minSleepTime = 0.0;
                }
                else
                {
                    b.m_sleepTime += step.dt;
                    minSleepTime = b2Math.b2Min(minSleepTime, b.m_sleepTime);
                }
            }

            if (minSleepTime >= b2Settings.b2_timeToSleep)
            {
                for (i = 0; i < m_bodyCount; ++i)
                {
                    b = m_bodies[i];
                    b.m_flags |= b2Body.e_sleepFlag;
                    b.m_linearVelocity.SetZero();
                    b.m_angularVelocity = 0.0;
                }
            }
        }
    }

    public void SolveTOI(b2TimeStep subStep)
    {
        int i = default;
        b2Body b = default;
        Fix k_toiBaumgarte = Fix.NaN;
        bool contactsOkay = default;
        m_contactSolver.Prepare(subStep, m_contacts, m_contactCount, m_allocator);

        for (i = 0; i < subStep.maxIterations; ++i)
        {
            m_contactSolver.SolveVelocityConstraints();
        }

        for (i = 0; i < m_bodyCount; ++i)
        {
            b = m_bodies[i];

            if (b.IsStatic())
                continue;

            b.m_sweep.c0.SetV(b.m_sweep.c);
            b.m_sweep.a0 = b.m_sweep.a;

            b.m_sweep.c.x += subStep.dt * b.m_linearVelocity.x;
            b.m_sweep.c.y += subStep.dt * b.m_linearVelocity.y;
            b.m_sweep.a += subStep.dt * b.m_angularVelocity;

            b.SynchronizeTransform();
        }

        k_toiBaumgarte = 0.75;
        for (i = 0; i < subStep.maxIterations; ++i)
        {
            contactsOkay = m_contactSolver.SolvePositionConstraints(k_toiBaumgarte);
            if (contactsOkay)
            {
                break;
            }
        }

        Report(m_contactSolver.m_constraints);
        m_contactSolver.ClearReferences();
    }

    private readonly b2ContactSolver m_contactSolver = new();
    private readonly b2ContactResult s_reportCR = new b2ContactResult();

    public void Report(b2ContactConstraint[] constraints)
    {
        int i = default;
        b2Contact c = default;
        b2ContactConstraint cc = default;
        b2ContactResult cr = default;
        b2Body b1 = default;
        int manifoldCount = default;
        b2Manifold[] manifolds = default;
        int j = default;
        b2Manifold manifold = default;
        int k = default;
        b2ManifoldPoint point = default;
        b2ContactConstraintPoint ccp = default;
        if (m_listener == null)
        {
            return;
        }

        for (i = 0; i < m_contactCount; ++i)
        {
            c = m_contacts[i];
            cc = constraints[i];
            cr = s_reportCR;
            cr.shape1 = c.m_shape1;
            cr.shape2 = c.m_shape2;
            b1 = cr.shape1.m_body;
            manifoldCount = c.m_manifoldCount;
            manifolds = c.GetManifolds();
            for (j = 0; j < manifoldCount; ++j)
            {
                manifold = manifolds[j];
                cr.normal.SetV(manifold.normal);
                for (k = 0; k < manifold.pointCount; ++k)
                {
                    point = manifold.points[k];
                    ccp = cc.points[k];
                    cr.position = b1.GetWorldPoint(point.localPoint1);

                    cr.normalImpulse = ccp.normalImpulse;
                    cr.tangentImpulse = ccp.tangentImpulse;
                    cr.id.key = point.id.key;

                    m_listener.Result(cr);
                }
            }
        }
    }

    public void AddBody(b2Body body)
    {
        m_bodies[m_bodyCount++] = body;
    }

    public void AddContact(b2Contact contact)
    {
        m_contacts[m_contactCount++] = contact;
    }

    public void AddJoint(b2Joint joint)
    {
        m_joints[m_jointCount++] = joint;
    }

    public object m_allocator;

    public b2ContactListener m_listener;

    public b2Body[] m_bodies = [];

    public b2Contact[] m_contacts = [];

    public b2Joint[] m_joints = [];

    public int m_bodyCount;

    public int m_jointCount;

    public int m_contactCount;

    public int m_bodyCapacity;

    public int m_contactCapacity;

    public int m_jointCapacity;

    public int m_positionIterationCount;
}
