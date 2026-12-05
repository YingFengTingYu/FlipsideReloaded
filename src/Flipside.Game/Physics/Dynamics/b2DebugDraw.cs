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

public class b2DebugDraw
{
    public b2DebugDraw()
    {
        m_drawFlags = 0;
    }

    public const uint e_shapeBit = 0x0001;

    public const uint e_jointBit = 0x0002;

    public const uint e_coreShapeBit = 0x0004;

    public const uint e_aabbBit = 0x0008;

    public const uint e_obbBit = 0x0010;

    public const uint e_pairBit = 0x0020;

    public const uint e_centerOfMassBit = 0x0040;

    public void SetFlags(uint flags)
    {
        m_drawFlags = flags;
    }

    public uint GetFlags()
    {
        return m_drawFlags;
    }

    public void AppendFlags(uint flags)
    {
        m_drawFlags |= flags;
    }

    public void ClearFlags(uint flags)
    {
        m_drawFlags &= ~flags;
    }

    public virtual void DrawPolygon(b2Vec2[] vertices, int vertexCount, b2Color color)
    {
        int i = default;
        m_sprite?.LineStyle(m_lineThickness, color.color, m_alpha);
        m_sprite?.MoveTo(vertices[0].x * m_drawScale, vertices[0].y * m_drawScale);
        for (i = 1; i < vertexCount; i++)
        {
            m_sprite?.LineTo(vertices[i].x * m_drawScale, vertices[i].y * m_drawScale);
        }
        m_sprite?.LineTo(vertices[0].x * m_drawScale, vertices[0].y * m_drawScale);
    }

    public virtual void DrawSolidPolygon(b2Vec2[] vertices, int vertexCount, b2Color color)
    {
        int i = default;
        m_sprite?.LineStyle(m_lineThickness, color.color, m_alpha);
        m_sprite?.MoveTo(vertices[0].x * m_drawScale, vertices[0].y * m_drawScale);
        m_sprite?.BeginFill(color.color, m_fillAlpha);
        for (i = 1; i < vertexCount; i++)
        {
            m_sprite?.LineTo(vertices[i].x * m_drawScale, vertices[i].y * m_drawScale);
        }
        m_sprite?.LineTo(vertices[0].x * m_drawScale, vertices[0].y * m_drawScale);
        m_sprite?.EndFill();
    }

    public virtual void DrawCircle(b2Vec2 center, Fix radius, b2Color color)
    {
        m_sprite?.LineStyle(m_lineThickness, color.color, m_alpha);
        m_sprite?.DrawCircle(center.x * m_drawScale, center.y * m_drawScale, radius * m_drawScale);
    }

    public virtual void DrawSolidCircle(b2Vec2 center, Fix radius, b2Vec2 axis, b2Color color)
    {
        m_sprite?.LineStyle(m_lineThickness, color.color, m_alpha);
        m_sprite?.MoveTo(0, 0);
        m_sprite?.BeginFill(color.color, m_fillAlpha);
        m_sprite?.DrawCircle(center.x * m_drawScale, center.y * m_drawScale, radius * m_drawScale);
        m_sprite?.EndFill();
        m_sprite?.MoveTo(center.x * m_drawScale, center.y * m_drawScale);
        m_sprite?.LineTo(
            (center.x + axis.x * radius) * m_drawScale,
            (center.y + axis.y * radius) * m_drawScale
        );
    }

    public virtual void DrawSegment(b2Vec2 p1, b2Vec2 p2, b2Color color)
    {
        m_sprite?.LineStyle(m_lineThickness, color.color, m_alpha);
        m_sprite?.MoveTo(p1.x * m_drawScale, p1.y * m_drawScale);
        m_sprite?.LineTo(p2.x * m_drawScale, p2.y * m_drawScale);
    }

    public virtual void DrawXForm(b2XForm xf)
    {
        m_sprite?.LineStyle(m_lineThickness, 0xff0000, m_alpha);
        m_sprite?.MoveTo(xf.position.x * m_drawScale, xf.position.y * m_drawScale);
        m_sprite?.LineTo(
            (xf.position.x + m_xformScale * xf.R.col1.x) * m_drawScale,
            (xf.position.y + m_xformScale * xf.R.col1.y) * m_drawScale
        );

        m_sprite?.LineStyle(m_lineThickness, 0x00ff00, m_alpha);
        m_sprite?.MoveTo(xf.position.x * m_drawScale, xf.position.y * m_drawScale);
        m_sprite?.LineTo(
            (xf.position.x + m_xformScale * xf.R.col2.x) * m_drawScale,
            (xf.position.y + m_xformScale * xf.R.col2.y) * m_drawScale
        );
    }

    public uint m_drawFlags;

    public b2DebugSurface m_sprite;

    public Fix m_drawScale = 1.0;

    public Fix m_lineThickness = 1.0;

    public Fix m_alpha = 1.0;

    public Fix m_fillAlpha = 1.0;

    public Fix m_xformScale = 1.0;
}
