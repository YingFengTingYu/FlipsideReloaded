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

public class b2GearJoint : b2Joint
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
        F = new b2Vec2(m_force * m_J.linear2.x, m_force * m_J.linear2.y);
        return F;
    }

    public override Fix GetReactionTorque()
    {
        b2Mat22 tMat = default;
        Fix rX = Fix.NaN;
        Fix rY = Fix.NaN;
        Fix tX = Fix.NaN;
        tMat = m_body2.m_xf.R;
        rX = m_localAnchor1.x - m_body2.m_sweep.localCenter.x;
        rY = m_localAnchor1.y - m_body2.m_sweep.localCenter.y;
        tX = tMat.col1.x * rX + tMat.col2.x * rY;
        rY = tMat.col1.y * rX + tMat.col2.y * rY;
        rX = tX;

        tX =
            m_force * m_J.angular2
            - (rX * (m_force * m_J.linear2.y) - rY * (m_force * m_J.linear2.x));
        return tX;
    }

    public Fix GetRatio()
    {
        return m_ratio;
    }

    public b2GearJoint(b2GearJointDef def)
        : base(def)
    {
        int type1 = default;
        int type2 = default;
        Fix coordinate1 = Fix.NaN;
        Fix coordinate2 = Fix.NaN;
        type1 = def.joint1.m_type;
        type2 = def.joint2.m_type;

        m_revolute1 = null;
        m_prismatic1 = null;
        m_revolute2 = null;
        m_prismatic2 = null;

        m_ground1 = def.joint1.m_body1;
        m_body1 = def.joint1.m_body2;
        if (type1 == b2Joint.e_revoluteJoint)
        {
            m_revolute1 = def.joint1 as b2RevoluteJoint;
            m_groundAnchor1.SetV(m_revolute1.m_localAnchor1);
            m_localAnchor1.SetV(m_revolute1.m_localAnchor2);
            coordinate1 = m_revolute1.GetJointAngle();
        }
        else
        {
            m_prismatic1 = def.joint1 as b2PrismaticJoint;
            m_groundAnchor1.SetV(m_prismatic1.m_localAnchor1);
            m_localAnchor1.SetV(m_prismatic1.m_localAnchor2);
            coordinate1 = m_prismatic1.GetJointTranslation();
        }

        m_ground2 = def.joint2.m_body1;
        m_body2 = def.joint2.m_body2;
        if (type2 == b2Joint.e_revoluteJoint)
        {
            m_revolute2 = def.joint2 as b2RevoluteJoint;
            m_groundAnchor2.SetV(m_revolute2.m_localAnchor1);
            m_localAnchor2.SetV(m_revolute2.m_localAnchor2);
            coordinate2 = m_revolute2.GetJointAngle();
        }
        else
        {
            m_prismatic2 = def.joint2 as b2PrismaticJoint;
            m_groundAnchor2.SetV(m_prismatic2.m_localAnchor1);
            m_localAnchor2.SetV(m_prismatic2.m_localAnchor2);
            coordinate2 = m_prismatic2.GetJointTranslation();
        }

        m_ratio = def.ratio;

        m_constant = coordinate1 + m_ratio * coordinate2;

        m_force = 0.0;
    }

    public override void InitVelocityConstraints(b2TimeStep step)
    {
        b2Body g1 = default;
        b2Body g2 = default;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix ugX = Fix.NaN;
        Fix ugY = Fix.NaN;
        Fix rX = Fix.NaN;
        Fix rY = Fix.NaN;
        b2Mat22 tMat = default;
        b2Vec2 tVec = default;
        Fix crug = Fix.NaN;
        Fix tX = Fix.NaN;
        Fix K = Fix.NaN;
        Fix P = Fix.NaN;
        g1 = m_ground1;
        g2 = m_ground2;
        b1 = m_body1;
        b2 = m_body2;

        K = 0.0;
        m_J.SetZero();

        if (m_revolute1 != null)
        {
            m_J.angular1 = -1.0;
            K += b1.m_invI;
        }
        else
        {
            tMat = g1.m_xf.R;
            tVec = m_prismatic1.m_localXAxis1;
            ugX = tMat.col1.x * tVec.x + tMat.col2.x * tVec.y;
            ugY = tMat.col1.y * tVec.x + tMat.col2.y * tVec.y;

            tMat = b1.m_xf.R;
            rX = m_localAnchor1.x - b1.m_sweep.localCenter.x;
            rY = m_localAnchor1.y - b1.m_sweep.localCenter.y;
            tX = tMat.col1.x * rX + tMat.col2.x * rY;
            rY = tMat.col1.y * rX + tMat.col2.y * rY;
            rX = tX;

            crug = rX * ugY - rY * ugX;

            m_J.linear1.Set(-ugX, -ugY);
            m_J.angular1 = -crug;
            K += b1.m_invMass + b1.m_invI * crug * crug;
        }

        if (m_revolute2 != null)
        {
            m_J.angular2 = -m_ratio;
            K += m_ratio * m_ratio * b2.m_invI;
        }
        else
        {
            tMat = g2.m_xf.R;
            tVec = m_prismatic2.m_localXAxis1;
            ugX = tMat.col1.x * tVec.x + tMat.col2.x * tVec.y;
            ugY = tMat.col1.y * tVec.x + tMat.col2.y * tVec.y;

            tMat = b2.m_xf.R;
            rX = m_localAnchor2.x - b2.m_sweep.localCenter.x;
            rY = m_localAnchor2.y - b2.m_sweep.localCenter.y;
            tX = tMat.col1.x * rX + tMat.col2.x * rY;
            rY = tMat.col1.y * rX + tMat.col2.y * rY;
            rX = tX;

            crug = rX * ugY - rY * ugX;

            m_J.linear2.Set(-m_ratio * ugX, -m_ratio * ugY);
            m_J.angular2 = -m_ratio * crug;
            K += m_ratio * m_ratio * (b2.m_invMass + b2.m_invI * crug * crug);
        }

        m_mass = 1.0 / K;

        if (step.warmStarting)
        {
            P = step.dt * m_force;

            b1.m_linearVelocity.x += b1.m_invMass * P * m_J.linear1.x;
            b1.m_linearVelocity.y += b1.m_invMass * P * m_J.linear1.y;
            b1.m_angularVelocity += b1.m_invI * P * m_J.angular1;

            b2.m_linearVelocity.x += b2.m_invMass * P * m_J.linear2.x;
            b2.m_linearVelocity.y += b2.m_invMass * P * m_J.linear2.y;
            b2.m_angularVelocity += b2.m_invI * P * m_J.angular2;
        }
        else
        {
            m_force = 0.0;
        }
    }

    public override void SolveVelocityConstraints(b2TimeStep step)
    {
        b2Body b1 = default;
        b2Body b2 = default;
        Fix Cdot = Fix.NaN;
        Fix force = Fix.NaN;
        Fix P = Fix.NaN;
        b1 = m_body1;
        b2 = m_body2;

        Cdot = m_J.Compute(
            b1.m_linearVelocity,
            b1.m_angularVelocity,
            b2.m_linearVelocity,
            b2.m_angularVelocity
        );

        force = -step.inv_dt * m_mass * Cdot;
        m_force += force;

        P = step.dt * force;
        b1.m_linearVelocity.x += b1.m_invMass * P * m_J.linear1.x;
        b1.m_linearVelocity.y += b1.m_invMass * P * m_J.linear1.y;
        b1.m_angularVelocity += b1.m_invI * P * m_J.angular1;
        b2.m_linearVelocity.x += b2.m_invMass * P * m_J.linear2.x;
        b2.m_linearVelocity.y += b2.m_invMass * P * m_J.linear2.y;
        b2.m_angularVelocity += b2.m_invI * P * m_J.angular2;
    }

    public override bool SolvePositionConstraints()
    {
        Fix linearError = Fix.NaN;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix coordinate1 = Fix.NaN;
        Fix coordinate2 = Fix.NaN;
        Fix C = Fix.NaN;
        Fix impulse = Fix.NaN;
        linearError = 0.0;

        b1 = m_body1;
        b2 = m_body2;

        if (m_revolute1 != null)
        {
            coordinate1 = m_revolute1.GetJointAngle();
        }
        else
        {
            coordinate1 = m_prismatic1.GetJointTranslation();
        }

        if (m_revolute2 != null)
        {
            coordinate2 = m_revolute2.GetJointAngle();
        }
        else
        {
            coordinate2 = m_prismatic2.GetJointTranslation();
        }

        C = m_constant - (coordinate1 + m_ratio * coordinate2);

        impulse = -m_mass * C;

        b1.m_sweep.c.x += b1.m_invMass * impulse * m_J.linear1.x;
        b1.m_sweep.c.y += b1.m_invMass * impulse * m_J.linear1.y;
        b1.m_sweep.a += b1.m_invI * impulse * m_J.angular1;
        b2.m_sweep.c.x += b2.m_invMass * impulse * m_J.linear2.x;
        b2.m_sweep.c.y += b2.m_invMass * impulse * m_J.linear2.y;
        b2.m_sweep.a += b2.m_invI * impulse * m_J.angular2;

        b1.SynchronizeTransform();
        b2.SynchronizeTransform();

        return linearError < b2Settings.b2_linearSlop;
    }

    public b2Body m_ground1;

    public b2Body m_ground2;

    public b2RevoluteJoint m_revolute1;

    public b2PrismaticJoint m_prismatic1;

    public b2RevoluteJoint m_revolute2;

    public b2PrismaticJoint m_prismatic2;

    public b2Vec2 m_groundAnchor1 = new b2Vec2();

    public b2Vec2 m_groundAnchor2 = new b2Vec2();

    public b2Vec2 m_localAnchor1 = new b2Vec2();

    public b2Vec2 m_localAnchor2 = new b2Vec2();

    public b2Jacobian m_J = new b2Jacobian();

    public Fix m_constant = Fix.NaN;

    public Fix m_ratio = Fix.NaN;

    public Fix m_mass = Fix.NaN;

    public Fix m_force = Fix.NaN;
}
