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

public class b2BroadPhase
{
    public const uint b2_invalid = b2Settings.USHRT_MAX;
    public const uint b2_nullEdge = b2Settings.USHRT_MAX;
    public static bool s_validate;

    public readonly b2PairManager m_pairManager = new();
    public readonly b2Proxy[] m_proxyPool = new b2Proxy[b2Settings.b2_maxProxies];
    public readonly b2Bound[][] m_bounds =
    [
        new b2Bound[2 * b2Settings.b2_maxProxies],
        new b2Bound[2 * b2Settings.b2_maxProxies],
    ];
    public readonly uint[] m_queryResults = new uint[b2Settings.b2_maxProxies];
    public readonly b2Vec2 m_quantizationFactor = new();
    public b2AABB m_worldAABB;
    public int m_proxyCount;
    public int m_queryResultCount;
    public uint m_freeProxy;
    public uint m_timeStamp = 1;

    private readonly record struct QuantizedBounds(
        uint LowerX,
        uint UpperX,
        uint LowerY,
        uint UpperY
    )
    {
        public uint Lower(int axis) => axis == 0 ? LowerX : LowerY;

        public uint Upper(int axis) => axis == 0 ? UpperX : UpperY;
    }

    public b2BroadPhase(b2AABB worldAABB, b2PairCallback callback)
    {
        m_worldAABB = worldAABB;
        m_pairManager.Initialize(this, callback);

        foreach (var axisBounds in m_bounds)
            for (int i = 0; i < axisBounds.Length; ++i)
                axisBounds[i] = new b2Bound();

        var width = worldAABB.upperBound.x - worldAABB.lowerBound.x;
        var height = worldAABB.upperBound.y - worldAABB.lowerBound.y;
        m_quantizationFactor.Set(b2Settings.USHRT_MAX / width, b2Settings.USHRT_MAX / height);
        for (int i = 0; i < b2Settings.b2_maxProxies; ++i)
        {
            var proxy = new b2Proxy { overlapCount = b2_invalid };
            proxy.SetNext(i + 1 < b2Settings.b2_maxProxies ? (uint)(i + 1) : b2Pair.b2_nullProxy);
            m_proxyPool[i] = proxy;
        }
    }

    public bool InRange(b2AABB aabb)
    {
        var distanceX = b2Math.b2Max(
            aabb.lowerBound.x - m_worldAABB.upperBound.x,
            m_worldAABB.lowerBound.x - aabb.upperBound.x
        );
        var distanceY = b2Math.b2Max(
            aabb.lowerBound.y - m_worldAABB.upperBound.y,
            m_worldAABB.lowerBound.y - aabb.upperBound.y
        );
        return b2Math.b2Max(distanceX, distanceY) < 0;
    }

    public b2Proxy? GetProxy(int proxyId)
    {
        if ((uint)proxyId >= b2Settings.b2_maxProxies)
            return null;
        var proxy = m_proxyPool[proxyId];
        return proxy.IsValid() ? proxy : null;
    }

    public b2Proxy? GetProxy(uint proxyId) => GetProxy(unchecked((int)proxyId));

    public uint CreateProxy(b2AABB aabb, object? userData)
    {
        if (m_freeProxy == b2Pair.b2_nullProxy)
            throw new InvalidOperationException("The broad-phase proxy pool is exhausted.");
        uint proxyId = m_freeProxy;
        var proxy = m_proxyPool[proxyId];
        m_freeProxy = proxy.GetNext();
        proxy.overlapCount = 0;
        proxy.userData = userData;

        int boundCount = 2 * m_proxyCount;
        var quantized = ComputeBounds(aabb);
        for (int axis = 0; axis < 2; ++axis)
        {
            var bounds = m_bounds[axis];
            Query(
                bounds,
                boundCount,
                quantized.Lower(axis),
                quantized.Upper(axis),
                axis,
                out int lowerIndex,
                out int upperIndex
            );

            CopyBounds(bounds, upperIndex, upperIndex + 2, boundCount - upperIndex);
            CopyBounds(bounds, lowerIndex, lowerIndex + 1, upperIndex - lowerIndex);
            ++upperIndex;

            var lower = bounds[lowerIndex];
            var upper = bounds[upperIndex];
            lower.value = quantized.Lower(axis);
            lower.proxyId = proxyId;
            upper.value = quantized.Upper(axis);
            upper.proxyId = proxyId;
            lower.stabbingCount = lowerIndex == 0 ? 0u : bounds[lowerIndex - 1].stabbingCount;
            upper.stabbingCount = bounds[upperIndex - 1].stabbingCount;

            for (int index = lowerIndex; index < upperIndex; ++index)
                bounds[index].stabbingCount++;
            UpdateProxyIndices(bounds, axis, lowerIndex, boundCount + 2);
        }

        ++m_proxyCount;
        for (int i = 0; i < m_queryResultCount; ++i)
            m_pairManager.AddBufferedPair(proxyId, m_queryResults[i]);
        m_pairManager.Commit();
        FinishQuery();
        return proxyId;
    }

