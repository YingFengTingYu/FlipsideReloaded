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

public class b2ContactSolver
{
    public b2ContactSolver(
        b2TimeStep step,
        b2Contact[] contacts,
        int contactCount,
        object allocator
    )
    {
        Prepare(step, contacts, contactCount, allocator);
    }

    internal b2ContactSolver() { }

    internal void Prepare(b2TimeStep step, b2Contact[] contacts, int contactCount, object allocator)
    {
        b2Contact contact = default;
        int i = default;
        b2Mat22 tMat = default;
        int count = default;
        b2Body b1 = default;
        b2Body b2 = default;
        int manifoldCount = default;
        b2Manifold[] manifolds = default;
        Fix friction = Fix.NaN;
        Fix restitution = Fix.NaN;
        Fix v1X = Fix.NaN;
        Fix v1Y = Fix.NaN;
        Fix v2X = Fix.NaN;
        Fix v2Y = Fix.NaN;
        Fix w1 = Fix.NaN;
        Fix w2 = Fix.NaN;
        int j = default;
        b2Manifold manifold = default;
        Fix normalX = Fix.NaN;
        Fix normalY = Fix.NaN;
        b2ContactConstraint c = default;
        uint k = default;
        b2ManifoldPoint cp = default;
        b2ContactConstraintPoint ccp = default;
        Fix tX = Fix.NaN;
        Fix tY = Fix.NaN;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix r1Sqr = Fix.NaN;
        Fix r2Sqr = Fix.NaN;
        Fix rn1 = Fix.NaN;
        Fix rn2 = Fix.NaN;
        Fix kNormal = Fix.NaN;
        Fix kEqualized = Fix.NaN;
        Fix tangentX = Fix.NaN;
        Fix tangentY = Fix.NaN;
        Fix rt1 = Fix.NaN;
        Fix rt2 = Fix.NaN;
        Fix kTangent = Fix.NaN;
        Fix vRel = Fix.NaN;

        m_step.dt = step.dt;
        m_step.inv_dt = step.inv_dt;
        m_step.maxIterations = step.maxIterations;

        m_allocator = allocator;

        m_constraintCount = 0;
        for (i = 0; i < contactCount; ++i)
        {
            contact = contacts[i];
            m_constraintCount += contact.m_manifoldCount;
        }

        if (m_constraints.Length < m_constraintCount)
            Array.Resize(ref m_constraints, Math.Max(m_constraintCount, 2 * m_constraints.Length));

        for (i = 0; i < m_constraintCount; i++)
            m_constraints[i] ??= new b2ContactConstraint();

        count = 0;
        for (i = 0; i < contactCount; ++i)
        {
            contact = contacts[i];
            b1 = contact.m_shape1.m_body;
            b2 = contact.m_shape2.m_body;
            manifoldCount = contact.m_manifoldCount;
            manifolds = contact.GetManifolds();
            friction = contact.m_friction;
            restitution = contact.m_restitution;

            v1X = b1.m_linearVelocity.x;
            v1Y = b1.m_linearVelocity.y;

            v2X = b2.m_linearVelocity.x;
            v2Y = b2.m_linearVelocity.y;
            w1 = b1.m_angularVelocity;
            w2 = b2.m_angularVelocity;

            for (j = 0; j < manifoldCount; ++j)
            {
                manifold = manifolds[j];

                normalX = manifold.normal.x;
                normalY = manifold.normal.y;

                c = m_constraints[count];
                c.body1 = b1;
                c.body2 = b2;
                c.manifold = manifold;

                c.normal.x = normalX;
                c.normal.y = normalY;
                c.pointCount = manifold.pointCount;
                c.friction = friction;
                c.restitution = restitution;

                for (k = 0; k < c.pointCount; ++k)
                {
                    cp = manifold.points[k];
                    ccp = c.points[k];

                    ccp.normalImpulse = cp.normalImpulse;
                    ccp.tangentImpulse = cp.tangentImpulse;
                    ccp.separation = cp.separation;
                    ccp.positionImpulse = 0.0;

                    ccp.localAnchor1.SetV(cp.localPoint1);
                    ccp.localAnchor2.SetV(cp.localPoint2);

                    tMat = b1.m_xf.R;
                    r1X = cp.localPoint1.x - b1.m_sweep.localCenter.x;
                    r1Y = cp.localPoint1.y - b1.m_sweep.localCenter.y;
                    tX = (tMat.col1.x * r1X + tMat.col2.x * r1Y);
                    r1Y = (tMat.col1.y * r1X + tMat.col2.y * r1Y);
                    r1X = tX;
                    ccp.r1.Set(r1X, r1Y);

                    tMat = b2.m_xf.R;
                    r2X = cp.localPoint2.x - b2.m_sweep.localCenter.x;
                    r2Y = cp.localPoint2.y - b2.m_sweep.localCenter.y;
                    tX = (tMat.col1.x * r2X + tMat.col2.x * r2Y);
                    r2Y = (tMat.col1.y * r2X + tMat.col2.y * r2Y);
                    r2X = tX;
                    ccp.r2.Set(r2X, r2Y);

                    r1Sqr = r1X * r1X + r1Y * r1Y;
                    r2Sqr = r2X * r2X + r2Y * r2Y;

                    rn1 = r1X * normalX + r1Y * normalY;

                    rn2 = r2X * normalX + r2Y * normalY;
                    kNormal = b1.m_invMass + b2.m_invMass;
                    kNormal += b1.m_invI * (r1Sqr - rn1 * rn1) + b2.m_invI * (r2Sqr - rn2 * rn2);

                    ccp.normalMass = 1.0 / kNormal;

                    kEqualized = b1.m_mass * b1.m_invMass + b2.m_mass * b2.m_invMass;
                    kEqualized +=
                        b1.m_mass * b1.m_invI * (r1Sqr - rn1 * rn1)
                        + b2.m_mass * b2.m_invI * (r2Sqr - rn2 * rn2);

                    ccp.equalizedMass = 1.0 / kEqualized;

                    tangentX = normalY;
                    tangentY = -normalX;

                    rt1 = r1X * tangentX + r1Y * tangentY;

                    rt2 = r2X * tangentX + r2Y * tangentY;
                    kTangent = b1.m_invMass + b2.m_invMass;
                    kTangent += b1.m_invI * (r1Sqr - rt1 * rt1) + b2.m_invI * (r2Sqr - rt2 * rt2);

                    ccp.tangentMass = 1.0 / kTangent;

                    ccp.velocityBias = 0.0;
                    if (ccp.separation > 0.0)
                    {
                        ccp.velocityBias = -60.0 * ccp.separation;
                    }

                    tX = v2X + (-w2 * r2Y) - v1X - (-w1 * r1Y);
                    tY = v2Y + (w2 * r2X) - v1Y - (w1 * r1X);

                    vRel = c.normal.x * tX + c.normal.y * tY;
                    if (vRel < -b2Settings.b2_velocityThreshold)
                    {
                        ccp.velocityBias += -c.restitution * vRel;
                    }
                }

                ++count;
            }
        }
    }

