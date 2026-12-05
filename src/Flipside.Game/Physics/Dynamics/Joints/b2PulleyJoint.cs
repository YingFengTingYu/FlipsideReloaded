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

public class b2PulleyJoint : b2Joint
{
    public override b2Vec2 GetAnchor1()
    {
        return m_body1.GetWorldPoint(m_localAnchor1);
    }

    public override b2Vec2 GetAnchor2()
    {
        return m_body2.GetWorldPoint(m_localAnchor2);
    }

    public override b2Vec2 GetReactionForce()
    {
        b2Vec2 F = default;
        F = m_u2.Copy();
        F.Multiply(m_force);
        return F;
    }

    public override Fix GetReactionTorque()
    {
        return 0.0;
    }

    public b2Vec2 GetGroundAnchor1()
    {
        b2Vec2 a = default;
        a = m_ground.m_xf.position.Copy();
        a.Add(m_groundAnchor1);
        return a;
    }

    public b2Vec2 GetGroundAnchor2()
    {
        b2Vec2 a = default;
        a = m_ground.m_xf.position.Copy();
        a.Add(m_groundAnchor2);
        return a;
    }

    public Fix GetLength1()
    {
        b2Vec2 p = default;
        Fix sX = Fix.NaN;
        Fix sY = Fix.NaN;
        Fix dX = Fix.NaN;
        Fix dY = Fix.NaN;
        p = m_body1.GetWorldPoint(m_localAnchor1);

        sX = m_ground.m_xf.position.x + m_groundAnchor1.x;
        sY = m_ground.m_xf.position.y + m_groundAnchor1.y;

        dX = p.x - sX;
        dY = p.y - sY;

        return FixMath.Sqrt(dX * dX + dY * dY);
    }

    public Fix GetLength2()
    {
        b2Vec2 p = default;
        Fix sX = Fix.NaN;
        Fix sY = Fix.NaN;
        Fix dX = Fix.NaN;
        Fix dY = Fix.NaN;
        p = m_body2.GetWorldPoint(m_localAnchor2);

        sX = m_ground.m_xf.position.x + m_groundAnchor2.x;
        sY = m_ground.m_xf.position.y + m_groundAnchor2.y;

        dX = p.x - sX;
        dY = p.y - sY;

        return FixMath.Sqrt(dX * dX + dY * dY);
    }

    public Fix GetRatio()
    {
        return m_ratio;
    }

    public b2PulleyJoint(b2PulleyJointDef def)
        : base(def)
    {
        Fix tX = Fix.NaN;
        Fix tY = Fix.NaN;
        m_ground = m_body1.m_world.m_groundBody;

        m_groundAnchor1.x = def.groundAnchor1.x - m_ground.m_xf.position.x;
        m_groundAnchor1.y = def.groundAnchor1.y - m_ground.m_xf.position.y;

        m_groundAnchor2.x = def.groundAnchor2.x - m_ground.m_xf.position.x;
        m_groundAnchor2.y = def.groundAnchor2.y - m_ground.m_xf.position.y;

        m_localAnchor1.SetV(def.localAnchor1);

        m_localAnchor2.SetV(def.localAnchor2);

        m_ratio = def.ratio;

        m_constant = def.length1 + m_ratio * def.length2;

        m_maxLength1 = b2Math.b2Min(def.maxLength1, m_constant - m_ratio * b2_minPulleyLength);
        m_maxLength2 = b2Math.b2Min(def.maxLength2, (m_constant - b2_minPulleyLength) / m_ratio);

        m_force = 0.0;
        m_limitForce1 = 0.0;
        m_limitForce2 = 0.0;
    }

