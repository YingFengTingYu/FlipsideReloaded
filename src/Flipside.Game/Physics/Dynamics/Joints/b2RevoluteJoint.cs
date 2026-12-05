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

public class b2RevoluteJoint : b2Joint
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
        return m_pivotForce;
    }

    public override Fix GetReactionTorque()
    {
        return m_limitForce;
    }

    public Fix GetJointAngle()
    {
        return m_body2.m_sweep.a - m_body1.m_sweep.a - m_referenceAngle;
    }

    public Fix GetJointSpeed()
    {
        return m_body2.m_angularVelocity - m_body1.m_angularVelocity;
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
        return m_lowerAngle;
    }

    public Fix GetUpperLimit()
    {
        return m_upperAngle;
    }

    public void SetLimits(Fix lower, Fix upper)
    {
        m_lowerAngle = lower;
        m_upperAngle = upper;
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

    public void SetMaxMotorTorque(Fix torque)
    {
        m_maxMotorTorque = torque;
    }

    public Fix GetMotorTorque()
    {
        return m_motorForce;
    }

    public b2RevoluteJoint(b2RevoluteJointDef def)
        : base(def)
    {
        m_localAnchor1.SetV(def.localAnchor1);

        m_localAnchor2.SetV(def.localAnchor2);

        m_referenceAngle = def.referenceAngle;

        m_pivotForce.Set(0.0, 0.0);
        m_motorForce = 0.0;
        m_limitForce = 0.0;
        m_limitPositionImpulse = 0.0;

        m_lowerAngle = def.lowerAngle;
        m_upperAngle = def.upperAngle;
        m_maxMotorTorque = def.maxMotorTorque;
        m_motorSpeed = def.motorSpeed;
        m_enableLimit = def.enableLimit;
        m_enableMotor = def.enableMotor;
    }

    private b2Mat22 K = new b2Mat22();

    private b2Mat22 K1 = new b2Mat22();

    private b2Mat22 K2 = new b2Mat22();

    private b2Mat22 K3 = new b2Mat22();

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
        Fix jointAngle = Fix.NaN;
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

        K1.col1.x = invMass1 + invMass2;
        K1.col2.x = 0.0;
        K1.col1.y = 0.0;
        K1.col2.y = invMass1 + invMass2;

        K2.col1.x = invI1 * r1Y * r1Y;
        K2.col2.x = -invI1 * r1X * r1Y;
        K2.col1.y = -invI1 * r1X * r1Y;
        K2.col2.y = invI1 * r1X * r1X;

        K3.col1.x = invI2 * r2Y * r2Y;
        K3.col2.x = -invI2 * r2X * r2Y;
        K3.col1.y = -invI2 * r2X * r2Y;
        K3.col2.y = invI2 * r2X * r2X;

        K.SetM(K1);
        K.AddM(K2);
        K.AddM(K3);

        K.Invert(m_pivotMass);

        m_motorMass = 1.0 / (invI1 + invI2);

        if (m_enableMotor == false)
        {
            m_motorForce = 0.0;
        }

        if (m_enableLimit)
        {
            jointAngle = b2.m_sweep.a - b1.m_sweep.a - m_referenceAngle;
            if (b2Math.b2Abs(m_upperAngle - m_lowerAngle) < 2.0 * b2Settings.b2_angularSlop)
            {
                m_limitState = e_equalLimits;
            }
            else if (jointAngle <= m_lowerAngle)
            {
                if (m_limitState != e_atLowerLimit)
                {
                    m_limitForce = 0.0;
                }
                m_limitState = e_atLowerLimit;
            }
            else if (jointAngle >= m_upperAngle)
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
        else
        {
            m_limitForce = 0.0;
        }

        if (step.warmStarting)
        {
            b1.m_linearVelocity.x -= step.dt * invMass1 * m_pivotForce.x;
            b1.m_linearVelocity.y -= step.dt * invMass1 * m_pivotForce.y;

            b1.m_angularVelocity -=
                step.dt
                * invI1
                * ((r1X * m_pivotForce.y - r1Y * m_pivotForce.x) + m_motorForce + m_limitForce);

            b2.m_linearVelocity.x += step.dt * invMass2 * m_pivotForce.x;
            b2.m_linearVelocity.y += step.dt * invMass2 * m_pivotForce.y;

            b2.m_angularVelocity +=
                step.dt
                * invI2
                * ((r2X * m_pivotForce.y - r2Y * m_pivotForce.x) + m_motorForce + m_limitForce);
        }
        else
        {
            m_pivotForce.SetZero();
            m_motorForce = 0.0;
            m_limitForce = 0.0;
        }

        m_limitPositionImpulse = 0.0;
    }

    public override void SolveVelocityConstraints(b2TimeStep step)
    {
        b2Body b1 = default;
        b2Body b2 = default;
        b2Mat22 tMat = default;
        Fix tX = Fix.NaN;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix oldLimitForce = Fix.NaN;
        Fix pivotCdotX = Fix.NaN;
        Fix pivotCdotY = Fix.NaN;
        Fix pivotForceX = Fix.NaN;
        Fix pivotForceY = Fix.NaN;
        Fix PX = Fix.NaN;
        Fix PY = Fix.NaN;
        Fix motorCdot = Fix.NaN;
        Fix motorForce = Fix.NaN;
        Fix oldMotorForce = Fix.NaN;
        Fix limitCdot = Fix.NaN;
        Fix limitForce = Fix.NaN;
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

        pivotCdotX =
            b2.m_linearVelocity.x
            + (-b2.m_angularVelocity * r2Y)
            - b1.m_linearVelocity.x
            - (-b1.m_angularVelocity * r1Y);
        pivotCdotY =
            b2.m_linearVelocity.y
            + (b2.m_angularVelocity * r2X)
            - b1.m_linearVelocity.y
            - (b1.m_angularVelocity * r1X);

        pivotForceX =
            -step.inv_dt * (m_pivotMass.col1.x * pivotCdotX + m_pivotMass.col2.x * pivotCdotY);
        pivotForceY =
            -step.inv_dt * (m_pivotMass.col1.y * pivotCdotX + m_pivotMass.col2.y * pivotCdotY);
        m_pivotForce.x += pivotForceX;
        m_pivotForce.y += pivotForceY;

        PX = step.dt * pivotForceX;
        PY = step.dt * pivotForceY;

        b1.m_linearVelocity.x -= b1.m_invMass * PX;
        b1.m_linearVelocity.y -= b1.m_invMass * PY;

        b1.m_angularVelocity -= b1.m_invI * (r1X * PY - r1Y * PX);

        b2.m_linearVelocity.x += b2.m_invMass * PX;
        b2.m_linearVelocity.y += b2.m_invMass * PY;

        b2.m_angularVelocity += b2.m_invI * (r2X * PY - r2Y * PX);

        if (m_enableMotor && m_limitState != e_equalLimits)
        {
            motorCdot = b2.m_angularVelocity - b1.m_angularVelocity - m_motorSpeed;
            motorForce = -step.inv_dt * m_motorMass * motorCdot;
            oldMotorForce = m_motorForce;
            m_motorForce = b2Math.b2Clamp(
                m_motorForce + motorForce,
                -m_maxMotorTorque,
                m_maxMotorTorque
            );
            motorForce = m_motorForce - oldMotorForce;

            b1.m_angularVelocity -= b1.m_invI * step.dt * motorForce;
            b2.m_angularVelocity += b2.m_invI * step.dt * motorForce;
        }

        if (m_enableLimit && m_limitState != e_inactiveLimit)
        {
            limitCdot = b2.m_angularVelocity - b1.m_angularVelocity;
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

            b1.m_angularVelocity -= b1.m_invI * step.dt * limitForce;
            b2.m_angularVelocity += b2.m_invI * step.dt * limitForce;
        }
    }

    public readonly b2Vec2 tImpulse = new b2Vec2();

    public override bool SolvePositionConstraints()
    {
        Fix oldLimitImpulse = Fix.NaN;
        Fix limitC = Fix.NaN;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix positionError = Fix.NaN;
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
        Fix ptpCX = Fix.NaN;
        Fix ptpCY = Fix.NaN;
        Fix invMass1 = Fix.NaN;
        Fix invMass2 = Fix.NaN;
        Fix invI1 = Fix.NaN;
        Fix invI2 = Fix.NaN;
        Fix impulseX = Fix.NaN;
        Fix impulseY = Fix.NaN;
        Fix angularError = Fix.NaN;
        Fix angle = Fix.NaN;
        Fix limitImpulse = Fix.NaN;
        b1 = m_body1;
        b2 = m_body2;

        positionError = 0.0;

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

        ptpCX = p2X - p1X;
        ptpCY = p2Y - p1Y;

        positionError = FixMath.Sqrt(ptpCX * ptpCX + ptpCY * ptpCY);

        invMass1 = b1.m_invMass;
        invMass2 = b2.m_invMass;

        invI1 = b1.m_invI;
        invI2 = b2.m_invI;

        K1.col1.x = invMass1 + invMass2;
        K1.col2.x = 0.0;
        K1.col1.y = 0.0;
        K1.col2.y = invMass1 + invMass2;

        K2.col1.x = invI1 * r1Y * r1Y;
        K2.col2.x = -invI1 * r1X * r1Y;
        K2.col1.y = -invI1 * r1X * r1Y;
        K2.col2.y = invI1 * r1X * r1X;

        K3.col1.x = invI2 * r2Y * r2Y;
        K3.col2.x = -invI2 * r2X * r2Y;
        K3.col1.y = -invI2 * r2X * r2Y;
        K3.col2.y = invI2 * r2X * r2X;

        K.SetM(K1);
        K.AddM(K2);
        K.AddM(K3);

        K.Solve(tImpulse, -ptpCX, -ptpCY);
        impulseX = tImpulse.x;
        impulseY = tImpulse.y;

        b1.m_sweep.c.x -= b1.m_invMass * impulseX;
        b1.m_sweep.c.y -= b1.m_invMass * impulseY;

        b1.m_sweep.a -= b1.m_invI * (r1X * impulseY - r1Y * impulseX);

        b2.m_sweep.c.x += b2.m_invMass * impulseX;
        b2.m_sweep.c.y += b2.m_invMass * impulseY;

        b2.m_sweep.a += b2.m_invI * (r2X * impulseY - r2Y * impulseX);

        b1.SynchronizeTransform();
        b2.SynchronizeTransform();

        angularError = 0.0;

        if (m_enableLimit && m_limitState != e_inactiveLimit)
        {
            angle = b2.m_sweep.a - b1.m_sweep.a - m_referenceAngle;
            limitImpulse = 0.0;

            if (m_limitState == e_equalLimits)
            {
                limitC = b2Math.b2Clamp(
                    angle,
                    -b2Settings.b2_maxAngularCorrection,
                    b2Settings.b2_maxAngularCorrection
                );
                limitImpulse = -m_motorMass * limitC;
                angularError = b2Math.b2Abs(limitC);
            }
            else if (m_limitState == e_atLowerLimit)
            {
                limitC = angle - m_lowerAngle;
                angularError = b2Math.b2Max(0.0, -limitC);

                limitC = b2Math.b2Clamp(
                    limitC + b2Settings.b2_angularSlop,
                    -b2Settings.b2_maxAngularCorrection,
                    0.0
                );
                limitImpulse = -m_motorMass * limitC;
                oldLimitImpulse = m_limitPositionImpulse;
                m_limitPositionImpulse = b2Math.b2Max(m_limitPositionImpulse + limitImpulse, 0.0);
                limitImpulse = m_limitPositionImpulse - oldLimitImpulse;
            }
            else if (m_limitState == e_atUpperLimit)
            {
                limitC = angle - m_upperAngle;
                angularError = b2Math.b2Max(0.0, limitC);

                limitC = b2Math.b2Clamp(
                    limitC - b2Settings.b2_angularSlop,
                    0.0,
                    b2Settings.b2_maxAngularCorrection
                );
                limitImpulse = -m_motorMass * limitC;
                oldLimitImpulse = m_limitPositionImpulse;
                m_limitPositionImpulse = b2Math.b2Min(m_limitPositionImpulse + limitImpulse, 0.0);
                limitImpulse = m_limitPositionImpulse - oldLimitImpulse;
            }

            b1.m_sweep.a -= b1.m_invI * limitImpulse;
            b2.m_sweep.a += b2.m_invI * limitImpulse;

            b1.SynchronizeTransform();
            b2.SynchronizeTransform();
        }

        return positionError <= b2Settings.b2_linearSlop
            && angularError <= b2Settings.b2_angularSlop;
    }

    public b2Vec2 m_localAnchor1 = new b2Vec2();

    public b2Vec2 m_localAnchor2 = new b2Vec2();

    public b2Vec2 m_pivotForce = new b2Vec2();

    public Fix m_motorForce = Fix.NaN;

    public Fix m_limitForce = Fix.NaN;

    public Fix m_limitPositionImpulse = Fix.NaN;

    public b2Mat22 m_pivotMass = new b2Mat22();

    public Fix m_motorMass = Fix.NaN;

    public bool m_enableMotor;

    public Fix m_maxMotorTorque = Fix.NaN;

    public Fix m_motorSpeed = Fix.NaN;

    public bool m_enableLimit;

    public Fix m_referenceAngle = Fix.NaN;

    public Fix m_lowerAngle = Fix.NaN;

    public Fix m_upperAngle = Fix.NaN;

    public int m_limitState;
}
