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

public class b2PulleyJointDef : b2JointDef
{
    public b2PulleyJointDef()
    {
        type = b2Joint.e_pulleyJoint;
        groundAnchor1.Set(-1.0, 1.0);
        groundAnchor2.Set(1.0, 1.0);
        localAnchor1.Set(-1.0, 0.0);
        localAnchor2.Set(1.0, 0.0);
        length1 = 0.0;
        maxLength1 = 0.0;
        length2 = 0.0;
        maxLength2 = 0.0;
        ratio = 1.0;
        collideConnected = true;
    }

    public void Initialize(
        b2Body b1,
        b2Body b2,
        b2Vec2 ga1,
        b2Vec2 ga2,
        b2Vec2 anchor1,
        b2Vec2 anchor2,
        Fix r
    )
    {
        Fix d1X = Fix.NaN;
        Fix d1Y = Fix.NaN;
        Fix d2X = Fix.NaN;
        Fix d2Y = Fix.NaN;
        Fix C = Fix.NaN;
        body1 = b1;
        body2 = b2;
        groundAnchor1.SetV(ga1);
        groundAnchor2.SetV(ga2);
        localAnchor1 = body1.GetLocalPoint(anchor1);
        localAnchor2 = body2.GetLocalPoint(anchor2);

        d1X = anchor1.x - ga1.x;
        d1Y = anchor1.y - ga1.y;

        length1 = FixMath.Sqrt(d1X * d1X + d1Y * d1Y);

        d2X = anchor2.x - ga2.x;
        d2Y = anchor2.y - ga2.y;

        length2 = FixMath.Sqrt(d2X * d2X + d2Y * d2Y);

        ratio = r;

        C = length1 + ratio * length2;
        maxLength1 = C - ratio * b2PulleyJoint.b2_minPulleyLength;
        maxLength2 = (C - b2PulleyJoint.b2_minPulleyLength) / ratio;
    }

    public b2Vec2 groundAnchor1 = new b2Vec2();

    public b2Vec2 groundAnchor2 = new b2Vec2();

    public b2Vec2 localAnchor1 = new b2Vec2();

    public b2Vec2 localAnchor2 = new b2Vec2();

    public Fix length1 = Fix.NaN;

    public Fix maxLength1 = Fix.NaN;

    public Fix length2 = Fix.NaN;

    public Fix maxLength2 = Fix.NaN;

    public Fix ratio = Fix.NaN;
}
