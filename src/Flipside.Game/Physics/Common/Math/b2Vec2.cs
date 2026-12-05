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

public class b2Vec2
{
    public b2Vec2(Fix x_ = default, Fix y_ = default)
    {
        x = x_;
        y = y_;
    }

    public void SetZero()
    {
        x = 0.0;
        y = 0.0;
    }

    public void Set(Fix x_ = default, Fix y_ = default)
    {
        x = x_;
        y = y_;
    }

    public void SetV(b2Vec2 v)
    {
        x = v.x;
        y = v.y;
    }

    public b2Vec2 Negative()
    {
        return new b2Vec2(-x, -y);
    }

    public static b2Vec2 Make(Fix x_, Fix y_)
    {
        return new b2Vec2(x_, y_);
    }

    public b2Vec2 Copy()
    {
        return new b2Vec2(x, y);
    }

    public void Add(b2Vec2 v)
    {
        x += v.x;
        y += v.y;
    }

    public void Subtract(b2Vec2 v)
    {
        x -= v.x;
        y -= v.y;
    }

    public void Multiply(Fix a)
    {
        x *= a;
        y *= a;
    }

    public void MulM(b2Mat22 A)
    {
        Fix tX = Fix.NaN;
        tX = x;
        x = A.col1.x * tX + A.col2.x * y;
        y = A.col1.y * tX + A.col2.y * y;
    }

    public void MulTM(b2Mat22 A)
    {
        Fix tX = Fix.NaN;
        tX = b2Math.b2Dot(this, A.col1);
        y = b2Math.b2Dot(this, A.col2);
        x = tX;
    }

    public void CrossVF(Fix s)
    {
        Fix tX = Fix.NaN;
        tX = x;
        x = s * y;
        y = -s * tX;
    }

    public void CrossFV(Fix s)
    {
        Fix tX = Fix.NaN;
        tX = x;
        x = -s * y;
        y = s * tX;
    }

    public void MinV(b2Vec2 b)
    {
        x = x < b.x ? x : b.x;
        y = y < b.y ? y : b.y;
    }

    public void MaxV(b2Vec2 b)
    {
        x = x > b.x ? x : b.x;
        y = y > b.y ? y : b.y;
    }

    public void Abs()
    {
        if (x < 0)
            x = -x;
        if (y < 0)
            y = -y;
    }

    public Fix Length()
    {
        return FixMath.Sqrt(x * x + y * y);
    }

    public Fix LengthSquared()
    {
        return (x * x + y * y);
    }

    public Fix Normalize()
    {
        Fix length = Fix.NaN;
        Fix invLength = Fix.NaN;
        length = FixMath.Sqrt(x * x + y * y);
        if (length < Fix.Epsilon)
        {
            return 0.0;
        }
        invLength = 1.0 / length;
        x *= invLength;
        y *= invLength;

        return length;
    }

    public bool IsValid()
    {
        return b2Math.b2IsValid(x) && b2Math.b2IsValid(y);
    }

    public Fix x = Fix.NaN;

    public Fix y = Fix.NaN;
}