    internal void ClearReferences()
    {
        for (int i = 0; i < m_constraintCount; i++)
        {
            b2ContactConstraint constraint = m_constraints[i];
            constraint.body1 = null;
            constraint.body2 = null;
            constraint.manifold = null;
        }
        m_constraintCount = 0;
    }

    public void InitVelocityConstraints(b2TimeStep step)
    {
        int i = default;
        b2ContactConstraint c = default;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix invMass1 = Fix.NaN;
        Fix invI1 = Fix.NaN;
        Fix invMass2 = Fix.NaN;
        Fix invI2 = Fix.NaN;
        Fix normalX = Fix.NaN;
        Fix normalY = Fix.NaN;
        Fix tangentX = Fix.NaN;
        Fix tangentY = Fix.NaN;
        Fix tX = Fix.NaN;
        int j = default;
        int tCount = default;
        b2ContactConstraintPoint ccp = default;
        Fix PX = Fix.NaN;
        Fix PY = Fix.NaN;
        b2ContactConstraintPoint ccp2 = default;
        for (i = 0; i < m_constraintCount; ++i)
        {
            c = m_constraints[i];

            b1 = c.body1;
            b2 = c.body2;
            invMass1 = b1.m_invMass;
            invI1 = b1.m_invI;
            invMass2 = b2.m_invMass;
            invI2 = b2.m_invI;

            normalX = c.normal.x;
            normalY = c.normal.y;

            tangentX = normalY;
            tangentY = -normalX;

            if (step.warmStarting)
            {
                tCount = c.pointCount;
                for (j = 0; j < tCount; ++j)
                {
                    ccp = c.points[j];
                    ccp.normalImpulse *= step.dtRatio;
                    ccp.tangentImpulse *= step.dtRatio;

                    PX = ccp.normalImpulse * normalX + ccp.tangentImpulse * tangentX;
                    PY = ccp.normalImpulse * normalY + ccp.tangentImpulse * tangentY;

                    b1.m_angularVelocity -= invI1 * (ccp.r1.x * PY - ccp.r1.y * PX);

                    b1.m_linearVelocity.x -= invMass1 * PX;
                    b1.m_linearVelocity.y -= invMass1 * PY;

                    b2.m_angularVelocity += invI2 * (ccp.r2.x * PY - ccp.r2.y * PX);

                    b2.m_linearVelocity.x += invMass2 * PX;
                    b2.m_linearVelocity.y += invMass2 * PY;
                }
            }
            else
            {
                tCount = c.pointCount;
                for (j = 0; j < tCount; ++j)
                {
                    ccp2 = c.points[j];
                    ccp2.normalImpulse = 0.0;
                    ccp2.tangentImpulse = 0.0;
                }
            }
        }
    }

