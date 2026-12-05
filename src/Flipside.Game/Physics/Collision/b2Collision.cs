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

public class b2Collision
{
    public const int b2_nullFeature = 0xff;

    public static int ClipSegmentToLine(
        ClipVertex[] vOut,
        ClipVertex[] vIn,
        b2Vec2 normal,
        Fix offset
    )
    {
        ClipVertex cv;
        int numOut;
        b2Vec2 vIn0;
        b2Vec2 vIn1;
        Fix distance0;
        Fix distance1;
        Fix interp;
        b2Vec2 tVec;
        ClipVertex cv2;

        numOut = 0;

        cv = vIn[0];
        vIn0 = cv.v;
        cv = vIn[1];
        vIn1 = cv.v;

        distance0 = b2Math.b2Dot(normal, vIn0) - offset;
        distance1 = b2Math.b2Dot(normal, vIn1) - offset;

        if (distance0 <= 0.0)
            vOut[numOut++] = vIn[0];
        if (distance1 <= 0.0)
            vOut[numOut++] = vIn[1];

        if (distance0 * distance1 < 0.0)
        {
            interp = distance0 / (distance0 - distance1);

            cv = vOut[numOut];
            tVec = cv.v;
            tVec.x = vIn0.x + interp * (vIn1.x - vIn0.x);
            tVec.y = vIn0.y + interp * (vIn1.y - vIn0.y);
            cv = vOut[numOut];
            if (distance0 > 0.0)
            {
                cv2 = vIn[0];
                cv.id = cv2.id;
            }
            else
            {
                cv2 = vIn[1];
                cv.id = cv2.id;
            }
            ++numOut;
        }

        return numOut;
    }

    public static Fix EdgeSeparation(
        b2PolygonShape poly1,
        b2XForm xf1,
        int edge1,
        b2PolygonShape poly2,
        b2XForm xf2
    )
    {
        int count1;
        b2Vec2[] vertices1;
        b2Vec2[] normals1;
        int count2;
        b2Vec2[] vertices2;
        b2Mat22 tMat;
        b2Vec2 tVec;
        Fix normal1WorldX;
        Fix normal1WorldY;
        Fix normal1X;
        Fix normal1Y;
        int index;
        Fix minDot;
        int i;
        Fix dot;
        Fix v1X;
        Fix v1Y;
        Fix v2X;
        Fix v2Y;
        Fix separation;

        count1 = poly1.m_vertexCount;
        vertices1 = poly1.m_vertices;
        normals1 = poly1.m_normals;

        count2 = poly2.m_vertexCount;
        vertices2 = poly2.m_vertices;

        tMat = xf1.R;
        tVec = normals1[edge1];
        normal1WorldX = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        normal1WorldY = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        tMat = xf2.R;
        normal1X = (tMat.col1.x * normal1WorldX + tMat.col1.y * normal1WorldY);
        normal1Y = (tMat.col2.x * normal1WorldX + tMat.col2.y * normal1WorldY);

        index = 0;
        minDot = Fix.MaxValue;
        for (i = 0; i < count2; ++i)
        {
            tVec = vertices2[i];
            dot = tVec.x * normal1X + tVec.y * normal1Y;
            if (dot < minDot)
            {
                minDot = dot;
                index = i;
            }
        }

        tVec = vertices1[edge1];
        tMat = xf1.R;
        v1X = xf1.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        v1Y = xf1.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        tVec = vertices2[index];
        tMat = xf2.R;
        v2X = xf2.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        v2Y = xf2.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        v2X -= v1X;
        v2Y -= v1Y;

        separation = v2X * normal1WorldX + v2Y * normal1WorldY;
        return separation;
    }

