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

public class b2PolygonDef : b2ShapeDef
{
    public b2PolygonDef()
    {
        int i;

        type = b2Shape.e_polygonShape;
        vertexCount = 0;

        for (i = 0; i < vertices.Length; i++)
        {
            vertices[i] = new b2Vec2();
        }
    }

    public void SetAsBox(Fix hx, Fix hy)
    {
        vertexCount = 4;
        vertices[0].Set(-hx, -hy);
        vertices[1].Set(hx, -hy);
        vertices[2].Set(hx, hy);
        vertices[3].Set(-hx, hy);
    }

    private readonly b2Mat22 s_mat = new b2Mat22();

    public void SetAsOrientedBox(Fix hx, Fix hy, b2Vec2? center = null, Fix angle = default)
    {
        b2Vec2 xfPosition;
        b2Mat22 xfR;
        int i;

        {
            vertexCount = 4;
            vertices[0].Set(-hx, -hy);
            vertices[1].Set(hx, -hy);
            vertices[2].Set(hx, hy);
            vertices[3].Set(-hx, hy);
        }

        if (center is not null)
        {
            xfPosition = center;

            xfR = s_mat;
            xfR.Set(angle);

            for (i = 0; i < vertexCount; ++i)
            {
                center = vertices[i];
                hx = xfPosition.x + (xfR.col1.x * center.x + xfR.col2.x * center.y);
                center.y = xfPosition.y + (xfR.col1.y * center.x + xfR.col2.y * center.y);
                center.x = hx;
            }
        }
    }

    // A caller supplying more vertices can replace this default buffer.
    public b2Vec2[] vertices = new b2Vec2[b2Settings.b2_maxPolygonVertices];

    public int vertexCount;
}