    public override void InitVelocityConstraints(b2TimeStep step)
    {
        b2Body b1 = default;
        b2Body b2 = default;
        b2Mat22 tMat = default;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix tX = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix p1X = Fix.NaN;
        Fix p1Y = Fix.NaN;
        Fix p2X = Fix.NaN;
        Fix p2Y = Fix.NaN;
        Fix s1X = Fix.NaN;
        Fix s1Y = Fix.NaN;
        Fix s2X = Fix.NaN;
        Fix s2Y = Fix.NaN;
        Fix length1 = Fix.NaN;
        Fix length2 = Fix.NaN;
        Fix C = Fix.NaN;
        Fix cr1u1 = Fix.NaN;
        Fix cr2u2 = Fix.NaN;
        Fix P1X = Fix.NaN;
        Fix P1Y = Fix.NaN;
        Fix P2X = Fix.NaN;
        Fix P2Y = Fix.NaN;
        b1 = m_body1;
        b2 = m_body2;

        tMat = b1.m_xf.R;
        r1X = m_localAnchor1.x - b1.m_sweep.localCenter.x;
        r1Y = m_localAnchor1.y - b1.m_sweep.localCenter.y;
        tX = (tMat.col1.x * r1X + tMat.col2.x * r1Y);
        r1Y = (tMat.col1.y * r1X + tMat.col2.y * r1Y);
        r1X = tX;

        tMat = b2.m_xf.R;
        r2X = m_localAnchor2.x - b2.m_sweep.localCenter.x;
        r2Y = m_localAnchor2.y - b2.m_sweep.localCenter.y;
        tX = (tMat.col1.x * r2X + tMat.col2.x * r2Y);
        r2Y = (tMat.col1.y * r2X + tMat.col2.y * r2Y);
        r2X = tX;

        p1X = b1.m_sweep.c.x + r1X;
        p1Y = b1.m_sweep.c.y + r1Y;

        p2X = b2.m_sweep.c.x + r2X;
        p2Y = b2.m_sweep.c.y + r2Y;

        s1X = m_ground.m_xf.position.x + m_groundAnchor1.x;
        s1Y = m_ground.m_xf.position.y + m_groundAnchor1.y;

        s2X = m_ground.m_xf.position.x + m_groundAnchor2.x;
        s2Y = m_ground.m_xf.position.y + m_groundAnchor2.y;

        m_u1.Set(p1X - s1X, p1Y - s1Y);

        m_u2.Set(p2X - s2X, p2Y - s2Y);

        length1 = m_u1.Length();
        length2 = m_u2.Length();

        if (length1 > b2Settings.b2_linearSlop)
        {
            m_u1.Multiply(1.0 / length1);
        }
        else
        {
            m_u1.SetZero();
        }

        if (length2 > b2Settings.b2_linearSlop)
        {
            m_u2.Multiply(1.0 / length2);
        }
        else
        {
            m_u2.SetZero();
        }

        C = m_constant - length1 - m_ratio * length2;
        if (C > 0.0)
        {
            m_state = e_inactiveLimit;
            m_force = 0.0;
        }
        else
        {
            m_state = e_atUpperLimit;
            m_positionImpulse = 0.0;
        }

        if (length1 < m_maxLength1)
        {
            m_limitState1 = e_inactiveLimit;
            m_limitForce1 = 0.0;
        }
        else
        {
            m_limitState1 = e_atUpperLimit;
            m_limitPositionImpulse1 = 0.0;
        }

        if (length2 < m_maxLength2)
        {
            m_limitState2 = e_inactiveLimit;
            m_limitForce2 = 0.0;
        }
        else
        {
            m_limitState2 = e_atUpperLimit;
            m_limitPositionImpulse2 = 0.0;
        }

        cr1u1 = r1X * m_u1.y - r1Y * m_u1.x;

        cr2u2 = r2X * m_u2.y - r2Y * m_u2.x;

        m_limitMass1 = b1.m_invMass + b1.m_invI * cr1u1 * cr1u1;
        m_limitMass2 = b2.m_invMass + b2.m_invI * cr2u2 * cr2u2;
        m_pulleyMass = m_limitMass1 + m_ratio * m_ratio * m_limitMass2;

        m_limitMass1 = 1.0 / m_limitMass1;
        m_limitMass2 = 1.0 / m_limitMass2;
        m_pulleyMass = 1.0 / m_pulleyMass;

        if (step.warmStarting)
        {
            P1X = step.dt * (-m_force - m_limitForce1) * m_u1.x;
            P1Y = step.dt * (-m_force - m_limitForce1) * m_u1.y;

            P2X = step.dt * (-m_ratio * m_force - m_limitForce2) * m_u2.x;
            P2Y = step.dt * (-m_ratio * m_force - m_limitForce2) * m_u2.y;

            b1.m_linearVelocity.x += b1.m_invMass * P1X;
            b1.m_linearVelocity.y += b1.m_invMass * P1Y;

            b1.m_angularVelocity += b1.m_invI * (r1X * P1Y - r1Y * P1X);

            b2.m_linearVelocity.x += b2.m_invMass * P2X;
            b2.m_linearVelocity.y += b2.m_invMass * P2Y;

            b2.m_angularVelocity += b2.m_invI * (r2X * P2Y - r2Y * P2X);
        }
        else
        {
            m_force = 0.0;
            m_limitForce1 = 0.0;
            m_limitForce2 = 0.0;
        }
    }

