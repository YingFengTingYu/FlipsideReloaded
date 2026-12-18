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

public class b2Body
{
    public b2Shape CreateShape(b2ShapeDef def)
    {
        b2Shape s = default;
        if (m_world.m_lock == true)
        {
            return null;
        }

        s = b2Shape.Create(def, m_world.m_blockAllocator);

        s.m_next = m_shapeList;
        m_shapeList = s;
        ++m_shapeCount;

        s.m_body = this;

        s.CreateProxy(m_world.m_broadPhase, m_xf);

        s.UpdateSweepRadius(m_sweep.localCenter);

        return s;
    }

    public void DestroyShape(b2Shape s)
    {
        b2Shape node = default;
        b2Shape ppS = default;

        if (m_world.m_lock == true)
        {
            return;
        }

        s.DestroyProxy(m_world.m_broadPhase);

        node = m_shapeList;
        ppS = null;

        while (node != null)
        {
            if (node == s)
            {
                if (ppS != null)
                    ppS.m_next = s.m_next;
                else
                    m_shapeList = s.m_next;

                break;
            }

            ppS = node;
            node = node.m_next;
        }

        s.m_body = null;
        s.m_next = null;

        --m_shapeCount;

        b2Shape.Destroy(s, m_world.m_blockAllocator);
    }

    public void SetMass(b2MassData massData)
    {
        b2Shape s = default;
        b2Mat22 tMat = default;
        b2Vec2 tVec = default;
        int oldType = default;
        if (m_world.m_lock == true)
        {
            return;
        }

        m_invMass = 0.0;
        m_I = 0.0;
        m_invI = 0.0;

        m_mass = massData.mass;

        if (m_mass > 0.0)
        {
            m_invMass = 1.0 / m_mass;
        }

        if ((m_flags & b2Body.e_fixedRotationFlag) == 0)
        {
            m_I = massData.I;
        }

        if (m_I > 0.0)
        {
            m_invI = 1.0 / m_I;
        }

        m_sweep.localCenter.SetV(massData.center);

        tMat = m_xf.R;
        tVec = m_sweep.localCenter;

        m_sweep.c.x = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);

        m_sweep.c.y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        m_sweep.c.x += m_xf.position.x;
        m_sweep.c.y += m_xf.position.y;

        m_sweep.c0.SetV(m_sweep.c);

        for (s = m_shapeList; s != null; s = s.m_next)
        {
            s.UpdateSweepRadius(m_sweep.localCenter);
        }

        oldType = m_type;
        if (m_invMass == 0.0 && m_invI == 0.0)
        {
            m_type = e_staticType;
        }
        else
        {
            m_type = e_dynamicType;
        }