    public void DestroyProxy(uint proxyId)
    {
        var proxy = m_proxyPool[proxyId];
        int boundCount = 2 * m_proxyCount;
        for (int axis = 0; axis < 2; ++axis)
        {
            var bounds = m_bounds[axis];
            int lowerIndex = (int)proxy.lowerBounds[axis];
            int upperIndex = (int)proxy.upperBounds[axis];
            uint lowerValue = bounds[lowerIndex].value;
            uint upperValue = bounds[upperIndex].value;

            CopyBounds(bounds, lowerIndex + 1, lowerIndex, upperIndex - lowerIndex - 1);
            CopyBounds(bounds, upperIndex + 1, upperIndex - 1, boundCount - upperIndex - 1);
            UpdateProxyIndices(bounds, axis, lowerIndex, boundCount - 2);

            for (int i = lowerIndex; i < upperIndex - 1; ++i)
                bounds[i].stabbingCount--;
            Query(bounds, boundCount - 2, lowerValue, upperValue, axis, out _, out _);
        }

        for (int i = 0; i < m_queryResultCount; ++i)
            m_pairManager.RemoveBufferedPair(proxyId, m_queryResults[i]);
        m_pairManager.Commit();
        FinishQuery();

        proxy.userData = null;
        proxy.overlapCount = b2_invalid;
        proxy.lowerBounds[1] = b2_invalid;
        proxy.upperBounds[0] = b2_invalid;
        proxy.upperBounds[1] = b2_invalid;
        proxy.SetNext(m_freeProxy);
        m_freeProxy = proxyId;
        --m_proxyCount;
    }

    public void MoveProxy(uint proxyId, b2AABB aabb)
    {
        var proxy = GetProxy(proxyId);
        if (proxy is null || !aabb.IsValid())
            return;

        var next = ComputeBounds(aabb);
        var previous = new QuantizedBounds(
            m_bounds[0][proxy.lowerBounds[0]].value,
            m_bounds[0][proxy.upperBounds[0]].value,
            m_bounds[1][proxy.lowerBounds[1]].value,
            m_bounds[1][proxy.upperBounds[1]].value
        );
        int boundCount = 2 * m_proxyCount;

        for (int axis = 0; axis < 2; ++axis)
        {
            var bounds = m_bounds[axis];
            int lowerIndex = (int)proxy.lowerBounds[axis];
            int upperIndex = (int)proxy.upperBounds[axis];
            uint lower = next.Lower(axis);
            uint upper = next.Upper(axis);
            bounds[lowerIndex].value = lower;
            bounds[upperIndex].value = upper;

            // Preserve the original sweep order: expand both edges before removing old overlap.
            if (lower < previous.Lower(axis))
                MoveBound(
                    proxyId,
                    proxy.lowerBounds,
                    bounds,
                    boundCount,
                    axis,
                    lower,
                    true,
                    true,
                    next
                );
            if (upper > previous.Upper(axis))
                MoveBound(
                    proxyId,
                    proxy.upperBounds,
                    bounds,
                    boundCount,
                    axis,
                    upper,
                    false,
                    true,
                    next
                );
            if (lower > previous.Lower(axis))
                MoveBound(
                    proxyId,
                    proxy.lowerBounds,
                    bounds,
                    boundCount,
                    axis,
                    lower,
                    true,
                    false,
                    previous
                );
            if (upper < previous.Upper(axis))
                MoveBound(
                    proxyId,
                    proxy.upperBounds,
                    bounds,
                    boundCount,
                    axis,
                    upper,
                    false,
                    false,
                    previous
                );
        }
    }

