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

public class b2MouseJoint : b2Joint
{
    public override b2Vec2 GetAnchor1()
    {
        return m_target;
    }

    public override b2Vec2 GetAnchor2()
    {
        return m_body2.GetWorldPoint(m_localAnchor);
    }

    public override b2Vec2 GetReactionForce()
    {
        return m_impulse;
    }

    public override Fix GetReactionTorque()
    {
        return 0.0;
    }

    public void SetTarget(b2Vec2 target)
    {
        if (m_body2.IsSleeping())
        {
            m_body2.WakeUp();
        }
        m_target = target;
    }

    public b2MouseJoint(b2MouseJointDef def)
        : base(def)
    {
        Fix tX = Fix.NaN;
        Fix tY = Fix.NaN;
        b2Mat22 tMat = default;
        Fix mass = Fix.NaN;
        Fix omega = Fix.NaN;
        Fix d = Fix.NaN;
        Fix k = Fix.NaN;
        m_target.SetV(def.target);

        tX = m_target.x - m_body2.m_xf.position.x;
        tY = m_target.y - m_body2.m_xf.position.y;
        tMat = m_body2.m_xf.R;
        m_localAnchor.x = (tX * tMat.col1.x + tY * tMat.col1.y);
        m_localAnchor.y = (tX * tMat.col2.x + tY * tMat.col2.y);

        m_maxForce = def.maxForce;
        m_impulse.SetZero();

        mass = m_body2.m_mass;

        omega = 2.0 * b2Settings.b2_pi * def.frequencyHz;

        d = 2.0 * mass * def.dampingRatio * omega;

        k = (def.timeStep * mass) * (omega * omega);

        m_gamma = 1.0 / (d + k);
        m_beta = k / (d + k);
    }

    private b2Mat22 K = new b2Mat22();

    private b2Mat22 K1 = new b2Mat22();

    private b2Mat22 K2 = new b2Mat22();

    public override void InitVelocityConstraints(b2TimeStep step)
    {
        b2Body b = default;
        b2Mat22 tMat = default;
        Fix rX = Fix.NaN;
        Fix rY = Fix.NaN;
        Fix tX = Fix.NaN;
        Fix invMass = Fix.NaN;
        Fix invI = Fix.NaN;
        Fix PX = Fix.NaN;
        Fix PY = Fix.NaN;
        b = m_body2;

        tMat = b.m_xf.R;
        rX = m_localAnchor.x - b.m_sweep.localCenter.x;
        rY = m_localAnchor.y - b.m_sweep.localCenter.y;
        tX = (tMat.col1.x * rX + tMat.col2.x * rY);
        rY = (tMat.col1.y * rX + tMat.col2.y * rY);
        rX = tX;

        invMass = b.m_invMass;
        invI = b.m_invI;

        K1.col1.x = invMass;
        K1.col2.x = 0.0;
        K1.col1.y = 0.0;
        K1.col2.y = invMass;

        K2.col1.x = invI * rY * rY;
        K2.col2.x = -invI * rX * rY;
        K2.col1.y = -invI * rX * rY;
        K2.col2.y = invI * rX * rX;

        K.SetM(K1);
        K.AddM(K2);
        K.col1.x += m_gamma;
        K.col2.y += m_gamma;

        K.Invert(m_mass);

        m_C.x = b.m_sweep.c.x + rX - m_target.x;
        m_C.y = b.m_sweep.c.y + rY - m_target.y;

        b.m_angularVelocity *= 0.98;

        PX = step.dt * m_impulse.x;
        PY = step.dt * m_impulse.y;

        b.m_linearVelocity.x += invMass * PX;
        b.m_linearVelocity.y += invMass * PY;

        b.m_angularVelocity += invI * (rX * PY - rY * PX);
    }

    public override void SolveVelocityConstraints(b2TimeStep step)
    {
        b2Body b = default;
        b2Mat22 tMat = default;
        Fix tX = Fix.NaN;
        Fix tY = Fix.NaN;
        Fix rX = Fix.NaN;
        Fix rY = Fix.NaN;
        Fix CdotX = Fix.NaN;
        Fix CdotY = Fix.NaN;
        Fix forceX = Fix.NaN;
        Fix forceY = Fix.NaN;
        Fix oldForceX = Fix.NaN;
        Fix oldForceY = Fix.NaN;
        Fix forceMagnitude = Fix.NaN;
        Fix PX = Fix.NaN;
        Fix PY = Fix.NaN;
        b = m_body2;

        tMat = b.m_xf.R;
        rX = m_localAnchor.x - b.m_sweep.localCenter.x;
        rY = m_localAnchor.y - b.m_sweep.localCenter.y;
        tX = (tMat.col1.x * rX + tMat.col2.x * rY);
        rY = (tMat.col1.y * rX + tMat.col2.y * rY);
        rX = tX;

        CdotX = b.m_linearVelocity.x + (-b.m_angularVelocity * rY);
        CdotY = b.m_linearVelocity.y + (b.m_angularVelocity * rX);

        tMat = m_mass;
        tX = CdotX + (m_beta * step.inv_dt) * m_C.x + m_gamma * step.dt * m_impulse.x;
        tY = CdotY + (m_beta * step.inv_dt) * m_C.y + m_gamma * step.dt * m_impulse.y;
        forceX = -step.inv_dt * (tMat.col1.x * tX + tMat.col2.x * tY);
        forceY = -step.inv_dt * (tMat.col1.y * tX + tMat.col2.y * tY);

        oldForceX = m_impulse.x;
        oldForceY = m_impulse.y;

        m_impulse.x += forceX;
        m_impulse.y += forceY;
        forceMagnitude = m_impulse.Length();
        if (forceMagnitude > m_maxForce)
        {
            m_impulse.Multiply(m_maxForce / forceMagnitude);
        }

        forceX = m_impulse.x - oldForceX;
        forceY = m_impulse.y - oldForceY;

        PX = step.dt * forceX;
        PY = step.dt * forceY;

        b.m_linearVelocity.x += b.m_invMass * PX;
        b.m_linearVelocity.y += b.m_invMass * PY;

        b.m_angularVelocity += b.m_invI * (rX * PY - rY * PX);
    }

    public override bool SolvePositionConstraints()
    {
        return true;
    }

    public b2Vec2 m_localAnchor = new b2Vec2();

    public b2Vec2 m_target = new b2Vec2();

    public b2Vec2 m_impulse = new b2Vec2();

    public b2Mat22 m_mass = new b2Mat22();

    public b2Vec2 m_C = new b2Vec2();

    public Fix m_maxForce = Fix.NaN;

    public Fix m_beta = Fix.NaN;

    public Fix m_gamma = Fix.NaN;
}
