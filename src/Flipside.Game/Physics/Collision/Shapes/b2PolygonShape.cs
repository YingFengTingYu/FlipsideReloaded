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

public class b2PolygonShape : b2Shape, IB2SupportMap
{
    public override bool TestPoint(b2XForm xf, b2Vec2 p)
    {
        b2Vec2 tVec;
        b2Mat22 tMat;
        Fix tX;
        Fix tY;
        Fix pLocalX;
        Fix pLocalY;
        int i;
        Fix dot;

        tMat = xf.R;
        tX = p.x - xf.position.x;
        tY = p.y - xf.position.y;
        pLocalX = (tX * tMat.col1.x + tY * tMat.col1.y);
        pLocalY = (tX * tMat.col2.x + tY * tMat.col2.y);

        for (i = 0; i < m_vertexCount; ++i)
        {
            tVec = m_vertices[i];
            tX = pLocalX - tVec.x;
            tY = pLocalY - tVec.y;
            tVec = m_normals[i];
            dot = (tVec.x * tX + tVec.y * tY);
            if (dot > 0.0)
            {
                return false;
            }
        }

        return true;
    }

    public override bool TestSegment(
        b2XForm xf,
        Fix[] lambda,
        b2Vec2 normal,
        b2Segment segment,
        Fix maxLambda
    )
    {
        Fix lower;
        Fix upper;
        Fix tX;
        Fix tY;
        b2Mat22 tMat;
        b2Vec2 tVec;
        Fix p1X;
        Fix p1Y;
        Fix p2X;
        Fix p2Y;
        Fix dX;
        Fix dY;
        int index;
        int i;
        Fix numerator;
        Fix denominator;

        lower = 0.0;
        upper = maxLambda;

        tX = segment.p1.x - xf.position.x;
        tY = segment.p1.y - xf.position.y;
        tMat = xf.R;
        p1X = (tX * tMat.col1.x + tY * tMat.col1.y);
        p1Y = (tX * tMat.col2.x + tY * tMat.col2.y);

        tX = segment.p2.x - xf.position.x;
        tY = segment.p2.y - xf.position.y;
        tMat = xf.R;
        p2X = (tX * tMat.col1.x + tY * tMat.col1.y);
        p2Y = (tX * tMat.col2.x + tY * tMat.col2.y);

        dX = p2X - p1X;
        dY = p2Y - p1Y;
        index = -1;

        for (i = 0; i < m_vertexCount; ++i)
        {
            tVec = m_vertices[i];
            tX = tVec.x - p1X;
            tY = tVec.y - p1Y;
            tVec = m_normals[i];
            numerator = (tVec.x * tX + tVec.y * tY);

            denominator = (tVec.x * dX + tVec.y * dY);

            if (denominator < 0.0 && numerator < lower * denominator)
            {
                lower = numerator / denominator;
                index = i;
            }
            else if (denominator > 0.0 && numerator < upper * denominator)
            {
                upper = numerator / denominator;
            }

            if (upper < lower)
            {
                return false;
            }
        }

        if (index >= 0)
        {
            lambda[0] = lower;

            tMat = xf.R;
            tVec = m_normals[index];
            normal.x = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
            normal.y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);
            return true;
        }

