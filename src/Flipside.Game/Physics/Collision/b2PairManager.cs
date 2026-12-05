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

namespace Flipside.Game.Racing;

public class b2PairManager
{
    public b2BroadPhase m_broadPhase = null!;
    public b2PairCallback m_callback = null!;
    public readonly b2Pair[] m_pairs = new b2Pair[b2Settings.b2_maxPairs];
    public uint m_freePair;
    public int m_pairCount;

    public readonly b2BufferedPair[] m_pairBuffer = new b2BufferedPair[b2Settings.b2_maxPairs];
    public int m_pairBufferCount;

    public readonly uint[] m_hashTable = new uint[b2Pair.b2_tableCapacity];

    public b2PairManager()
    {
        Array.Fill(m_hashTable, b2Pair.b2_nullPair);
        for (int i = 0; i < m_pairs.Length; ++i)
        {
            m_pairs[i] = new b2Pair
            {
                proxyId1 = b2Pair.b2_nullProxy,
                proxyId2 = b2Pair.b2_nullProxy,
                next = i + 1 < m_pairs.Length ? (uint)(i + 1) : b2Pair.b2_nullPair,
            };
            m_pairBuffer[i] = new b2BufferedPair();
        }
    }

    public void Initialize(b2BroadPhase broadPhase, b2PairCallback callback)
    {
        m_broadPhase = broadPhase;
        m_callback = callback;
    }

    public void AddBufferedPair(uint proxyId1, uint proxyId2)
    {
        Sort(ref proxyId1, ref proxyId2);
        uint hash = Bucket(proxyId1, proxyId2);
        b2Pair pair = FindHash(proxyId1, proxyId2, hash) ?? AddPair(proxyId1, proxyId2, hash);
        Buffer(pair);
        pair.ClearRemoved();
    }

    public void RemoveBufferedPair(uint proxyId1, uint proxyId2)
    {
        Sort(ref proxyId1, ref proxyId2);
        b2Pair? pair = FindHash(proxyId1, proxyId2, Bucket(proxyId1, proxyId2));
        if (pair is null)
            return;
        Buffer(pair);
        pair.SetRemoved();
    }

    private void Buffer(b2Pair pair)
    {
        if (pair.IsBuffered())
            return;
        pair.SetBuffered();
        var bufferedPair = m_pairBuffer[m_pairBufferCount++];
        bufferedPair.proxyId1 = pair.proxyId1;
        bufferedPair.proxyId2 = pair.proxyId2;
    }

    public void Commit()
    {
        int removeCount = 0;
        var proxies = m_broadPhase.m_proxyPool;
        for (int i = 0; i < m_pairBufferCount; ++i)
        {
            var buffered = m_pairBuffer[i];
            b2Pair pair = FindHash(
                buffered.proxyId1,
                buffered.proxyId2,
                Bucket(buffered.proxyId1, buffered.proxyId2)
            )
                ?? throw new InvalidOperationException(
                    "A buffered pair is missing from the broad-phase pair table."
                );
            pair.ClearBuffered();
            var first = proxies[pair.proxyId1];
            var second = proxies[pair.proxyId2];
            if (pair.IsRemoved())
            {
                if (pair.IsFinal())
                    m_callback.PairRemoved(first.userData, second.userData, pair.userData);

                var pendingRemoval = m_pairBuffer[removeCount++];
                pendingRemoval.proxyId1 = pair.proxyId1;
                pendingRemoval.proxyId2 = pair.proxyId2;
            }
            else if (!pair.IsFinal())
            {
                pair.userData = m_callback.PairAdded(first.userData, second.userData);
                pair.SetFinal();
            }
        }

        for (int i = 0; i < removeCount; ++i)
        {
            var pendingRemoval = m_pairBuffer[i];
            RemovePair(pendingRemoval.proxyId1, pendingRemoval.proxyId2);
        }
        m_pairBufferCount = 0;

        if (b2BroadPhase.s_validate)
            ValidateTable();
    }