    public override void SolveVelocityConstraints(b2TimeStep step)
    {
        b2Body b1 = default;
        b2Body b2 = default;
        b2Mat22 tMat = default;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix tX = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix v1X = Fix.NaN;
        Fix v1Y = Fix.NaN;
        Fix v2X = Fix.NaN;
        Fix v2Y = Fix.NaN;
        Fix P1X = Fix.NaN;
        Fix P1Y = Fix.NaN;
        Fix P2X = Fix.NaN;
        Fix P2Y = Fix.NaN;
        Fix Cdot = Fix.NaN;
        Fix force = Fix.NaN;
        Fix oldForce = Fix.NaN;
        b1 = m_body1;
        b2 = m_body2;

        tMat = b1.m_xf.R;
        r1X = m_localAnchor1.x - b1.m_sweep.localCenter.x;
        r1Y = m_localAnchor1.y - b1.m_sweep.localCenter.y;
        tX = (tMat.col1.x * r1X + tMat.col2.x * r1Y);
        r1Y = (tMat.col1.y * r1X + tMat.col2.y * r1Y);
        r1X = tX;

        tMat = b2.m_xf.R;
        r2X = m_localAnchor2.x - b2.m_sweep.localCenter.x;
        r2Y = m_localAnchor2.y - b2.m_sweep.localCenter.y;
        tX = (tMat.col1.x * r2X + tMat.col2.x * r2Y);
        r2Y = (tMat.col1.y * r2X + tMat.col2.y * r2Y);
        r2X = tX;

        if (m_state == e_atUpperLimit)
        {
            v1X = b1.m_linearVelocity.x + (-b1.m_angularVelocity * r1Y);
            v1Y = b1.m_linearVelocity.y + (b1.m_angularVelocity * r1X);

            v2X = b2.m_linearVelocity.x + (-b2.m_angularVelocity * r2Y);
            v2Y = b2.m_linearVelocity.y + (b2.m_angularVelocity * r2X);

            Cdot = -(m_u1.x * v1X + m_u1.y * v1Y) - m_ratio * (m_u2.x * v2X + m_u2.y * v2Y);
            force = -step.inv_dt * m_pulleyMass * Cdot;
            oldForce = m_force;
            m_force = b2Math.b2Max(0.0, m_force + force);
            force = m_force - oldForce;

            P1X = -step.dt * force * m_u1.x;
            P1Y = -step.dt * force * m_u1.y;

            P2X = -step.dt * m_ratio * force * m_u2.x;
            P2Y = -step.dt * m_ratio * force * m_u2.y;

            b1.m_linearVelocity.x += b1.m_invMass * P1X;
            b1.m_linearVelocity.y += b1.m_invMass * P1Y;

            b1.m_angularVelocity += b1.m_invI * (r1X * P1Y - r1Y * P1X);

            b2.m_linearVelocity.x += b2.m_invMass * P2X;
            b2.m_linearVelocity.y += b2.m_invMass * P2Y;

            b2.m_angularVelocity += b2.m_invI * (r2X * P2Y - r2Y * P2X);
        }

        if (m_limitState1 == e_atUpperLimit)
        {
            v1X = b1.m_linearVelocity.x + (-b1.m_angularVelocity * r1Y);
            v1Y = b1.m_linearVelocity.y + (b1.m_angularVelocity * r1X);

            Cdot = -(m_u1.x * v1X + m_u1.y * v1Y);
            force = -step.inv_dt * m_limitMass1 * Cdot;
            oldForce = m_limitForce1;
            m_limitForce1 = b2Math.b2Max(0.0, m_limitForce1 + force);
            force = m_limitForce1 - oldForce;

            P1X = -step.dt * force * m_u1.x;
            P1Y = -step.dt * force * m_u1.y;

            b1.m_linearVelocity.x += b1.m_invMass * P1X;
            b1.m_linearVelocity.y += b1.m_invMass * P1Y;

            b1.m_angularVelocity += b1.m_invI * (r1X * P1Y - r1Y * P1X);
        }

        if (m_limitState2 == e_atUpperLimit)
        {
            v2X = b2.m_linearVelocity.x + (-b2.m_angularVelocity * r2Y);
            v2Y = b2.m_linearVelocity.y + (b2.m_angularVelocity * r2X);

            Cdot = -(m_u2.x * v2X + m_u2.y * v2Y);
            force = -step.inv_dt * m_limitMass2 * Cdot;
            oldForce = m_limitForce2;
            m_limitForce2 = b2Math.b2Max(0.0, m_limitForce2 + force);
            force = m_limitForce2 - oldForce;

            P2X = -step.dt * force * m_u2.x;
            P2Y = -step.dt * force * m_u2.y;

            b2.m_linearVelocity.x += b2.m_invMass * P2X;
            b2.m_linearVelocity.y += b2.m_invMass * P2Y;

            b2.m_angularVelocity += b2.m_invI * (r2X * P2Y - r2Y * P2X);
        }
    }

