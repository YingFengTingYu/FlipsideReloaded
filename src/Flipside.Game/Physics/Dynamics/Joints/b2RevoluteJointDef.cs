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

public class b2RevoluteJointDef : b2JointDef
{
    public b2RevoluteJointDef()
    {
        type = b2Joint.e_revoluteJoint;
        localAnchor1.Set(0.0, 0.0);
        localAnchor2.Set(0.0, 0.0);
        referenceAngle = 0.0;
        lowerAngle = 0.0;
        upperAngle = 0.0;
        maxMotorTorque = 0.0;
        motorSpeed = 0.0;
        enableLimit = false;
        enableMotor = false;
    }

    public void Initialize(b2Body b1, b2Body b2, b2Vec2 anchor)
    {
        body1 = b1;
        body2 = b2;
        localAnchor1 = body1.GetLocalPoint(anchor);
        localAnchor2 = body2.GetLocalPoint(anchor);
        referenceAngle = body2.GetAngle() - body1.GetAngle();
    }

    public b2Vec2 localAnchor1 = new b2Vec2();

    public b2Vec2 localAnchor2 = new b2Vec2();

    public Fix referenceAngle = Fix.NaN;

    public bool enableLimit;

    public Fix lowerAngle = Fix.NaN;

    public Fix upperAngle = Fix.NaN;

    public bool enableMotor;

    public Fix motorSpeed = Fix.NaN;

    public Fix maxMotorTorque = Fix.NaN;
}