    private void MoveBound(
        uint proxyId,
        uint[] movingIndices,
        b2Bound[] bounds,
        int boundCount,
        int axis,
        uint value,
        bool isLower,
        bool expands,
        QuantizedBounds overlapBounds
    )
    {
        int direction = isLower == expands ? -1 : 1;
        int index = (int)movingIndices[axis];
        int adjacent = index + direction;
        while (adjacent >= 0 && adjacent < boundCount)
        {
            var neighbour = bounds[adjacent];
            if (direction < 0 ? value >= neighbour.value : value < neighbour.value)
                break;

            var moving = bounds[index];
            uint neighbourId = neighbour.proxyId;
            var neighbourProxy = m_proxyPool[neighbourId];
            bool neighbourIsLower = neighbour.IsLower();
            bool oppositeEdges = neighbourIsLower != isLower;

            if (expands)
                neighbour.stabbingCount++;
            else
                neighbour.stabbingCount--;

            if (oppositeEdges && TestOverlap(overlapBounds, neighbourProxy))
            {
                if (expands)
                    m_pairManager.AddBufferedPair(proxyId, neighbourId);
                else
                    m_pairManager.RemoveBufferedPair(proxyId, neighbourId);
            }

            var neighbourIndices = neighbourIsLower
                ? neighbourProxy.lowerBounds
                : neighbourProxy.upperBounds;
            neighbourIndices[axis] = (uint)index;
            if (oppositeEdges == expands)
                moving.stabbingCount++;
            else
                moving.stabbingCount--;
            movingIndices[axis] = (uint)adjacent;
            moving.Swap(neighbour);
            index = adjacent;
            adjacent += direction;
        }
    }

    public void Commit() => m_pairManager.Commit();

    public int QueryAABB(b2AABB aabb, object?[] userData, int maxCount)
    {
        var quantized = ComputeBounds(aabb);
        int boundCount = 2 * m_proxyCount;
        for (int axis = 0; axis < 2; ++axis)
            Query(
                m_bounds[axis],
                boundCount,
                quantized.Lower(axis),
                quantized.Upper(axis),
                axis,
                out _,
                out _
            );

        int count = Math.Min(m_queryResultCount, Math.Min(maxCount, userData.Length));
        for (int i = 0; i < count; ++i)
            userData[i] = m_proxyPool[m_queryResults[i]].userData;
        FinishQuery();
        return Math.Max(0, count);
    }

    public void Validate()
    {
        int boundCount = 2 * m_proxyCount;
        for (int axis = 0; axis < 2; ++axis)
        {
            var bounds = m_bounds[axis];
            int stabbingCount = 0;
            for (int i = 0; i < boundCount; ++i)
            {
                var bound = bounds[i];
                if (i > 0 && bounds[i - 1].value > bound.value)
                    throw new InvalidOperationException("Broad-phase bounds are out of order.");

                var proxy = m_proxyPool[bound.proxyId];
                var indices = bound.IsLower() ? proxy.lowerBounds : proxy.upperBounds;
                stabbingCount += bound.IsLower() ? 1 : -1;
                if (
                    !proxy.IsValid()
                    || indices[axis] != (uint)i
                    || stabbingCount < 0
                    || bound.stabbingCount != (uint)stabbingCount
                )
                    throw new InvalidOperationException(
                        "A broad-phase proxy references inconsistent bounds."
                    );
            }
            if (stabbingCount != 0)
                throw new InvalidOperationException("Broad-phase bounds are unbalanced.");
        }
    }

    private QuantizedBounds ComputeBounds(b2AABB aabb)
    {
        var lower = m_worldAABB.lowerBound;
        var upper = m_worldAABB.upperBound;
        uint lx = Quantize(aabb.lowerBound.x, lower.x, upper.x, m_quantizationFactor.x);
        uint ly = Quantize(aabb.lowerBound.y, lower.y, upper.y, m_quantizationFactor.y);
        uint ux = Quantize(aabb.upperBound.x, lower.x, upper.x, m_quantizationFactor.x);
        uint uy = Quantize(aabb.upperBound.y, lower.y, upper.y, m_quantizationFactor.y);
        return new(lx & 0xfffe, ux | 1, ly & 0xfffe, uy | 1);
    }