    public void SolveVelocityConstraints()
    {
        int j = default;
        b2ContactConstraintPoint ccp = default;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix dvX = Fix.NaN;
        Fix dvY = Fix.NaN;
        Fix vn = Fix.NaN;
        Fix vt = Fix.NaN;
        Fix lambda_n = Fix.NaN;
        Fix lambda_t = Fix.NaN;
        Fix newImpulse_n = Fix.NaN;
        Fix newImpulse_t = Fix.NaN;
        Fix PX = Fix.NaN;
        Fix PY = Fix.NaN;
        int i = default;
        b2ContactConstraint c = default;
        b2Body b1 = default;
        b2Body b2 = default;
        Fix w1 = Fix.NaN;
        Fix w2 = Fix.NaN;
        b2Vec2 v1 = default;
        b2Vec2 v2 = default;
        Fix invMass1 = Fix.NaN;
        Fix invI1 = Fix.NaN;
        Fix invMass2 = Fix.NaN;
        Fix invI2 = Fix.NaN;
        Fix normalX = Fix.NaN;
        Fix normalY = Fix.NaN;
        Fix tangentX = Fix.NaN;
        Fix tangentY = Fix.NaN;
        Fix friction = Fix.NaN;
        Fix tX = Fix.NaN;
        int tCount = default;
        Fix maxFriction = Fix.NaN;
        for (i = 0; i < m_constraintCount; ++i)
        {
            c = m_constraints[i];
            b1 = c.body1;
            b2 = c.body2;
            w1 = b1.m_angularVelocity;
            w2 = b2.m_angularVelocity;
            v1 = b1.m_linearVelocity;
            v2 = b2.m_linearVelocity;

            invMass1 = b1.m_invMass;
            invI1 = b1.m_invI;
            invMass2 = b2.m_invMass;
            invI2 = b2.m_invI;

            normalX = c.normal.x;
            normalY = c.normal.y;

            tangentX = normalY;
            tangentY = -normalX;
            friction = c.friction;

            tCount = c.pointCount;
            for (j = 0; j < tCount; ++j)
            {
                ccp = c.points[j];

                dvX = v2.x + (-w2 * ccp.r2.y) - v1.x - (-w1 * ccp.r1.y);
                dvY = v2.y + (w2 * ccp.r2.x) - v1.y - (w1 * ccp.r1.x);

                vn = dvX * normalX + dvY * normalY;
                lambda_n = -ccp.normalMass * (vn - ccp.velocityBias);

                vt = dvX * tangentX + dvY * tangentY;
                lambda_t = ccp.tangentMass * (-vt);

                newImpulse_n = b2Math.b2Max(ccp.normalImpulse + lambda_n, 0.0);
                lambda_n = newImpulse_n - ccp.normalImpulse;

                maxFriction = friction * ccp.normalImpulse;
                newImpulse_t = b2Math.b2Clamp(
                    ccp.tangentImpulse + lambda_t,
                    -maxFriction,
                    maxFriction
                );
                lambda_t = newImpulse_t - ccp.tangentImpulse;

                PX = lambda_n * normalX + lambda_t * tangentX;
                PY = lambda_n * normalY + lambda_t * tangentY;

                v1.x -= invMass1 * PX;
                v1.y -= invMass1 * PY;
                w1 -= invI1 * (ccp.r1.x * PY - ccp.r1.y * PX);

                v2.x += invMass2 * PX;
                v2.y += invMass2 * PY;
                w2 += invI2 * (ccp.r2.x * PY - ccp.r2.y * PX);

                ccp.normalImpulse = newImpulse_n;
                ccp.tangentImpulse = newImpulse_t;
            }

            b1.m_angularVelocity = w1;
            b2.m_angularVelocity = w2;
        }
    }