        if (oldType != m_type)
        {
            for (s = m_shapeList; s != null; s = s.m_next)
            {
                s.RefilterProxy(m_world.m_broadPhase, m_xf);
            }
        }
    }

    private readonly b2MassData s_massData = new b2MassData();

    public void SetMassFromShapes()
    {
        b2Shape s = default;
        Fix centerX = Fix.NaN;
        Fix centerY = Fix.NaN;
        b2MassData massData = default;
        b2Mat22 tMat = default;
        b2Vec2 tVec = default;
        int oldType = default;
        if (m_world.m_lock == true)
        {
            return;
        }

        m_mass = 0.0;
        m_invMass = 0.0;
        m_I = 0.0;
        m_invI = 0.0;

        centerX = 0.0;
        centerY = 0.0;
        massData = s_massData;
        for (s = m_shapeList; s != null; s = s.m_next)
        {
            s.ComputeMass(massData);
            m_mass += massData.mass;

            centerX += massData.mass * massData.center.x;
            centerY += massData.mass * massData.center.y;
            m_I += massData.I;
        }

        if (m_mass > 0.0)
        {
            m_invMass = 1.0 / m_mass;
            centerX *= m_invMass;
            centerY *= m_invMass;
        }

        if (m_I > 0.0 && (m_flags & e_fixedRotationFlag) == 0)
        {
            m_I -= m_mass * (centerX * centerX + centerY * centerY);

            m_invI = 1.0 / m_I;
        }
        else
        {
            m_I = 0.0;
            m_invI = 0.0;
        }

        m_sweep.localCenter.Set(centerX, centerY);

        tMat = m_xf.R;
        tVec = m_sweep.localCenter;

        m_sweep.c.x = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);

        m_sweep.c.y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        m_sweep.c.x += m_xf.position.x;
        m_sweep.c.y += m_xf.position.y;

        m_sweep.c0.SetV(m_sweep.c);

        for (s = m_shapeList; s != null; s = s.m_next)
        {
            s.UpdateSweepRadius(m_sweep.localCenter);
        }

        oldType = m_type;
        if (m_invMass == 0.0 && m_invI == 0.0)
        {
            m_type = e_staticType;
        }
        else
        {
            m_type = e_dynamicType;
        }

        if (oldType != m_type)
        {
            for (s = m_shapeList; s != null; s = s.m_next)
            {
                s.RefilterProxy(m_world.m_broadPhase, m_xf);
            }
        }
    }

    public bool SetXForm(b2Vec2 position, Fix angle)
    {
        b2Shape s = default;
        b2Mat22 tMat = default;
        b2Vec2 tVec = default;
        bool freeze = default;
        bool inRange = default;
        if (m_world.m_lock == true)
        {
            return true;
        }

        if (IsFrozen())
        {
            return false;
        }

        m_xf.R.Set(angle);
        m_xf.position.SetV(position);

        tMat = m_xf.R;
        tVec = m_sweep.localCenter;

        m_sweep.c.x = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);

        m_sweep.c.y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        m_sweep.c.x += m_xf.position.x;
        m_sweep.c.y += m_xf.position.y;

        m_sweep.c0.SetV(m_sweep.c);

        m_sweep.a0 = m_sweep.a = angle;

        freeze = false;
        for (s = m_shapeList; s != null; s = s.m_next)
        {
            inRange = s.Synchronize(m_world.m_broadPhase, m_xf, m_xf);

            if (inRange == false)
            {
                freeze = true;
                break;
            }
        }

        if (freeze == true)
        {
            m_flags |= e_frozenFlag;
            m_linearVelocity.SetZero();
            m_angularVelocity = 0.0;
            for (s = m_shapeList; s != null; s = s.m_next)
            {
                s.DestroyProxy(m_world.m_broadPhase);
            }

            return false;
        }

        m_world.m_broadPhase.Commit();
        return true;
    }

    public b2XForm GetXForm()
    {
        return m_xf;
    }

    public b2Vec2 GetPosition()
    {
        return m_xf.position;
    }

    public Fix GetAngle()
    {
        return m_sweep.a;
    }

    public b2Vec2 GetWorldCenter()
    {
        return m_sweep.c;
    }

    public b2Vec2 GetLocalCenter()
    {
        return m_sweep.localCenter;
    }

    public void SetLinearVelocity(b2Vec2 v)
    {
        m_linearVelocity.SetV(v);
    }

    public b2Vec2 GetLinearVelocity()
    {
        return m_linearVelocity;
    }

    public void SetAngularVelocity(Fix omega)
    {
        m_angularVelocity = omega;
    }

    public Fix GetAngularVelocity()
    {
        return m_angularVelocity;
    }

    public void ApplyForce(b2Vec2 force, b2Vec2 point)
    {
        ApplyCenterForce(force.x, force.y);
        m_torque += (point.x - m_sweep.c.x) * force.y - (point.y - m_sweep.c.y) * force.x;
    }

    internal void ApplyCenterForce(Fix x, Fix y)
    {
        if (IsSleeping())
            WakeUp();
        m_force.x += x;
        m_force.y += y;
    }

    public void ApplyTorque(Fix torque)
    {
        if (IsSleeping())
        {
            WakeUp();
        }
        m_torque += torque;
    }

    public void ApplyImpulse(b2Vec2 impulse, b2Vec2 point)
    {
        if (IsSleeping())
        {
            WakeUp();
        }

        m_linearVelocity.x += m_invMass * impulse.x;
        m_linearVelocity.y += m_invMass * impulse.y;

        m_angularVelocity +=
            m_invI * ((point.x - m_sweep.c.x) * impulse.y - (point.y - m_sweep.c.y) * impulse.x);
    }

    public Fix GetMass()
    {
        return m_mass;
    }

    public Fix GetInertia()
    {
        return m_I;
    }

    public b2Vec2 GetWorldPoint(b2Vec2 localPoint)
    {
        var result = new b2Vec2();
        GetWorldPoint(localPoint, result);
        return result;
    }

    internal void GetWorldPoint(b2Vec2 localPoint, b2Vec2 result)
    {
        (result.x, result.y) = GetWorldPoint(localPoint.x, localPoint.y);
    }

    internal (Fix X, Fix Y) GetWorldPoint(Fix x, Fix y)
    {
        var rotation = m_xf.R;
        return (rotation.col1.x * x + rotation.col2.x * y + m_xf.position.x,
            rotation.col1.y * x + rotation.col2.y * y + m_xf.position.y);
    }

    public b2Vec2 GetWorldVector(b2Vec2 localVector)
    {
        return b2Math.b2MulMV(m_xf.R, localVector);
    }

    public b2Vec2 GetLocalPoint(b2Vec2 worldPoint)
    {
        return b2Math.b2MulXT(m_xf, worldPoint);
    }

    public b2Vec2 GetLocalVector(b2Vec2 worldVector)
    {
        return b2Math.b2MulTMV(m_xf.R, worldVector);
    }

    public b2Vec2 GetLinearVelocityFromWorldPoint(b2Vec2 worldPoint)
    {
        return new b2Vec2(
            m_linearVelocity.x - m_angularVelocity * (worldPoint.y - m_sweep.c.y),
            m_linearVelocity.y + m_angularVelocity * (worldPoint.x - m_sweep.c.x)
        );
    }

    public b2Vec2 GetLinearVelocityFromLocalPoint(b2Vec2 localPoint)
    {
        var result = GetWorldPoint(localPoint);
        GetLocalPointVelocity(result, out Fix x, out Fix y);
        result.Set(x, y);
        return result;
    }

    // Preserve the original local-point formula, including the X velocity
    // in both components. Callers have already transformed the point.
    internal void GetLocalPointVelocity(b2Vec2 worldPoint, out Fix x, out Fix y)
    {
        x = m_linearVelocity.x + m_angularVelocity * (worldPoint.y - m_sweep.c.y);
        y = m_linearVelocity.x - m_angularVelocity * (worldPoint.x - m_sweep.c.x);
    }

    public bool IsBullet()
    {
        return (m_flags & e_bulletFlag) == e_bulletFlag;
    }

    public void SetBullet(bool flag)
    {
        if (flag)
        {
            m_flags |= e_bulletFlag;
        }
        else
        {
            m_flags &= ~e_bulletFlag;
        }
    }

    public bool IsStatic()
    {
        return m_type == e_staticType;
    }

    public bool IsDynamic()
    {
        return m_type == e_dynamicType;
    }

    public bool IsFrozen()
    {
        return (m_flags & e_frozenFlag) == e_frozenFlag;
    }

    public bool IsSleeping()
    {
        return (m_flags & e_sleepFlag) == e_sleepFlag;
    }

    public void AllowSleeping(bool flag)
    {
        if (flag)
        {
            m_flags |= e_allowSleepFlag;
        }
        else
        {
            m_flags &= ~e_allowSleepFlag;
            WakeUp();
        }
    }

    public void WakeUp()
    {
        m_flags &= ~e_sleepFlag;
        m_sleepTime = 0.0;
    }

    public void PutToSleep()
    {
        m_flags |= e_sleepFlag;
        m_sleepTime = 0.0;
        m_linearVelocity.SetZero();
        m_angularVelocity = 0.0;
        m_force.SetZero();
        m_torque = 0.0;
    }

    public b2Shape GetShapeList()
    {
        return m_shapeList;
    }

    public b2JointEdge GetJointList()
    {
        return m_jointList;
    }

    public b2Body GetNext()
    {
        return m_next;
    }

    public object GetUserData()
    {
        return m_userData;
    }

    public void SetUserData(object data)
    {
        m_userData = data;
    }

    public b2World GetWorld()
    {
        return m_world;
    }

    public b2Body(b2BodyDef bd, b2World world)
    {
        b2Mat22 tMat = default;
        b2Vec2 tVec = default;
        m_flags = 0;

        if (bd.isBullet)
        {
            m_flags |= e_bulletFlag;
        }
        if (bd.fixedRotation)
        {
            m_flags |= e_fixedRotationFlag;
        }
        if (bd.allowSleep)
        {
            m_flags |= e_allowSleepFlag;
        }
        if (bd.isSleeping)
        {
            m_flags |= e_sleepFlag;
        }

        m_world = world;

        m_xf.position.SetV(bd.position);
        m_xf.R.Set(bd.angle);

        m_sweep.localCenter.SetV(bd.massData.center);
        m_sweep.t0 = 1.0;
        m_sweep.a0 = m_sweep.a = bd.angle;

        tMat = m_xf.R;
        tVec = m_sweep.localCenter;

        m_sweep.c.x = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);

        m_sweep.c.y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        m_sweep.c.x += m_xf.position.x;
        m_sweep.c.y += m_xf.position.y;

        m_sweep.c0.SetV(m_sweep.c);

        m_jointList = null;
        m_contactList = null;
        m_prev = null;
        m_next = null;

        m_linearDamping = bd.linearDamping;
        m_angularDamping = bd.angularDamping;

        m_force.Set(0.0, 0.0);
        m_torque = 0.0;

        m_linearVelocity.SetZero();
        m_angularVelocity = 0.0;

        m_sleepTime = 0.0;

        m_invMass = 0.0;
        m_I = 0.0;
        m_invI = 0.0;

        m_mass = bd.massData.mass;

        if (m_mass > 0.0)
        {
            m_invMass = 1.0 / m_mass;
        }

        if ((m_flags & b2Body.e_fixedRotationFlag) == 0)
        {
            m_I = bd.massData.I;
        }

        if (m_I > 0.0)
        {
            m_invI = 1.0 / m_I;
        }

        if (m_invMass == 0.0 && m_invI == 0.0)
        {
            m_type = e_staticType;
        }
        else
        {
            m_type = e_dynamicType;
        }

        m_userData = bd.userData;

        m_shapeList = null;
        m_shapeCount = 0;
    }

    private readonly b2XForm s_xf1 = new b2XForm();

    internal void IntegratePosition(Fix dt)
    {
        m_sweep.c0.SetV(m_sweep.c);
        m_sweep.a0 = m_sweep.a;
        s_xf1.R.RememberRotation(m_xf.R);
        m_sweep.c.x += dt * m_linearVelocity.x;
        m_sweep.c.y += dt * m_linearVelocity.y;
        m_sweep.a += dt * m_angularVelocity;
        SynchronizeTransform();
    }

    public bool SynchronizeShapes()
    {
        b2Shape s = default;
        bool inRange = default;
        var xf1 = s_xf1;
        xf1.SetFromCenter(m_sweep.c0, m_sweep.a0, m_sweep.localCenter);

        inRange = true;
        for (s = m_shapeList; s != null; s = s.m_next)
        {
            inRange = s.Synchronize(m_world.m_broadPhase, xf1, m_xf);
            if (inRange == false)
            {
                break;
            }
        }

        if (inRange == false)
        {
            m_flags |= e_frozenFlag;
            m_linearVelocity.SetZero();
            m_angularVelocity = 0.0;
            for (s = m_shapeList; s != null; s = s.m_next)
            {
                s.DestroyProxy(m_world.m_broadPhase);
            }

            return false;
        }

        return true;
    }

    public void SynchronizeTransform() =>
        m_xf.SetFromCenter(m_sweep.c, m_sweep.a, m_sweep.localCenter);

    public bool IsConnected(b2Body other)
    {
        b2JointEdge jn = default;
        for (jn = m_jointList; jn != null; jn = jn.next)
        {
            if (jn.other == other)
                return jn.joint.m_collideConnected == false;
        }

        return false;
    }

    public void Advance(Fix t)
    {
        m_sweep.Advance(t);
        m_sweep.c.SetV(m_sweep.c0);
        m_sweep.a = m_sweep.a0;
        SynchronizeTransform();
    }

    public uint m_flags;

    public int m_type;

    public b2XForm m_xf = new b2XForm();

    public b2Sweep m_sweep = new b2Sweep();

    public b2Vec2 m_linearVelocity = new b2Vec2();

    public Fix m_angularVelocity = Fix.NaN;

    public b2Vec2 m_force = new b2Vec2();

    public Fix m_torque = Fix.NaN;

    public b2World m_world;

    public b2Body m_prev;

    public b2Body m_next;

    public b2Shape m_shapeList;

    public int m_shapeCount;

    public b2JointEdge m_jointList;

    public b2ContactEdge m_contactList;

    public Fix m_mass = Fix.NaN;

    public Fix m_invMass = Fix.NaN;

    public Fix m_I = Fix.NaN;

    public Fix m_invI = Fix.NaN;

    public Fix m_linearDamping = Fix.NaN;

    public Fix m_angularDamping = Fix.NaN;

    public Fix m_sleepTime = Fix.NaN;

    public object m_userData;

    public const uint e_frozenFlag = 0x0002;

    public const uint e_islandFlag = 0x0004;

    public const uint e_sleepFlag = 0x0008;

    public const uint e_allowSleepFlag = 0x0010;

    public const uint e_bulletFlag = 0x0020;

    public const uint e_fixedRotationFlag = 0x0040;

    public const int e_staticType = 1;

    public const int e_dynamicType = 2;

    public const uint e_maxTypes = 3;
}