        return false;
    }

    private readonly b2Mat22 computeMatrix = new b2Mat22();

    public override void ComputeAABB(b2AABB aabb, b2XForm xf)
    {
        b2Mat22 tMat;
        b2Vec2 tVec;
        b2Mat22 R;
        b2Mat22 absR;
        Fix hX;
        Fix hY;
        Fix positionX;
        Fix positionY;

        R = computeMatrix;

        tMat = xf.R;
        tVec = m_obb.R.col1;

        R.col1.x = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        R.col1.y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        tVec = m_obb.R.col2;

        R.col2.x = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        R.col2.y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        R.Abs();
        absR = R;

        tVec = m_obb.extents;
        hX = (absR.col1.x * tVec.x + absR.col2.x * tVec.y);
        hY = (absR.col1.y * tVec.x + absR.col2.y * tVec.y);

        tMat = xf.R;
        tVec = m_obb.center;
        positionX = xf.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        positionY = xf.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        aabb.lowerBound.Set(positionX - hX, positionY - hY);

        aabb.upperBound.Set(positionX + hX, positionY + hY);
    }

    private readonly b2AABB sweptAabb1 = new b2AABB();
    private readonly b2AABB sweptAabb2 = new b2AABB();

    public override void ComputeSweptAABB(b2AABB aabb, b2XForm transform1, b2XForm transform2)
    {
        b2AABB aabb1;
        b2AABB aabb2;

        aabb1 = sweptAabb1;
        aabb2 = sweptAabb2;
        ComputeAABB(aabb1, transform1);
        ComputeAABB(aabb2, transform2);

        aabb.lowerBound.Set(
            (aabb1.lowerBound.x < aabb2.lowerBound.x ? aabb1.lowerBound.x : aabb2.lowerBound.x),
            (aabb1.lowerBound.y < aabb2.lowerBound.y ? aabb1.lowerBound.y : aabb2.lowerBound.y)
        );

        aabb.upperBound.Set(
            (aabb1.upperBound.x > aabb2.upperBound.x ? aabb1.upperBound.x : aabb2.upperBound.x),
            (aabb1.upperBound.y > aabb2.upperBound.y ? aabb1.upperBound.y : aabb2.upperBound.y)
        );
    }

    public override void ComputeMass(b2MassData massData)
    {
        Fix centerX;
        Fix centerY;
        Fix area;
        Fix I;
        Fix p1X;
        Fix p1Y;
        Fix k_inv3;
        int i;
        b2Vec2 p2;
        b2Vec2 p3;
        Fix e1X;
        Fix e1Y;
        Fix e2X;
        Fix e2Y;
        Fix D;
        Fix triangleArea;
        Fix px;
        Fix py;
        Fix ex1;
        Fix ey1;
        Fix ex2;
        Fix ey2;
        Fix intx2;
        Fix inty2;

        centerX = 0.0;
        centerY = 0.0;
        area = 0.0;
        I = 0.0;

        p1X = 0.0;
        p1Y = 0.0;

        k_inv3 = 1.0 / 3.0;

        for (i = 0; i < m_vertexCount; ++i)
        {
            p2 = m_vertices[i];

            p3 = i + 1 < m_vertexCount ? m_vertices[(int)(i + 1)] : m_vertices[0];

            e1X = p2.x - p1X;
            e1Y = p2.y - p1Y;

            e2X = p3.x - p1X;
            e2Y = p3.y - p1Y;

            D = e1X * e2Y - e1Y * e2X;

            triangleArea = 0.5 * D;
            area += triangleArea;

            centerX += triangleArea * k_inv3 * (p1X + p2.x + p3.x);
            centerY += triangleArea * k_inv3 * (p1Y + p2.y + p3.y);

            px = p1X;
            py = p1Y;

            ex1 = e1X;
            ey1 = e1Y;

            ex2 = e2X;
            ey2 = e2Y;

            intx2 =
                k_inv3 * (0.25 * (ex1 * ex1 + ex2 * ex1 + ex2 * ex2) + (px * ex1 + px * ex2))
                + 0.5 * px * px;

            inty2 =
                k_inv3 * (0.25 * (ey1 * ey1 + ey2 * ey1 + ey2 * ey2) + (py * ey1 + py * ey2))
                + 0.5 * py * py;

            I += D * (intx2 + inty2);
        }

        massData.mass = m_density * area;

        centerX *= 1.0 / area;
        centerY *= 1.0 / area;

        massData.center.Set(centerX, centerY);

        massData.I = m_density * I;
    }

    public b2OBB GetOBB()
    {
        return m_obb;
    }

    public b2Vec2 GetCentroid()
    {
        return m_centroid;
    }

    public int GetVertexCount()
    {
        return m_vertexCount;
    }

    public b2Vec2[] GetVertices()
    {
        return m_vertices;
    }

    public b2Vec2[] GetCoreVertices()
    {
        return m_coreVertices;
    }

    public b2Vec2[] GetNormals()
    {
        return m_normals;
    }

    public b2Vec2 GetFirstVertex(b2XForm xf)
    {
        var result = new b2Vec2();
        GetFirstVertex(xf, result);
        return result;
    }

    internal void GetFirstVertex(b2XForm xf, b2Vec2 destination)
    {
        destination.SetV(m_coreVertices[0]);
        destination.MulM(xf.R);
        destination.Add(xf.position);
    }

    public b2Vec2 Centroid(b2XForm xf)
    {
        return b2Math.b2MulX(xf, m_centroid);
    }

    public b2Vec2 Support(b2XForm xf, Fix dX, Fix dY)
    {
        var destination = new b2Vec2();
        Support(xf, dX, dY, destination);
        return destination;
    }

    public void Support(b2XForm xf, Fix dX, Fix dY, b2Vec2 destination)
    {
        b2Vec2 tVec;
        b2Mat22 tMat;
        Fix dLocalX;
        Fix dLocalY;
        int bestIndex;
        Fix bestValue;
        int i;
        Fix value;

        tMat = xf.R;
        dLocalX = (dX * tMat.col1.x + dY * tMat.col1.y);
        dLocalY = (dX * tMat.col2.x + dY * tMat.col2.y);

        bestIndex = 0;

        tVec = m_coreVertices[0];
        bestValue = (tVec.x * dLocalX + tVec.y * dLocalY);
        for (i = 1; i < m_vertexCount; ++i)
        {
            tVec = m_coreVertices[i];
            value = (tVec.x * dLocalX + tVec.y * dLocalY);
            if (value > bestValue)
            {
                bestIndex = i;
                bestValue = value;
            }
        }

        tMat = xf.R;
        tVec = m_coreVertices[bestIndex];
        destination.x = xf.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        destination.y = xf.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);
    }

    public b2PolygonShape(b2ShapeDef def)
        : base(def)
    {
        b2PolygonDef poly;
        int i;
        int i1;
        int i2;
        Fix edgeX;
        Fix edgeY;
        Fix len;
        Fix n1X;
        Fix n1Y;
        Fix n2X;
        Fix n2Y;
        Fix vX;
        Fix vY;
        Fix dX;
        Fix dY;
        Fix det;

        m_type = e_polygonShape;
        poly = (b2PolygonDef)def;

        m_vertexCount = poly.vertexCount;
        m_vertices = new b2Vec2[m_vertexCount];
        m_normals = new b2Vec2[m_vertexCount];
        m_coreVertices = new b2Vec2[m_vertexCount];

        for (i = 0; i < m_vertexCount; ++i)
        {
            m_vertices[i] = poly.vertices[i].Copy();
        }

        for (i = 0; i < m_vertexCount; ++i)
        {
            i1 = i;
            i2 = i + 1 < m_vertexCount ? i + 1 : 0;

            edgeX = m_vertices[i2].x - m_vertices[i1].x;
            edgeY = m_vertices[i2].y - m_vertices[i1].y;

            len = FixMath.Sqrt(edgeX * edgeX + edgeY * edgeY);

            m_normals[i] = new b2Vec2(edgeY / len, -edgeX / len);
        }

        m_centroid = ComputeCentroid(poly.vertices, poly.vertexCount);

        ComputeOBB(m_obb, m_vertices, m_vertexCount);

        for (i = 0; i < m_vertexCount; ++i)
        {
            i1 = i - 1 >= 0 ? i - 1 : m_vertexCount - 1;
            i2 = i;

            n1X = m_normals[i1].x;
            n1Y = m_normals[i1].y;

            n2X = m_normals[i2].x;
            n2Y = m_normals[i2].y;

            vX = m_vertices[i].x - m_centroid.x;
            vY = m_vertices[i].y - m_centroid.y;

            dX = (n1X * vX + n1Y * vY) - b2Settings.b2_toiSlop;
            dY = (n2X * vX + n2Y * vY) - b2Settings.b2_toiSlop;

            det = 1.0 / (n1X * n2Y - n1Y * n2X);

            m_coreVertices[i] = new b2Vec2(
                det * (n2Y * dX - n1Y * dY) + m_centroid.x,
                det * (n1X * dY - n2X * dX) + m_centroid.y
            );
        }
    }

    public override void UpdateSweepRadius(b2Vec2 center)
    {
        b2Vec2 tVec;
        int i;
        Fix dX;
        Fix dY;

        m_sweepRadius = 0.0;
        for (i = 0; i < m_vertexCount; ++i)
        {
            tVec = m_coreVertices[i];
            dX = tVec.x - center.x;
            dY = tVec.y - center.y;
            dX = FixMath.Sqrt(dX * dX + dY * dY);

            if (dX > m_sweepRadius)
                m_sweepRadius = dX;
        }
    }

    public b2Vec2 m_centroid;

    public b2OBB m_obb = new b2OBB();

    public b2Vec2[] m_vertices;
    public b2Vec2[] m_normals;
    public b2Vec2[] m_coreVertices;

    public int m_vertexCount;

    public static b2Vec2 ComputeCentroid(b2Vec2[] vs, int count)
    {
        b2Vec2 c;
        Fix area;
        Fix p1X;
        Fix p1Y;
        Fix inv3;
        int i;
        b2Vec2 p2;
        b2Vec2 p3;
        Fix e1X;
        Fix e1Y;
        Fix e2X;
        Fix e2Y;
        Fix D;
        Fix triangleArea;

        c = new b2Vec2();
        area = 0.0;

        p1X = 0.0;
        p1Y = 0.0;

        inv3 = 1.0 / 3.0;

        for (i = 0; i < count; ++i)
        {
            p2 = vs[i];

            p3 = i + 1 < count ? vs[(int)(i + 1)] : vs[0];

            e1X = p2.x - p1X;
            e1Y = p2.y - p1Y;

            e2X = p3.x - p1X;
            e2Y = p3.y - p1Y;

            D = (e1X * e2Y - e1Y * e2X);

            triangleArea = 0.5 * D;
            area += triangleArea;

            c.x += triangleArea * inv3 * (p1X + p2.x + p3.x);
            c.y += triangleArea * inv3 * (p1Y + p2.y + p3.y);
        }

        c.x *= 1.0 / area;
        c.y *= 1.0 / area;
        return c;
    }

    public static void ComputeOBB(b2OBB obb, b2Vec2[] vs, int count)
    {
        int i;
        Fix minArea;
        b2Vec2 root;
        Fix uxX;
        Fix uxY;
        Fix length;
        Fix uyX;
        Fix uyY;
        Fix lowerX;
        Fix lowerY;
        Fix upperX;
        Fix upperY;
        int j;
        Fix dX;
        Fix dY;
        Fix rX;
        Fix rY;
        Fix area;
        Fix centerX;
        Fix centerY;
        b2Mat22 tMat;

        minArea = Fix.MaxValue;

        for (i = 1; i <= count; ++i)
        {
            root = vs[i - 1];
            var next = vs[i == count ? 0 : i];

            uxX = next.x - root.x;
            uxY = next.y - root.y;

            length = FixMath.Sqrt(uxX * uxX + uxY * uxY);
            uxX /= length;
            uxY /= length;

            uyX = -uxY;
            uyY = uxX;

            lowerX = Fix.MaxValue;
            lowerY = Fix.MaxValue;

            upperX = -Fix.MaxValue;
            upperY = -Fix.MaxValue;

            for (j = 0; j < count; ++j)
            {
                dX = vs[j].x - root.x;
                dY = vs[j].y - root.y;

                rX = (uxX * dX + uxY * dY);

                rY = (uyX * dX + uyY * dY);

                if (rX < lowerX)
                    lowerX = rX;
                if (rY < lowerY)
                    lowerY = rY;

                if (rX > upperX)
                    upperX = rX;
                if (rY > upperY)
                    upperY = rY;
            }

            area = (upperX - lowerX) * (upperY - lowerY);
            if (area < 0.95 * minArea)
            {
                minArea = area;

                obb.R.col1.x = uxX;
                obb.R.col1.y = uxY;

                obb.R.col2.x = uyX;
                obb.R.col2.y = uyY;

                centerX = 0.5 * (lowerX + upperX);
                centerY = 0.5 * (lowerY + upperY);

                tMat = obb.R;
                obb.center.x = root.x + (tMat.col1.x * centerX + tMat.col2.x * centerY);
                obb.center.y = root.y + (tMat.col1.y * centerX + tMat.col2.y * centerY);

                obb.extents.x = 0.5 * (upperX - lowerX);
                obb.extents.y = 0.5 * (upperY - lowerY);
            }
        }
    }
}
