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

public class b2ContactPoint
{
    internal void Set(b2Contact contact, b2Manifold manifold, b2ManifoldPoint point, b2ContactListener listener)
    {
        shape1 = contact.m_shape1;
        shape2 = contact.m_shape2;
        friction = contact.m_friction;
        restitution = contact.m_restitution;
        listener.PrepareMotion(this, point);
        normal.SetV(manifold.normal);
        separation = point.separation;
        id.key = point.id._key;
    }

    public b2Shape shape1;
    public b2Shape shape2;
    public b2Vec2 position = new b2Vec2();
    public b2Vec2 velocity = new b2Vec2();
    public b2Vec2 normal = new b2Vec2();
    public Fix separation;
    public Fix friction;
    public Fix restitution;
    public b2ContactID id = new b2ContactID();
}