    private b2Pair AddPair(uint proxyId1, uint proxyId2, uint hash)
    {
        uint index = m_freePair;
        if (index == b2Pair.b2_nullPair)
            throw new InvalidOperationException("The broad-phase pair pool is exhausted.");

        var pair = m_pairs[index];
        m_freePair = pair.next;
        pair.proxyId1 = proxyId1;
        pair.proxyId2 = proxyId2;
        pair.status = 0;
        pair.userData = null;
        pair.next = m_hashTable[hash];
        m_hashTable[hash] = index;
        ++m_pairCount;
        return pair;
    }

    private void RemovePair(uint proxyId1, uint proxyId2)
    {
        uint hash = Bucket(proxyId1, proxyId2);
        b2Pair? previous = null;
        for (uint index = m_hashTable[hash]; index != b2Pair.b2_nullPair; )
        {
            var pair = m_pairs[index];
            if (Equals(pair, proxyId1, proxyId2))
            {
                if (previous is null)
                    m_hashTable[hash] = pair.next;
                else
                    previous.next = pair.next;

                pair.next = m_freePair;
                pair.proxyId1 = b2Pair.b2_nullProxy;
                pair.proxyId2 = b2Pair.b2_nullProxy;
                pair.userData = null;
                pair.status = 0;
                m_freePair = index;
                --m_pairCount;
                return;
            }
            previous = pair;
            index = pair.next;
        }
    }

    private b2Pair? FindHash(uint proxyId1, uint proxyId2, uint hash)
    {
        for (uint index = m_hashTable[hash]; index != b2Pair.b2_nullPair; )
        {
            var pair = m_pairs[index];
            if (Equals(pair, proxyId1, proxyId2))
                return pair;
            index = pair.next;
        }
        return null;
    }

    private void ValidateTable()
    {
        int count = 0;
        for (int bucket = 0; bucket < m_hashTable.Length; ++bucket)
        {
            for (uint index = m_hashTable[bucket]; index != b2Pair.b2_nullPair; )
            {
                var pair = m_pairs[index];
                if (
                    Bucket(pair.proxyId1, pair.proxyId2) != (uint)bucket
                    || pair.proxyId1 >= pair.proxyId2
                    || pair.IsBuffered()
                    || pair.IsRemoved()
                    || !pair.IsFinal()
                    || ++count > m_pairCount
                )
                    throw new InvalidOperationException(
                        "The broad-phase pair table is inconsistent."
                    );
                index = pair.next;
            }
        }
        if (count != m_pairCount)
            throw new InvalidOperationException(
                "The broad-phase pair table count is inconsistent."
            );
    }

    private static void Sort(ref uint proxyId1, ref uint proxyId2)
    {
        if (proxyId1 > proxyId2)
            (proxyId1, proxyId2) = (proxyId2, proxyId1);
    }

    private static uint Bucket(uint proxyId1, uint proxyId2) =>
        Hash(proxyId1, proxyId2) & (uint)b2Pair.b2_tableMask;

    // Thomas Wang's integer hash, with unsigned 32-bit wraparound.
    public static uint Hash(uint proxyId1, uint proxyId2)
    {
        unchecked
        {
            uint key = (proxyId2 << 16) | proxyId1;
            key = ~key + (key << 15);
            key ^= key >> 12;
            key += key << 2;
            key ^= key >> 4;
            key *= 2057;
            key ^= key >> 16;
            return key;
        }
    }

    public static bool Equals(b2Pair pair, uint proxyId1, uint proxyId2) =>
        pair.proxyId1 == proxyId1 && pair.proxyId2 == proxyId2;

    public static bool EqualsPair(b2BufferedPair pair1, b2BufferedPair pair2) =>
        pair1.proxyId1 == pair2.proxyId1 && pair1.proxyId2 == pair2.proxyId2;
}