    public void FinalizeVelocityConstraints()
    {
        int i = default;
        b2ContactConstraint c = default;
        b2Manifold m = default;
        int j = default;
        b2ManifoldPoint point1 = default;
        b2ContactConstraintPoint point2 = default;
        for (i = 0; i < m_constraintCount; ++i)
        {
            c = m_constraints[i];
            m = c.manifold;

            for (j = 0; j < c.pointCount; ++j)
            {
                point1 = m.points[j];
                point2 = c.points[j];
                point1.normalImpulse = point2.normalImpulse;
                point1.tangentImpulse = point2.tangentImpulse;
            }
        }
    }

    public bool SolvePositionConstraints(Fix baumgarte)
    {
        Fix minSeparation = Fix.NaN;
        b2Mat22 tMat = default;
        b2Vec2 tVec = default;
        int i = default;
        b2ContactConstraint c = default;
        b2Body b1 = default;
        b2Body b2 = default;
        b2Vec2 b1_sweep_c = default;
        Fix b1_sweep_a = Fix.NaN;
        b2Vec2 b2_sweep_c = default;
        Fix b2_sweep_a = Fix.NaN;
        Fix invMass1 = Fix.NaN;
        Fix invI1 = Fix.NaN;
        Fix invMass2 = Fix.NaN;
        Fix invI2 = Fix.NaN;
        Fix normalX = Fix.NaN;
        Fix normalY = Fix.NaN;
        int tCount = default;
        int j = default;
        b2ContactConstraintPoint ccp = default;
        Fix r1X = Fix.NaN;
        Fix r1Y = Fix.NaN;
        Fix r2X = Fix.NaN;
        Fix r2Y = Fix.NaN;
        Fix tX = Fix.NaN;
        Fix p1X = Fix.NaN;
        Fix p1Y = Fix.NaN;
        Fix p2X = Fix.NaN;
        Fix p2Y = Fix.NaN;
        Fix dpX = Fix.NaN;
        Fix dpY = Fix.NaN;
        Fix separation = Fix.NaN;
        Fix C = Fix.NaN;
        Fix dImpulse = Fix.NaN;
        Fix impulse0 = Fix.NaN;
        Fix impulseX = Fix.NaN;
        Fix impulseY = Fix.NaN;
        minSeparation = 0.0;

        for (i = 0; i < m_constraintCount; ++i)
        {
            c = m_constraints[i];
            b1 = c.body1;
            b2 = c.body2;
            b1_sweep_c = b1.m_sweep.c;
            b1_sweep_a = b1.m_sweep.a;
            b2_sweep_c = b2.m_sweep.c;
            b2_sweep_a = b2.m_sweep.a;

            invMass1 = b1.m_mass * b1.m_invMass;
            invI1 = b1.m_mass * b1.m_invI;
            invMass2 = b2.m_mass * b2.m_invMass;
            invI2 = b2.m_mass * b2.m_invI;

            normalX = c.normal.x;
            normalY = c.normal.y;

            tCount = c.pointCount;
            for (j = 0; j < tCount; ++j)
            {
                ccp = c.points[j];

                tMat = b1.m_xf.R;
                tVec = b1.m_sweep.localCenter;
                r1X = ccp.localAnchor1.x - tVec.x;
                r1Y = ccp.localAnchor1.y - tVec.y;
                tX = (tMat.col1.x * r1X + tMat.col2.x * r1Y);
                r1Y = (tMat.col1.y * r1X + tMat.col2.y * r1Y);
                r1X = tX;

                tMat = b2.m_xf.R;
                tVec = b2.m_sweep.localCenter;
                r2X = ccp.localAnchor2.x - tVec.x;
                r2Y = ccp.localAnchor2.y - tVec.y;
                tX = (tMat.col1.x * r2X + tMat.col2.x * r2Y);
                r2Y = (tMat.col1.y * r2X + tMat.col2.y * r2Y);
                r2X = tX;

                p1X = b1_sweep_c.x + r1X;
                p1Y = b1_sweep_c.y + r1Y;

                p2X = b2_sweep_c.x + r2X;
                p2Y = b2_sweep_c.y + r2Y;

                dpX = p2X - p1X;
                dpY = p2Y - p1Y;

                separation = (dpX * normalX + dpY * normalY) + ccp.separation;

                minSeparation = b2Math.b2Min(minSeparation, separation);

                C =
                    baumgarte
                    * b2Math.b2Clamp(
                        separation + b2Settings.b2_linearSlop,
                        -b2Settings.b2_maxLinearCorrection,
                        0.0
                    );

                dImpulse = -ccp.equalizedMass * C;

                impulse0 = ccp.positionImpulse;
                ccp.positionImpulse = b2Math.b2Max(impulse0 + dImpulse, 0.0);
                dImpulse = ccp.positionImpulse - impulse0;

                impulseX = dImpulse * normalX;
                impulseY = dImpulse * normalY;

                b1_sweep_c.x -= invMass1 * impulseX;
                b1_sweep_c.y -= invMass1 * impulseY;
                b1_sweep_a -= invI1 * (r1X * impulseY - r1Y * impulseX);
                b1.m_sweep.a = b1_sweep_a;
                b1.SynchronizeTransform();

                b2_sweep_c.x += invMass2 * impulseX;
                b2_sweep_c.y += invMass2 * impulseY;
                b2_sweep_a += invI2 * (r2X * impulseY - r2Y * impulseX);
                b2.m_sweep.a = b2_sweep_a;
                b2.SynchronizeTransform();
            }
        }

        return minSeparation >= -1.5 * b2Settings.b2_linearSlop;
    }

    public b2TimeStep m_step = new b2TimeStep();

    public object m_allocator;

    public b2ContactConstraint[] m_constraints = [];

    public int m_constraintCount;
}