    public static Fix FindMaxSeparation(
        int[] edgeIndex,
        b2PolygonShape poly1,
        b2XForm xf1,
        b2PolygonShape poly2,
        b2XForm xf2
    )
    {
        int count1;
        b2Vec2[] normals1;
        b2Vec2 tVec;
        b2Mat22 tMat;
        Fix dX;
        Fix dY;
        Fix dLocal1X;
        Fix dLocal1Y;
        int edge;
        Fix maxDot;
        int i;
        Fix dot;
        Fix s;
        int prevEdge;
        Fix sPrev;
        int nextEdge;
        Fix sNext;
        int bestEdge;
        Fix bestSeparation;
        int increment;

        count1 = poly1.m_vertexCount;
        normals1 = poly1.m_normals;

        tMat = xf2.R;
        tVec = poly2.m_centroid;
        dX = xf2.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        dY = xf2.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);
        tMat = xf1.R;
        tVec = poly1.m_centroid;
        dX -= xf1.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        dY -= xf1.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        dLocal1X = (dX * xf1.R.col1.x + dY * xf1.R.col1.y);
        dLocal1Y = (dX * xf1.R.col2.x + dY * xf1.R.col2.y);

        edge = 0;
        maxDot = -Fix.MaxValue;
        for (i = 0; i < count1; ++i)
        {
            tVec = normals1[i];
            dot = (tVec.x * dLocal1X + tVec.y * dLocal1Y);
            if (dot > maxDot)
            {
                maxDot = dot;
                edge = i;
            }
        }

        s = EdgeSeparation(poly1, xf1, edge, poly2, xf2);
        if (s > 0.0)
        {
            return s;
        }

        prevEdge = edge - 1 >= 0 ? edge - 1 : count1 - 1;
        sPrev = EdgeSeparation(poly1, xf1, prevEdge, poly2, xf2);
        if (sPrev > 0.0)
        {
            return sPrev;
        }

        nextEdge = edge + 1 < count1 ? edge + 1 : 0;
        sNext = EdgeSeparation(poly1, xf1, nextEdge, poly2, xf2);
        if (sNext > 0.0)
        {
            return sNext;
        }

        if (sPrev > s && sPrev > sNext)
        {
            increment = -1;
            bestEdge = prevEdge;
            bestSeparation = sPrev;
        }
        else if (sNext > s)
        {
            increment = 1;
            bestEdge = nextEdge;
            bestSeparation = sNext;
        }
        else
        {
            edgeIndex[0] = edge;
            return s;
        }

        while (true)
        {
            if (increment == -1)
                edge = bestEdge - 1 >= 0 ? bestEdge - 1 : count1 - 1;
            else
                edge = bestEdge + 1 < count1 ? bestEdge + 1 : 0;

            s = EdgeSeparation(poly1, xf1, edge, poly2, xf2);
            if (s > 0.0)
            {
                return s;
            }

            if (s > bestSeparation)
            {
                bestEdge = edge;
                bestSeparation = s;
            }
            else
            {
                break;
            }
        }

