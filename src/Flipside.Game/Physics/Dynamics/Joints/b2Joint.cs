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

public abstract class b2Joint
{
    public new int GetType()
    {
        return m_type;
    }

    public abstract b2Vec2 GetAnchor1();

    public abstract b2Vec2 GetAnchor2();

    public abstract b2Vec2 GetReactionForce();

    public abstract Fix GetReactionTorque();

    public b2Body GetBody1()
    {
        return m_body1;
    }

    public b2Body GetBody2()
    {
        return m_body2;
    }

    public b2Joint GetNext()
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

    public static b2Joint Create(b2JointDef def, object allocator)
    {
        b2Joint joint = default;
        joint = null;

        switch (def.type)
        {
            case e_distanceJoint:
                {
                    joint = new b2DistanceJoint(def as b2DistanceJointDef);
                }
                break;

            case e_mouseJoint:
                {
                    joint = new b2MouseJoint(def as b2MouseJointDef);
                }
                break;

            case e_prismaticJoint:
                {
                    joint = new b2PrismaticJoint(def as b2PrismaticJointDef);
                }
                break;

            case e_revoluteJoint:
                {
                    joint = new b2RevoluteJoint(def as b2RevoluteJointDef);
                }
                break;

            case e_pulleyJoint:
                {
                    joint = new b2PulleyJoint(def as b2PulleyJointDef);
                }
                break;

            case e_gearJoint:
                {
                    joint = new b2GearJoint(def as b2GearJointDef);
                }
                break;

            default:

                break;
        }

        return joint;
    }

    public static void Destroy(b2Joint joint, object allocator) { }

    protected b2Joint(b2JointDef def)
    {
        m_type = def.type;
        m_prev = null;
        m_next = null;
        m_body1 = def.body1;
        m_body2 = def.body2;
        m_collideConnected = def.collideConnected;
        m_islandFlag = false;
        m_userData = def.userData;
    }

    public abstract void InitVelocityConstraints(b2TimeStep step);

    public abstract void SolveVelocityConstraints(b2TimeStep step);

    public virtual void InitPositionConstraints() { }

    public abstract bool SolvePositionConstraints();

    public int m_type;

    public b2Joint m_prev;

    public b2Joint m_next;

    public b2JointEdge m_node1 = new b2JointEdge();

    public b2JointEdge m_node2 = new b2JointEdge();

    public b2Body m_body1;

    public b2Body m_body2;

    public Fix m_inv_dt = Fix.NaN;

    public bool m_islandFlag;

    public bool m_collideConnected;

    public object m_userData;

    public const int e_unknownJoint = 0;

    public const int e_revoluteJoint = 1;

    public const int e_prismaticJoint = 2;

    public const int e_distanceJoint = 3;

    public const int e_pulleyJoint = 4;

    public const int e_mouseJoint = 5;

    public const int e_gearJoint = 6;

    public const int e_inactiveLimit = 0;

    public const int e_atLowerLimit = 1;

    public const int e_atUpperLimit = 2;

    public const int e_equalLimits = 3;
}
