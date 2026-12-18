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

public class b2Mat22
{
    private Fix lastAngle = Fix.NaN, sine, cosine;

    public b2Mat22(Fix angle = default, b2Vec2 c1 = null, b2Vec2 c2 = null)
    {
        if (c1 != null && c2 != null)
            SetVV(c1, c2);
        else
            Set(angle);
    }

    public void Set(Fix angle)
    {
        if (lastAngle != angle)
        {
            angle.SinCos(out sine, out cosine);
            lastAngle = angle;
        }
        // The columns are mutable and may have been used for a different matrix.
        col1.Set(cosine, sine);
        col2.Set(-sine, cosine);
    }

    // A sweep will need this rotation after the body has advanced. Copy only
    // the cached values so Set can still check its angle and rebuild the columns.
    internal void RememberRotation(b2Mat22 source)
    {
        lastAngle = source.lastAngle;
        sine = source.sine;
        cosine = source.cosine;
    }

    public void SetVV(b2Vec2 c1, b2Vec2 c2)
    {
        col1.SetV(c1);
        col2.SetV(c2);
    }

    public b2Mat22 Copy()
    {
        return new b2Mat22(0, col1, col2);
    }

    public void SetM(b2Mat22 m)
    {
        col1.SetV(m.col1);
        col2.SetV(m.col2);
    }

    public void AddM(b2Mat22 m)
    {
        col1.x += m.col1.x;
        col1.y += m.col1.y;
        col2.x += m.col2.x;
        col2.y += m.col2.y;
    }

    public void SetIdentity()
    {
        col1.x = 1.0;
        col2.x = 0.0;
        col1.y = 0.0;
        col2.y = 1.0;
    }

    public void SetZero()
    {
        col1.x = 0.0;
        col2.x = 0.0;
        col1.y = 0.0;
        col2.y = 0.0;
    }

    public Fix GetAngle()
    {
        return FixMath.Atan2(col1.y, col1.x);
    }

    public b2Mat22 Invert(b2Mat22 @out)
    {
        Fix a = Fix.NaN;
        Fix b = Fix.NaN;
        Fix c = Fix.NaN;
        Fix d = Fix.NaN;
        Fix det = Fix.NaN;
        a = col1.x;
        b = col2.x;
        c = col1.y;
        d = col2.y;

        det = a * d - b * c;

        det = 1.0 / det;
        @out.col1.x = det * d;
        @out.col2.x = -det * b;
        @out.col1.y = -det * c;
        @out.col2.y = det * a;
        return @out;
    }

    public b2Vec2 Solve(b2Vec2 @out, Fix bX, Fix bY)
    {
        Fix a11 = Fix.NaN;
        Fix a12 = Fix.NaN;
        Fix a21 = Fix.NaN;
        Fix a22 = Fix.NaN;
        Fix det = Fix.NaN;
        a11 = col1.x;
        a12 = col2.x;
        a21 = col1.y;
        a22 = col2.y;

        det = a11 * a22 - a12 * a21;

        det = 1.0 / det;
        @out.x = det * (a22 * bX - a12 * bY);
        @out.y = det * (a11 * bY - a21 * bX);

        return @out;
    }

    public void Abs()
    {
        col1.Abs();
        col2.Abs();
    }

    public b2Vec2 col1 = new b2Vec2();

    public b2Vec2 col2 = new b2Vec2();
}
