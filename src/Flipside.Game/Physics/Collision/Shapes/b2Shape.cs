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

// Adapted to C# and fixed-point arithmetic from Box2DFlash 2.0.1.
// Upstream mirror: https://github.com/jwagner/box2d2-js/tree/master/flash/Box2D
#nullable disable warnings

namespace Flipside.Game.Racing;

public class b2Shape
{
    public new int GetType()
    {
        return m_type;
    }

    public bool IsSensor()
    {
        return m_isSensor;
    }

    public void SetFilterData(b2FilterData filter)
    {
        m_filter = filter.Copy();
    }

    public b2FilterData GetFilterData()
    {
        return m_filter.Copy();
    }

    public b2Body GetBody()
    {
        return m_body;
    }

    public b2Shape GetNext()
    {
        return m_next;
    }

    public object? GetUserData()
    {
        return m_userData;
    }

    public void SetUserData(object? data)
    {
        m_userData = data;
    }

    public virtual bool TestPoint(b2XForm xf, b2Vec2 p)
    {
        return false;
    }

    public virtual bool TestSegment(
        b2XForm xf,
        Fix[] lambda,
        b2Vec2 normal,
        b2Segment segment,
        Fix maxLambda
    )
    {
        return false;
    }

    public virtual void ComputeAABB(b2AABB aabb, b2XForm xf) { }

    public virtual void ComputeSweptAABB(b2AABB aabb, b2XForm xf1, b2XForm xf2) { }

    public virtual void ComputeMass(b2MassData massData) { }

    public Fix GetSweepRadius()
    {
        return m_sweepRadius;
    }

    public Fix GetFriction()
    {
        return m_friction;
    }

    public Fix GetRestitution()
    {
        return m_restitution;
    }

    public static b2Shape Create(b2ShapeDef def, object? allocator)
    {
        switch (def.type)
        {
            case e_circleShape:
            {
                return new b2CircleShape(def);
            }

            case e_polygonShape:
            {
                return new b2PolygonShape(def);
            }

            default:

                return null;
        }
    }

    public static void Destroy(b2Shape shape, object? allocator) { }

    public b2Shape(b2ShapeDef def)
    {
        m_userData = def.userData;
        m_friction = def.friction;
        m_restitution = def.restitution;
        m_density = def.density;
        m_body = null;
        m_sweepRadius = 0.0;

        m_next = null;

        m_proxyId = b2Pair.b2_nullProxy;

        m_filter = def.filter.Copy();

        m_isSensor = def.isSensor;
    }

    private readonly b2AABB proxyAabb = new();

    public void CreateProxy(b2BroadPhase broadPhase, b2XForm transform)
    {
        ComputeAABB(proxyAabb, transform);
        m_proxyId = broadPhase.InRange(proxyAabb)
            ? broadPhase.CreateProxy(proxyAabb, this)
            : b2Pair.b2_nullProxy;
    }

    public void DestroyProxy(b2BroadPhase broadPhase)
    {
        if (m_proxyId != b2Pair.b2_nullProxy)
        {
            broadPhase.DestroyProxy(m_proxyId);
            m_proxyId = b2Pair.b2_nullProxy;
        }
    }

    public bool Synchronize(b2BroadPhase broadPhase, b2XForm transform1, b2XForm transform2)
    {
        if (m_proxyId == b2Pair.b2_nullProxy)
            return false;

        ComputeSweptAABB(proxyAabb, transform1, transform2);
        if (!broadPhase.InRange(proxyAabb))
            return false;
        broadPhase.MoveProxy(m_proxyId, proxyAabb);
        return true;
    }

    public void RefilterProxy(b2BroadPhase broadPhase, b2XForm transform)
    {
        if (m_proxyId == b2Pair.b2_nullProxy)
            return;

        broadPhase.DestroyProxy(m_proxyId);
        CreateProxy(broadPhase, transform);
    }

    public virtual void UpdateSweepRadius(b2Vec2 center) { }

    public int m_type;
    public b2Shape m_next;
    public b2Body m_body;

    public Fix m_sweepRadius;

    public Fix m_density;
    public Fix m_friction;
    public Fix m_restitution;

    public uint m_proxyId;
    public b2FilterData m_filter;

    public bool m_isSensor;

    public object? m_userData;

    public const int e_unknownShape = -1;
    public const int e_circleShape = 0;
    public const int e_polygonShape = 1;
    public const int e_shapeTypeCount = 2;
}