    public override bool SolvePositionConstraints()
    {
        b2Body b1 = default;
        b2Body b2 = default;
        b2Mat22 tMat = default;
        Fix s1X = Fix.NaN;
        Fix s1Y = Fix.NaN;
        Fix s2X = Fix.NaN;
        Fix s2Y = Fix.NaN;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix p1X = Fix.NaN;
        Fix p1Y = Fix.NaN;
        Fix p2X = Fix.NaN;
        Fix p2Y = Fix.NaN;
        Fix length1 = Fix.NaN;
        Fix length2 = Fix.NaN;
        Fix C = Fix.NaN;
        Fix impulse = Fix.NaN;
        Fix oldImpulse = Fix.NaN;
        Fix oldLimitPositionImpulse = Fix.NaN;
        Fix tX = Fix.NaN;
        Fix linearError = Fix.NaN;
        b1 = m_body1;
        b2 = m_body2;

        s1X = m_ground.m_xf.position.x + m_groundAnchor1.x;
        s1Y = m_ground.m_xf.position.y + m_groundAnchor1.y;

        s2X = m_ground.m_xf.position.x + m_groundAnchor2.x;
        s2Y = m_ground.m_xf.position.y + m_groundAnchor2.y;

        linearError = 0.0;

        if (m_state == e_atUpperLimit)
        {
            tMat = b1.m_xf.R;
            r1X = m_localAnchor1.x - b1.m_sweep.localCenter.x;
            r1Y = m_localAnchor1.y - b1.m_sweep.localCenter.y;
            tX = (tMat.col1.x * r1X + tMat.col2.x * r1Y);
            r1Y = (tMat.col1.y * r1X + tMat.col2.y * r1Y);
            r1X = tX;

            tMat = b2.m_xf.R;
            r2X = m_localAnchor2.x - b2.m_sweep.localCenter.x;
            r2Y = m_localAnchor2.y - b2.m_sweep.localCenter.y;
            tX = (tMat.col1.x * r2X + tMat.col2.x * r2Y);
            r2Y = (tMat.col1.y * r2X + tMat.col2.y * r2Y);
            r2X = tX;

            p1X = b1.m_sweep.c.x + r1X;
            p1Y = b1.m_sweep.c.y + r1Y;

            p2X = b2.m_sweep.c.x + r2X;
            p2Y = b2.m_sweep.c.y + r2Y;

            m_u1.Set(p1X - s1X, p1Y - s1Y);

            m_u2.Set(p2X - s2X, p2Y - s2Y);

            length1 = m_u1.Length();
            length2 = m_u2.Length();

            if (length1 > b2Settings.b2_linearSlop)
            {
                m_u1.Multiply(1.0 / length1);
            }
            else
            {
                m_u1.SetZero();
            }

            if (length2 > b2Settings.b2_linearSlop)
            {
                m_u2.Multiply(1.0 / length2);
            }
            else
            {
                m_u2.SetZero();
            }

            C = m_constant - length1 - m_ratio * length2;
            linearError = b2Math.b2Max(linearError, -C);
            C = b2Math.b2Clamp(
                C + b2Settings.b2_linearSlop,
                -b2Settings.b2_maxLinearCorrection,
                0.0
            );
            impulse = -m_pulleyMass * C;

            oldImpulse = m_positionImpulse;
            m_positionImpulse = b2Math.b2Max(0.0, m_positionImpulse + impulse);
            impulse = m_positionImpulse - oldImpulse;

            p1X = -impulse * m_u1.x;
            p1Y = -impulse * m_u1.y;
            p2X = -m_ratio * impulse * m_u2.x;
            p2Y = -m_ratio * impulse * m_u2.y;

            b1.m_sweep.c.x += b1.m_invMass * p1X;
            b1.m_sweep.c.y += b1.m_invMass * p1Y;
            b1.m_sweep.a += b1.m_invI * (r1X * p1Y - r1Y * p1X);
            b2.m_sweep.c.x += b2.m_invMass * p2X;
            b2.m_sweep.c.y += b2.m_invMass * p2Y;
            b2.m_sweep.a += b2.m_invI * (r2X * p2Y - r2Y * p2X);

            b1.SynchronizeTransform();
            b2.SynchronizeTransform();
        }

        if (m_limitState1 == e_atUpperLimit)
        {
            tMat = b1.m_xf.R;
            r1X = m_localAnchor1.x - b1.m_sweep.localCenter.x;
            r1Y = m_localAnchor1.y - b1.m_sweep.localCenter.y;
            tX = (tMat.col1.x * r1X + tMat.col2.x * r1Y);
            r1Y = (tMat.col1.y * r1X + tMat.col2.y * r1Y);
            r1X = tX;

            p1X = b1.m_sweep.c.x + r1X;
            p1Y = b1.m_sweep.c.y + r1Y;

            m_u1.Set(p1X - s1X, p1Y - s1Y);

            length1 = m_u1.Length();

            if (length1 > b2Settings.b2_linearSlop)
            {
                m_u1.x *= 1.0 / length1;
                m_u1.y *= 1.0 / length1;
            }
            else
            {
                m_u1.SetZero();
            }

            C = m_maxLength1 - length1;
            linearError = b2Math.b2Max(linearError, -C);
            C = b2Math.b2Clamp(
                C + b2Settings.b2_linearSlop,
                -b2Settings.b2_maxLinearCorrection,
                0.0
            );
            impulse = -m_limitMass1 * C;
            oldLimitPositionImpulse = m_limitPositionImpulse1;
            m_limitPositionImpulse1 = b2Math.b2Max(0.0, m_limitPositionImpulse1 + impulse);
            impulse = m_limitPositionImpulse1 - oldLimitPositionImpulse;

            p1X = -impulse * m_u1.x;
            p1Y = -impulse * m_u1.y;

            b1.m_sweep.c.x += b1.m_invMass * p1X;
            b1.m_sweep.c.y += b1.m_invMass * p1Y;

            b1.m_sweep.a += b1.m_invI * (r1X * p1Y - r1Y * p1X);

            b1.SynchronizeTransform();
        }

        if (m_limitState2 == e_atUpperLimit)
        {
            tMat = b2.m_xf.R;
            r2X = m_localAnchor2.x - b2.m_sweep.localCenter.x;
            r2Y = m_localAnchor2.y - b2.m_sweep.localCenter.y;
            tX = (tMat.col1.x * r2X + tMat.col2.x * r2Y);
            r2Y = (tMat.col1.y * r2X + tMat.col2.y * r2Y);
            r2X = tX;

            p2X = b2.m_sweep.c.x + r2X;
            p2Y = b2.m_sweep.c.y + r2Y;

            m_u2.Set(p2X - s2X, p2Y - s2Y);

            length2 = m_u2.Length();

            if (length2 > b2Settings.b2_linearSlop)
            {
                m_u2.x *= 1.0 / length2;
                m_u2.y *= 1.0 / length2;
            }
            else
            {
                m_u2.SetZero();
            }

            C = m_maxLength2 - length2;
            linearError = b2Math.b2Max(linearError, -C);
            C = b2Math.b2Clamp(
                C + b2Settings.b2_linearSlop,
                -b2Settings.b2_maxLinearCorrection,
                0.0
            );
            impulse = -m_limitMass2 * C;
            oldLimitPositionImpulse = m_limitPositionImpulse2;
            m_limitPositionImpulse2 = b2Math.b2Max(0.0, m_limitPositionImpulse2 + impulse);
            impulse = m_limitPositionImpulse2 - oldLimitPositionImpulse;

            p2X = -impulse * m_u2.x;
            p2Y = -impulse * m_u2.y;

            b2.m_sweep.c.x += b2.m_invMass * p2X;
            b2.m_sweep.c.y += b2.m_invMass * p2Y;

            b2.m_sweep.a += b2.m_invI * (r2X * p2Y - r2Y * p2X);

            b2.SynchronizeTransform();
        }

        return linearError < b2Settings.b2_linearSlop;
    }

