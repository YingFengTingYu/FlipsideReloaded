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

public class b2ContactID
{
    public b2ContactID()
    {
        features._m_id = this;
    }

    public void Set(b2ContactID id)
    {
        key = id._key;
    }

    public b2ContactID Copy()
    {
        b2ContactID id;

        id = new b2ContactID();
        id.key = key;
        return id;
    }

    public uint key
    {
        get { return _key; }
        set
        {
            _key = value;
            features._referenceEdge = (int)(_key & 0xffu);
            features._incidentEdge = (int)((_key >> 8) & 0xffu);
            features._incidentVertex = (int)((_key >> 16) & 0xffu);
            features._flip = (int)(_key >> 24);
        }
    }
    public Features features = new Features();
    public uint _key;
}
