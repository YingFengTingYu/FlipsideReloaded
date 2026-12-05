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

public class Features
{
    public int referenceEdge
    {
        get { return _referenceEdge; }
        set
        {
            _referenceEdge = value;
            _m_id._key = (_m_id._key & 0xffffff00u) | ((uint)_referenceEdge & 0xffu);
        }
    }
    public int _referenceEdge;

    public int incidentEdge
    {
        get { return _incidentEdge; }
        set
        {
            _incidentEdge = value;
            _m_id._key = (_m_id._key & 0xffff00ffu) | (((uint)_incidentEdge & 0xffu) << 8);
        }
    }
    public int _incidentEdge;

    public int incidentVertex
    {
        get { return _incidentVertex; }
        set
        {
            _incidentVertex = value;
            _m_id._key = (_m_id._key & 0xff00ffffu) | (((uint)_incidentVertex & 0xffu) << 16);
        }
    }
    public int _incidentVertex;

    public int flip
    {
        get { return _flip; }
        set
        {
            _flip = value;
            _m_id._key = (_m_id._key & 0x00ffffffu) | (((uint)_flip & 0xffu) << 24);
        }
    }
    public int _flip;

    public b2ContactID _m_id;
}
