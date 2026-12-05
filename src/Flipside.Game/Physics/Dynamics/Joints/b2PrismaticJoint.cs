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

public class b2PrismaticJoint : b2Joint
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
        b2Mat22 tMat = default;
        Fix ax1X = Fix.NaN;
        Fix ax1Y = Fix.NaN;
        Fix ay1X = Fix.NaN;
        Fix ay1Y = Fix.NaN;
        tMat = m_body1.m_xf.R;

        ax1X = m_limitForce * (tMat.col1.x * m_localXAxis1.x + tMat.col2.x * m_localXAxis1.y);
        ax1Y = m_limitForce * (tMat.col1.y * m_localXAxis1.x + tMat.col2.y * m_localXAxis1.y);

        ay1X = m_force * (tMat.col1.x * m_localYAxis1.x + tMat.col2.x * m_localYAxis1.y);
        ay1Y = m_force * (tMat.col1.y * m_localYAxis1.x + tMat.col2.y * m_localYAxis1.y);

        return new b2Vec2(
            m_limitForce * ax1X + m_force * ay1X,
            m_limitForce * ax1Y + m_force * ay1Y
        );
    }

    public override Fix GetReactionTorque()
    {
        return m_torque;
    }

    public Fix GetJointTranslation()
    {
        b2Body b1 = default;
        b2Body b2 = default;
        b2Vec2 p1 = default;
        b2Vec2 p2 = default;
        Fix dX = Fix.NaN;
        Fix dY = Fix.NaN;
        b2Vec2 axis = default;
        Fix translation = Fix.NaN;
        b1 = m_body1;
        b2 = m_body2;

        p1 = b1.GetWorldPoint(m_localAnchor1);
        p2 = b2.GetWorldPoint(m_localAnchor2);

        dX = p2.x - p1.x;
        dY = p2.y - p1.y;

        axis = b1.GetWorldVector(m_localXAxis1);

        translation = axis.x * dX + axis.y * dY;
        return translation;
    }

    public Fix GetJointSpeed()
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
        Fix dX = Fix.NaN;
        Fix dY = Fix.NaN;
        b2Vec2 axis = default;
        b2Vec2 v1 = default;
        b2Vec2 v2 = default;
        Fix w1 = Fix.NaN;
        Fix w2 = Fix.NaN;
        Fix speed = Fix.NaN;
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

        dX = p2X - p1X;
        dY = p2Y - p1Y;

        axis = b1.GetWorldVector(m_localXAxis1);

        v1 = b1.m_linearVelocity;
        v2 = b2.m_linearVelocity;
        w1 = b1.m_angularVelocity;
        w2 = b2.m_angularVelocity;

        speed =
            (dX * (-w1 * axis.y) + dY * (w1 * axis.x))
            + (
                axis.x * (((v2.x + (-w2 * r2Y)) - v1.x) - (-w1 * r1Y))
                + axis.y * (((v2.y + (w2 * r2X)) - v1.y) - (w1 * r1X))
            );

        return speed;
    }

    public bool IsLimitEnabled()
    {
        return m_enableLimit;
    }

    public void EnableLimit(bool flag)
    {
        m_enableLimit = flag;
    }

    public Fix GetLowerLimit()
    {
        return m_lowerTranslation;
    }

    public Fix GetUpperLimit()
    {
        return m_upperTranslation;
    }

    public void SetLimits(Fix lower, Fix upper)
    {
        m_lowerTranslation = lower;
        m_upperTranslation = upper;
    }

    public bool IsMotorEnabled()
    {
        return m_enableMotor;
    }

    public void EnableMotor(bool flag)
    {
        m_enableMotor = flag;
    }

    public void SetMotorSpeed(Fix speed)
    {
        m_motorSpeed = speed;
    }

    public Fix GetMotorSpeed()
    {
        return m_motorSpeed;
    }

    public void SetMaxMotorForce(Fix force)
    {
        m_maxMotorForce = force;
    }

    public Fix GetMotorForce()
    {
        return m_motorForce;
    }

    public b2PrismaticJoint(b2PrismaticJointDef def)
        : base(def)
    {
        Fix tX = Fix.NaN;
        Fix tY = Fix.NaN;
        m_localAnchor1.SetV(def.localAnchor1);
        m_localAnchor2.SetV(def.localAnchor2);
        m_localXAxis1.SetV(def.localAxis1);

        m_localYAxis1.x = -m_localXAxis1.y;
        m_localYAxis1.y = m_localXAxis1.x;

        m_refAngle = def.referenceAngle;

        m_linearJacobian.SetZero();
        m_linearMass = 0.0;
        m_force = 0.0;

        m_angularMass = 0.0;
        m_torque = 0.0;

        m_motorJacobian.SetZero();
        m_motorMass = 0.0;
        m_motorForce = 0.0;
        m_limitForce = 0.0;
        m_limitPositionImpulse = 0.0;

        m_lowerTranslation = def.lowerTranslation;
        m_upperTranslation = def.upperTranslation;
        m_maxMotorForce = def.maxMotorForce;
        m_motorSpeed = def.motorSpeed;
        m_enableLimit = def.enableLimit;
        m_enableMotor = def.enableMotor;
    }

    public override void InitVelocityConstraints(b2TimeStep step)
    {
        b2Body b1 = default;
        b2Body b2 = default;
        b2Mat22 tMat = default;
        Fix tX = Fix.NaN;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix invMass1 = Fix.NaN;
        Fix invMass2 = Fix.NaN;
        Fix invI1 = Fix.NaN;
        Fix invI2 = Fix.NaN;
        Fix ay1X = Fix.NaN;
        Fix ay1Y = Fix.NaN;
        Fix eX = Fix.NaN;
        Fix eY = Fix.NaN;
        Fix ax1X = Fix.NaN;
        Fix ax1Y = Fix.NaN;
        Fix dX = Fix.NaN;
        Fix dY = Fix.NaN;
        Fix jointTranslation = Fix.NaN;
        Fix P1X = Fix.NaN;
        Fix P1Y = Fix.NaN;
        Fix P2X = Fix.NaN;
        Fix P2Y = Fix.NaN;
        Fix L1 = Fix.NaN;
        Fix L2 = Fix.NaN;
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

        invMass1 = b1.m_invMass;
        invMass2 = b2.m_invMass;

        invI1 = b1.m_invI;
        invI2 = b2.m_invI;

        tMat = b1.m_xf.R;
        ay1X = tMat.col1.x * m_localYAxis1.x + tMat.col2.x * m_localYAxis1.y;
        ay1Y = tMat.col1.y * m_localYAxis1.x + tMat.col2.y * m_localYAxis1.y;

        eX = b2.m_sweep.c.x + r2X - b1.m_sweep.c.x;
        eY = b2.m_sweep.c.y + r2Y - b1.m_sweep.c.y;

        m_linearJacobian.linear1.x = -ay1X;
        m_linearJacobian.linear1.y = -ay1Y;
        m_linearJacobian.linear2.x = ay1X;
        m_linearJacobian.linear2.y = ay1Y;
        m_linearJacobian.angular1 = -(eX * ay1Y - eY * ay1X);
        m_linearJacobian.angular2 = r2X * ay1Y - r2Y * ay1X;

        m_linearMass =
            invMass1
            + invI1 * m_linearJacobian.angular1 * m_linearJacobian.angular1
            + invMass2
            + invI2 * m_linearJacobian.angular2 * m_linearJacobian.angular2;

        m_linearMass = 1.0 / m_linearMass;

        m_angularMass = invI1 + invI2;
        if (m_angularMass > Fix.Epsilon)
        {
            m_angularMass = 1.0 / m_angularMass;
        }

        if (m_enableLimit || m_enableMotor)
        {
            tMat = b1.m_xf.R;
            ax1X = tMat.col1.x * m_localXAxis1.x + tMat.col2.x * m_localXAxis1.y;
            ax1Y = tMat.col1.y * m_localXAxis1.x + tMat.col2.y * m_localXAxis1.y;

            m_motorJacobian.linear1.x = -ax1X;
            m_motorJacobian.linear1.y = -ax1Y;
            m_motorJacobian.linear2.x = ax1X;
            m_motorJacobian.linear2.y = ax1Y;
            m_motorJacobian.angular1 = -(eX * ax1Y - eY * ax1X);
            m_motorJacobian.angular2 = r2X * ax1Y - r2Y * ax1X;

            m_motorMass =
                invMass1
                + invI1 * m_motorJacobian.angular1 * m_motorJacobian.angular1
                + invMass2
                + invI2 * m_motorJacobian.angular2 * m_motorJacobian.angular2;

            m_motorMass = 1.0 / m_motorMass;

            if (m_enableLimit)
            {
                dX = eX - r1X;
                dY = eY - r1Y;

                jointTranslation = ax1X * dX + ax1Y * dY;
                if (
                    b2Math.b2Abs(m_upperTranslation - m_lowerTranslation)
                    < 2.0 * b2Settings.b2_linearSlop
                )
                {
                    m_limitState = e_equalLimits;
                }
                else if (jointTranslation <= m_lowerTranslation)
                {
                    if (m_limitState != e_atLowerLimit)
                    {
                        m_limitForce = 0.0;
                    }
                    m_limitState = e_atLowerLimit;
                }
                else if (jointTranslation >= m_upperTranslation)
                {
                    if (m_limitState != e_atUpperLimit)
                    {
                        m_limitForce = 0.0;
                    }
                    m_limitState = e_atUpperLimit;
                }
                else
                {
                    m_limitState = e_inactiveLimit;
                    m_limitForce = 0.0;
                }
            }
        }

        if (m_enableMotor == false)
        {
            m_motorForce = 0.0;
        }

        if (m_enableLimit == false)
        {
            m_limitForce = 0.0;
        }

        if (step.warmStarting)
        {
            P1X =
                step.dt
                * (
                    m_force * m_linearJacobian.linear1.x
                    + (m_motorForce + m_limitForce) * m_motorJacobian.linear1.x
                );
            P1Y =
                step.dt
                * (
                    m_force * m_linearJacobian.linear1.y
                    + (m_motorForce + m_limitForce) * m_motorJacobian.linear1.y
                );

            P2X =
                step.dt
                * (
                    m_force * m_linearJacobian.linear2.x
                    + (m_motorForce + m_limitForce) * m_motorJacobian.linear2.x
                );
            P2Y =
                step.dt
                * (
                    m_force * m_linearJacobian.linear2.y
                    + (m_motorForce + m_limitForce) * m_motorJacobian.linear2.y
                );

            L1 =
                step.dt
                * (
                    m_force * m_linearJacobian.angular1
                    - m_torque
                    + (m_motorForce + m_limitForce) * m_motorJacobian.angular1
                );

            L2 =
                step.dt
                * (
                    m_force * m_linearJacobian.angular2
                    + m_torque
                    + (m_motorForce + m_limitForce) * m_motorJacobian.angular2
                );

            b1.m_linearVelocity.x += invMass1 * P1X;
            b1.m_linearVelocity.y += invMass1 * P1Y;

            b1.m_angularVelocity += invI1 * L1;

            b2.m_linearVelocity.x += invMass2 * P2X;
            b2.m_linearVelocity.y += invMass2 * P2Y;

            b2.m_angularVelocity += invI2 * L2;
        }
        else
        {
            m_force = 0.0;
            m_torque = 0.0;
            m_limitForce = 0.0;
            m_motorForce = 0.0;
        }

        m_limitPositionImpulse = 0.0;
    }

    public override void SolveVelocityConstraints(b2TimeStep step)
    {
        b2Body b1 = default;
        b2Body b2 = default;
        Fix invMass1 = Fix.NaN;
        Fix invMass2 = Fix.NaN;
        Fix invI1 = Fix.NaN;
        Fix invI2 = Fix.NaN;
        Fix oldLimitForce = Fix.NaN;
        Fix linearCdot = Fix.NaN;
        Fix force = Fix.NaN;
        Fix P = Fix.NaN;
        Fix angularCdot = Fix.NaN;
        Fix torque = Fix.NaN;
        Fix L = Fix.NaN;
        Fix motorCdot = Fix.NaN;
        Fix motorForce = Fix.NaN;
        Fix oldMotorForce = Fix.NaN;
        Fix limitCdot = Fix.NaN;
        Fix limitForce = Fix.NaN;
        b1 = m_body1;
        b2 = m_body2;

        invMass1 = b1.m_invMass;
        invMass2 = b2.m_invMass;
        invI1 = b1.m_invI;
        invI2 = b2.m_invI;

        linearCdot = m_linearJacobian.Compute(
            b1.m_linearVelocity,
            b1.m_angularVelocity,
            b2.m_linearVelocity,
            b2.m_angularVelocity
        );
        force = -step.inv_dt * m_linearMass * linearCdot;
        m_force += force;

        P = step.dt * force;

        b1.m_linearVelocity.x += (invMass1 * P) * m_linearJacobian.linear1.x;
        b1.m_linearVelocity.y += (invMass1 * P) * m_linearJacobian.linear1.y;

        b1.m_angularVelocity += invI1 * P * m_linearJacobian.angular1;

        b2.m_linearVelocity.x += (invMass2 * P) * m_linearJacobian.linear2.x;
        b2.m_linearVelocity.y += (invMass2 * P) * m_linearJacobian.linear2.y;

        b2.m_angularVelocity += invI2 * P * m_linearJacobian.angular2;

        angularCdot = b2.m_angularVelocity - b1.m_angularVelocity;
        torque = -step.inv_dt * m_angularMass * angularCdot;
        m_torque += torque;

        L = step.dt * torque;
        b1.m_angularVelocity -= invI1 * L;
        b2.m_angularVelocity += invI2 * L;

        if (m_enableMotor && m_limitState != e_equalLimits)
        {
            motorCdot =
                m_motorJacobian.Compute(
                    b1.m_linearVelocity,
                    b1.m_angularVelocity,
                    b2.m_linearVelocity,
                    b2.m_angularVelocity
                ) - m_motorSpeed;
            motorForce = -step.inv_dt * m_motorMass * motorCdot;
            oldMotorForce = m_motorForce;
            m_motorForce = b2Math.b2Clamp(
                m_motorForce + motorForce,
                -m_maxMotorForce,
                m_maxMotorForce
            );
            motorForce = m_motorForce - oldMotorForce;

            P = step.dt * motorForce;

            b1.m_linearVelocity.x += (invMass1 * P) * m_motorJacobian.linear1.x;
            b1.m_linearVelocity.y += (invMass1 * P) * m_motorJacobian.linear1.y;

            b1.m_angularVelocity += invI1 * P * m_motorJacobian.angular1;

            b2.m_linearVelocity.x += (invMass2 * P) * m_motorJacobian.linear2.x;
            b2.m_linearVelocity.y += (invMass2 * P) * m_motorJacobian.linear2.y;

            b2.m_angularVelocity += invI2 * P * m_motorJacobian.angular2;
        }

        if (m_enableLimit && m_limitState != e_inactiveLimit)
        {
            limitCdot = m_motorJacobian.Compute(
                b1.m_linearVelocity,
                b1.m_angularVelocity,
                b2.m_linearVelocity,
                b2.m_angularVelocity
            );
            limitForce = -step.inv_dt * m_motorMass * limitCdot;

            if (m_limitState == e_equalLimits)
            {
                m_limitForce += limitForce;
            }
            else if (m_limitState == e_atLowerLimit)
            {
                oldLimitForce = m_limitForce;
                m_limitForce = b2Math.b2Max(m_limitForce + limitForce, 0.0);
                limitForce = m_limitForce - oldLimitForce;
            }
            else if (m_limitState == e_atUpperLimit)
            {
                oldLimitForce = m_limitForce;
                m_limitForce = b2Math.b2Min(m_limitForce + limitForce, 0.0);
                limitForce = m_limitForce - oldLimitForce;
            }

            P = step.dt * limitForce;

            b1.m_linearVelocity.x += (invMass1 * P) * m_motorJacobian.linear1.x;
            b1.m_linearVelocity.y += (invMass1 * P) * m_motorJacobian.linear1.y;

            b1.m_angularVelocity += invI1 * P * m_motorJacobian.angular1;

            b2.m_linearVelocity.x += (invMass2 * P) * m_motorJacobian.linear2.x;
            b2.m_linearVelocity.y += (invMass2 * P) * m_motorJacobian.linear2.y;

            b2.m_angularVelocity += invI2 * P * m_motorJacobian.angular2;
        }
    }

    public override bool SolvePositionConstraints()
    {
        Fix limitC = Fix.NaN;
        Fix oldLimitImpulse = Fix.NaN;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix invMass1 = Fix.NaN;
        Fix invMass2 = Fix.NaN;
        Fix invI1 = Fix.NaN;
        Fix invI2 = Fix.NaN;
        b2Mat22 tMat = default;
        Fix tX = Fix.NaN;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix p1X = Fix.NaN;
        Fix p1Y = Fix.NaN;
        Fix p2X = Fix.NaN;
        Fix p2Y = Fix.NaN;
        Fix dX = Fix.NaN;
        Fix dY = Fix.NaN;
        Fix ay1X = Fix.NaN;
        Fix ay1Y = Fix.NaN;
        Fix linearC = Fix.NaN;
        Fix linearImpulse = Fix.NaN;
        Fix positionError = Fix.NaN;
        Fix angularC = Fix.NaN;
        Fix angularImpulse = Fix.NaN;
        Fix angularError = Fix.NaN;
        Fix ax1X = Fix.NaN;
        Fix ax1Y = Fix.NaN;
        Fix translation = Fix.NaN;
        Fix limitImpulse = Fix.NaN;
        b1 = m_body1;
        b2 = m_body2;

        invMass1 = b1.m_invMass;
        invMass2 = b2.m_invMass;
        invI1 = b1.m_invI;
        invI2 = b2.m_invI;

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

        dX = p2X - p1X;
        dY = p2Y - p1Y;

        tMat = b1.m_xf.R;
        ay1X = tMat.col1.x * m_localYAxis1.x + tMat.col2.x * m_localYAxis1.y;
        ay1Y = tMat.col1.y * m_localYAxis1.x + tMat.col2.y * m_localYAxis1.y;

        linearC = ay1X * dX + ay1Y * dY;

        linearC = b2Math.b2Clamp(
            linearC,
            -b2Settings.b2_maxLinearCorrection,
            b2Settings.b2_maxLinearCorrection
        );
        linearImpulse = -m_linearMass * linearC;

        b1.m_sweep.c.x += (invMass1 * linearImpulse) * m_linearJacobian.linear1.x;
        b1.m_sweep.c.y += (invMass1 * linearImpulse) * m_linearJacobian.linear1.y;

        b1.m_sweep.a += invI1 * linearImpulse * m_linearJacobian.angular1;

        b2.m_sweep.c.x += (invMass2 * linearImpulse) * m_linearJacobian.linear2.x;
        b2.m_sweep.c.y += (invMass2 * linearImpulse) * m_linearJacobian.linear2.y;

        b2.m_sweep.a += invI2 * linearImpulse * m_linearJacobian.angular2;

        positionError = b2Math.b2Abs(linearC);

        angularC = b2.m_sweep.a - b1.m_sweep.a - m_refAngle;

        angularC = b2Math.b2Clamp(
            angularC,
            -b2Settings.b2_maxAngularCorrection,
            b2Settings.b2_maxAngularCorrection
        );
        angularImpulse = -m_angularMass * angularC;

        b1.m_sweep.a -= b1.m_invI * angularImpulse;
        b2.m_sweep.a += b2.m_invI * angularImpulse;
        b1.SynchronizeTransform();
        b2.SynchronizeTransform();

        angularError = b2Math.b2Abs(angularC);

        if (m_enableLimit && m_limitState != e_inactiveLimit)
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

            dX = p2X - p1X;
            dY = p2Y - p1Y;

            tMat = b1.m_xf.R;
            ax1X = tMat.col1.x * m_localXAxis1.x + tMat.col2.x * m_localXAxis1.y;
            ax1Y = tMat.col1.y * m_localXAxis1.x + tMat.col2.y * m_localXAxis1.y;

            translation = (ax1X * dX + ax1Y * dY);
            limitImpulse = 0.0;

            if (m_limitState == e_equalLimits)
            {
                limitC = b2Math.b2Clamp(
                    translation,
                    -b2Settings.b2_maxLinearCorrection,
                    b2Settings.b2_maxLinearCorrection
                );
                limitImpulse = -m_motorMass * limitC;
                positionError = b2Math.b2Max(positionError, b2Math.b2Abs(angularC));
            }
            else if (m_limitState == e_atLowerLimit)
            {
                limitC = translation - m_lowerTranslation;
                positionError = b2Math.b2Max(positionError, -limitC);

                limitC = b2Math.b2Clamp(
                    limitC + b2Settings.b2_linearSlop,
                    -b2Settings.b2_maxLinearCorrection,
                    0.0
                );
                limitImpulse = -m_motorMass * limitC;
                oldLimitImpulse = m_limitPositionImpulse;
                m_limitPositionImpulse = b2Math.b2Max(m_limitPositionImpulse + limitImpulse, 0.0);
                limitImpulse = m_limitPositionImpulse - oldLimitImpulse;
            }
            else if (m_limitState == e_atUpperLimit)
            {
                limitC = translation - m_upperTranslation;
                positionError = b2Math.b2Max(positionError, limitC);

                limitC = b2Math.b2Clamp(
                    limitC - b2Settings.b2_linearSlop,
                    0.0,
                    b2Settings.b2_maxLinearCorrection
                );
                limitImpulse = -m_motorMass * limitC;
                oldLimitImpulse = m_limitPositionImpulse;
                m_limitPositionImpulse = b2Math.b2Min(m_limitPositionImpulse + limitImpulse, 0.0);
                limitImpulse = m_limitPositionImpulse - oldLimitImpulse;
            }

            b1.m_sweep.c.x += (invMass1 * limitImpulse) * m_motorJacobian.linear1.x;
            b1.m_sweep.c.y += (invMass1 * limitImpulse) * m_motorJacobian.linear1.y;

            b1.m_sweep.a += invI1 * limitImpulse * m_motorJacobian.angular1;

            b2.m_sweep.c.x += (invMass2 * limitImpulse) * m_motorJacobian.linear2.x;
            b2.m_sweep.c.y += (invMass2 * limitImpulse) * m_motorJacobian.linear2.y;

            b2.m_sweep.a += invI2 * limitImpulse * m_motorJacobian.angular2;

            b1.SynchronizeTransform();
            b2.SynchronizeTransform();
        }

        return positionError <= b2Settings.b2_linearSlop
            && angularError <= b2Settings.b2_angularSlop;
    }

    public b2Vec2 m_localAnchor1 = new b2Vec2();

    public b2Vec2 m_localAnchor2 = new b2Vec2();

    public b2Vec2 m_localXAxis1 = new b2Vec2();

    public b2Vec2 m_localYAxis1 = new b2Vec2();

    public Fix m_refAngle = Fix.NaN;

    public b2Jacobian m_linearJacobian = new b2Jacobian();

    public Fix m_linearMass = Fix.NaN;

    public Fix m_force = Fix.NaN;

    public Fix m_angularMass = Fix.NaN;

    public Fix m_torque = Fix.NaN;

    public b2Jacobian m_motorJacobian = new b2Jacobian();

    public Fix m_motorMass = Fix.NaN;

    public Fix m_motorForce = Fix.NaN;

    public Fix m_limitForce = Fix.NaN;

    public Fix m_limitPositionImpulse = Fix.NaN;

    public Fix m_lowerTranslation = Fix.NaN;

    public Fix m_upperTranslation = Fix.NaN;

    public Fix m_maxMotorForce = Fix.NaN;

    public Fix m_motorSpeed = Fix.NaN;

    public bool m_enableLimit;

    public bool m_enableMotor;

    public int m_limitState;
}