    public b2Body m_ground;

    public b2Vec2 m_groundAnchor1 = new b2Vec2();

    public b2Vec2 m_groundAnchor2 = new b2Vec2();

    public b2Vec2 m_localAnchor1 = new b2Vec2();

    public b2Vec2 m_localAnchor2 = new b2Vec2();

    public b2Vec2 m_u1 = new b2Vec2();

    public b2Vec2 m_u2 = new b2Vec2();

    public Fix m_constant = Fix.NaN;

    public Fix m_ratio = Fix.NaN;

    public Fix m_maxLength1 = Fix.NaN;

    public Fix m_maxLength2 = Fix.NaN;

    public Fix m_pulleyMass = Fix.NaN;

    public Fix m_limitMass1 = Fix.NaN;

    public Fix m_limitMass2 = Fix.NaN;

    public Fix m_force = Fix.NaN;

    public Fix m_limitForce1 = Fix.NaN;

    public Fix m_limitForce2 = Fix.NaN;

    public Fix m_positionImpulse = Fix.NaN;

    public Fix m_limitPositionImpulse1 = Fix.NaN;

    public Fix m_limitPositionImpulse2 = Fix.NaN;

    public int m_state;

    public int m_limitState1;

    public int m_limitState2;

    public static readonly Fix b2_minPulleyLength = 2.0;
}
