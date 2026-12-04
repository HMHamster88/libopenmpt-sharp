// Port of soundlib/ModSequence.h and ModSequence.cpp (OpenMPT 0.9.0-pre.13,
// commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;
using System.Collections.Generic;

namespace LibOpenMPT.SoundLib;

internal sealed class ModSequence : List<ushort>
{
    public string Name = string.Empty;
    public ushort RestartPos;
    public Tempo DefaultTempo = new Tempo(125, 0);
    public uint DefaultSpeed = 6;

    public ModSequence()
    {
    }

    public ModSequence(IEnumerable<ushort> orders)
    {
        AddRange(orders);
    }

    public ushort GetLength() => (ushort)Math.Min(Count, (int)SndDefs.MAX_ORDERS);

    public ushort GetLastIndex() => (ushort)(Math.Max((ushort)1, GetLength()) - 1);

    public ushort GetLengthTailTrimmed()
    {
        int end = Count;
        while (end > 0 && this[end - 1] == SndDefs.PATTERNINDEX_INVALID)
            end--;
        return (ushort)end;
    }

    public ushort GetLengthFirstEmpty()
    {
        for (int i = 0; i < Count; i++)
        {
            if (this[i] == SndDefs.PATTERNINDEX_INVALID)
                return (ushort)i;
        }
        return (ushort)Count;
    }

    public void Assign(ushort newSize, ushort pattern)
    {
        Clear();
        for (int i = 0; i < newSize; i++)
            Add(pattern);
    }

    public void PushBack() => PushBack(SndDefs.PATTERNINDEX_INVALID);

    public void PushBack(ushort pattern)
    {
        if (GetLength() < SndDefs.MAX_ORDERS)
            Add(pattern);
    }

    public void Resize(ushort newSize) => Resize(newSize, SndDefs.PATTERNINDEX_INVALID);

    public void Resize(ushort newSize, ushort pattern)
    {
        int target = Math.Min((int)SndDefs.MAX_ORDERS, (int)newSize);
        if (target < Count)
        {
            RemoveRange(target, Count - target);
        }
        else
        {
            while (Count < target)
                Add(pattern);
        }
    }

    public void RemoveRange(ushort posBegin, ushort posEnd)
    {
        if (posBegin >= Count || posEnd <= posBegin)
            return;
        int end = Math.Min((int)posEnd, Count);
        RemoveRange((int)posBegin, end - posBegin);
    }

    public void RemovePattern(ushort pattern)
    {
        for (int i = 0; i < Count; i++)
        {
            if (this[i] == pattern)
                this[i] = SndDefs.PATTERNINDEX_INVALID;
        }
    }

    public void Replace(ushort oldPattern, ushort newPattern)
    {
        if (oldPattern == newPattern)
            return;
        for (int i = 0; i < Count; i++)
        {
            if (this[i] == oldPattern)
                this[i] = newPattern;
        }
    }

    public void Shrink() => Resize(GetLengthTailTrimmed());

    public bool IsValidPat(ushort ord) =>
        ord < Count
        && this[ord] != SndDefs.PATTERNINDEX_INVALID
        && this[ord] != SndDefs.PATTERNINDEX_SKIP;

    public ushort GetPreviousOrderIgnoringSkips(ushort start)
    {
        if (Count == 0)
            return 0;
        int order = Math.Min((int)start, Count - 1);
        while (order > 0 && this[order] == SndDefs.PATTERNINDEX_SKIP)
            order--;
        if (this[order] == SndDefs.PATTERNINDEX_SKIP)
            order = 0;
        return (ushort)order;
    }

    public ushort GetNextOrderIgnoringSkips(ushort start)
    {
        if (Count == 0)
            return 0;
        int order = Math.Min((int)start, Count - 1);
        while (order + 1 < Count && this[order] == SndDefs.PATTERNINDEX_SKIP)
            order++;
        if (this[order] == SndDefs.PATTERNINDEX_SKIP)
            order = Count - 1;
        return (ushort)order;
    }

    public ushort GetFirstValidIndex()
    {
        for (int i = 0; i < Count; i++)
        {
            if (IsValidPat((ushort)i))
                return (ushort)i;
        }
        return SndDefs.ORDERINDEX_INVALID;
    }

    public ushort FindOrder(ushort pattern, ushort startSearchAt = 0, bool searchForward = true)
    {
        if (Count == 0)
            return SndDefs.ORDERINDEX_INVALID;
        if (searchForward)
        {
            for (int i = Math.Min(startSearchAt, Count - 1); i < Count; i++)
            {
                if (this[i] == pattern)
                    return (ushort)i;
            }
        }
        else
        {
            for (int i = Math.Min(startSearchAt, Count - 1); i >= 0; i--)
            {
                if (this[i] == pattern)
                    return (ushort)i;
            }
        }
        return SndDefs.ORDERINDEX_INVALID;
    }

    public void SetDefaultTempo(Tempo tempo)
    {
        DefaultTempo = tempo;
    }

    public void SetDefaultTempoInt(uint tempo)
    {
        DefaultTempo = new Tempo((uint)Math.Min(tempo, ushort.MaxValue), 0);
    }

    public void SetDefaultSpeed(uint speed)
    {
        DefaultSpeed = speed != 0 ? speed : 6;
    }
}

internal sealed class ModSequenceSet
{
    private readonly List<ModSequence> _sequences = new List<ModSequence>();
    private ushort _currentSequence;

    public ModSequenceSet()
    {
        Initialize();
    }

    public void Initialize()
    {
        _sequences.Clear();
        _sequences.Add(new ModSequence());
        _currentSequence = 0;
    }

    public ModSequence Current => _sequences[_currentSequence];

    public ModSequence this[int index] => _sequences[index];

    public int Count => _sequences.Count;

    public ushort GetNumSequences() => (ushort)_sequences.Count;
    public ushort GetCurrentSequenceIndex() => _currentSequence;

    public void SetSequence(ushort sequence)
    {
        if (sequence < _sequences.Count)
            _currentSequence = sequence;
    }

    public ushort AddSequence()
    {
        if (_sequences.Count >= SndDefs.MAX_SEQUENCES)
            return SndDefs.SEQUENCEINDEX_INVALID;
        _sequences.Add(new ModSequence());
        return (ushort)(_sequences.Count - 1);
    }

    public void RemoveSequence(ushort sequence)
    {
        if (sequence >= _sequences.Count || _sequences.Count <= 1)
            return;
        _sequences.RemoveAt(sequence);
        if (_currentSequence >= _sequences.Count)
            _currentSequence = (ushort)(_sequences.Count - 1);
    }
}
