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

    private readonly b2Mat22 K = new();
    private Fix r1X, r1Y, r2X, r2Y;

    // A rounded fixed-point square root is at most s when its integer
    // radicand is at most s*s + s. Compute that exact boundary once.
    private static readonly Fix PositionToleranceSquared = Fix.FromRaw(
        (b2Settings.b2_linearSlop.Raw * (b2Settings.b2_linearSlop.Raw + 1)) >> Fix.FractionalBits);

    private static void Offset(b2Body body, b2Vec2 anchor, out Fix x, out Fix y)
    {
        Fix dx = anchor.x - body.m_sweep.localCenter.x;
        Fix dy = anchor.y - body.m_sweep.localCenter.y;
        if (dx == 0 && dy == 0)
        {
            x = y = Fix.Zero;
            return;
        }
        var rotation = body.m_xf.R;
        x = rotation.col1.x * dx + rotation.col2.x * dy;
        y = rotation.col1.y * dx + rotation.col2.y * dy;
    }

    private void UpdatePivot()
    {
        Offset(m_body1, m_localAnchor1, out r1X, out r1Y);
        Offset(m_body2, m_localAnchor2, out r2X, out r2Y);

        // The two off-diagonal entries are equal. Keep each inertia product
        // left-associated so fixed-point rounding matches the original solver.
        Fix mass = m_body1.m_invMass + m_body2.m_invMass;
        Fix x1 = m_body1.m_invI * r1X, x2 = m_body2.m_invI * r2X;
        K.col1.x = mass + m_body1.m_invI * r1Y * r1Y + m_body2.m_invI * r2Y * r2Y;
        K.col2.x = K.col1.y = -x1 * r1Y - x2 * r2Y;
        K.col2.y = mass + x1 * r1X + x2 * r2X;
    }

    public override void InitVelocityConstraints(b2TimeStep step)
    {
        var b1 = m_body1;
        var b2 = m_body2;
        // The anchors stay fixed throughout all velocity iterations of this step.
        UpdatePivot();
        K.Invert(m_pivotMass);
        m_motorMass = 1 / (b1.m_invI + b2.m_invI);

        if (m_enableMotor == false)
        {
            m_motorForce = 0;
        }

        if (m_enableLimit)
        {
            Fix jointAngle = b2.m_sweep.a - b1.m_sweep.a - m_referenceAngle;
            if (b2Math.b2Abs(m_upperAngle - m_lowerAngle) < 2 * b2Settings.b2_angularSlop)
            {
                m_limitState = e_equalLimits;
            }
            else if (jointAngle <= m_lowerAngle)
            {
                if (m_limitState != e_atLowerLimit)
                {
                    m_limitForce = 0;
                }
                m_limitState = e_atLowerLimit;
            }
            else if (jointAngle >= m_upperAngle)
            {
                if (m_limitState != e_atUpperLimit)
                {
                    m_limitForce = 0;
                }
                m_limitState = e_atUpperLimit;
            }
            else
            {
                m_limitState = e_inactiveLimit;
                m_limitForce = 0;
            }
        }
        else
        {
            m_limitForce = 0;
        }

        if (step.warmStarting)
        {
            Fix linear1 = step.dt * b1.m_invMass;
            b1.m_linearVelocity.x -= linear1 * m_pivotForce.x;
            b1.m_linearVelocity.y -= linear1 * m_pivotForce.y;

            b1.m_angularVelocity -=
                step.dt
                * b1.m_invI
                * ((r1X * m_pivotForce.y - r1Y * m_pivotForce.x) + m_motorForce + m_limitForce);

            Fix linear2 = step.dt * b2.m_invMass;
            b2.m_linearVelocity.x += linear2 * m_pivotForce.x;
            b2.m_linearVelocity.y += linear2 * m_pivotForce.y;

            b2.m_angularVelocity +=
                step.dt
                * b2.m_invI
                * ((r2X * m_pivotForce.y - r2Y * m_pivotForce.x) + m_motorForce + m_limitForce);
        }
        else
        {
            m_pivotForce.SetZero();
            m_motorForce = 0;
            m_limitForce = 0;
        }

        m_limitPositionImpulse = 0;
    }

    public override void SolveVelocityConstraints(b2TimeStep step)
    {
        var b1 = m_body1;
        var b2 = m_body2;
        Fix pivotCdotX =
            b2.m_linearVelocity.x
            + (-b2.m_angularVelocity * r2Y)
            - b1.m_linearVelocity.x
            - (-b1.m_angularVelocity * r1Y);
        Fix pivotCdotY =
            b2.m_linearVelocity.y
            + (b2.m_angularVelocity * r2X)
            - b1.m_linearVelocity.y
            - (b1.m_angularVelocity * r1X);

        Fix pivotForceX =
            -step.inv_dt * (m_pivotMass.col1.x * pivotCdotX + m_pivotMass.col2.x * pivotCdotY);
        Fix pivotForceY =
            -step.inv_dt * (m_pivotMass.col1.y * pivotCdotX + m_pivotMass.col2.y * pivotCdotY);
        m_pivotForce.x += pivotForceX;
        m_pivotForce.y += pivotForceY;

        Fix PX = step.dt * pivotForceX;
        Fix PY = step.dt * pivotForceY;

        b1.m_linearVelocity.x -= b1.m_invMass * PX;
        b1.m_linearVelocity.y -= b1.m_invMass * PY;

        b1.m_angularVelocity -= b1.m_invI * (r1X * PY - r1Y * PX);

        b2.m_linearVelocity.x += b2.m_invMass * PX;
        b2.m_linearVelocity.y += b2.m_invMass * PY;

        b2.m_angularVelocity += b2.m_invI * (r2X * PY - r2Y * PX);

        if (m_enableMotor && m_limitState != e_equalLimits)
        {
            Fix motorCdot = b2.m_angularVelocity - b1.m_angularVelocity - m_motorSpeed;
            Fix motorForce = -step.inv_dt * m_motorMass * motorCdot;
            Fix oldMotorForce = m_motorForce;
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
            Fix limitCdot = b2.m_angularVelocity - b1.m_angularVelocity;
            Fix limitForce = -step.inv_dt * m_motorMass * limitCdot;

            if (m_limitState == e_equalLimits)
            {
                m_limitForce += limitForce;
            }
            else if (m_limitState == e_atLowerLimit)
            {
                Fix oldLimitForce = m_limitForce;
                m_limitForce = b2Math.b2Max(m_limitForce + limitForce, 0);
                limitForce = m_limitForce - oldLimitForce;
            }
            else if (m_limitState == e_atUpperLimit)
            {
                Fix oldLimitForce = m_limitForce;
                m_limitForce = b2Math.b2Min(m_limitForce + limitForce, 0);
                limitForce = m_limitForce - oldLimitForce;
            }

            b1.m_angularVelocity -= b1.m_invI * step.dt * limitForce;
            b2.m_angularVelocity += b2.m_invI * step.dt * limitForce;
        }
    }

    public readonly b2Vec2 tImpulse = new b2Vec2();

    public override bool SolvePositionConstraints()
    {
        var b1 = m_body1;
        var b2 = m_body2;
        UpdatePivot();
        Fix ptpCX = (b2.m_sweep.c.x + r2X) - (b1.m_sweep.c.x + r1X);
        Fix ptpCY = (b2.m_sweep.c.y + r2Y) - (b1.m_sweep.c.y + r1Y);
        Fix positionErrorSquared = ptpCX * ptpCX + ptpCY * ptpCY;

        K.Solve(tImpulse, -ptpCX, -ptpCY);
        Fix impulseX = tImpulse.x;
        Fix impulseY = tImpulse.y;

        b1.m_sweep.c.x -= b1.m_invMass * impulseX;
        b1.m_sweep.c.y -= b1.m_invMass * impulseY;

        b1.m_sweep.a -= b1.m_invI * (r1X * impulseY - r1Y * impulseX);

        b2.m_sweep.c.x += b2.m_invMass * impulseX;
        b2.m_sweep.c.y += b2.m_invMass * impulseY;

        b2.m_sweep.a += b2.m_invI * (r2X * impulseY - r2Y * impulseX);

        Fix angularError = Fix.Zero;

        if (m_enableLimit && m_limitState != e_inactiveLimit)
        {
            Fix angle = b2.m_sweep.a - b1.m_sweep.a - m_referenceAngle;
            Fix limitC, limitImpulse = Fix.Zero;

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
                angularError = b2Math.b2Max(0, -limitC);

                limitC = b2Math.b2Clamp(
                    limitC + b2Settings.b2_angularSlop,
                    -b2Settings.b2_maxAngularCorrection,
                    0
                );
                limitImpulse = -m_motorMass * limitC;
                Fix oldLimitImpulse = m_limitPositionImpulse;
                m_limitPositionImpulse = b2Math.b2Max(m_limitPositionImpulse + limitImpulse, 0);
                limitImpulse = m_limitPositionImpulse - oldLimitImpulse;
            }
            else if (m_limitState == e_atUpperLimit)
            {
                limitC = angle - m_upperAngle;
                angularError = b2Math.b2Max(0, limitC);

                limitC = b2Math.b2Clamp(
                    limitC - b2Settings.b2_angularSlop,
                    0,
                    b2Settings.b2_maxAngularCorrection
                );
                limitImpulse = -m_motorMass * limitC;
                Fix oldLimitImpulse = m_limitPositionImpulse;
                m_limitPositionImpulse = b2Math.b2Min(m_limitPositionImpulse + limitImpulse, 0);
                limitImpulse = m_limitPositionImpulse - oldLimitImpulse;
            }

            b1.m_sweep.a -= b1.m_invI * limitImpulse;
            b2.m_sweep.a += b2.m_invI * limitImpulse;
        }

        b1.SynchronizeTransform();
        b2.SynchronizeTransform();
        return positionErrorSquared <= PositionToleranceSquared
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
