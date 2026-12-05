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

public class b2DistanceJoint : b2Joint
{
    public b2DistanceJoint(b2DistanceJointDef def)
        : base(def)
    {
        Fix tX = Fix.NaN;
        Fix tY = Fix.NaN;
        m_localAnchor1.SetV(def.localAnchor1);

        m_localAnchor2.SetV(def.localAnchor2);

        m_length = def.length;
        m_frequencyHz = def.frequencyHz;
        m_dampingRatio = def.dampingRatio;
        m_impulse = 0.0;
        m_gamma = 0.0;
        m_bias = 0.0;
        m_inv_dt = 0.0;
    }

    public override void InitVelocityConstraints(b2TimeStep step)
    {
        b2Mat22 tMat = default;
        Fix tX = Fix.NaN;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix length = Fix.NaN;
        Fix cr1u = Fix.NaN;
        Fix cr2u = Fix.NaN;
        Fix invMass = Fix.NaN;
        Fix C = Fix.NaN;
        Fix omega = Fix.NaN;
        Fix d = Fix.NaN;
        Fix k = Fix.NaN;
        Fix PX = Fix.NaN;
        Fix PY = Fix.NaN;
        m_inv_dt = step.inv_dt;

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

        m_u.x = b2.m_sweep.c.x + r2X - b1.m_sweep.c.x - r1X;
        m_u.y = b2.m_sweep.c.y + r2Y - b1.m_sweep.c.y - r1Y;

        length = FixMath.Sqrt(m_u.x * m_u.x + m_u.y * m_u.y);
        if (length > b2Settings.b2_linearSlop)
        {
            m_u.Multiply(1.0 / length);
        }
        else
        {
            m_u.SetZero();
        }

        cr1u = (r1X * m_u.y - r1Y * m_u.x);

        cr2u = (r2X * m_u.y - r2Y * m_u.x);

        invMass = b1.m_invMass + b1.m_invI * cr1u * cr1u + b2.m_invMass + b2.m_invI * cr2u * cr2u;

        m_mass = 1.0 / invMass;

        if (m_frequencyHz > 0.0)
        {
            C = length - m_length;

            omega = 2.0 * FixMath.PI * m_frequencyHz;

            d = 2.0 * m_mass * m_dampingRatio * omega;

            k = m_mass * omega * omega;

            m_gamma = 1.0 / (step.dt * (d + step.dt * k));
            m_bias = C * step.dt * k * m_gamma;

            m_mass = 1.0 / (invMass + m_gamma);
        }

        if (step.warmStarting)
        {
            m_impulse *= step.dtRatio;

            PX = m_impulse * m_u.x;
            PY = m_impulse * m_u.y;

            b1.m_linearVelocity.x -= b1.m_invMass * PX;
            b1.m_linearVelocity.y -= b1.m_invMass * PY;

            b1.m_angularVelocity -= b1.m_invI * (r1X * PY - r1Y * PX);

            b2.m_linearVelocity.x += b2.m_invMass * PX;
            b2.m_linearVelocity.y += b2.m_invMass * PY;

            b2.m_angularVelocity += b2.m_invI * (r2X * PY - r2Y * PX);
        }
        else
        {
            m_impulse = 0.0;
        }
    }

    public override void SolveVelocityConstraints(b2TimeStep step)
    {
        b2Mat22 tMat = default;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix tX = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix v1X = Fix.NaN;
        Fix v1Y = Fix.NaN;
        Fix v2X = Fix.NaN;
        Fix v2Y = Fix.NaN;
        Fix Cdot = Fix.NaN;
        Fix impulse = Fix.NaN;
        Fix PX = Fix.NaN;
        Fix PY = Fix.NaN;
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

        v1X = b1.m_linearVelocity.x + (-b1.m_angularVelocity * r1Y);
        v1Y = b1.m_linearVelocity.y + (b1.m_angularVelocity * r1X);

        v2X = b2.m_linearVelocity.x + (-b2.m_angularVelocity * r2Y);
        v2Y = b2.m_linearVelocity.y + (b2.m_angularVelocity * r2X);

        Cdot = (m_u.x * (v2X - v1X) + m_u.y * (v2Y - v1Y));

        impulse = -m_mass * (Cdot + m_bias + m_gamma * m_impulse);
        m_impulse += impulse;

        PX = impulse * m_u.x;
        PY = impulse * m_u.y;

        b1.m_linearVelocity.x -= b1.m_invMass * PX;
        b1.m_linearVelocity.y -= b1.m_invMass * PY;

        b1.m_angularVelocity -= b1.m_invI * (r1X * PY - r1Y * PX);

        b2.m_linearVelocity.x += b2.m_invMass * PX;
        b2.m_linearVelocity.y += b2.m_invMass * PY;

        b2.m_angularVelocity += b2.m_invI * (r2X * PY - r2Y * PX);
    }

    public override bool SolvePositionConstraints()
    {
        b2Mat22 tMat = default;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix tX = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix dX = Fix.NaN;
        Fix dY = Fix.NaN;
        Fix length = Fix.NaN;
        Fix C = Fix.NaN;
        Fix impulse = Fix.NaN;
        Fix PX = Fix.NaN;
        Fix PY = Fix.NaN;
        if (m_frequencyHz > 0.0)
        {
            return true;
        }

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

        dX = b2.m_sweep.c.x + r2X - b1.m_sweep.c.x - r1X;
        dY = b2.m_sweep.c.y + r2Y - b1.m_sweep.c.y - r1Y;

        length = FixMath.Sqrt(dX * dX + dY * dY);
        dX /= length;
        dY /= length;

        C = length - m_length;
        C = b2Math.b2Clamp(
            C,
            -b2Settings.b2_maxLinearCorrection,
            b2Settings.b2_maxLinearCorrection
        );

        impulse = -m_mass * C;

        m_u.Set(dX, dY);

        PX = impulse * m_u.x;
        PY = impulse * m_u.y;

        b1.m_sweep.c.x -= b1.m_invMass * PX;
        b1.m_sweep.c.y -= b1.m_invMass * PY;

        b1.m_sweep.a -= b1.m_invI * (r1X * PY - r1Y * PX);

        b2.m_sweep.c.x += b2.m_invMass * PX;
        b2.m_sweep.c.y += b2.m_invMass * PY;

        b2.m_sweep.a += b2.m_invI * (r2X * PY - r2Y * PX);

        b1.SynchronizeTransform();
        b2.SynchronizeTransform();

        return b2Math.b2Abs(C) < b2Settings.b2_linearSlop;
    }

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
        F = new b2Vec2();
        F.SetV(m_u);
        F.Multiply(m_inv_dt * m_impulse);
        return F;
    }

    public override Fix GetReactionTorque()
    {
        return 0.0;
    }

    public b2Vec2 m_localAnchor1 = new b2Vec2();

    public b2Vec2 m_localAnchor2 = new b2Vec2();

    public b2Vec2 m_u = new b2Vec2();

    public Fix m_frequencyHz = Fix.NaN;

    public Fix m_dampingRatio = Fix.NaN;

    public Fix m_gamma = Fix.NaN;

    public Fix m_bias = Fix.NaN;

    public Fix m_impulse = Fix.NaN;

    public Fix m_mass = Fix.NaN;

    public Fix m_length = Fix.NaN;
}