        edgeIndex[0] = bestEdge;
        return bestSeparation;
    }

    public static void FindIncidentEdge(
        ClipVertex[] c,
        b2PolygonShape poly1,
        b2XForm xf1,
        int edge1,
        b2PolygonShape poly2,
        b2XForm xf2
    )
    {
        int count1;
        b2Vec2[] normals1;
        int count2;
        b2Vec2[] vertices2;
        b2Vec2[] normals2;
        b2Mat22 tMat;
        b2Vec2 tVec;
        Fix normal1X;
        Fix normal1Y;
        Fix tX;
        int index;
        Fix minDot;
        int i;
        Fix dot;
        ClipVertex tClip;
        int i1;
        int i2;

        count1 = poly1.m_vertexCount;
        normals1 = poly1.m_normals;

        count2 = poly2.m_vertexCount;
        vertices2 = poly2.m_vertices;
        normals2 = poly2.m_normals;

        tMat = xf1.R;
        tVec = normals1[edge1];
        normal1X = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        normal1Y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);
        tMat = xf2.R;
        tX = (tMat.col1.x * normal1X + tMat.col1.y * normal1Y);
        normal1Y = (tMat.col2.x * normal1X + tMat.col2.y * normal1Y);
        normal1X = tX;

        index = 0;
        minDot = Fix.MaxValue;
        for (i = 0; i < count2; ++i)
        {
            tVec = normals2[i];
            dot = (normal1X * tVec.x + normal1Y * tVec.y);
            if (dot < minDot)
            {
                minDot = dot;
                index = i;
            }
        }

        i1 = index;
        i2 = i1 + 1 < count2 ? i1 + 1 : 0;

        tClip = c[0];

        tVec = vertices2[i1];
        tMat = xf2.R;
        tClip.v.x = xf2.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        tClip.v.y = xf2.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        tClip.id.features.referenceEdge = edge1;
        tClip.id.features.incidentEdge = i1;
        tClip.id.features.incidentVertex = 0;

        tClip = c[1];

        tVec = vertices2[i2];
        tMat = xf2.R;
        tClip.v.x = xf2.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        tClip.v.y = xf2.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        tClip.id.features.referenceEdge = edge1;
        tClip.id.features.incidentEdge = i2;
        tClip.id.features.incidentVertex = 1;
    }

    public static void b2CollidePolygons(
        b2Manifold manifold,
        b2PolygonShape polyA,
        b2XForm xfA,
        b2PolygonShape polyB,
        b2XForm xfB
    )
    {
        ClipVertex cv;
        int edgeA;
        int[] edgeAO;
        Fix separationA;
        int edgeB;
        int[] edgeBO;
        Fix separationB;
        b2PolygonShape poly1;
        b2PolygonShape poly2;
        b2XForm xf1;
        b2XForm xf2;
        int edge1;
        int flip;
        Fix k_relativeTol;
        Fix k_absoluteTol;
        ClipVertex[] incidentEdge;
        int count1;
        b2Vec2[] vertices1;
        b2Vec2 tVec;
        b2Vec2 v11;
        b2Vec2 v12;
        b2Vec2 dv;
        b2Vec2 sideNormal;
        b2Vec2 frontNormal;
        Fix frontOffset;
        Fix sideOffset1;
        Fix sideOffset2;
        ClipVertex[] clipPoints1;
        ClipVertex[] clipPoints2;
        int np;
        int pointCount;
        int i;
        Fix separation;
        b2ManifoldPoint cp;

        manifold.pointCount = 0;

        edgeA = 0;
        edgeAO = [edgeA];
        separationA = FindMaxSeparation(edgeAO, polyA, xfA, polyB, xfB);
        edgeA = edgeAO[0];
        if (separationA > 0.0)
            return;

        edgeB = 0;
        edgeBO = [edgeB];
        separationB = FindMaxSeparation(edgeBO, polyB, xfB, polyA, xfA);
        edgeB = edgeBO[0];
        if (separationB > 0.0)
            return;

        xf1 = new b2XForm();
        xf2 = new b2XForm();
        k_relativeTol = 0.98;
        k_absoluteTol = 0.001;

        if (separationB > k_relativeTol * separationA + k_absoluteTol)
        {
            poly1 = polyB;
            poly2 = polyA;
            xf1.Set(xfB);
            xf2.Set(xfA);
            edge1 = edgeB;
            flip = 1;
        }
        else
        {
            poly1 = polyA;
            poly2 = polyB;
            xf1.Set(xfA);
            xf2.Set(xfB);
            edge1 = edgeA;
            flip = 0;
        }

        incidentEdge = [new ClipVertex(), new ClipVertex()];
        FindIncidentEdge(incidentEdge, poly1, xf1, edge1, poly2, xf2);

        count1 = poly1.m_vertexCount;
        vertices1 = poly1.m_vertices;

        tVec = vertices1[edge1];
        v11 = tVec.Copy();
        if (edge1 + 1 < count1)
        {
            tVec = vertices1[(int)(edge1 + 1)];
            v12 = tVec.Copy();
        }
        else
        {
            tVec = vertices1[0];
            v12 = tVec.Copy();
        }

        dv = b2Math.SubtractVV(v12, v11);
        sideNormal = b2Math.b2MulMV(xf1.R, b2Math.SubtractVV(v12, v11));
        sideNormal.Normalize();
        frontNormal = b2Math.b2CrossVF(sideNormal, 1.0);

        v11 = b2Math.b2MulX(xf1, v11);
        v12 = b2Math.b2MulX(xf1, v12);

        frontOffset = b2Math.b2Dot(frontNormal, v11);
        sideOffset1 = -b2Math.b2Dot(sideNormal, v11);
        sideOffset2 = b2Math.b2Dot(sideNormal, v12);

        clipPoints1 = [new ClipVertex(), new ClipVertex()];
        clipPoints2 = [new ClipVertex(), new ClipVertex()];

        np = ClipSegmentToLine(clipPoints1, incidentEdge, sideNormal.Negative(), sideOffset1);

        if (np < 2)
            return;

        np = ClipSegmentToLine(clipPoints2, clipPoints1, sideNormal, sideOffset2);

        if (np < 2)
            return;

        manifold.normal = flip != 0 ? frontNormal.Negative() : frontNormal.Copy();

        pointCount = 0;
        for (i = 0; i < b2Settings.b2_maxManifoldPoints; ++i)
        {
            cv = clipPoints2[i];
            separation = b2Math.b2Dot(frontNormal, cv.v) - frontOffset;

            if (separation <= 0.0)
            {
                cp = manifold.points[pointCount];
                cp.separation = separation;
                cp.localPoint1 = b2Math.b2MulXT(xfA, cv.v);
                cp.localPoint2 = b2Math.b2MulXT(xfB, cv.v);
                cp.id.key = cv.id._key;
                cp.id.features.flip = flip;
                ++pointCount;
            }
        }

        manifold.pointCount = pointCount;
    }

    public static void b2CollideCircles(
        b2Manifold manifold,
        b2CircleShape circle1,
        b2XForm xf1,
        b2CircleShape circle2,
        b2XForm xf2
    )
    {
        b2Mat22 tMat;
        b2Vec2 tVec;
        Fix p1X;
        Fix p1Y;
        Fix p2X;
        Fix p2Y;
        Fix dX;
        Fix dY;
        Fix distSqr;
        Fix r1;
        Fix r2;
        Fix radiusSum;
        Fix separation;
        Fix dist;
        Fix a;
        b2ManifoldPoint tPoint;
        Fix pX;
        Fix pY;
        Fix tX;
        Fix tY;

        manifold.pointCount = 0;

        tMat = xf1.R;
        tVec = circle1.m_localPosition;
        p1X = xf1.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        p1Y = xf1.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        tMat = xf2.R;
        tVec = circle2.m_localPosition;
        p2X = xf2.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        p2Y = xf2.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        dX = p2X - p1X;
        dY = p2Y - p1Y;

        distSqr = dX * dX + dY * dY;
        r1 = circle1.m_radius;
        r2 = circle2.m_radius;
        radiusSum = r1 + r2;
        if (distSqr > radiusSum * radiusSum)
        {
            return;
        }

        if (distSqr < Fix.Epsilon)
        {
            separation = -radiusSum;
            manifold.normal.Set(0.0, 1.0);
        }
        else
        {
            dist = FixMath.Sqrt(distSqr);
            separation = dist - radiusSum;
            a = 1.0 / dist;
            manifold.normal.x = a * dX;
            manifold.normal.y = a * dY;
        }

        manifold.pointCount = 1;
        tPoint = manifold.points[0];
        tPoint.id.key = 0;
        tPoint.separation = separation;

        p1X += r1 * manifold.normal.x;
        p1Y += r1 * manifold.normal.y;
        p2X -= r2 * manifold.normal.x;
        p2Y -= r2 * manifold.normal.y;

        pX = 0.5 * (p1X + p2X);
        pY = 0.5 * (p1Y + p2Y);

        tX = pX - xf1.position.x;
        tY = pY - xf1.position.y;
        tPoint.localPoint1.x = (tX * xf1.R.col1.x + tY * xf1.R.col1.y);
        tPoint.localPoint1.y = (tX * xf1.R.col2.x + tY * xf1.R.col2.y);

        tX = pX - xf2.position.x;
        tY = pY - xf2.position.y;
        tPoint.localPoint2.x = (tX * xf2.R.col1.x + tY * xf2.R.col1.y);
        tPoint.localPoint2.y = (tX * xf2.R.col2.x + tY * xf2.R.col2.y);
    }

    public static void b2CollidePolygonAndCircle(
        b2Manifold manifold,
        b2PolygonShape polygon,
        b2XForm xf1,
        b2CircleShape circle,
        b2XForm xf2
    )
    {
        b2ManifoldPoint tPoint;
        Fix dX;
        Fix dY;
        Fix positionX;
        Fix positionY;
        b2Vec2 tVec;
        b2Mat22 tMat;
        Fix cX;
        Fix cY;
        Fix cLocalX;
        Fix cLocalY;
        Fix dist;
        int normalIndex;
        Fix separation;
        Fix radius;
        int vertexCount;
        b2Vec2[] vertices;
        b2Vec2[] normals;
        int i;
        Fix s;
        int vertIndex1;
        int vertIndex2;
        b2Vec2 tVec2;
        Fix eX;
        Fix eY;
        Fix length;
        Fix u;
        Fix pX;

        manifold.pointCount = 0;

        tMat = xf2.R;
        tVec = circle.m_localPosition;
        cX = xf2.position.x + (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
        cY = xf2.position.y + (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

        dX = cX - xf1.position.x;
        dY = cY - xf1.position.y;
        tMat = xf1.R;
        cLocalX = (dX * tMat.col1.x + dY * tMat.col1.y);
        cLocalY = (dX * tMat.col2.x + dY * tMat.col2.y);

        normalIndex = 0;
        separation = -Fix.MaxValue;
        radius = circle.m_radius;
        vertexCount = polygon.m_vertexCount;
        vertices = polygon.m_vertices;
        normals = polygon.m_normals;

        for (i = 0; i < vertexCount; ++i)
        {
            tVec = vertices[i];
            dX = cLocalX - tVec.x;
            dY = cLocalY - tVec.y;
            tVec = normals[i];
            s = tVec.x * dX + tVec.y * dY;

            if (s > radius)
            {
                return;
            }

            if (s > separation)
            {
                separation = s;
                normalIndex = i;
            }
        }

        if (separation < Fix.Epsilon)
        {
            manifold.pointCount = 1;

            tVec = normals[normalIndex];
            tMat = xf1.R;
            manifold.normal.x = (tMat.col1.x * tVec.x + tMat.col2.x * tVec.y);
            manifold.normal.y = (tMat.col1.y * tVec.x + tMat.col2.y * tVec.y);

            tPoint = manifold.points[0];
            tPoint.id.features.incidentEdge = normalIndex;
            tPoint.id.features.incidentVertex = b2_nullFeature;
            tPoint.id.features.referenceEdge = 0;
            tPoint.id.features.flip = 0;

            positionX = cX - radius * manifold.normal.x;
            positionY = cY - radius * manifold.normal.y;

            dX = positionX - xf1.position.x;
            dY = positionY - xf1.position.y;
            tMat = xf1.R;
            tPoint.localPoint1.x = (dX * tMat.col1.x + dY * tMat.col1.y);
            tPoint.localPoint1.y = (dX * tMat.col2.x + dY * tMat.col2.y);

            dX = positionX - xf2.position.x;
            dY = positionY - xf2.position.y;
            tMat = xf2.R;
            tPoint.localPoint2.x = (dX * tMat.col1.x + dY * tMat.col1.y);
            tPoint.localPoint2.y = (dX * tMat.col2.x + dY * tMat.col2.y);

            tPoint.separation = separation - radius;
            return;
        }

        vertIndex1 = normalIndex;
        vertIndex2 = vertIndex1 + 1 < vertexCount ? vertIndex1 + 1 : 0;
        tVec = vertices[vertIndex1];
        tVec2 = vertices[vertIndex2];

        eX = tVec2.x - tVec.x;
        eY = tVec2.y - tVec.y;

        length = FixMath.Sqrt(eX * eX + eY * eY);
        eX /= length;
        eY /= length;

        dX = cLocalX - tVec.x;
        dY = cLocalY - tVec.y;
        u = dX * eX + dY * eY;

        tPoint = manifold.points[0];

        Fix pY;
        if (u <= 0.0)
        {
            pX = tVec.x;
            pY = tVec.y;
            tPoint.id.features.incidentEdge = b2_nullFeature;
            tPoint.id.features.incidentVertex = vertIndex1;
        }
        else if (u >= length)
        {
            pX = tVec2.x;
            pY = tVec2.y;
            tPoint.id.features.incidentEdge = b2_nullFeature;
            tPoint.id.features.incidentVertex = vertIndex2;
        }
        else
        {
            pX = eX * u + tVec.x;
            pY = eY * u + tVec.y;
            tPoint.id.features.incidentEdge = normalIndex;
            // Distinguish an exterior face from an interior circle for contact warm starting.
            tPoint.id.features.incidentVertex = 0;
        }

        dX = cLocalX - pX;
        dY = cLocalY - pY;

        dist = FixMath.Sqrt(dX * dX + dY * dY);
        dX /= dist;
        dY /= dist;
        if (dist > radius)
        {
            return;
        }

        manifold.pointCount = 1;

        tMat = xf1.R;
        manifold.normal.x = tMat.col1.x * dX + tMat.col2.x * dY;
        manifold.normal.y = tMat.col1.y * dX + tMat.col2.y * dY;

        positionX = cX - radius * manifold.normal.x;
        positionY = cY - radius * manifold.normal.y;

        dX = positionX - xf1.position.x;
        dY = positionY - xf1.position.y;
        tMat = xf1.R;
        tPoint.localPoint1.x = (dX * tMat.col1.x + dY * tMat.col1.y);
        tPoint.localPoint1.y = (dX * tMat.col2.x + dY * tMat.col2.y);

        dX = positionX - xf2.position.x;
        dY = positionY - xf2.position.y;
        tMat = xf2.R;
        tPoint.localPoint2.x = (dX * tMat.col1.x + dY * tMat.col1.y);
        tPoint.localPoint2.y = (dX * tMat.col2.x + dY * tMat.col2.y);
        tPoint.separation = dist - radius;
        tPoint.id.features.referenceEdge = 0;
        tPoint.id.features.flip = 0;
    }

    public static bool b2TestOverlap(b2AABB a, b2AABB b)
    {
        b2Vec2 t1;
        b2Vec2 t2;
        Fix d1X;
        Fix d1Y;
        Fix d2X;
        Fix d2Y;

        t1 = b.lowerBound;
        t2 = a.upperBound;

        d1X = t1.x - t2.x;
        d1Y = t1.y - t2.y;

        t1 = a.lowerBound;
        t2 = b.upperBound;
        d2X = t1.x - t2.x;
        d2Y = t1.y - t2.y;

        if (d1X > 0.0 || d1Y > 0.0)
            return false;

        if (d2X > 0.0 || d2Y > 0.0)
            return false;

        return true;
    }
}
