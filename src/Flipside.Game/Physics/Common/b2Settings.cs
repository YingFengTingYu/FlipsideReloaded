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

public class b2Settings
{
    public const int USHRT_MAX = 0x0000ffff;

    public static readonly Fix b2_pi = FixMath.PI;

    public const int b2_maxManifoldPoints = 2;

    public const int b2_maxPolygonVertices = 8;

    public const int b2_maxProxies = 1024;

    public const int b2_maxPairs = 8 * b2_maxProxies;

    public static readonly Fix b2_linearSlop = 0.005;

    public static readonly Fix b2_angularSlop = (Fix)2.0 / 180.0 * b2_pi;

    public static readonly Fix b2_toiSlop = 8.0 * b2_linearSlop;

    public const int b2_maxTOIContactsPerIsland = 32;

    public static readonly Fix b2_velocityThreshold = 1.0;

    public static readonly Fix b2_maxLinearCorrection = 0.2;

    public static readonly Fix b2_maxAngularCorrection = (Fix)8.0 / 180.0 * b2_pi;

    public static readonly Fix b2_maxLinearVelocity = 200.0;

    public static readonly Fix b2_maxLinearVelocitySquared =
        b2_maxLinearVelocity * b2_maxLinearVelocity;

    public static readonly Fix b2_maxAngularVelocity = 250.0;

    public static readonly Fix b2_maxAngularVelocitySquared =
        b2_maxAngularVelocity * b2_maxAngularVelocity;

    public static readonly Fix b2_contactBaumgarte = 0.2;

    public static readonly Fix b2_timeToSleep = 0.5;

    public static readonly Fix b2_linearSleepTolerance = 0.01;

    public static readonly Fix b2_angularSleepTolerance = (Fix)2.0 / 180.0;

    public static void b2Assert(bool a)
    {
        if (!a)
            throw new InvalidOperationException("Box2D assertion failed.");
    }
}
