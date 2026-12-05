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

public class b2CircleShape : b2Shape
{
    public override bool TestPoint(b2XForm transform, b2Vec2 p)
    {
        b2Mat22 tMat;
        Fix dX;
        Fix dY;

        tMat = transform.R;
        dX =
            transform.position.x
            + (tMat.col1.x * m_localPosition.x + tMat.col2.x * m_localPosition.y);
        dY =
            transform.position.y
            + (tMat.col1.y * m_localPosition.x + tMat.col2.y * m_localPosition.y);

        dX = p.x - dX;
        dY = p.y - dY;

        return (dX * dX + dY * dY) <= m_radius * m_radius;
    }

    public override bool TestSegment(
        b2XForm transform,
        Fix[] lambda,
        b2Vec2 normal,
        b2Segment segment,
        Fix maxLambda
    )
    {
        b2Mat22 tMat;
        Fix positionX;
        Fix positionY;
        Fix sX;
        Fix sY;
        Fix b;
        Fix rX;
        Fix rY;
        Fix c;
        Fix rr;
        Fix sigma;
        Fix a;

        tMat = transform.R;
        positionX =
            transform.position.x
            + (tMat.col1.x * m_localPosition.x + tMat.col2.x * m_localPosition.y);
        positionY =
            transform.position.y
            + (tMat.col1.y * m_localPosition.x + tMat.col2.y * m_localPosition.y);

        sX = segment.p1.x - positionX;
        sY = segment.p1.y - positionY;

        b = (sX * sX + sY * sY) - m_radius * m_radius;

        if (b < 0.0)
        {
            return false;
        }

        rX = segment.p2.x - segment.p1.x;
        rY = segment.p2.y - segment.p1.y;

        c = (sX * rX + sY * rY);

        rr = (rX * rX + rY * rY);
        sigma = c * c - rr * b;

        if (sigma < 0.0 || rr < Fix.Epsilon)
        {
            return false;
        }

        a = -(c + FixMath.Sqrt(sigma));

        if (0.0 <= a && a <= maxLambda * rr)
        {
            a /= rr;

            lambda[0] = a;

            normal.x = sX + a * rX;
            normal.y = sY + a * rY;
            normal.Normalize();
            return true;
        }

        return false;
    }

    public override void ComputeAABB(b2AABB aabb, b2XForm transform)
    {
        b2Mat22 tMat;
        Fix pX;
        Fix pY;

        tMat = transform.R;
        pX =
            transform.position.x
            + (tMat.col1.x * m_localPosition.x + tMat.col2.x * m_localPosition.y);
        pY =
            transform.position.y
            + (tMat.col1.y * m_localPosition.x + tMat.col2.y * m_localPosition.y);
        aabb.lowerBound.Set(pX - m_radius, pY - m_radius);
        aabb.upperBound.Set(pX + m_radius, pY + m_radius);
    }

    public override void ComputeSweptAABB(b2AABB aabb, b2XForm transform1, b2XForm transform2)
    {
        b2Mat22 tMat;
        Fix p1X;
        Fix p1Y;
        Fix p2X;
        Fix p2Y;

        tMat = transform1.R;
        p1X =
            transform1.position.x
            + (tMat.col1.x * m_localPosition.x + tMat.col2.x * m_localPosition.y);
        p1Y =
            transform1.position.y
            + (tMat.col1.y * m_localPosition.x + tMat.col2.y * m_localPosition.y);

        tMat = transform2.R;
        p2X =
            transform2.position.x
            + (tMat.col1.x * m_localPosition.x + tMat.col2.x * m_localPosition.y);
        p2Y =
            transform2.position.y
            + (tMat.col1.y * m_localPosition.x + tMat.col2.y * m_localPosition.y);

        aabb.lowerBound.Set((p1X < p2X ? p1X : p2X) - m_radius, (p1Y < p2Y ? p1Y : p2Y) - m_radius);

        aabb.upperBound.Set((p1X > p2X ? p1X : p2X) + m_radius, (p1Y > p2Y ? p1Y : p2Y) + m_radius);
    }

    public override void ComputeMass(b2MassData massData)
    {
        massData.mass = m_density * b2Settings.b2_pi * m_radius * m_radius;
        massData.center.SetV(m_localPosition);

        massData.I =
            massData.mass
            * (
                0.5 * m_radius * m_radius
                + (m_localPosition.x * m_localPosition.x + m_localPosition.y * m_localPosition.y)
            );
    }

    public b2Vec2 GetLocalPosition()
    {
        return m_localPosition;
    }

    public Fix GetRadius()
    {
        return m_radius;
    }

    public b2CircleShape(b2ShapeDef def)
        : base(def)
    {
        var circleDef = (b2CircleDef)def;

        m_type = e_circleShape;
        m_localPosition.SetV(circleDef.localPosition);
        m_radius = circleDef.radius;
    }

    public override void UpdateSweepRadius(b2Vec2 center)
    {
        Fix dX;
        Fix dY;

        dX = m_localPosition.x - center.x;
        dY = m_localPosition.y - center.y;
        dX = FixMath.Sqrt(dX * dX + dY * dY);

        m_sweepRadius = dX + m_radius - b2Settings.b2_toiSlop;
    }

    public b2Vec2 m_localPosition = new b2Vec2();
    public Fix m_radius;
}