    private static uint Quantize(Fix value, Fix lower, Fix upper, Fix factor)
    {
        var clipped = b2Math.b2Max(b2Math.b2Min(value, upper), lower);
        return (uint)(factor * (clipped - lower)) & 0xffff;
    }

    public bool TestOverlap(b2BoundValues bounds, b2Proxy proxy) =>
        TestOverlap(
            new QuantizedBounds(
                bounds.lowerValues[0],
                bounds.upperValues[0],
                bounds.lowerValues[1],
                bounds.upperValues[1]
            ),
            proxy
        );

    private bool TestOverlap(QuantizedBounds values, b2Proxy proxy)
    {
        for (int axis = 0; axis < 2; ++axis)
        {
            var bounds = m_bounds[axis];
            if (
                values.Lower(axis) > bounds[proxy.upperBounds[axis]].value
                || values.Upper(axis) < bounds[proxy.lowerBounds[axis]].value
            )
                return false;
        }
        return true;
    }

    private void Query(
        b2Bound[] bounds,
        int boundCount,
        uint lowerValue,
        uint upperValue,
        int axis,
        out int lowerIndex,
        out int upperIndex
    )
    {
        lowerIndex = (int)BinarySearch(bounds, boundCount, lowerValue);
        upperIndex = (int)BinarySearch(bounds, boundCount, upperValue);
        for (int i = lowerIndex; i < upperIndex; ++i)
            if (bounds[i].IsLower())
                IncrementOverlapCount(bounds[i].proxyId);

        if (lowerIndex == 0)
            return;
        int index = lowerIndex - 1;
        uint active = bounds[index].stabbingCount;
        while (active != 0)
        {
            var bound = bounds[index];
            if (bound.IsLower() && (uint)lowerIndex <= m_proxyPool[bound.proxyId].upperBounds[axis])
            {
                IncrementOverlapCount(bound.proxyId);
                --active;
            }
            --index;
        }
    }

    private void IncrementOverlapCount(uint proxyId)
    {
        var proxy = m_proxyPool[proxyId];
        if (proxy.timeStamp < m_timeStamp)
        {
            proxy.timeStamp = m_timeStamp;
            proxy.overlapCount = 1;
        }
        else
        {
            proxy.overlapCount = 2;
            m_queryResults[m_queryResultCount++] = proxyId;
        }
    }

    private void FinishQuery()
    {
        m_queryResultCount = 0;
        if (m_timeStamp != b2Settings.USHRT_MAX)
        {
            ++m_timeStamp;
            return;
        }
        for (int i = 0; i < b2Settings.b2_maxProxies; ++i)
            m_proxyPool[i].timeStamp = 0;
        m_timeStamp = 1;
    }

    private void UpdateProxyIndices(b2Bound[] bounds, int axis, int first, int end)
    {
        for (int i = first; i < end; ++i)
        {
            var bound = bounds[i];
            var proxy = m_proxyPool[bound.proxyId];
            var indices = bound.IsLower() ? proxy.lowerBounds : proxy.upperBounds;
            indices[axis] = (uint)i;
        }
    }

    private static void CopyBounds(b2Bound[] bounds, int source, int destination, int count)
    {
        // Bound objects retain their identities during the copy.
        if (destination > source)
        {
            for (int i = count - 1; i >= 0; --i)
                bounds[destination + i].CopyFrom(bounds[source + i]);
        }
        else
        {
            for (int i = 0; i < count; ++i)
                bounds[destination + i].CopyFrom(bounds[source + i]);
        }
    }

    public static uint BinarySearch(b2Bound[] bounds, int count, uint value)
    {
        int low = 0,
            high = count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            uint current = bounds[middle].value;
            if (current > value)
                high = middle - 1;
            else if (current < value)
                low = middle + 1;
            else
                return (uint)middle;
        }
        return (uint)low;
    }
}
