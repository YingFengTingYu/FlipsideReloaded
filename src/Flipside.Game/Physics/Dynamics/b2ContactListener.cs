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

/// <summary>Contact callback data is reused by the world and is valid only during the callback.</summary>
public class b2ContactListener
{
    internal virtual bool NeedsResult => true;

    internal virtual void PrepareMotion(b2ContactPoint contact, b2ManifoldPoint point)
    {
        // Public listeners may retain the position object after their callback.
        var first = contact.shape1.m_body;
        var second = contact.shape2.m_body;
        contact.position = first.GetWorldPoint(point.localPoint1);
        first.GetLocalPointVelocity(contact.position, out Fix x1, out Fix y1);
        second.GetWorldPoint(point.localPoint2, contact.velocity);
        second.GetLocalPointVelocity(contact.velocity, out Fix x2, out Fix y2);
        contact.velocity.Set(x2 - x1, y2 - y1);
    }

    public virtual void Add(b2ContactPoint point) { }

    public virtual void Persist(b2ContactPoint point) { }

    public virtual void Remove(b2ContactPoint point) { }

    // Kept separate so a game can distinguish destruction of a broad-phase pair from
    // a point that disappeared while the pair is still being updated.
    internal virtual void RemoveDestroyedPoint(b2ContactPoint point) => Remove(point);

    public virtual void Result(b2ContactResult point) { }
}
