// Port of soundlib/RowVisitor.h / RowVisitor.cpp
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;
using System.Collections.Generic;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    private const ulong Fnv1aBasis = 14695981039346656037UL;
    private const ulong Fnv1aPrime = 1099511628211UL;

    // Stores for every (order, row) combination in the sequence whether it has
    // been visited and, for rows inside pattern loops, which loop states have
    // been seen (as FNV-1a hashes of the per-channel loop counts).
    private bool[][] m_visitedRows = Array.Empty<bool[]>();
    private readonly Dictionary<(uint Order, uint Row), List<ulong>> m_visitedLoopStates = new();

    private static uint VisitedRowsVectorSize(Pattern? pattern) =>
        pattern != null && pattern.IsValid() ? pattern.Rows : 1u;

    /// <summary>Resizes (and optionally clears) the visited-row bookkeeping.</summary>
    private void InitializeVisitedRows(bool reset)
    {
        int endOrder = Order.Current.Count;
        if (reset || m_visitedRows.Length != endOrder)
        {
            m_visitedRows = new bool[endOrder][];
            for (int ord = 0; ord < endOrder; ord++)
            {
                uint pat = Order.Current[ord];
                Pattern? pattern = pat < Patterns.Count ? Patterns[(int)pat] : null;
                m_visitedRows[ord] = new bool[VisitedRowsVectorSize(pattern)];
            }
        }
        if (reset)
            m_visitedLoopStates.Clear();
    }

    private void ResetVisitedRows() => InitializeVisitedRows(true);

    /// <summary>
    /// Marks an order/row combination as visited. Returns true if it had been
    /// visited before with the same pattern-loop state (i.e. the song loops).
    /// </summary>
    private bool VisitRow(uint order, uint row, bool ignoreRow)
    {
        if (order >= Order.Current.Count)
            return false;
        if (order >= m_visitedRows.Length)
            InitializeVisitedRows(false);

        if (row >= m_visitedRows[order].Length)
            return false;

        ulong hash = Fnv1aBasis;
        if (ignoreRow)
            hash = (hash ^ 0xFFu) * Fnv1aPrime;

        for (int chn = 0; chn < GetNumChannels(); chn++)
        {
            byte count = m_PlayState.Chn[chn].nPatternLoopCount;
            if (count != 0)
            {
                hash = (hash ^ (ulong)chn) * Fnv1aPrime;
                hash = (hash ^ count) * Fnv1aPrime;
            }
        }

        var key = (order, row);
        bool oldHadLoops = m_visitedLoopStates.TryGetValue(key, out var loopStates)
                           && loopStates.Count > 0;
        bool newHasLoops = hash != Fnv1aBasis;
        bool wasVisited = m_visitedRows[order][row];

        if (!oldHadLoops && !newHasLoops && wasVisited)
            return true;
        if (oldHadLoops && loopStates!.Contains(hash))
            return true;

        if (oldHadLoops || newHasLoops)
        {
            if (!m_visitedLoopStates.TryGetValue(key, out loopStates))
            {
                loopStates = new List<ulong>();
                m_visitedLoopStates[key] = loopStates;
            }
            // If the row was visited before without loops, keep the empty state
            // so that returning to it plainly is also recognised as a loop.
            if (!oldHadLoops && wasVisited)
                loopStates.Add(Fnv1aBasis);
            loopStates.Add(hash);
        }

        m_visitedRows[order][row] = true;
        return false;
    }

    /// <summary>
    /// Returns false when the song has reached its end (a previously visited
    /// row was reached again and no repeats are left).
    /// </summary>
    private bool CheckSongEnd(uint order, uint row, bool ignoreRow)
    {
        bool overrideLoopCheck = m_nRepeatCount != -1
                                 && (m_PlayState.m_flags & PlayFlags.SONG_PATTERNLOOP) != 0;
        if (overrideLoopCheck || !VisitRow(order, row, ignoreRow))
            return true;

        if (m_nRepeatCount != 0)
        {
            if (m_nRepeatCount > 0)
                m_nRepeatCount--;
            ResetVisitedRows();
            VisitRow(order, row, ignoreRow);
            return true;
        }
        return false;
    }
}
