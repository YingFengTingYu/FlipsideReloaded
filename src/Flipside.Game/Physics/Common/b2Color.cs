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

public class b2Color
{
    public b2Color(Fix rr, Fix gg, Fix bb)
    {
        _r = (uint)(255 * b2Math.b2Clamp(rr, 0.0, 1.0));
        _g = (uint)(255 * b2Math.b2Clamp(gg, 0.0, 1.0));
        _b = (uint)(255 * b2Math.b2Clamp(bb, 0.0, 1.0));
    }

    public void Set(Fix rr, Fix gg, Fix bb)
    {
        _r = (uint)(255 * b2Math.b2Clamp(rr, 0.0, 1.0));
        _g = (uint)(255 * b2Math.b2Clamp(gg, 0.0, 1.0));
        _b = (uint)(255 * b2Math.b2Clamp(bb, 0.0, 1.0));
    }

    private uint _r = 0;

    private uint _g = 0;

    private uint _b = 0;

    public Fix r
    {
        set { _r = (uint)(255 * b2Math.b2Clamp(value, 0.0, 1.0)); }
    }

    public Fix g
    {
        set { _g = (uint)(255 * b2Math.b2Clamp(value, 0.0, 1.0)); }
    }

    public Fix b
    {
        set { _b = (uint)(255 * b2Math.b2Clamp(value, 0.0, 1.0)); }
    }

    public uint color
    {
        get { return (_r) | (_g << 8) | (_b << 16); }
    }
}
