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

public class b2Sweep
{
    public void GetXForm(b2XForm xf, Fix t) => GetXForm(xf, t, false);

    internal void GetXForm(b2XForm xf, Fix t, bool centeredCircle)
    {
        Fix angle;
        Fix interval = 1 - t0;
        if (!(interval > Fix.Epsilon))
        {
            xf.position.SetV(c);
            angle = a;
        }
        else if (t == t0)
        {
            xf.position.SetV(c0);
            angle = a0;
        }
        else
        {
            Fix alpha = (t - t0) / interval;
            Fix beta = 1 - alpha;
            xf.position.x = beta * c0.x + alpha * c.x;
            xf.position.y = beta * c0.y + alpha * c.y;
            angle = centeredCircle ? Fix.Zero : beta * a0 + alpha * a;
        }

        var tMat = xf.R;
        if (centeredCircle)
        {
            tMat.SetIdentity();
            return;
        }
        tMat.Set(angle);
        if (localCenter.x == 0 && localCenter.y == 0)
            return;
        xf.position.x -= (tMat.col1.x * localCenter.x + tMat.col2.x * localCenter.y);
        xf.position.y -= (tMat.col1.y * localCenter.x + tMat.col2.y * localCenter.y);
    }

    public void Advance(Fix t)
    {
        Fix alpha = Fix.NaN;
        if (t0 < t && 1.0 - t0 > Fix.Epsilon)
        {
            alpha = (t - t0) / (1.0 - t0);

            c0.x = (1.0 - alpha) * c0.x + alpha * c.x;
            c0.y = (1.0 - alpha) * c0.y + alpha * c.y;
            a0 = (1.0 - alpha) * a0 + alpha * a;
            t0 = t;
        }
    }

    public b2Vec2 localCenter = new b2Vec2();

    public b2Vec2 c0 = new b2Vec2();

    public b2Vec2 c = new b2Vec2();

    public Fix a0 = Fix.NaN;

    public Fix a = Fix.NaN;

    public Fix t0 = Fix.NaN;
}
