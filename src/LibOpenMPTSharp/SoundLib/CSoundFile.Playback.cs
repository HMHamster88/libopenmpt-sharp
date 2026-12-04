// Port of the MOD playback path: tick timing, row navigation and note state
// from Sndmix.cpp / Snd_fx.cpp (OpenMPT 0.9.0-pre.13, commit 8647d88).
// The mixer and the remaining effect families are added in later milestones.
// BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    public PlayState m_PlayState = new PlayState();
    public MixerSettings m_MixerSettings = new MixerSettings();
    public SoundFilePlayConfig m_PlayConfig = new SoundFilePlayConfig();
    public ushort m_nMixChannels;
    public uint m_nTempoFactor = 65536;
    public uint m_nFreqFactor = 65536;
    public int m_nRepeatCount;

    /// <summary>
    /// Raised when a new row is about to be processed, before its audio is mixed.
    /// Arguments are (order, pattern, row).
    /// </summary>
    public event Action<int, int, int>? RowStarted;

    public void InitPlayback(int sampleRate, int channels = 2)
    {
        m_MixerSettings.gdwMixingFreq = (uint)sampleRate;
        m_MixerSettings.gnChannels = (uint)channels;

        m_PlayState = new PlayState();
        for (ushort i = 0; i < SndDefs.MAX_CHANNELS; i++)
        {
            m_PlayState.Chn[i].Reset(ModChannel.ResetFlags.resetSetPosFull, this, i, ChannelFlags.CHN_SYNCMUTE);
            m_PlayState.ChnMix[i] = i;
        }

        m_PlayState.m_nGlobalVolume = (int)m_nDefaultGlobalVolume;
        m_PlayState.ResetGlobalVolumeRamping();
        m_PlayState.m_nMusicSpeed = Order.Current.DefaultSpeed;
        if (m_PlayState.m_nMusicSpeed == 0)
            m_PlayState.m_nMusicSpeed = 6;
        m_PlayState.m_nMusicTempo = Order.Current.DefaultTempo;
        if (m_PlayState.m_nMusicTempo.GetRaw() == 0)
            m_PlayState.m_nMusicTempo = new Tempo(125, 0);

        if (m_nTempoMode == TempoMode.Modern && m_nDefaultRowsPerBeat == 0)
            m_nDefaultRowsPerBeat = 1;
        m_PlayState.m_nCurrentRowsPerBeat = m_nDefaultRowsPerBeat;
        m_PlayState.m_nCurrentRowsPerMeasure = m_nDefaultRowsPerMeasure;

        m_PlayState.m_nNextOrder = 0;
        m_PlayState.m_nNextRow = 0;
        m_PlayState.m_nRow = 0;
        m_PlayState.m_nCurrentOrder = 0;
        m_PlayState.m_nPattern = 0;
        m_PlayState.m_nTickCount = PlayState.TicksRowFinished;
        m_PlayState.m_nBufferCount = 0;
        m_PlayState.m_lTotalSampleCount = 0;
        m_PlayState.m_nPatternDelay = 0;
        m_PlayState.m_nFrameDelay = 0;

        ResetVisitedRows();
        m_nMixChannels = 0;
        RecalculateSamplesPerTick();
    }

    public double PositionSeconds => m_MixerSettings.gdwMixingFreq > 0
        ? m_PlayState.m_lTotalSampleCount / (double)m_MixerSettings.gdwMixingFreq
        : 0;

    public uint RenderedFrames => m_PlayState.m_lTotalSampleCount;

    public uint CurrentOrder => m_PlayState.m_nCurrentOrder;
    public uint CurrentPattern => m_PlayState.m_nPattern;
    public uint CurrentRow => m_PlayState.m_nRow;
    public uint CurrentSpeed => m_PlayState.m_nMusicSpeed;
    public Tempo CurrentTempo => m_PlayState.m_nMusicTempo;

    /// <summary>True once playback has reached the end and repeat is disabled.</summary>
    public bool IsEnded => (m_PlayState.m_flags & PlayFlags.SONG_ENDREACHED) != 0;

    /// <summary>True when reach-the-end wrapping is enabled.</summary>
    public bool IsRepeatEnabled => m_nRepeatCount < 0;

    /// <summary>
    /// Enables or disables wrapping at the song's restart point. Disabling
    /// repeat leaves an already-finished song in the ended state.
    /// </summary>
    public void SetRepeat(bool repeat)
    {
        m_nRepeatCount = repeat ? -1 : 0;
        if (repeat)
            m_PlayState.m_flags &= ~PlayFlags.SONG_ENDREACHED;
    }

    /// <summary>
    /// Restarts playback at an order/row without re-parsing the module. The
    /// position counter starts at 0 and channels, speed, tempo and the visited
    /// row set are reset, matching the native seek path.
    /// </summary>
    public void SeekToOrderRow(int order, int row) => SeekToOrderRow(order, row, 0, 0);

    /// <summary>
    /// Restarts playback at an order/row with an explicit speed/tempo, for
    /// hosts that know the values in effect at the target (a plain reset would
    /// use the module defaults and can change the playback rate).
    /// </summary>
    public void SeekToOrderRow(int order, int row, int speed, int tempo)
    {
        int orderCount = Order.Current.Count;
        if (orderCount == 0)
            return;

        int targetOrder = Math.Clamp(order, 0, orderCount - 1);
        ushort pattern = Order.Current[targetOrder];
        uint patternRows = pattern < Patterns.Count && Patterns[(int)pattern].IsValid()
            ? Patterns[(int)pattern].Rows
            : 0;
        int targetRow = patternRows > 0
            ? Math.Clamp(row, 0, (int)patternRows - 1)
            : 0;

        for (ushort chn = 0; chn < SndDefs.MAX_CHANNELS; chn++)
        {
            m_PlayState.Chn[chn].Reset(ModChannel.ResetFlags.resetSetPosFull, this, chn, ChannelFlags.CHN_SYNCMUTE);
            m_PlayState.ChnMix[chn] = chn;
        }

        m_PlayState.m_nGlobalVolume = (int)m_nDefaultGlobalVolume;
        m_PlayState.ResetGlobalVolumeRamping();
        m_PlayState.m_nMusicSpeed = speed > 0 ? (uint)speed : Order.Current.DefaultSpeed;
        if (m_PlayState.m_nMusicSpeed == 0)
            m_PlayState.m_nMusicSpeed = 6;
        m_PlayState.m_nMusicTempo = tempo > 0 ? new Tempo((uint)tempo, 0) : Order.Current.DefaultTempo;
        if (m_PlayState.m_nMusicTempo.GetRaw() == 0)
            m_PlayState.m_nMusicTempo = new Tempo(125, 0);
        m_PlayState.m_nCurrentRowsPerBeat = m_nDefaultRowsPerBeat;
        m_PlayState.m_nCurrentRowsPerMeasure = m_nDefaultRowsPerMeasure;
        m_PlayState.m_dBufferDiff = 0;

        m_PlayState.m_nCurrentOrder = (ushort)targetOrder;
        m_PlayState.m_nNextOrder = (ushort)targetOrder;
        m_PlayState.m_nRow = (ushort)targetRow;
        m_PlayState.m_nNextRow = (ushort)targetRow;
        m_PlayState.m_nPattern = pattern < Patterns.Count ? (uint)pattern : 0u;
        m_PlayState.m_nTickCount = PlayState.TicksRowFinished;
        m_PlayState.m_nBufferCount = 0;
        m_PlayState.m_lTotalSampleCount = 0;
        m_PlayState.m_nPatternDelay = 0;
        m_PlayState.m_nFrameDelay = 0;
        m_PlayState.m_breakRow = SndDefs.ROWINDEX_INVALID;
        m_PlayState.m_posJump = SndDefs.ORDERINDEX_INVALID;
        m_PlayState.m_flags &= ~(PlayFlags.SONG_ENDREACHED | PlayFlags.SONG_BREAKTOROW | PlayFlags.SONG_PATTERNLOOP);

        ResetVisitedRows();
        m_nMixChannels = 0;
        RecalculateSamplesPerTick();
    }

    /// <summary>Mutes or unmutes one pattern channel without stopping it.</summary>
    public void SetChannelMute(int channel, bool muted)
    {
        if ((uint)channel >= GetNumChannels() || channel >= ChnSettings.Count)
            return;

        if (muted)
        {
            ChnSettings[channel].dwFlags |= ChannelFlags.CHN_MUTE;
            m_PlayState.Chn[channel].dwFlags |= ChannelFlags.CHN_MUTE | ChannelFlags.CHN_SYNCMUTE;
        }
        else
        {
            ChnSettings[channel].dwFlags &= ~ChannelFlags.CHN_MUTE;
            m_PlayState.Chn[channel].dwFlags &= ~(ChannelFlags.CHN_MUTE | ChannelFlags.CHN_SYNCMUTE);
        }
    }

    /// <summary>Returns the mute state for one pattern channel.</summary>
    public bool GetChannelMute(int channel)
    {
        if ((uint)channel >= GetNumChannels() || channel >= ChnSettings.Count)
            return false;
        return (ChnSettings[channel].dwFlags & ChannelFlags.CHN_MUTE) != 0
               || (m_PlayState.Chn[channel].dwFlags & (ChannelFlags.CHN_MUTE | ChannelFlags.CHN_SYNCMUTE)) != 0;
    }

    /// <summary>Advances exactly one tick without mixing audio.</summary>
    public bool AdvanceTick()
    {
        if ((m_PlayState.m_flags & PlayFlags.SONG_ENDREACHED) != 0)
            return false;

        if (!ReadNote())
        {
            m_PlayState.m_flags |= PlayFlags.SONG_ENDREACHED;
            return false;
        }

        m_PlayState.m_lTotalSampleCount = unchecked(m_PlayState.m_lTotalSampleCount + m_PlayState.m_nBufferCount);
        m_PlayState.m_nBufferCount = 0;
        return true;
    }

    public bool ReadNote()
    {
        for (int chn = 0; chn < m_PlayState.Chn.Length; chn++)
            m_PlayState.Chn[chn].dwOldFlags = m_PlayState.Chn[chn].dwFlags;
        if (!ProcessRow())
            return false;
        if (m_PlayState.m_nMusicTempo.GetRaw() == 0)
            return false;

        m_PlayState.m_nSamplesPerTick = GetTickDuration(m_PlayState);
        m_PlayState.m_nBufferCount = m_PlayState.m_nSamplesPerTick;

        SetupMixerChannels();
        return true;
    }

    public uint GetTickDuration(PlayState playState)
    {
        uint rawTempo = playState.m_nMusicTempo.GetRaw();
        if (rawTempo == 0)
            rawTempo = 1250000;

        uint retval;
        switch (m_nTempoMode)
        {
            case TempoMode.Alternative:
                retval = Util.MulDivUnsigned(
                    m_MixerSettings.gdwMixingFreq, Tempo.FractFact, Math.Max(1u, rawTempo));
                break;

            case TempoMode.Modern:
            {
                uint rowsPerBeat = playState.m_nCurrentRowsPerBeat != 0
                    ? playState.m_nCurrentRowsPerBeat
                    : 4;
                double accurateBufferCount = (double)m_MixerSettings.gdwMixingFreq
                    * (60.0 / (playState.m_nMusicTempo.ToDouble()
                               * (double)(playState.m_nMusicSpeed * rowsPerBeat)));
                TempoSwing swing = GetTempoSwing(playState);
                if (swing.Count != 0)
                {
                    uint swingFactor = swing[(int)(playState.m_nRow % (uint)swing.Count)];
                    accurateBufferCount = accurateBufferCount * swingFactor / (double)TempoSwing.Unity;
                }
                uint bufferCount = (uint)(int)accurateBufferCount;
                playState.m_dBufferDiff += accurateBufferCount - bufferCount;
                if (playState.m_dBufferDiff >= 1)
                {
                    bufferCount++;
                    playState.m_dBufferDiff--;
                }
                else if (playState.m_dBufferDiff <= -1)
                {
                    bufferCount--;
                    playState.m_dBufferDiff++;
                }
                retval = bufferCount;
                break;
            }

            case TempoMode.Classic:
            default:
                retval = Util.MulDivUnsigned(
                    m_MixerSettings.gdwMixingFreq, 5 * Tempo.FractFact,
                    Math.Max(1u, rawTempo << 1));
                break;
        }

        retval = Util.MulDivRUnsigned(retval, m_nTempoFactor, 65536);
        return retval == 0 ? 1u : retval;
    }

    public void RecalculateSamplesPerTick()
    {
        uint rawTempo = m_PlayState.m_nMusicTempo.GetRaw();
        if (rawTempo == 0)
            rawTempo = 1250000;

        uint retval;
        switch (m_nTempoMode)
        {
            case TempoMode.Modern:
            {
                uint rowsPerBeat = m_PlayState.m_nCurrentRowsPerBeat != 0
                    ? m_PlayState.m_nCurrentRowsPerBeat
                    : 4;
                retval = Util.MulDivUnsigned(
                    m_MixerSettings.gdwMixingFreq, 60 * Tempo.FractFact,
                    Math.Max(1u, m_PlayState.m_nMusicSpeed * rowsPerBeat * rawTempo));
                break;
            }
            case TempoMode.Alternative:
                retval = Util.MulDivUnsigned(
                    m_MixerSettings.gdwMixingFreq, Tempo.FractFact, Math.Max(1u, rawTempo));
                break;
            case TempoMode.Classic:
            default:
                retval = Util.MulDivUnsigned(
                    m_MixerSettings.gdwMixingFreq, 5 * Tempo.FractFact,
                    Math.Max(1u, rawTempo << 1));
                break;
        }

        retval = Util.MulDivRUnsigned(retval, m_nTempoFactor, 65536);
        m_PlayState.m_nSamplesPerTick = retval == 0 ? 1u : retval;
    }

    private void SetupMixerChannels()
    {
        int count = 0;
        for (ushort chn = 0; chn < m_PlayState.Chn.Length; chn++)
        {
            ModChannel channel = m_PlayState.Chn[chn];
            if (channel.nMasterChn != 0 && chn < GetNumChannels()
                && channel.nnaChannelAge < uint.MaxValue)
                channel.nnaChannelAge++;
            // Stopped virtual channels are only skipped when they have no
            // trailing EndChannelOfs offset left to emit (native re-adds them
            // to the mix list otherwise, so the click tail is chunk-invariant).
            if (chn >= GetNumChannels() && channel.nLength == 0
                && channel.nLOfs == 0 && channel.nROfs == 0)
                continue;
            if ((channel.dwFlags & (ChannelFlags.CHN_MUTE | ChannelFlags.CHN_SYNCMUTE)) != 0)
                continue;
            channel.nRampLength = 0;
            // Native ProcessTick resets the channel increment every tick and
            // only recomputes it for channels that have a playing sample.
            channel.increment.Set(0);
            channel.nRealPan = channel.nPan;
            channel.nRealVolume = 0;
            channel.newLeftVol = 0;
            channel.newRightVol = 0;

            if (channel.pModInstrument != null
                && m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling])
            {
                // IT mode advances envelope positions before evaluating them.
                IncrementEnvelopePositions(channel);
            }

            ProcessPanningEnvelope(channel);

            int channelVolume = channel.nVolume;
            ProcessTremolo(channel, ref channelVolume);
            ProcessTremor(channel, ref channelVolume);
            channelVolume = Util.Clip(channelVolume, 0, 256) << 6;
            if (channel.pModInstrument != null)
            {
                ProcessVolumeEnvelope(channel, ref channelVolume);
                ProcessInstrumentFade(channel, ref channelVolume);
            }
            else
            {
                // Native "No Envelope: key off => note cut": channels without an
                // instrument (MOD/S3M, and NNA/note-fade copies) are silenced when
                // CHN_NOTEFADE is set, so the volume ramp becomes a crossfade.
                if ((channel.dwFlags & ChannelFlags.CHN_NOTEFADE) != 0)
                {
                    channel.nFadeOutVol = 0;
                    channelVolume = 0;
                }
            }

            // Native stops a note-faded channel once its fade-out volume and
            // both ramped channel volumes are zero. leftVol/rightVol are kept
            // up to date by the mixer, so this is checked per tick exactly like
            // ProcessTick's "Prevent notes to be stopped after a fadeout" check.
            if ((channel.dwFlags & ChannelFlags.CHN_NOTEFADE) != 0
                && (channel.nFadeOutVol | channel.leftVol | channel.rightVol) == 0
                && !m_playBehaviour[(int)PlayBehaviour.kFT2ProcessSilentChannels])
            {
                channel.nLength = 0;
                channel.nROfs = channel.nLOfs = 0;
            }

            int period = channel.nPeriod;
            if (period < (int)m_nMinPeriod)
                period = (int)m_nMinPeriod;
            ProcessArpeggio(chn, ref period);
            ApplyAmigaLimits(channel, ref period);
            ProcessVibrato(chn, ref period);
            ProcessPitchEnvelope(channel, ref period);
            int periodFrac = 0;
            ProcessSampleAutoVibrato(channel, ref period, ref periodFrac);
            if (period <= (int)m_nMinPeriod)
                period = (int)m_nMinPeriod;

            if (period != 0 && channel.nLength != 0 && channel.pModSample != null)
            {
                int vol = channelVolume;
                channel.nRealVolume = Util.MulDiv(
                    vol * (int)SndDefs.MAX_GLOBAL_VOLUME,
                    channel.nGlobalVol * channel.nInsVol,
                    1 << 20);

                var (increment, _) = GetChannelIncrement(channel, (uint)period, periodFrac);
                if (increment.IsZero())
                    increment.Set(0, 1);
                if ((channel.dwFlags & ChannelFlags.CHN_PINGPONGFLAG) != 0)
                    increment = -increment;
                channel.increment = increment;

                ProcessPanbrello(channel);

                uint masterVol = m_nSamplePreAmp;
                int pan = Util.Clip(channel.nRealPan, 0, 256);
                int realVol = (channel.nRealVolume * (int)masterVol) / 128;
                if (!m_PlayConfig.UseGlobalPreAmp)
                    realVol /= 2;
                if (m_PlayConfig.PanningMode == PanningMode.FT2Panning)
                {
                    int ft2Pan = Math.Min(pan, 255);
                    int panL = ft2Pan > 0 ? Tables.XMPanningTable[256 - ft2Pan] : 65536;
                    int panR = Tables.XMPanningTable[ft2Pan];
                    channel.newLeftVol = (realVol * panL) / 65536;
                    channel.newRightVol = (realVol * panR) / 65536;
                }
                else
                {
                    channel.newLeftVol = (realVol * (256 - pan)) / 256;
                    channel.newRightVol = (realVol * pan) / 256;
                }
                int extraAttenuation = m_PlayConfig.ExtraSampleAttenuation;
                channel.newLeftVol /= 1 << extraAttenuation;
                channel.newRightVol /= 1 << extraAttenuation;
                if ((channel.dwFlags & ChannelFlags.CHN_SURROUND) != 0 && m_MixerSettings.gnChannels == 2)
                    channel.newRightVol = -channel.newRightVol;
            }
            else
            {
                channel.leftVol = channel.rightVol = 0;
                channel.nLength = 0;
            }

            if ((channel.nRealVolume | channel.rightVol | channel.leftVol) != 0)
                channel.dwFlags |= ChannelFlags.CHN_VOLUMERAMP;
            else
                channel.dwFlags &= ~ChannelFlags.CHN_VOLUMERAMP;
            ProcessRamping(channel);

            channel.pCurrentSample =
                (channel.pModSample != null
                 && channel.pModSample.HasSampleData()
                 && channel.nLength != 0
                 && !channel.increment.IsZero())
                    ? channel.pModSample
                    : null;

            // Native ProcessTick: stop NNA channels that are effectively
            // muted (zero note/global/instrument volume) so they can be reused.
            if (chn >= GetNumChannels() && channel.pCurrentSample != null
                && (channel.nVolume == 0 || channel.nGlobalVol == 0 || channel.nInsVol == 0))
            {
                channel.nLength = 0;
            }

            if (channel.pModInstrument != null
                && !m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling])
            {
                IncrementEnvelopePositions(channel);
            }

            m_PlayState.ChnMix[count++] = chn;
        }
        m_nMixChannels = (ushort)count;
    }

    public bool PeriodsAreFrequencies() =>
        m_playBehaviour[(int)PlayBehaviour.kPeriodsAreHertz] && !UseFinetuneAndTranspose();

    public (SamplePosition increment, uint freq) GetChannelIncrement(ModChannel chn, uint period, int periodFrac)
    {
        uint freq = GetFreqFromPeriod(period, (uint)chn.nC5Speed, periodFrac);
        if (chn.microTuning != 0)
        {
            int finetune = chn.microTuning;
            if (chn.pModInstrument != null)
                finetune *= chn.pModInstrument.midiPWD;
            if (finetune != 0)
                freq = Util.SaturateRoundUInt(freq * Math.Pow(2.0, finetune / (12.0 * 256.0 * 128.0)));
        }
        if (freq > int.MaxValue)
            freq = int.MaxValue;
        return (SamplePosition.Ratio(freq, (m_MixerSettings.gdwMixingFreq << SndDefs.FREQ_FRACBITS)), freq);
    }

    public uint GetFreqFromPeriod(uint period, uint c5speed, int periodFrac)
    {
        if (period == 0)
            return 0;

        if ((GetType() & (ModType.XM | ModType.MTM)) != 0
            || ((m_SongFlags & SongFlags.SONG_LINEARSLIDES) != 0 && UseFinetuneAndTranspose()))
        {
            if ((m_SongFlags & SongFlags.SONG_LINEARSLIDES) != 0)
            {
                if (period > 29 * 768)
                    return 0;
                uint octave = (period / 768) + 2;
                return (Tables.XMLinearTable[period % 768] << (SndDefs.FREQ_FRACBITS + 2)) >> (int)octave;
            }
            if (period == 0)
                period = 1;
            return (uint)(((8363 * 1712L) << SndDefs.FREQ_FRACBITS) / period);
        }

        if (UseFinetuneAndTranspose())
            return (uint)(((3546895L * 4) << SndDefs.FREQ_FRACBITS) / period);

        Util.LimitMax(ref period, uint.MaxValue >> 8);
        if (PeriodsAreFrequencies())
        {
            return (uint)((((ulong)period << 8) + (uint)periodFrac) >> (8 - SndDefs.FREQ_FRACBITS));
        }
        if ((m_SongFlags & SongFlags.SONG_LINEARSLIDES) != 0)
        {
            if (c5speed == 0)
                c5speed = 8363;
            return Util.MulDivUnsigned(c5speed, (1712u << 8) << SndDefs.FREQ_FRACBITS, (period << 8) + (uint)periodFrac);
        }
        return Util.MulDivUnsigned(8363, (1712u << 8) << SndDefs.FREQ_FRACBITS, (period << 8) + (uint)periodFrac);
    }

    public uint GetPeriodFromNote(uint note, int nFineTune, uint nC5Speed)
    {
        if (note == ModCommand.NOTE_NONE || note >= ModCommand.NOTE_MIN_SPECIAL)
            return 0;
        note -= ModCommand.NOTE_MIN;

        if (!UseFinetuneAndTranspose())
        {
            if (nC5Speed == 0)
                nC5Speed = 8363;
            if (PeriodsAreFrequencies())
            {
                // Compute everything in Hertz rather than periods.
                uint freq = Util.MulDivUnsigned(
                    nC5Speed,
                    unchecked(Tables.LinearSlideUpTable[(note % 12) * 16] << (int)(note / 12)),
                    65536 << 5);
                Util.LimitMax(ref freq, (uint)int.MaxValue);
                return freq;
            }
            if ((m_SongFlags & SongFlags.SONG_LINEARSLIDES) != 0)
                return (uint)((Tables.FreqS3MTable[note % 12] << 5) >> (int)(note / 12));
            Util.LimitMax(ref nC5Speed, uint.MaxValue >> (int)(note / 12));
            return Util.MulDivUnsigned(8363, (uint)(Tables.FreqS3MTable[note % 12] << 5), nC5Speed << (int)(note / 12));
        }

            if ((GetType() & (ModType.XM | ModType.MTM)) != 0 || (m_SongFlags & SongFlags.SONG_LINEARSLIDES) != 0)
            {
                if (note < 12)
                    note = 12;
                note -= 12;
                if (GetType() == ModType.MTM)
                    nFineTune *= 16;
                else if (m_playBehaviour[(int)PlayBehaviour.kFT2FinetunePrecision])
                    nFineTune &= ~7;
                if ((m_SongFlags & SongFlags.SONG_LINEARSLIDES) != 0)
            {
                int l = (int)(((120 - note) << 6) - (nFineTune / 2));
                if (l < 1)
                    l = 1;
                return (uint)l;
            }
            int finetune = nFineTune;
            uint rnote = (note % 12) << 3;
            uint roct = note / 12;
            int rfine = finetune / 16;
            int i = (int)rnote + rfine + 8;
            i = Util.Clip(i, 0, 103);
            uint per1 = Tables.XMPeriodTable[i];
            if (finetune < 0)
            {
                rfine--;
                finetune = -finetune;
            }
            else
            {
                rfine++;
            }
            i = (int)rnote + rfine + 8;
            i = Util.Clip(i, 0, 103);
            uint per2 = Tables.XMPeriodTable[i];
            rfine = finetune & 0x0F;
            per1 *= (uint)(16 - rfine);
            per2 *= (uint)rfine;
            return ((per1 + per2) << 1) >> (int)roct;
        }

        nFineTune = Tables.XM2MODFineTune(nFineTune);
        if (nFineTune != 0 || note < 24 || note >= 24 + (uint)Tables.ProTrackerPeriodTable.Length)
            return (uint)((Tables.ProTrackerTunedPeriods[nFineTune * 12 + (int)(note % 12)] << 5) >> (int)(note / 12));
        return (uint)(Tables.ProTrackerPeriodTable[(int)note - 24] << 2);
    }

    public bool ProcessRow()
    {
        while (unchecked(++m_PlayState.m_nTickCount) >= m_PlayState.TicksOnRow())
        {
            bool breakRow = (m_PlayState.m_flags & PlayFlags.SONG_BREAKTOROW) != 0;
            bool patternLoop = (m_PlayState.m_flags & PlayFlags.SONG_PATTERNLOOP) != 0;
            bool ignoreRow = m_PlayState.m_nPatternDelay > 1 && breakRow && GetType() == ModType.MOD;

            m_PlayState.m_nPatternDelay = 0;
            m_PlayState.m_nFrameDelay = 0;
            m_PlayState.m_nTickCount = 0;
            m_PlayState.m_nRow = m_PlayState.m_nNextRow;
            m_PlayState.m_nCurrentOrder = m_PlayState.m_nNextOrder;

            if (!patternLoop)
            {
                uint songEnd = (uint)Order.Current.Count;
                uint pattern = m_PlayState.m_nCurrentOrder < songEnd
                    ? Order.Current[m_PlayState.m_nCurrentOrder]
                    : SndDefs.PATTERNINDEX_INVALID;
                if (pattern < Patterns.Count && !Patterns[(int)pattern].IsValid())
                    pattern = SndDefs.PATTERNINDEX_SKIP;

                int guard = 0;
                while (pattern >= Patterns.Count)
                {
                    if (pattern == SndDefs.PATTERNINDEX_INVALID || m_PlayState.m_nCurrentOrder >= songEnd)
                    {
                        ushort restart = Order.Current.RestartPos;
                        if (restart == 0 && m_PlayState.m_nCurrentOrder <= songEnd && m_PlayState.m_nCurrentOrder > 0)
                        {
                            for (int ord = m_PlayState.m_nCurrentOrder - 1; ord > 0; ord--)
                            {
                                if (Order.Current[ord] == SndDefs.PATTERNINDEX_INVALID)
                                {
                                    restart = (ushort)(ord + 1);
                                    break;
                                }
                            }
                        }

                        if (restart == 0 && (m_PlayState.m_flags & PlayFlags.SONG_BREAKTOROW) == 0)
                        {
                            m_PlayState.m_nMusicSpeed = Order.Current.DefaultSpeed;
                            m_PlayState.m_nMusicTempo = Order.Current.DefaultTempo;
                            m_PlayState.m_nGlobalVolume = (int)m_nDefaultGlobalVolume;
                            m_PlayState.ResetGlobalVolumeRamping();
                        }

                        m_PlayState.m_nCurrentOrder = restart;
                        m_PlayState.m_flags &= ~PlayFlags.SONG_BREAKTOROW;
                        while (m_PlayState.m_nCurrentOrder < Order.Current.Count
                               && Order.Current[m_PlayState.m_nCurrentOrder] == SndDefs.PATTERNINDEX_SKIP)
                        {
                            m_PlayState.m_nCurrentOrder++;
                        }

                        if (m_PlayState.m_nCurrentOrder >= Order.Current.Count
                            || !Order.Current.IsValidPat(m_PlayState.m_nCurrentOrder))
                        {
                            return false;
                        }
                    }
                    else
                    {
                        m_PlayState.m_nCurrentOrder++;
                    }

                    pattern = m_PlayState.m_nCurrentOrder < Order.Current.Count
                        ? Order.Current[m_PlayState.m_nCurrentOrder]
                        : SndDefs.PATTERNINDEX_INVALID;
                    if (pattern < Patterns.Count && !Patterns[(int)pattern].IsValid())
                        pattern = SndDefs.PATTERNINDEX_SKIP;

                    if (++guard > SndDefs.MAX_ORDERS)
                        return false;
                }

                m_PlayState.m_nPattern = pattern;
                m_PlayState.m_nNextOrder = m_PlayState.m_nCurrentOrder;
            }

            if (m_PlayState.m_nPattern >= Patterns.Count || !Patterns[(int)m_PlayState.m_nPattern].IsValid())
                return false;
            Pattern currentPattern = Patterns[(int)m_PlayState.m_nPattern];
            if (m_PlayState.m_nRow >= currentPattern.Rows)
                m_PlayState.m_nRow = 0;

            // Native RowVisitor: stop when a previously visited row is reached
            // again (with the same pattern-loop state) and no repeats remain.
            if (!CheckSongEnd(m_PlayState.m_nCurrentOrder, m_PlayState.m_nRow, ignoreRow))
                return false;

            RowStarted?.Invoke(m_PlayState.m_nCurrentOrder, (int)m_PlayState.m_nPattern, (int)m_PlayState.m_nRow);

            SetupNextRow(patternLoop);

            // Native ProcessRow: update the time signature after the row
            // transition so Modern tempo uses the new pattern's rows/beat.
            UpdateTimeSignature();

            for (ushort chn = 0; chn < GetNumChannels(); chn++)
            {
                ModChannel channel = m_PlayState.Chn[chn];
                channel.dwFlags &= ~(ChannelFlags.CHN_VIBRATO | ChannelFlags.CHN_TREMOLO);
                channel.nCommand = (byte)EffectCommand.CMD_NONE;
                channel.rowCommand = currentPattern.GetCommand(m_PlayState.m_nRow, chn);
            }

            if (ignoreRow)
            {
                m_PlayState.m_nTickCount = m_PlayState.m_nMusicSpeed;
                continue;
            }
            break;
        }

        if (m_PlayState.m_nMusicSpeed == 0)
            m_PlayState.m_nMusicSpeed = 1;

        if (m_PlayState.m_nTickCount != 0)
        {
            m_PlayState.m_flags &= ~PlayFlags.SONG_FIRSTTICK;
            if ((GetType() & ModType.XM) == 0
                && (GetType() != ModType.MOD || (m_SongFlags & SongFlags.SONG_PT_MODE) != 0)
                && m_PlayState.m_nTickCount < m_PlayState.TicksOnRow())
            {
                if (m_PlayState.m_nTickCount % (m_PlayState.m_nMusicSpeed + m_PlayState.m_nFrameDelay) == 0)
                    m_PlayState.m_flags |= PlayFlags.SONG_FIRSTTICK;
            }
        }
        else
        {
            m_PlayState.m_flags |= PlayFlags.SONG_FIRSTTICK;
            m_PlayState.m_flags &= ~PlayFlags.SONG_BREAKTOROW;
        }

        return ProcessEffects();
    }

    private void SetupNextRow(bool patternLoop)
    {
        m_PlayState.m_nNextRow = m_PlayState.m_nRow + 1;
        if (m_PlayState.m_nNextRow >= Patterns[(int)m_PlayState.m_nPattern].Rows)
        {
            if (!patternLoop)
                m_PlayState.m_nNextOrder = (ushort)(m_PlayState.m_nCurrentOrder + 1);
            m_PlayState.m_nNextRow = 0;
        }
    }

    private bool ProcessEffects()
    {
        m_PlayState.m_breakRow = SndDefs.ROWINDEX_INVALID;
        m_PlayState.m_patLoopRow = SndDefs.ROWINDEX_INVALID;
        m_PlayState.m_posJump = SndDefs.ORDERINDEX_INVALID;

        bool firstTick = (m_PlayState.m_flags & PlayFlags.SONG_FIRSTTICK) != 0;

        for (ushort chnIndex = 0; chnIndex < GetNumChannels(); chnIndex++)
        {
            bool mutedChannel = m_playBehaviour[(int)PlayBehaviour.kST3NoMutedChannels]
                                && (ChnSettings[chnIndex].dwFlags & ChannelFlags.CHN_MUTE) != 0;

            ModChannel chn = m_PlayState.Chn[chnIndex];
            if (chn.rowCommand.IsEmpty())
                continue;
            uint tickCount = m_PlayState.m_nTickCount % (m_PlayState.m_nMusicSpeed + m_PlayState.m_nFrameDelay);
            uint param = chn.rowCommand.param;
            uint instr = chn.rowCommand.instr;
            VolumeCommand volcmd = chn.rowCommand.volcmd;
            uint vol = chn.rowCommand.vol;
            EffectCommand cmd = chn.rowCommand.command;
            bool bPorta = chn.rowCommand.IsTonePortamento();
            uint nStartTick = 0;
            int numTicks = (int)(m_PlayState.m_nMusicSpeed + m_PlayState.m_nFrameDelay);
            chn.isFirstTick = firstTick;

            if (cmd == EffectCommand.CMD_MODCMDEX)
            {
                if (param == 0)
                    param = chn.nOldCmdEx;
                else
                    chn.nOldCmdEx = (byte)param;

                if ((param & 0xF0) == 0xD0)
                {
                    if ((param & 0x0F) < (uint)numTicks)
                        nStartTick = param & 0x0F;
                }
                else if (firstTick)
                {
                    if ((param & 0xF0) == 0xE0)
                        m_PlayState.m_nPatternDelay = 1 + (param & 0x0F);
                    else if ((param & 0xF0) == 0x60)
                        PatternLoop(chn, (byte)(param & 0x0F));
                }
            }
            else if (cmd == EffectCommand.CMD_S3MCMDEX)
            {
                // ST3 note delay (SDx) uses the low nibble of the S3M command.
                if ((param & 0xF0) == 0xD0 && (param & 0x0F) < numTicks)
                    nStartTick = param & 0x0F;
            }

            bool triggerNote = m_PlayState.m_nTickCount == nStartTick;

            // ProTracker: with a note delay, sample properties are still loaded
            // on the first tick (native ReadNote's SONG_PT_MODE block). The
            // stacked offset is cleared whenever an instrument number is
            // present, even if the note triggers normally.
            if ((m_SongFlags & SongFlags.SONG_PT_MODE) != 0 && instr != 0
                && m_PlayState.m_nTickCount == 0)
            {
                chn.prevNoteOffset = 0;
                if (!triggerNote && chn.IsSamplePlaying() && instr <= GetNumSamples())
                {
                    chn.nNewIns = (byte)instr;
                    chn.swapSampleIndex = (ushort)instr;
                    ModSample smp = Samples[(int)instr];
                    chn.nVolume = smp.nVolume;
                    chn.nFineTune = smp.nFineTune;
                }
            }

            if (triggerNote)
                HandleNote(chn, chnIndex, (byte)instr, volcmd, (byte)vol, cmd, (byte)param, bPorta);

            if (mutedChannel)
            {
                // Notes and volume columns are still processed on muted S3M
                // channels, but the effect column is ignored.
                continue;
            }

            ProcessVolumeColumn(chn, volcmd, (byte)vol, firstTick, triggerNote);
            ProcessModEffect(chn, cmd, (byte)param, volcmd, (byte)vol, firstTick, triggerNote);

            if (m_playBehaviour[(int)PlayBehaviour.kST3EffectMemory]
                && cmd != EffectCommand.CMD_NONE && chn.rowCommand.param != 0)
            {
                UpdateS3MEffectMemory(chn, chn.rowCommand.param);
            }

            if (cmd == EffectCommand.CMD_TEMPO)
                SetTempo(chn, param);

            if (firstTick)
            {
                switch (cmd)
                {
                    case EffectCommand.CMD_SPEED:
                        SetSpeed(param);
                        break;
                    case EffectCommand.CMD_POSITIONJUMP:
                        PositionJump((byte)param);
                        break;
                    case EffectCommand.CMD_PATTERNBREAK:
                        m_PlayState.m_breakRow = (uint)param;
                        break;
                }
            }
        }

        if (firstTick)
        {
            if (HandleNextRow())
                m_PlayState.m_flags |= PlayFlags.SONG_BREAKTOROW;
        }

        return true;
    }

    private int GetChannelIndex(ModChannel chn)
    {
        for (int i = 0; i < m_PlayState.Chn.Length; i++)
        {
            if (ReferenceEquals(m_PlayState.Chn[i], chn))
                return i;
        }
        return 0;
    }

    private void HandleItNote(ModChannel chn, ushort chnIndex, byte instr, VolumeCommand volcmd, byte vol, bool bPorta)
    {
        byte note = chn.rowCommand.note;
        chn.isPaused = false;

        if (!ModCommand.IsNote(note) && !ModCommand.IsSpecialNote(note) && instr == 0)
            return;

        if (!bPorta && ModCommand.IsNote(note))
            CheckNna(chnIndex, instr, note);
        if (ModCommand.IsNote(note))
            RestorePanAndFilter(chn);

        // Native NoteChange handles KEYOFF/NOTECUT/FADE without an instrument
        // number directly, without going through InstrumentChange, so the
        // current sample, instrument and envelopes stay untouched.
        if (instr == 0 && note >= ModCommand.NOTE_MIN_SPECIAL)
        {
            bool isItType = (GetType() & (ModType.IT | ModType.MPT)) != 0;
            // Native NoteChange: key-off runs KeyOff() for every format, while
            // a note cut / note fade only does so outside IT-compatible mode.
            if (note == ModCommand.NOTE_KEYOFF || !isItType)
                KeyOff(chn);
            else
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;

            if (note == ModCommand.NOTE_NOTECUT)
            {
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_FASTVOLRAMP;
                // IT sample mode keeps the channel volume; the fade-out is
                // driven by CHN_NOTEFADE / nFadeOutVol and the increment stop.
                if (!isItType
                    || (m_nInstruments != 0
                        && !m_playBehaviour[(int)PlayBehaviour.kITInstrWithNoteOff]))
                    chn.nVolume = 0;
                if (m_playBehaviour[(int)PlayBehaviour.kITInstrWithNoteOff])
                    chn.increment.Set(0);
                chn.nFadeOutVol = 0;
            }
            if (m_playBehaviour[(int)PlayBehaviour.kITClearOldNoteAfterCut])
                chn.nNote = chn.nNewNote = ModCommand.NOTE_NONE;
            return;
        }

        ModInstrument? oldIns = chn.pModInstrument;
        ModInstrument? pIns = oldIns;
        ModSample? pSmp = null;

        if (m_nInstruments > 0)
        {
            if (instr != 0)
            {
                pIns = instr <= m_nInstruments ? Instruments[instr] : null;
                if (pIns == null)
                {
                    chn.pModInstrument = null;
                    chn.swapSampleIndex = chn.nNewIns = 0;
                    return;
                }
                chn.pModInstrument = pIns;
            }

            if (pIns != null && ModCommand.IsNote(note))
            {
                int idx = note - ModCommand.NOTE_MIN;
                if (idx < 0 || idx >= 120)
                    return;
                ushort sampleIndex = pIns.Keyboard[idx];
                if (sampleIndex == 0)
                {
                    // Impulse Tracker ignores empty slots; otherwise the
                    // empty slot maps to the dummy sample and cuts the note.
                    if (m_playBehaviour[(int)PlayBehaviour.kITEmptyNoteMapSlot])
                        return;
                    pSmp = Samples.Count > 0 ? Samples[0] : null;
                }
                else
                {
                    pSmp = sampleIndex <= GetNumSamples() ? Samples[sampleIndex] : Samples[0];
                }
            }
            else if (pIns != null && note >= ModCommand.NOTE_MIN_SPECIAL)
            {
                return;
            }
        }
        else if (instr != 0)
        {
            pSmp = instr <= GetNumSamples() ? Samples[instr] : null;
        }
        else
        {
            pSmp = chn.pModSample;
        }

        bool instrumentChanged = pIns != oldIns;

        // InstrumentChange: sample / volume / panning.
        if (instr != 0 || pIns != null)
        {
            if (pSmp != null)
            {
                // Native InstrumentChange updates the volume to the sample's
                // default volume on every explicit instrument number, even on
                // tone portamento (unless the sample opts out).
                if ((pSmp.uFlags & SampleFlags.SMP_NODEFAULTVOLUME) == 0)
                    chn.nVolume = pSmp.nVolume;
            }
            else if (pIns != null)
            {
                chn.nVolume = 0;
            }
        }

        if (!bPorta || instrumentChanged)
        {
            chn.swapSampleIndex = chn.nNewIns = 0;
        }

        // Sample / instrument panning is applied on note or instrument number.
        if ((instr != 0 || ModCommand.IsNote(note)) && pSmp != null)
        {
            bool panApplied = false;
            if (pIns != null && (pIns.dwFlags & InstrumentFlags.INS_SETPANNING) != 0)
            {
                if (m_playBehaviour[(int)PlayBehaviour.kITDoNotOverrideChannelPan])
                    chn.nRestorePanOnNewNote = (ushort)((chn.nPan + 1)
                        | ((chn.dwFlags & ChannelFlags.CHN_SURROUND) != 0 ? 0x8000 : 0));
                chn.nPan = pIns.nPan;
                panApplied = true;
            }
            if ((pSmp.uFlags & SampleFlags.CHN_PANNING) != 0)
            {
                if (m_playBehaviour[(int)PlayBehaviour.kITDoNotOverrideChannelPan])
                    chn.nRestorePanOnNewNote = (ushort)((chn.nPan + 1)
                        | ((chn.dwFlags & ChannelFlags.CHN_SURROUND) != 0 ? 0x8000 : 0));
                chn.nPan = pSmp.nPan;
                panApplied = true;
            }
            // Native ApplyInstrumentPanning: sample/instrument panning clears
            // the surround flag unless the song explicitly uses surround pan.
            if (panApplied
                && m_playBehaviour[(int)PlayBehaviour.kPanOverride]
                && (m_PlayState.m_flags & PlayFlags.SONG_SURROUNDPAN) == 0)
            {
                chn.dwFlags &= ~ChannelFlags.CHN_SURROUND;
            }
        }

        // Envelope / fade setup.
        if (pIns != null)
        {
            int oldFadeOutVol = chn.nFadeOutVol;
            bool insNumber = instr != 0;
            bool reset = chn.nLength == 0
                         || (insNumber && bPorta && (m_SongFlags & SongFlags.SONG_ITCOMPATGXX) != 0)
                         || (insNumber && !bPorta
                             && (chn.dwFlags & (ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_KEYOFF)) != 0
                             && (m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) != 0);
            bool resetAlways = oldFadeOutVol == 0
                               || instrumentChanged
                               || (m_playBehaviour[(int)PlayBehaviour.kITCarryAfterNoteOff]
                                       ? !chn.rowCommand.IsNote()
                                       : (chn.dwFlags & ChannelFlags.CHN_KEYOFF) != 0);

            if (reset)
            {
                chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                if (resetAlways)
                {
                    ResetEnvelopes(chn);
                }
                else
                {
                    // Envelope carry: only reset envelopes without ENV_CARRY.
                    if ((pIns.VolEnv.dwFlags & EnvelopeFlags.ENV_CARRY) == 0)
                        chn.VolEnv.Reset();
                    if ((pIns.PanEnv.dwFlags & EnvelopeFlags.ENV_CARRY) == 0)
                        chn.PanEnv.Reset();
                    if ((pIns.PitchEnv.dwFlags & EnvelopeFlags.ENV_CARRY) == 0)
                        chn.PitchEnv.Reset();
                    if (!m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello])
                    {
                        chn.nAutoVibDepth = 0;
                        chn.nAutoVibPos = 0;
                    }
                }
            }
            else if ((pIns.VolEnv.dwFlags & EnvelopeFlags.ENV_ENABLED) == 0)
            {
                chn.VolEnv.Reset();
            }
            chn.nFadeOutVol = 65536;
            chn.nNNA = pIns.nNNA;
        }

        if (pSmp == null)
            return;

        // Native NoteChange: a real note clears any pending sample swap and
        // the panbrello offset.
        if (ModCommand.IsNote(note))
        {
            chn.swapSampleIndex = 0;
            chn.nNewIns = 0;
            chn.nPanbrelloOffset = 0;
        }

        // Note change.
        int realNote = note;
        if (ModCommand.IsNote(note) && pIns != null)
            note = pIns.NoteMap[note - ModCommand.NOTE_MIN];

        if (note >= ModCommand.NOTE_MIN_SPECIAL)
        {
            if (note == ModCommand.NOTE_KEYOFF)
            {
                chn.dwFlags |= ChannelFlags.CHN_KEYOFF;
            }
            else if (note == ModCommand.NOTE_NOTECUT)
            {
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_FASTVOLRAMP;
                chn.nVolume = 0;
                chn.nFadeOutVol = 0;
            }
            else
            {
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
            }
            if (m_playBehaviour[(int)PlayBehaviour.kITClearOldNoteAfterCut])
                chn.nNote = chn.nNewNote = ModCommand.NOTE_NONE;
            return;
        }

        // Native NoteChange: with a tone portamento but no note playing
        // (increment is zero), IT ignores the portamento and treats the note
        // as a normal one. This must happen before ApplySample/C5Speed/period
        // handling, and uses the pre-note increment.
        if (bPorta && chn.increment.GetRaw() == 0 && m_playBehaviour[(int)PlayBehaviour.kITPortaNoNote])
            bPorta = false;

        // Native ApplySample returns early for IT/S3M/MPT when a tone
        // portamento keeps the same sample and it is still playing, so the
        // sample, loop points and ping-pong direction are preserved.
        ModSample? oldSample = chn.pModSample;
        bool sampleChanged = !ReferenceEquals(pSmp, chn.pModSample);
        bool keepSample = bPorta && !sampleChanged && chn.nLength != 0
                          && (GetType() & (ModType.IT | ModType.S3M | ModType.MPT)) != 0;
        if (!keepSample)
        {
            chn.pModSample = pSmp;
            chn.nLength = pSmp.nLength;
            chn.nLoopStart = 0;
            chn.nLoopEnd = pSmp.nLength;
            chn.nInsVol = (byte)pSmp.nGlobalVol;
            if (pIns != null)
                chn.nInsVol = (byte)((chn.nInsVol * pIns.nGlobalVol) / 64);
            chn.dwFlags = (chn.dwFlags & SndDefs.CHN_CHANNELFLAGS) | ((ChannelFlags)pSmp.uFlags & SndDefs.CHN_SAMPLEFLAGS);
            chn.dwFlags &= ~ChannelFlags.CHN_PORTAMENTO;
            if ((chn.dwFlags & ChannelFlags.CHN_SUSTAINLOOP) != 0)
            {
                chn.nLoopStart = pSmp.nSustainStart;
                chn.nLoopEnd = pSmp.nSustainEnd;
                if ((chn.dwFlags & ChannelFlags.CHN_PINGPONGSUSTAIN) != 0)
                    chn.dwFlags |= ChannelFlags.CHN_PINGPONGLOOP;
                chn.dwFlags |= ChannelFlags.CHN_LOOP;
                if (chn.nLength > chn.nLoopEnd)
                    chn.nLength = chn.nLoopEnd;
            }
            else if ((chn.dwFlags & ChannelFlags.CHN_LOOP) != 0)
            {
                chn.nLoopStart = pSmp.nLoopStart;
                // ProTracker one-shot loops: when the loop starts at 0, the whole
                // sample is looped instead of the (often tiny) declared loop.
                if (m_playBehaviour[(int)PlayBehaviour.kMODOneShotLoops] && chn.nLoopStart == 0)
                    chn.nLoopEnd = pSmp.nLength;
                else
                    chn.nLoopEnd = pSmp.nLoopEnd;
                if (chn.nLength > chn.nLoopEnd)
                    chn.nLength = chn.nLoopEnd;
            }
            ResetNoteVibrato(chn);
        }

        // Native ReadNote: when an explicit instrument switches the sample, the
        // old sample's last output is handed to the dry offsets so the sample
        // swap does not click (there is no NNA channel fading it out).
        if (instr != 0 && oldSample != null && oldSample != chn.pModSample)
        {
            _dryLOfsVol += chn.nLOfs;
            _dryROfsVol += chn.nROfs;
            chn.nLOfs = chn.nROfs = 0;
        }

        // Native ReadNote: an IT tone-portamento note that changes the sample
        // either resets the playback position immediately (kITPortamentoSwap-
        // ResetsPos) or is treated as a normal note (portamento ignored).
        if (bPorta && sampleChanged && ModCommand.IsNote(note)
            && (GetType() & (ModType.IT | ModType.MPT)) != 0)
        {
            if (m_playBehaviour[(int)PlayBehaviour.kITPortamentoSwapResetsPos])
                chn.position.Set(0);
            else
                bPorta = false;
        }

        // Native InstrumentChange: C5Speed follows the new sample unless a
        // MOD/XM portamento keeps the old sample.
        if (!bPorta || sampleChanged || (GetType() & (ModType.MOD | ModType.XM)) == 0)
            chn.nC5Speed = (int)pSmp.nC5Speed;

        int targetNote = note;
        int period = (int)GetPeriodFromNote((uint)targetNote, chn.nFineTune, (uint)chn.nC5Speed);
        if (bPorta)
        {
            chn.nPortamentoDest = period;
            // Native NoteChange: a portamento note with no previous period
            // starts from the target period instead of sliding from zero.
            // This is hit after a seek or on a fresh channel.
            if (period != 0 && chn.nPeriod == 0)
                chn.nPeriod = period;
        }
        else
        {
            chn.nPortamentoDest = 0;
            chn.nPeriod = period;
            chn.position.Set(0);
            chn.prevNoteOffset = 0;
        }
        // Native NoteChange: a tone-portamento note that runs past the sample
        // end is pre-wrapped to the loop start before the mixer sees it, so the
        // mixer does not run its loop-wrap interpolation there.
        if (period != 0 && chn.position.GetUInt() >= chn.nLength)
            chn.position.SetInt((int)chn.nLoopStart);

        chn.nNote = (byte)Util.Clip(realNote, ModCommand.NOTE_MIN, ModCommand.NOTE_MAX);
        chn.nNewNote = (byte)realNote;
        chn.nLastNote = (byte)realNote;
        chn.dwFlags &= ~(ChannelFlags.CHN_KEYOFF | ChannelFlags.CHN_NOTEFADE);

        // Native NoteChange() only resets the channel volume for a real note
        // change; a tone-portamento note keeps the current ramp volume.
        if (!bPorta)
        {
            chn.leftVol = chn.rightVol = 0;
            chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        }

        // IT instrument filter settings are applied when a note is triggered.
        if (ModCommand.IsNote((byte)realNote))
        {
            chn.triggerNote = true;
            if (!bPorta)
                chn.dwFlags &= ~ChannelFlags.CHN_FILTER;
            bool useFilter = false;
            if (pIns != null)
            {
                if (pIns.IsResonanceEnabled())
                {
                    chn.nResonance = pIns.GetResonance();
                    useFilter = true;
                }
                if (pIns.IsCutoffEnabled())
                {
                    chn.nCutOff = pIns.GetCutoff();
                    useFilter = true;
                }
                if (useFilter && pIns.filterMode != FilterMode.Unchanged)
                    chn.nFilterMode = pIns.filterMode;
            }
            if (chn.nCutOff < 0x7F || m_playBehaviour[(int)PlayBehaviour.kITFilterBehaviour])
                SetupChannelFilter(chn, true);
            chn.triggerNote = false;
        }

        if (volcmd == VolumeCommand.VOLCMD_VOLUME)
        {
            chn.nVolume = Math.Min((int)vol, 64) * 4;
            chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        }
        else if (volcmd == VolumeCommand.VOLCMD_PANNING)
        {
            Panning(chn, (byte)Math.Min((int)vol, 64), 6);
        }
    }

    private void ProcessPitchEnvelope(ModChannel chn, ref int period)
    {
        if (!IsEnvelopeProcessed(chn, EnvelopeType.ENV_PITCH))
            return;

        ModInstrument ins = chn.pModInstrument!;
        int envpos = (int)chn.PitchEnv.nEnvPosition;
        if (m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling])
        {
            if (envpos == 0)
                return;
            envpos--;
        }

        int envval = ins.PitchEnv.GetValueFromPosition(envpos, 512, EnvelopeConstants.ENVELOPE_MAX) - 256;

        // Filter envelope: controls the cutoff frequency.
        if ((chn.PitchEnv.flags & EnvelopeFlags.ENV_FILTER) != 0)
        {
            SetupChannelFilter(chn, (chn.dwFlags & ChannelFlags.CHN_FILTER) == 0, envval);
            return;
        }
        bool useFreq = PeriodsAreFrequencies();
        uint[] upTable = useFreq ? Tables.LinearSlideUpTable : Tables.LinearSlideDownTable;
        uint[] downTable = useFreq ? Tables.LinearSlideDownTable : Tables.LinearSlideUpTable;

        int l = envval;
        if (l < 0)
        {
            l = -l;
            if (l > 255)
                l = 255;
            period = Util.MulDiv(period, (int)downTable[l], 65536);
        }
        else
        {
            if (l > 255)
                l = 255;
            period = Util.MulDiv(period, (int)upTable[l], 65536);
        }
    }

    private void ProcessSampleAutoVibrato(ModChannel chn, ref int period, ref int periodFrac)
    {
        ModSample? sample = chn.pModSample;
        if (sample == null || sample.nVibDepth == 0)
            return;

        bool useFreq = PeriodsAreFrequencies();
        uint[] upTable = useFreq ? Tables.LinearSlideUpTable : Tables.LinearSlideDownTable;
        uint[] downTable = useFreq ? Tables.LinearSlideDownTable : Tables.LinearSlideUpTable;
        uint[] fineUpTable = useFreq ? Tables.FineLinearSlideUpTable : Tables.FineLinearSlideDownTable;
        uint[] fineDownTable = useFreq ? Tables.FineLinearSlideDownTable : Tables.FineLinearSlideUpTable;

        if (m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello]
            && GetType() != ModType.MT2)
        {
            if (sample.nVibRate == 0)
                return;

            int vibpos = chn.nAutoVibPos & 0xFF;
            int adepth = chn.nAutoVibDepth;
            adepth += sample.nVibSweep;
            int maxDepth = sample.nVibDepth * 256;
            if (adepth > maxDepth)
                adepth = maxDepth;
            chn.nAutoVibDepth = adepth;
            adepth /= 256;
            chn.nAutoVibPos = unchecked((byte)(chn.nAutoVibPos + sample.nVibRate));

            int vdelta;
            switch (sample.nVibType)
            {
                case VibratoType.VIB_RANDOM:
                    vdelta = _autoVibRandom.Next(0, 128) - 0x40;
                    break;
                case VibratoType.VIB_RAMP_DOWN:
                    vdelta = 64 - (vibpos + 1) / 2;
                    break;
                case VibratoType.VIB_RAMP_UP:
                    vdelta = ((vibpos + 1) / 2) - 64;
                    break;
                case VibratoType.VIB_SQUARE:
                    vdelta = vibpos < 128 ? 64 : 0;
                    break;
                default:
                    vdelta = Tables.ITSinusTable[vibpos];
                    break;
            }

            vdelta = (vdelta * adepth) / 64;
            int l = Math.Abs(vdelta);
            int maxPeriod = int.MaxValue / 256;
            if (period > maxPeriod)
                period = maxPeriod;
            period *= 256;
            if (vdelta < 0)
            {
                vdelta = Util.MulDiv(period, (int)downTable[l / 4], 0x10000) - period;
                if ((l & 0x03) != 0)
                    vdelta += Util.MulDiv(period, (int)fineDownTable[l & 0x03], 0x10000) - period;
            }
            else
            {
                vdelta = Util.MulDiv(period, (int)upTable[l / 4], 0x10000) - period;
                if ((l & 0x03) != 0)
                    vdelta += Util.MulDiv(period, (int)fineUpTable[l & 0x03], 0x10000) - period;
            }
            if (int.MaxValue - period >= vdelta)
            {
                period = (period + vdelta) / 256;
                periodFrac = vdelta & 0xFF;
            }
            else
            {
                period = int.MaxValue / 256;
                periodFrac = 0;
            }
            return;
        }

        int autoVibDepth2 = chn.nAutoVibDepth;
        int fullDepth = sample.nVibDepth * 256;
        if (sample.nVibSweep == 0 && (GetType() & (ModType.IT | ModType.MPT)) == 0)
        {
            autoVibDepth2 = fullDepth;
        }
        else if ((GetType() & (ModType.IT | ModType.MPT)) != 0)
        {
            autoVibDepth2 += sample.nVibSweep * 2;
            if (autoVibDepth2 > fullDepth)
                autoVibDepth2 = fullDepth;
            chn.nAutoVibDepth = autoVibDepth2;
        }
        else
        {
            if ((chn.dwFlags & ChannelFlags.CHN_KEYOFF) == 0 && autoVibDepth2 <= fullDepth)
            {
                autoVibDepth2 += fullDepth / Math.Max(1, (int)sample.nVibSweep);
                chn.nAutoVibDepth = autoVibDepth2;
            }
            if (autoVibDepth2 > fullDepth)
                autoVibDepth2 = fullDepth;
            else if ((chn.dwFlags & ChannelFlags.CHN_KEYOFF) != 0
                     && m_playBehaviour[(int)PlayBehaviour.kFT2AutoVibratoAbortSweep])
                autoVibDepth2 = fullDepth / Math.Max(1, (int)sample.nVibSweep);
        }
        chn.nAutoVibPos = unchecked((byte)(chn.nAutoVibPos + sample.nVibRate));

        int nv;
        switch (sample.nVibType)
        {
            case VibratoType.VIB_RANDOM:
                nv = Tables.ModRandomTable[chn.nAutoVibPos & 0x3F];
                chn.nAutoVibPos = unchecked((byte)(chn.nAutoVibPos + 1));
                break;
            case VibratoType.VIB_RAMP_DOWN:
                nv = ((0x40 - (chn.nAutoVibPos / 2)) & 0x7F) - 0x40;
                break;
            case VibratoType.VIB_RAMP_UP:
                nv = ((0x40 + (chn.nAutoVibPos / 2)) & 0x7F) - 0x40;
                break;
            case VibratoType.VIB_SQUARE:
                nv = (chn.nAutoVibPos & 128) != 0 ? +64 : -64;
                break;
            default:
                nv = GetType() == ModType.MT2
                    ? (-Tables.ITSinusTable[(chn.nAutoVibPos + 192) & 0xFF] + 64) / 2
                    : -Tables.ITSinusTable[chn.nAutoVibPos & 0xFF];
                break;
        }

        int n = (nv * autoVibDepth2) / 256;
        if (GetType() != ModType.XM)
        {
            int df1, df2;
            if (n < 0)
            {
                n = -n;
                int n1 = n / 256;
                df1 = (int)downTable[Math.Min(n1, 255)];
                df2 = (int)downTable[Math.Min(n1 + 1, 255)];
            }
            else
            {
                int n1 = n / 256;
                df1 = (int)upTable[Math.Min(n1, 255)];
                df2 = (int)upTable[Math.Min(n1 + 1, 255)];
            }
            n /= 4;
            period = Util.MulDiv(period, df1 + ((df2 - df1) * (n & 0x3F) / 64), 256);
            periodFrac = period & 0xFF;
            period /= 256;
        }
        else
        {
            period += n / 64;
        }
    }

    private readonly Random _autoVibRandom = new Random(0x5eed);

    private void HandleNote(ModChannel chn, ushort chnIndex, byte instr, VolumeCommand volcmd, byte vol, EffectCommand cmd, byte param, bool bPorta)
    {
        if (GetType() == ModType.IT)
        {
            HandleItNote(chn, chnIndex, instr, volcmd, vol, bPorta);
            return;
        }

        byte note = chn.rowCommand.note;
        bool keptSampleLength = false;

        if (!bPorta && ModCommand.IsNote(note))
            CheckNna(chnIndex, instr, note);
        if (ModCommand.IsNote(note))
            RestorePanAndFilter(chn);

        if (GetType() == ModType.XM && instr != 0)
        {
            if (instr < Instruments.Count)
            {
                if (note == ModCommand.NOTE_NONE)
                {
                    // FT2 instrument memory: a lone instrument number only
                    // queues the instrument for the next note and retriggers
                    // the current sample's envelopes. It does not switch or
                    // restart the current sample.
                    chn.nNewIns = (byte)instr;
                    chn.nOldIns = (byte)instr;
                    chn.nFadeOutVol = 65536;
                    chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                    chn.dwFlags &= ~ChannelFlags.CHN_NOTEFADE;
                    if (m_playBehaviour[(int)PlayBehaviour.kFT2NoteOffFlags])
                        chn.dwFlags &= ~ChannelFlags.CHN_KEYOFF;
                    ResetEnvelopes(chn);
                    if (!m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello])
                    {
                        chn.nAutoVibDepth = 0;
                        chn.nAutoVibPos = 0;
                    }
                    ModSample? current = chn.pModSample;
                    if (current != null)
                    {
                        if ((current.uFlags & SampleFlags.SMP_NODEFAULTVOLUME) == 0)
                            chn.nVolume = current.nVolume;
                        // Native reloadSampleSettings applies the sample pan.
                        chn.nPan = current.nPan;
                    }
                    if (ModCommand.IsNote(chn.nLastNote) && Instruments[instr] != null)
                    {
                        ushort swap = Instruments[instr].Keyboard[chn.nLastNote - ModCommand.NOTE_MIN];
                        chn.swapSampleIndex = swap <= GetNumSamples() ? swap : (ushort)0;
                    }
                }
                else if (bPorta
                    && m_playBehaviour[(int)PlayBehaviour.kFT2PortaIgnoreInstr]
                    && (chn.pModInstrument != null || chn.pModSample != null))
                {
                    // FastTracker 2: a new instrument number next to a tone
                    // portamento is ignored, but the old settings are reloaded.
                    ModInstrument? oldIns = chn.pModInstrument;
                    ModSample? oldSmp = chn.pModSample;
                    chn.nNewIns = 0;
                    chn.swapSampleIndex = 0;
                    chn.nFadeOutVol = 65536;
                    if (oldIns != null)
                    {
                        chn.pModInstrument = oldIns;
                        chn.nInsVol = (byte)oldIns.nGlobalVol;
                        chn.nNNA = oldIns.nNNA;
                    }
                    if (oldSmp != null && oldSmp.HasSampleData())
                        chn.nVolume = oldSmp.nVolume;
                    ResetEnvelopes(chn);
                    if (!m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello])
                    {
                        chn.nAutoVibDepth = 0;
                        chn.nAutoVibPos = 0;
                    }
                    chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                    if (oldIns != null && (oldIns.dwFlags & InstrumentFlags.INS_SETPANNING) != 0)
                        chn.nPan = oldIns.nPan;
                    if (oldSmp != null && (oldSmp.uFlags & SampleFlags.CHN_PANNING) != 0)
                        chn.nPan = oldSmp.nPan;
                }
                else
                {
                ModInstrument ins = Instruments[instr];
                chn.nNewIns = (byte)instr;
                chn.nOldIns = (byte)instr;
                chn.pModInstrument = ins;
                chn.nInsVol = (byte)ins.nGlobalVol;
                chn.nFadeOutVol = 65536;
                // Native InstrumentChange resets XM envelopes and auto-vibrato
                // on every instrument change, even with tone portamento
                // (XM is not IT/MPT/DBM, so resetAlways is true).
                ResetEnvelopes(chn);
                if (!m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello])
                {
                    chn.nAutoVibDepth = 0;
                    chn.nAutoVibPos = 0;
                }
                chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;

                int noteIndex = ModCommand.IsNote(note)
                    ? note - ModCommand.NOTE_MIN
                    : (ModCommand.IsNote(chn.nNote) ? chn.nNote - ModCommand.NOTE_MIN : 0);
                noteIndex = Util.Clip(noteIndex, 0, 127);
                ushort smpIndex = ins.Keyboard[noteIndex];
                if (smpIndex > 0 && smpIndex < Samples.Count)
                {
                    ModSample sample = Samples[smpIndex];
                    chn.pModSample = sample;
                    chn.swapSampleIndex = 0;
                    chn.nFineTune = sample.nFineTune;
                    chn.nC5Speed = (int)sample.nC5Speed;
                    if (!bPorta)
                    {
                        chn.nLength = sample.nLength;
                        chn.nLoopStart = 0;
                        chn.nLoopEnd = sample.nLength;
                        chn.dwFlags = (chn.dwFlags & SndDefs.CHN_CHANNELFLAGS) | (ChannelFlags)sample.uFlags;
                        if ((chn.dwFlags & ChannelFlags.CHN_LOOP) != 0)
                        {
                            chn.nLoopStart = sample.nLoopStart;
                            if (m_playBehaviour[(int)PlayBehaviour.kMODOneShotLoops] && chn.nLoopStart == 0)
                                chn.nLoopEnd = sample.nLength;
                            else
                                chn.nLoopEnd = sample.nLoopEnd;
                            if (chn.nLength > chn.nLoopEnd)
                                chn.nLength = chn.nLoopEnd;
                        }
                    }
                    if (sample.HasSampleData())
                        chn.nVolume = sample.nVolume;
                    if ((sample.uFlags & SampleFlags.CHN_PANNING) != 0)
                        chn.nPan = sample.nPan;
                }
                else
                {
                    // Native InstrumentChange: an empty note-map slot leaves
                    // no sample and silences the channel.
                    chn.pModSample = null;
                    chn.nLength = 0;
                    chn.nVolume = 0;
                }
                }
            }
        }
        else if (instr != 0 && instr < Samples.Count)
        {
            chn.nNewIns = instr;
            chn.nOldIns = instr;
            ModSample sample = Samples[instr];
            chn.nInsVol = 64;

            bool loneModInstrument = note == ModCommand.NOTE_NONE
                                     && m_playBehaviour[(int)PlayBehaviour.kMODSampleSwap];
            // ProTracker: a lone instrument number only queues the swap while
            // the old sample is playing, or when the new sample would not loop
            // and the channel is already stopped. A looping sample on a stopped
            // channel is applied immediately (native keepInstr).
            bool deferSwap = !bPorta
                             && note == ModCommand.NOTE_NONE
                             && m_playBehaviour[(int)PlayBehaviour.kMODSampleSwap]
                             && (chn.IsSamplePlaying()
                                 || (sample.uFlags & SampleFlags.CHN_LOOP) == 0);

            if (deferSwap)
            {
                // ProTracker sample swap: the new sample starts when the old
                // one reaches its loop end / sample end.
                chn.swapSampleIndex = instr;
                chn.nVolume = sample.nVolume;
                chn.nFineTune = sample.nFineTune;
                // A lone instrument's volume jump uses the short global ramp.
                chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
            }
            else
            {
                // Native InstrumentChange: with tone portamento, a sample change
                // is deferred while the old sample is still playing. ProTracker
                // always does this; ST3 does it when kST3PortaSampleChange is set
                // (GUS-based S3Ms). The old sample keeps playing, only volume and
                // (for ST3) the middle-C speed are updated.
                bool portaKeepSample = bPorta
                                       && chn.pModSample != null
                                       && chn.pModSample != sample
                                       && chn.IsSamplePlaying()
                                       && (GetType() == ModType.MOD
                                           || GetType() == ModType.PLM
                                           || (GetType() == ModType.S3M
                                               && m_playBehaviour[(int)PlayBehaviour.kST3PortaSampleChange]));

                if (portaKeepSample)
                {
                    bool updVol = (GetType() & (ModType.MOD | ModType.S3M)) == 0 || sample.HasSampleData();
                    if (updVol && (sample.uFlags & SampleFlags.SMP_NODEFAULTVOLUME) == 0)
                        chn.nVolume = sample.nVolume;
                    if (GetType() == ModType.MOD && m_playBehaviour[(int)PlayBehaviour.kMODSampleSwap])
                        chn.nFineTune = sample.nFineTune;
                    if (GetType() == ModType.S3M && sample.HasSampleData())
                        chn.nC5Speed = (int)sample.nC5Speed;
                }
                else
                {
                    bool sampleChanged = !ReferenceEquals(chn.pModSample, sample);
                    bool wasPlaying = chn.nLength != 0;
                    // Native InstrumentChange returns early when a tone
                    // portamento keeps the same sample that is still playing
                    // (S3M/MPT only). Otherwise it loads the full sample.
                    bool keepSampleLength = bPorta && !sampleChanged && wasPlaying
                                            && (GetType() & (ModType.S3M | ModType.MPT)) != 0;
                    keptSampleLength = keepSampleLength;
                    chn.pModSample = sample;
                    chn.swapSampleIndex = 0;
                    chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                    // Native InstrumentChange applies the sample's default volume on
                    // an explicit instrument number, even with tone portamento. For
                    // MOD/S3M this only happens if the sample actually has data.
                    bool updVol = (GetType() & (ModType.MOD | ModType.S3M)) == 0 || sample.HasSampleData();
                    if (updVol && (sample.uFlags & SampleFlags.SMP_NODEFAULTVOLUME) == 0)
                        chn.nVolume = sample.nVolume;
                    if (!keepSampleLength)
                    {
                        chn.nFineTune = sample.nFineTune;
                        chn.nC5Speed = (int)sample.nC5Speed;
                        chn.nLength = sample.nLength;
                        chn.nLoopStart = 0;
                        chn.nLoopEnd = sample.nLength;
                        chn.dwFlags = (chn.dwFlags & SndDefs.CHN_CHANNELFLAGS) | (ChannelFlags)sample.uFlags;
                        if ((chn.dwFlags & ChannelFlags.CHN_LOOP) != 0)
                        {
                            chn.nLoopStart = sample.nLoopStart;
                            if (m_playBehaviour[(int)PlayBehaviour.kMODOneShotLoops] && chn.nLoopStart == 0)
                                chn.nLoopEnd = sample.nLength;
                            else
                                chn.nLoopEnd = sample.nLoopEnd;
                            if (chn.nLength > chn.nLoopEnd)
                                chn.nLength = chn.nLoopEnd;
                        }
                        // A lone ProTracker instrument number reloads the
                        // sample but must not restart the vibrato waveform.
                        // A tone portamento on a still-playing sample does not
                        // reset it either.
                        if (!loneModInstrument && (!bPorta || !wasPlaying))
                            ResetNoteVibrato(chn);
                    }
                    else
                    {
                        chn.nFineTune = sample.nFineTune;
                        if (GetType() == ModType.S3M && sample.HasSampleData())
                            chn.nC5Speed = (int)sample.nC5Speed;
                    }
                }

                // Native clears the pending instrument once it has been applied
                // on a note; MOD keeps it across tone portamento (PortaSwapPT).
                if (GetType() == ModType.MOD)
                {
                    if (!bPorta || !m_playBehaviour[(int)PlayBehaviour.kMODSampleSwap])
                        chn.nNewIns = 0;
                }
                else if (!m_playBehaviour[(int)PlayBehaviour.kITInstrWithNoteOff]
                         || ModCommand.IsNote(note))
                {
                    chn.nNewIns = 0;
                }
            }
        }

        // ProTracker compatibility: a lone instrument number does not switch the
        // sample immediately (kMODSampleSwap). If the old sample is still playing
        // when the next note is triggered, the deferred instrument takes effect
        // then (native ReadNote: instrChange -> InstrumentChange(nNewIns)).
        if (instr == 0 && chn.nNewIns != 0 && ModCommand.IsNote(note)
            && GetType() == ModType.MOD && m_nInstruments == 0)
        {
            int newIns = chn.nNewIns;
            if (newIns < Samples.Count)
            {
                ModSample sample = Samples[newIns];
                bool keepPlaying = bPorta
                                   && m_playBehaviour[(int)PlayBehaviour.kMODSampleSwap]
                                   && chn.IsSamplePlaying();
                if (keepPlaying)
                {
                    // InstrumentChange returns right after the volume adjustment,
                    // which is skipped for MOD here, keeping the old sample.
                    chn.nFineTune = sample.nFineTune;
                }
                else
                {
                    bool bUpdVol = chn.pModSample == null && chn.pModInstrument == null;
                    chn.pModSample = sample;
                    chn.swapSampleIndex = 0;
                    chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                    if (bUpdVol && (sample.uFlags & SampleFlags.SMP_NODEFAULTVOLUME) == 0)
                        chn.nVolume = sample.nVolume;
                    chn.nFineTune = sample.nFineTune;
                    chn.nC5Speed = (int)sample.nC5Speed;
                    chn.nLength = sample.nLength;
                    chn.nLoopStart = sample.nLoopStart;
                    chn.nLoopEnd = sample.nLoopEnd;
                    if (m_playBehaviour[(int)PlayBehaviour.kMODOneShotLoops] && chn.nLoopStart == 0)
                        chn.nLoopEnd = sample.nLength;
                    chn.dwFlags = (chn.dwFlags & SndDefs.CHN_CHANNELFLAGS) | (ChannelFlags)sample.uFlags;
                    if ((chn.dwFlags & ChannelFlags.CHN_LOOP) != 0 && chn.nLoopEnd < chn.nLength)
                        chn.nLength = chn.nLoopEnd;
                }
                chn.nNewIns = 0;
            }
        }

        // FT2 instrument memory: a queued instrument number takes effect when
        // the next note is played (native ReadNote instrChange path). The
        // channels' volume, panning and envelopes are not reset.
        if (GetType() == ModType.XM && instr == 0 && chn.nNewIns != 0
            && ModCommand.IsNote(note) && m_nInstruments != 0)
        {
            int pendingIns = chn.nNewIns;
            if (pendingIns > 0 && pendingIns < Instruments.Count)
            {
                ModInstrument pending = Instruments[pendingIns];
                int pidx = note - ModCommand.NOTE_MIN;
                if (pidx >= 0 && pidx < 120
                    && pending.NoteMap[pidx] <= ModCommand.NOTE_MAX)
                {
                    bool bUpdVol = chn.pModSample == null && chn.pModInstrument == null;
                    chn.pModInstrument = pending;
                    chn.nNNA = pending.nNNA;
                    // Native InstrumentChange copies the envelope flags of the
                    // newly selected instrument (without resetting positions).
                    chn.VolEnv.flags = pending.VolEnv.dwFlags;
                    chn.PanEnv.flags = pending.PanEnv.dwFlags;
                    chn.PitchEnv.flags = pending.PitchEnv.dwFlags;
                    ushort smpIndex = pending.Keyboard[pidx];
                    ModSample? pSmp = smpIndex > 0 && smpIndex < Samples.Count
                        ? Samples[smpIndex]
                        : null;
                    if (pSmp != null)
                    {
                        chn.pModSample = pSmp;
                        chn.nLength = pSmp.nLength;
                        chn.nLoopStart = pSmp.nLoopStart;
                        chn.nLoopEnd = pSmp.nLoopEnd;
                        chn.dwFlags = (chn.dwFlags & SndDefs.CHN_CHANNELFLAGS)
                                      | (ChannelFlags)pSmp.uFlags;
                        chn.nInsVol = (byte)pSmp.nGlobalVol;
                        chn.nInsVol = (byte)((chn.nInsVol * pending.nGlobalVol) / 64);
                        chn.nC5Speed = (int)pSmp.nC5Speed;
                        chn.nFineTune = pSmp.nFineTune;
                        chn.nTranspose = pSmp.RelativeTone;
                        if (bUpdVol && (pSmp.uFlags & SampleFlags.SMP_NODEFAULTVOLUME) == 0)
                            chn.nVolume = pSmp.nVolume;
                    }
                    chn.nNewIns = 0;
                }
            }
        }

        if (GetType() == ModType.XM && chn.pModInstrument != null && ModCommand.IsNote(note))
            note = chn.pModInstrument.NoteMap[note - ModCommand.NOTE_MIN];

        if (ModCommand.IsNote(note))
        {
            // Native NoteChange: a real note clears any pending sample swap
            // (except MOD/XM tone portamento).
            if (!bPorta || (GetType() & (ModType.S3M | ModType.IT | ModType.MPT)) != 0)
            {
                chn.swapSampleIndex = 0;
                chn.nNewIns = 0;
            }
            chn.nPanbrelloOffset = 0;
            chn.nNote = note;
            chn.nLastNote = note;
            chn.nNewNote = note;
            ModSample? sample = chn.pModSample;
            int relativeTone = sample?.RelativeTone ?? 0;
            int targetPeriod = (int)GetPeriodFromNote((uint)(note + relativeTone), chn.nFineTune, (uint)chn.nC5Speed);
            if (bPorta)
            {
                chn.nPortamentoDest = targetPeriod;
                // Native NoteChange: a portamento note with no previous period
                // starts from the target period instead of sliding from zero.
                if (targetPeriod != 0 && chn.nPeriod == 0)
                    chn.nPeriod = targetPeriod;
            }
            else
            {
                chn.nPortamentoDest = 0;
                chn.nPeriod = targetPeriod;
                chn.position.Set(0);
                bool recallOffset = (m_SongFlags & SongFlags.SONG_PT_MODE) != 0
                                    || m_playBehaviour[(int)PlayBehaviour.kST3OffsetWithoutInstrument]
                                    || GetType() == ModType.MED;
                if (recallOffset && instr == 0)
                {
                    // Native uses SmpLength arithmetic, so an nLength of 0
                    // (e.g. right after CheckNNA stopped the source channel)
                    // underflows to the maximum and keeps the running offset.
                    uint limit = unchecked(chn.nLength - 1);
                    chn.position.SetInt((int)Math.Min(chn.prevNoteOffset, limit));
                }
                else
                {
                    chn.prevNoteOffset = 0;
                }
                chn.dwFlags &= ~(ChannelFlags.CHN_KEYOFF | ChannelFlags.CHN_NOTEFADE);
                if (sample != null)
                {
                    chn.nLength = sample.nLength;
                    chn.nLoopStart = 0;
                    chn.nLoopEnd = sample.nLength;
                    chn.dwFlags = (chn.dwFlags & SndDefs.CHN_CHANNELFLAGS) | (ChannelFlags)sample.uFlags;
                    if ((chn.dwFlags & ChannelFlags.CHN_LOOP) != 0)
                    {
                        chn.nLoopStart = sample.nLoopStart;
                        if (m_playBehaviour[(int)PlayBehaviour.kMODOneShotLoops] && chn.nLoopStart == 0)
                            chn.nLoopEnd = sample.nLength;
                        else
                            chn.nLoopEnd = sample.nLoopEnd;
                        if (chn.nLength > chn.nLoopEnd)
                            chn.nLength = chn.nLoopEnd;
                    }
                    chn.dwFlags &= ~ChannelFlags.CHN_PORTAMENTO;
                    // Native ApplySample re-initialises the vibrato/tremolo
                    // waveform phase whenever a note applies a sample.
                    ResetNoteVibrato(chn);
                }
            }

            // Native NoteChange: a tone-portamento note that runs past the
            // sample end is pre-wrapped to the loop start before the mixer sees
            // it, so the mixer does not run its loop-wrap interpolation there.
            if (targetPeriod != 0 && chn.position.GetUInt() >= chn.nLength)
                chn.position.SetInt((int)chn.nLoopStart);

            // Native NoteChange clears the note-off/fade state on a tone
            // portamento note, except when the same sample keeps playing
            // (S3M/IT early return) or FT2's lone-portamento quirk applies.
            if (bPorta)
            {
                bool keepKeyOff = (GetType() & (ModType.XM | ModType.MT2)) != 0
                                  && m_playBehaviour[(int)PlayBehaviour.kITFT2DontResetNoteOffOnPorta]
                                  && chn.rowCommand.instr == 0;
                if (!keepKeyOff && !keptSampleLength)
                    chn.dwFlags &= ~(ChannelFlags.CHN_KEYOFF | ChannelFlags.CHN_NOTEFADE);
            }

            // Port of NoteChange(): reset the volume only on a real note change;
            // tone portamento keeps the current ramp volume.
            if (!bPorta)
            {
                chn.leftVol = chn.rightVol = 0;
                chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
            }
        }
        else if (note == ModCommand.NOTE_NOTECUT)
        {
            // Native NoteChange: note cut fades the sample with a fast ramp
            // instead of setting CHN_KEYOFF.
            chn.nVolume = 0;
            chn.dwFlags |= ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_FASTVOLRAMP;
            chn.nFadeOutVol = 0;
        }
        else if (note == ModCommand.NOTE_KEYOFF)
        {
            // XM: key-off + sample == note cut, but only if there is no
            // instrument number or volume effect and the note has no volume
            // envelope. Native sets FASTVOLRAMP and nVolume=0 instead of
            // calling KeyOff, so CHN_KEYOFF stays clear.
            bool ft2KeyOffCut = (GetType() & (ModType.XM | ModType.MT2)) != 0
                && (chn.pModInstrument == null
                    || (chn.VolEnv.flags & EnvelopeFlags.ENV_ENABLED) == 0)
                && ((instr == 0
                     && volcmd != VolumeCommand.VOLCMD_VOLUME
                     && cmd != EffectCommand.CMD_VOLUME)
                    || !m_playBehaviour[(int)PlayBehaviour.kFT2KeyOff]);
            if (ft2KeyOffCut)
            {
                chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                chn.nVolume = 0;
                if (chn.isFirstTick
                    && m_playBehaviour[(int)PlayBehaviour.kFT2NoteOffFlags])
                    chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
            }
            else
            {
                KeyOff(chn);
            }
        }

        if (volcmd == VolumeCommand.VOLCMD_VOLUME)
        {
            chn.nVolume = Math.Min((int)vol, 64) * 4;
            chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        }
        else if (volcmd == VolumeCommand.VOLCMD_PANNING)
            Panning(chn, (byte)Math.Min((int)vol, 64), 6);
    }

    private void PositionJump(byte param)
    {
        m_PlayState.m_nextPatStartRow = 0;
        m_PlayState.m_posJump = param;
        if (GetType() == ModType.MOD && m_PlayState.m_breakRow != SndDefs.ROWINDEX_INVALID)
            m_PlayState.m_breakRow = 0;
    }

    private void PatternLoop(ModChannel chn, byte param)
    {
        if (param == 0)
        {
            chn.nPatternLoop = m_PlayState.m_nRow;
            return;
        }

        if (chn.nPatternLoopCount != 0)
        {
            chn.nPatternLoopCount--;
            if (chn.nPatternLoopCount == 0)
                return;
        }
        else
        {
            chn.nPatternLoopCount = param;
        }

        m_PlayState.m_patLoopRow = chn.nPatternLoop;
    }

    private bool HandleNextRow()
    {
        bool doPatternLoop = m_PlayState.m_patLoopRow != SndDefs.ROWINDEX_INVALID;
        bool doBreakRow = m_PlayState.m_breakRow != SndDefs.ROWINDEX_INVALID;
        bool doPosJump = m_PlayState.m_posJump != SndDefs.ORDERINDEX_INVALID;
        bool breakToRow = false;

        if ((doBreakRow || doPosJump) && !doPatternLoop)
        {
            breakToRow = true;
            if (!doPosJump)
                m_PlayState.m_posJump = (ushort)(m_PlayState.m_nCurrentOrder + 1);
            if (!doBreakRow)
                m_PlayState.m_breakRow = 0;
            if (m_PlayState.m_posJump >= Order.Current.Count)
                m_PlayState.m_posJump = Order.Current.RestartPos;
            m_PlayState.m_nNextRow = m_PlayState.m_breakRow;
            m_PlayState.m_nNextOrder = m_PlayState.m_posJump;
        }
        else if (doPatternLoop)
        {
            m_PlayState.m_nNextOrder = m_PlayState.m_nCurrentOrder;
            m_PlayState.m_nNextRow = m_PlayState.m_patLoopRow;
            if (m_PlayState.m_nPatternDelay != 0 && GetType() != ModType.IT && GetType() != ModType.S3M)
                m_PlayState.m_nNextRow++;
            if (m_PlayState.m_patLoopRow >= Patterns[(int)m_PlayState.m_nPattern].Rows)
            {
                m_PlayState.m_nNextOrder++;
                m_PlayState.m_nNextRow = 0;
            }
        }

        return breakToRow;
    }

    private void ProcessVolumeColumn(ModChannel chn, VolumeCommand volcmd, byte vol, bool firstTick, bool triggerNote)
    {
        // FT2 compatibility: FT2 ignores most volume-column commands with a
        // zero parameter (no effect memory). Tone portamento is handled
        // separately by native and is not affected.
        if (m_playBehaviour[(int)PlayBehaviour.kFT2VolColMemory] && vol == 0
            && volcmd > VolumeCommand.VOLCMD_PANNING
            && volcmd != VolumeCommand.VOLCMD_TONEPORTAMENTO)
        {
            if (volcmd == VolumeCommand.VOLCMD_PANSLIDELEFT)
            {
                if (!firstTick)
                    chn.nPan = 0;
                volcmd = VolumeCommand.VOLCMD_NONE;
            }
            else if (volcmd != VolumeCommand.VOLCMD_VIBRATODEPTH)
            {
                volcmd = VolumeCommand.VOLCMD_NONE;
            }
        }

        switch (volcmd)
        {
            case VolumeCommand.VOLCMD_VOLUME:
                // Applied on the note-trigger tick (delayed with EDx), not
                // necessarily the first tick of the row.
                if (triggerNote)
                {
                    chn.nVolume = Math.Min((int)vol, 64) * 4;
                    chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                }
                break;

            case VolumeCommand.VOLCMD_PANNING:
                if (triggerNote)
                    Panning(chn, (byte)Math.Min((int)vol, 64), 6);
                break;

            case VolumeCommand.VOLCMD_VOLSLIDEUP:
            case VolumeCommand.VOLCMD_VOLSLIDEDOWN:
                if (vol != 0)
                    chn.nOldVolParam = vol;
                else if (chn.nOldVolParam == 0)
                    break;
                else
                    vol = chn.nOldVolParam;
                VolumeSlide(chn, volcmd == VolumeCommand.VOLCMD_VOLSLIDEUP ? (byte)(vol << 4) : vol);
                break;

            case VolumeCommand.VOLCMD_FINEVOLUP:
                if (firstTick)
                    FineVolumeUp(chn, vol, m_playBehaviour[(int)PlayBehaviour.kITVolColMemory]);
                break;

            case VolumeCommand.VOLCMD_FINEVOLDOWN:
                if (firstTick)
                    FineVolumeDown(chn, vol, m_playBehaviour[(int)PlayBehaviour.kITVolColMemory]);
                break;

            case VolumeCommand.VOLCMD_VIBRATOSPEED:
                Vibrato(chn, (byte)(vol << 4));
                break;

            case VolumeCommand.VOLCMD_VIBRATODEPTH:
                Vibrato(chn, vol);
                break;

            case VolumeCommand.VOLCMD_PANSLIDELEFT:
                PanningSlide(chn, vol);
                break;

            case VolumeCommand.VOLCMD_PANSLIDERIGHT:
                PanningSlide(chn, (byte)(vol << 4));
                break;

            case VolumeCommand.VOLCMD_PORTAUP:
                PortamentoUp(chn, (byte)(vol << 2));
                break;

            case VolumeCommand.VOLCMD_PORTADOWN:
                PortamentoDown(chn, (byte)(vol << 2));
                break;

            case VolumeCommand.VOLCMD_TONEPORTAMENTO:
                if (vol != 0)
                    chn.portamentoSlide = (ushort)(vol << 4);
                TonePortamento(chn, 0);
                break;
        }
    }

    private void ProcessModEffect(ModChannel chn, EffectCommand cmd, byte param, VolumeCommand volcmd, byte vol, bool firstTick, bool triggerNote)
    {
        if (cmd == EffectCommand.CMD_MODCMDEX)
        {
            ProcessModEx(chn, param, firstTick);
            return;
        }

        switch (cmd)
        {
            case EffectCommand.CMD_VOLUME:
                if (firstTick)
                {
                    chn.nVolume = param < 64 ? param * 4 : 256;
                    chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                }
                break;

            case EffectCommand.CMD_OFFSET:
                if (triggerNote)
                    ProcessSampleOffset(chn, param);
                break;

            case EffectCommand.CMD_PORTAMENTOUP:
                if (param != 0 || GetType() != ModType.MOD)
                    PortamentoUp(chn, param);
                break;

            case EffectCommand.CMD_PORTAMENTODOWN:
                if (param != 0 || GetType() != ModType.MOD)
                    PortamentoDown(chn, param);
                break;

            case EffectCommand.CMD_TONEPORTAMENTO:
                TonePortamento(chn, param);
                break;

            case EffectCommand.CMD_TONEPORTAVOL:
                if ((param != 0 || GetType() != ModType.MOD)
                    && !(firstTick && m_playBehaviour[(int)PlayBehaviour.kS3MIgnoreCombinedFineSlides]))
                    VolumeSlide(chn, param);
                TonePortamento(chn, 0);
                break;

            case EffectCommand.CMD_VIBRATO:
                Vibrato(chn, param);
                break;

            case EffectCommand.CMD_VIBRATOVOL:
                if ((param != 0 || GetType() != ModType.MOD)
                    && !(firstTick && m_playBehaviour[(int)PlayBehaviour.kS3MIgnoreCombinedFineSlides]))
                    VolumeSlide(chn, param);
                Vibrato(chn, 0);
                break;

            case EffectCommand.CMD_VOLUMESLIDE:
                if (param != 0 || GetType() != ModType.MOD)
                    VolumeSlide(chn, param);
                break;

            case EffectCommand.CMD_TREMOLO:
                Tremolo(chn, param);
                break;

            case EffectCommand.CMD_ARPEGGIO:
                if (firstTick)
                {
                    if (param == 0 && GetType() == ModType.MOD)
                        break;
                    chn.nCommand = (byte)EffectCommand.CMD_ARPEGGIO;
                    if (param != 0)
                        chn.nArpeggio = param;
                }
                break;

            case EffectCommand.CMD_PANNING8:
                if (firstTick)
                    Panning(chn, param, 8);
                break;

            case EffectCommand.CMD_RETRIG:
                if (m_playBehaviour[(int)PlayBehaviour.kITRetrigger])
                {
                    // IT retrigger memory: a zero parameter reuses the last
                    // Rxy value instead of firing immediately.
                    if (param != 0)
                        chn.nRetrigParam = (byte)param;
                    Retrigger(chn, chn.nRetrigParam);
                }
                else
                {
                    // XM/S3M/MOD retrigger memory: a zero parameter reuses
                    // the last Rxy value.
                    if (param != 0)
                        chn.nRetrigParam = (byte)param;
                    else
                        param = chn.nRetrigParam;
                    Retrigger(chn, (byte)param);
                }
                break;

            case EffectCommand.CMD_KEYOFF:
                if (firstTick)
                    KeyOff(chn);
                break;

            case EffectCommand.CMD_CHANNELVOLUME:
                if (firstTick && param <= 64)
                    chn.nGlobalVol = (byte)param;
                break;

            case EffectCommand.CMD_CHANNELVOLSLIDE:
                ChannelVolSlide(chn, param);
                break;

            case EffectCommand.CMD_GLOBALVOLUME:
                if (firstTick)
                    GlobalVolume(param);
                break;

            case EffectCommand.CMD_GLOBALVOLSLIDE:
                GlobalVolSlide(param);
                break;

            case EffectCommand.CMD_PANNINGSLIDE:
                PanningSlide(chn, param);
                break;

            case EffectCommand.CMD_FINEVIBRATO:
                FineVibrato(chn, param);
                break;

            case EffectCommand.CMD_PANBRELLO:
                Panbrello(chn, param);
                break;

            case EffectCommand.CMD_S3MCMDEX:
                ProcessS3MCommand(chn, param, firstTick);
                break;

            case EffectCommand.CMD_TREMOR:
                if (firstTick)
                {
                    chn.nCommand = (byte)EffectCommand.CMD_TREMOR;
                    if (param != 0)
                        chn.nTremorParam = param;
                }
                break;

            case EffectCommand.CMD_MIDI:
            case EffectCommand.CMD_SMOOTHMIDI:
                // Default OpenMPT MIDI configuration for IT/S3M: Z00-Z7F sets
                // cutoff, Z80-Z8F sets resonance (4-bit, scaled by 8).
                if ((GetType() & (ModType.IT | ModType.MPT | ModType.S3M)) != 0)
                {
                    if (param < 0x80)
                    {
                        chn.nCutOff = (byte)param;
                        SetupChannelFilter(chn, (chn.dwFlags & ChannelFlags.CHN_FILTER) == 0);
                    }
                    else if ((param & 0xF0) == 0x80)
                    {
                        chn.nResonance = (byte)((param & 0x0F) * 8);
                        SetupChannelFilter(chn, (chn.dwFlags & ChannelFlags.CHN_FILTER) == 0);
                    }
                }
                break;
        }
    }

    private void GlobalVolume(byte param)
    {
        if ((GetType() & (ModType.IT | ModType.MPT | ModType.IMF | ModType.J2B | ModType.MID
                          | ModType.AMS | ModType.DBM | ModType.PTM | ModType.MDL | ModType.DTM)) == 0
            && param < 128)
        {
            param = (byte)(param * 2);
        }

        if (param <= 128)
            m_PlayState.m_nGlobalVolume = param * 2;
        else if ((GetType() & (ModType.IT | ModType.MPT | ModType.S3M)) == 0)
            m_PlayState.m_nGlobalVolume = (int)SndDefs.MAX_GLOBAL_VOLUME;
    }

    private void GlobalVolSlide(byte param)
    {
        ModChannel memory = m_PlayState.Chn[0];
        if (param != 0)
            memory.nOldGlobalVolSlide = param;
        else
            param = memory.nOldGlobalVolSlide;

        if (GetType() == ModType.XM || GetType() == ModType.MT2)
            param = (param & 0xF0) != 0 ? (byte)(param & 0xF0) : (byte)(param & 0x0F);

        bool firstTick = (m_PlayState.m_flags & PlayFlags.SONG_FIRSTTICK) != 0;
        int slide = 0;
        if ((param & 0x0F) == 0x0F && (param & 0xF0) != 0)
        {
            if (firstTick)
                slide = (param >> 4) * 2;
        }
        else if ((param & 0xF0) == 0xF0 && (param & 0x0F) != 0)
        {
            if (firstTick)
                slide = -(param & 0x0F) * 2;
        }
        else if (!firstTick)
        {
            if ((param & 0xF0) != 0)
            {
                if ((GetType() & (ModType.IT | ModType.MPT | ModType.IMF | ModType.J2B | ModType.MID
                                  | ModType.AMS | ModType.DBM)) == 0 || (param & 0x0F) == 0)
                {
                    slide = ((param & 0xF0) >> 4) * 2;
                }
            }
            else
            {
                slide = -(param & 0x0F) * 2;
            }
        }

        if (slide != 0)
        {
            if ((GetType() & (ModType.IT | ModType.MPT | ModType.IMF | ModType.J2B | ModType.MID
                              | ModType.AMS | ModType.DBM)) == 0)
            {
                slide *= 2;
            }
            int volume = m_PlayState.m_nGlobalVolume + slide;
            m_PlayState.m_nGlobalVolume = Util.Clip(volume, 0, (int)SndDefs.MAX_GLOBAL_VOLUME);
        }
    }

    private void ChannelVolSlide(ModChannel chn, byte param)
    {
        if (param != 0)
            chn.nOldChnVolSlide = param;
        else
            param = chn.nOldChnVolSlide;

        bool firstTick = (m_PlayState.m_flags & PlayFlags.SONG_FIRSTTICK) != 0;
        int slide = 0;
        if ((param & 0x0F) == 0x0F && (param & 0xF0) != 0)
        {
            if (firstTick)
                slide = param >> 4;
        }
        else if ((param & 0xF0) == 0xF0 && (param & 0x0F) != 0)
        {
            if (firstTick)
                slide = -(param & 0x0F);
        }
        else if (!firstTick)
        {
            if ((param & 0x0F) != 0)
                slide = -(param & 0x0F);
            else
                slide = (param & 0xF0) >> 4;
        }

        if (slide != 0)
        {
            int volume = chn.nGlobalVol + slide;
            chn.nGlobalVol = (byte)Util.Clip(volume, 0, 64);
        }
    }

    private void PanningSlide(ModChannel chn, byte param)
    {
        if (param != 0)
            chn.nOldPanSlide = param;
        else
            param = chn.nOldPanSlide;

        bool firstTick = (m_PlayState.m_flags & PlayFlags.SONG_FIRSTTICK) != 0;
        int slide = 0;
        if ((GetType() & (ModType.XM | ModType.MT2)) != 0)
        {
            param = (param & 0xF0) != 0 ? (byte)(param & 0xF0) : (byte)(param & 0x0F);
            if (!firstTick)
            {
                if ((param & 0xF0) != 0)
                    slide = (param & 0xF0) / 4;
                else
                    slide = -(param & 0x0F) * 4;
                // FT2 panning slide is like IT's fine panning slide.
                if (m_playBehaviour[(int)PlayBehaviour.kFT2PanSlide])
                    slide /= 4;
            }
        }
        else
        {
            if ((param & 0x0F) == 0x0F && (param & 0xF0) != 0)
            {
                if (firstTick)
                    slide = -(param & 0xF0) / 4;
            }
            else if ((param & 0xF0) == 0xF0 && (param & 0x0F) != 0)
            {
                if (firstTick)
                    slide = (param & 0x0F) * 4;
            }
            else if (!firstTick)
            {
                if ((param & 0x0F) != 0)
                {
                    if ((GetType() & (ModType.IT | ModType.MPT)) == 0 || (param & 0xF0) == 0)
                        slide = (param & 0x0F) * 4;
                }
                else
                {
                    slide = -(param & 0xF0) / 4;
                }
            }
        }

        if (slide != 0)
        {
            int pan = chn.nPan + slide;
            chn.nPan = Util.Clip(pan, 0, 256);
            chn.nRestorePanOnNewNote = 0;
        }
    }

    private void ProcessModEx(ModChannel chn, byte param, bool firstTick)
    {
        if (param == 0 && (GetType() & (ModType.S3M | ModType.IT | ModType.MPT)) != 0)
            param = chn.nOldCmdEx;
        else
            chn.nOldCmdEx = param;

        switch (param & 0xF0)
        {
            case 0x10:
                if ((param & 0x0F) != 0 || (GetType() & (ModType.XM | ModType.MT2)) != 0)
                    FinePortamentoUp(chn, (byte)(param & 0x0F));
                break;
            case 0x20:
                if ((param & 0x0F) != 0 || (GetType() & (ModType.XM | ModType.MT2)) != 0)
                    FinePortamentoDown(chn, (byte)(param & 0x0F));
                break;
            case 0x30:
                if (firstTick)
                {
                    if ((param & 0x0F) != 0)
                        chn.dwFlags |= ChannelFlags.CHN_GLISSANDO;
                    else
                        chn.dwFlags &= ~ChannelFlags.CHN_GLISSANDO;
                }
                break;
            case 0x40:
                chn.nVibratoType = (byte)(param & 0x07);
                break;
            case 0x50:
                if (firstTick && (GetType() & (ModType.MOD | ModType.DIGI | ModType.AMF0 | ModType.MED)) != 0)
                {
                    chn.nFineTune = Tables.MOD2XMFineTune(param & 0x0F);
                    if (chn.nPeriod != 0 && chn.rowCommand.IsNote())
                        chn.nPeriod = (int)GetPeriodFromNote(chn.nNote, chn.nFineTune, (uint)chn.nC5Speed);
                }
                break;
            case 0x70:
                chn.nTremoloType = (byte)(param & 0x07);
                break;
            case 0x80:
                if (firstTick)
                    Panning(chn, (byte)(param & 0x0F), 4);
                break;
            case 0x90:
                Retrigger(chn, (byte)(param & 0x0F));
                break;
            case 0xA0:
                if ((param & 0x0F) != 0 || (GetType() & (ModType.XM | ModType.MT2)) != 0)
                    FineVolumeUp(chn, (byte)(param & 0x0F), false);
                break;
            case 0xB0:
                if ((param & 0x0F) != 0 || (GetType() & (ModType.XM | ModType.MT2)) != 0)
                    FineVolumeDown(chn, (byte)(param & 0x0F), false);
                break;
            case 0xC0:
                NoteCut(chn, (uint)(param & 0x0F), false);
                break;
        }
    }

    private void PortamentoUp(ModChannel chn, byte param)
    {
        if (param != 0)
        {
            // FT2 keeps separate effect memory for porta up and down.
            if (!m_playBehaviour[(int)PlayBehaviour.kFT2PortaUpDownMemory])
                chn.nOldPortaDown = param;
            chn.nOldPortaUp = param;
        }
        else
        {
            param = chn.nOldPortaUp;
        }

        if (ModFormat.UseCombinedPortamentoCommands(m_nType) && param >= 0xE0)
        {
            if ((param & 0x0F) != 0)
            {
                if ((param & 0xF0) == 0xF0)
                {
                    FinePortamentoUp(chn, (byte)(param & 0x0F));
                    return;
                }
                if ((param & 0xF0) == 0xE0)
                {
                    ExtraFinePortamentoUp(chn, (byte)(param & 0x0F));
                    return;
                }
            }
            return;
        }

        if (!chn.isFirstTick)
            DoFreqSlide(chn, ref chn.nPeriod, param * 4);
    }

    private void PortamentoDown(ModChannel chn, byte param)
    {
        if (param != 0)
        {
            // FT2 keeps separate effect memory for porta up and down.
            if (!m_playBehaviour[(int)PlayBehaviour.kFT2PortaUpDownMemory])
                chn.nOldPortaUp = param;
            chn.nOldPortaDown = param;
        }
        else
        {
            param = chn.nOldPortaDown;
        }

        if (ModFormat.UseCombinedPortamentoCommands(m_nType) && param >= 0xE0)
        {
            if ((param & 0x0F) != 0)
            {
                if ((param & 0xF0) == 0xF0)
                {
                    FinePortamentoDown(chn, (byte)(param & 0x0F));
                    return;
                }
                if ((param & 0xF0) == 0xE0)
                {
                    ExtraFinePortamentoDown(chn, (byte)(param & 0x0F));
                    return;
                }
            }
            return;
        }

        if (!chn.isFirstTick)
            DoFreqSlide(chn, ref chn.nPeriod, -param * 4);
    }

    private void ExtraFinePortamentoUp(ModChannel chn, byte param)
    {
        if (param != 0)
            chn.nOldExtraFinePortaUpDown = param;
        else
            param = chn.nOldExtraFinePortaUpDown;

        if (chn.isFirstTick && chn.nPeriod != 0 && param != 0)
            DoFreqSlide(chn, ref chn.nPeriod, param);
    }

    private void ExtraFinePortamentoDown(ModChannel chn, byte param)
    {
        if (param != 0)
            chn.nOldExtraFinePortaUpDown = param;
        else
            param = chn.nOldExtraFinePortaUpDown;

        if (chn.isFirstTick && chn.nPeriod != 0 && param != 0)
        {
            DoFreqSlide(chn, ref chn.nPeriod, -param);
            if (chn.nPeriod > 0xFFFF && !m_playBehaviour[(int)PlayBehaviour.kPeriodsAreHertz]
                && ((m_SongFlags & SongFlags.SONG_LINEARSLIDES) == 0 || GetType() == ModType.XM))
            {
                chn.nPeriod = 0xFFFF;
            }
        }
    }

    private void FinePortamentoUp(ModChannel chn, byte param)
    {
        if (param != 0)
            chn.nOldFinePortaUpDown = param;
        else
            param = chn.nOldFinePortaUpDown;

        if (chn.isFirstTick && chn.nPeriod != 0 && param != 0)
            DoFreqSlide(chn, ref chn.nPeriod, param * 4);
    }

    private void FinePortamentoDown(ModChannel chn, byte param)
    {
        if (param != 0)
            chn.nOldFinePortaUpDown = param;
        else
            param = chn.nOldFinePortaUpDown;

        if (chn.isFirstTick && chn.nPeriod != 0 && param != 0)
            DoFreqSlide(chn, ref chn.nPeriod, -param * 4);
    }

    private void TonePortamento(ModChannel chn, byte param)
    {
        chn.dwFlags |= ChannelFlags.CHN_PORTAMENTO;

        if (param != 0)
            chn.portamentoSlide = param;

        int delta = chn.portamentoSlide * 4;
        bool doPorta = !chn.isFirstTick;

        if (chn.nPeriod != 0 && chn.nPortamentoDest != 0 && doPorta)
        {
            int actualDelta = PeriodsAreFrequencies() ? delta : -delta;
            if (chn.nPeriod < chn.nPortamentoDest || chn.portaTargetReached)
            {
                DoFreqSlide(chn, ref chn.nPeriod, actualDelta, true);
                if (chn.nPeriod > chn.nPortamentoDest)
                    chn.nPeriod = chn.nPortamentoDest;
            }
            else if (chn.nPeriod > chn.nPortamentoDest)
            {
                DoFreqSlide(chn, ref chn.nPeriod, -actualDelta, true);
                if (chn.nPeriod < chn.nPortamentoDest)
                    chn.nPeriod = chn.nPortamentoDest;
                if (chn.nPeriod == chn.nPortamentoDest
                    && m_playBehaviour[(int)PlayBehaviour.kFT2PortaResetDirection])
                    chn.portaTargetReached = true;
            }
        }

        if (chn.nPeriod == chn.nPortamentoDest
            && (m_playBehaviour[(int)PlayBehaviour.kITPortaTargetReached] || GetType() == ModType.MOD))
            chn.nPortamentoDest = 0;
    }

    private void VolumeSlide(ModChannel chn, byte param)
    {
        if (param != 0)
            chn.nOldVolumeSlide = param;
        else
            param = chn.nOldVolumeSlide;

        if ((GetType() & (ModType.MOD | ModType.XM | ModType.MT2 | ModType.MED | ModType.DIGI | ModType.STP | ModType.DTM)) != 0)
        {
            param = (param & 0xF0) != 0 ? (byte)(param & 0xF0) : (byte)(param & 0x0F);
        }

        int newVolume = chn.nVolume;
        if ((GetType() & (ModType.MOD | ModType.XM | ModType.AMF0 | ModType.MED | ModType.DIGI)) == 0)
        {
            if ((param & 0x0F) == 0x0F)
            {
                if ((param & 0xF0) != 0)
                {
                    FineVolumeUp(chn, (byte)(param >> 4), false);
                    return;
                }
                if (chn.isFirstTick && (m_SongFlags & SongFlags.SONG_FASTVOLSLIDES) == 0)
                    newVolume -= 0x0F * 4;
            }
            else if ((param & 0xF0) == 0xF0)
            {
                if ((param & 0x0F) != 0)
                {
                    FineVolumeDown(chn, (byte)(param & 0x0F), false);
                    return;
                }
                if (chn.isFirstTick && (m_SongFlags & SongFlags.SONG_FASTVOLSLIDES) == 0)
                    newVolume += 0x0F * 4;
            }
        }
        if (!chn.isFirstTick || (m_SongFlags & SongFlags.SONG_FASTVOLSLIDES) != 0)
        {
            if ((param & 0x0F) != 0)
                newVolume -= (param & 0x0F) * 4;
            else
                newVolume += (param & 0xF0) >> 2;
            if (GetType() == ModType.MOD)
                chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        }

        chn.nVolume = Util.Clip(newVolume, 0, 256);
    }

    private void FineVolumeUp(ModChannel chn, byte param, bool volCol)
    {
        if (GetType() == ModType.XM)
        {
            // FT2 compatibility: EAx / EBx memory is not linked (split nibbles)
            if (param != 0)
                chn.nOldFineVolUpDown = (byte)((param << 4) | (chn.nOldFineVolUpDown & 0x0F));
            else
                param = (byte)(chn.nOldFineVolUpDown >> 4);
        }
        else if (volCol)
        {
            if (param != 0)
                chn.nOldVolParam = param;
            else
                param = chn.nOldVolParam;
        }
        else
        {
            if (param != 0)
                chn.nOldFineVolUpDown = param;
            else
                param = chn.nOldFineVolUpDown;
        }

        if (chn.isFirstTick)
        {
            chn.nVolume += param * 4;
            if (chn.nVolume > 256)
                chn.nVolume = 256;
            if (GetType() == ModType.MOD)
                chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        }
    }

    private void FineVolumeDown(ModChannel chn, byte param, bool volCol)
    {
        if (GetType() == ModType.XM)
        {
            // FT2 compatibility: EAx / EBx memory is not linked (split nibbles)
            if (param != 0)
                chn.nOldFineVolUpDown = (byte)(param | (chn.nOldFineVolUpDown & 0xF0));
            else
                param = (byte)(chn.nOldFineVolUpDown & 0x0F);
        }
        else if (volCol)
        {
            if (param != 0)
                chn.nOldVolParam = param;
            else
                param = chn.nOldVolParam;
        }
        else
        {
            if (param != 0)
                chn.nOldFineVolUpDown = param;
            else
                param = chn.nOldFineVolUpDown;
        }

        if (chn.isFirstTick)
        {
            chn.nVolume -= param * 4;
            if (chn.nVolume < 0)
                chn.nVolume = 0;
            if (GetType() == ModType.MOD)
                chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        }
    }

    private void Panning(ModChannel chn, byte param, int panBits)
    {
        if ((m_playBehaviour[(int)PlayBehaviour.kMODIgnorePanning])) 
            return;

        // Native Panning: IT (and 8-bit panning) disables surround unless the
        // song uses explicit surround panning.
        if ((m_PlayState.m_flags & PlayFlags.SONG_SURROUNDPAN) == 0
            && (panBits == 8 || m_playBehaviour[(int)PlayBehaviour.kPanOverride]))
        {
            chn.dwFlags &= ~ChannelFlags.CHN_SURROUND;
        }

        if (panBits == 4)
            chn.nPan = (param * 256 + 8) / 15;
        else if (panBits == 6)
            chn.nPan = Math.Min((int)param, 64) * 4;
        else if ((GetType() & (ModType.S3M | ModType.DSM | ModType.AMF0 | ModType.AMF | ModType.MTM)) != 0)
        {
            // S3M and friends use 7-bit panning plus surround.
            if (param <= 0x80)
                chn.nPan = param << 1;
            else if (param == 0xA4)
            {
                chn.dwFlags |= ChannelFlags.CHN_SURROUND;
                chn.nPan = 0x80;
            }
        }
        else
            chn.nPan = param;

        chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        chn.nRestorePanOnNewNote = 0;
        if (m_playBehaviour[(int)PlayBehaviour.kPanOverride])
        {
            chn.nPanSwing = 0;
            chn.nPanbrelloOffset = 0;
        }
    }

    private void Vibrato(ModChannel chn, byte param)
    {
        if ((param & 0x0F) != 0)
            chn.nVibratoDepth = (byte)((param & 0x0F) * 4);
        if ((param & 0xF0) != 0)
            chn.nVibratoSpeed = (byte)((param >> 4) & 0x0F);
        chn.dwFlags |= ChannelFlags.CHN_VIBRATO;
    }

    private void Tremolo(ModChannel chn, byte param)
    {
        if ((param & 0x0F) != 0)
            chn.nTremoloDepth = (byte)((param & 0x0F) << 2);
        if ((param & 0xF0) != 0)
            chn.nTremoloSpeed = (byte)((param >> 4) & 0x0F);
        chn.dwFlags |= ChannelFlags.CHN_TREMOLO;
    }

    private void FineVibrato(ModChannel chn, byte param)
    {
        if ((param & 0x0F) != 0)
            chn.nVibratoDepth = (byte)(param & 0x0F);
        if ((param & 0xF0) != 0)
            chn.nVibratoSpeed = (byte)((param >> 4) & 0x0F);
        chn.dwFlags |= ChannelFlags.CHN_VIBRATO;
        if (m_playBehaviour[(int)PlayBehaviour.kST3VibratoMemory] && (param & 0x0F) != 0)
            chn.nVibratoDepth *= 4;
    }

    private void Panbrello(ModChannel chn, byte param)
    {
        if ((param & 0x0F) != 0)
            chn.nPanbrelloDepth = (byte)(param & 0x0F);
        if ((param & 0xF0) != 0)
            chn.nPanbrelloSpeed = (byte)((param >> 4) & 0x0F);
    }

    private void ProcessS3MCommand(ModChannel chn, byte param, bool firstTick)
    {
        if (param == 0 && (GetType() & (ModType.S3M | ModType.IT | ModType.MPT)) != 0)
            param = chn.nOldCmdEx;
        else
            chn.nOldCmdEx = param;

        switch (param & 0xF0)
        {
            case 0x10: // S1x: glissando control
                chn.dwFlags = (param & 0x0F) != 0
                    ? chn.dwFlags | ChannelFlags.CHN_GLISSANDO
                    : chn.dwFlags & ~ChannelFlags.CHN_GLISSANDO;
                break;

            case 0x20: // S2x: set finetune
                if (!firstTick)
                    break;
                chn.nC5Speed = Tables.S3MFineTuneTable[param & 0x0F];
                chn.nFineTune = Tables.MOD2XMFineTune(param & 0x0F);
                if (chn.nPeriod != 0)
                    chn.nPeriod = (int)GetPeriodFromNote(chn.nNote, chn.nFineTune, (uint)chn.nC5Speed);
                break;

            case 0x30: // S3x: vibrato waveform
                chn.nVibratoType = (byte)(param & (GetType() == ModType.S3M ? 0x03 : 0x07));
                break;

            case 0x40: // S4x: tremolo waveform
                chn.nTremoloType = (byte)(param & (GetType() == ModType.S3M ? 0x03 : 0x07));
                break;

            case 0x50: // S5x: panbrello waveform
                chn.nPanbrelloType = (byte)(param & 0x07);
                chn.nPanbrelloPos = 0;
                break;

            case 0x60: // S6x: pattern delay for x frames
                if (firstTick && m_PlayState.m_nTickCount == 0)
                    m_PlayState.m_nFrameDelay += (uint)(param & 0x0F);
                break;

            case 0x80: // S8x: set 4-bit panning
                if (firstTick)
                    Panning(chn, (byte)(param & 0x0F), 4);
                break;

            case 0x90: // S9x: extended channel effects (surround/reverb/modes)
                if (!firstTick)
                    break;
                switch (param & 0x0F)
                {
                    case 0x00: // S90: surround off
                        chn.dwFlags &= ~ChannelFlags.CHN_SURROUND;
                        break;
                    case 0x01: // S91: surround on
                        chn.dwFlags |= ChannelFlags.CHN_SURROUND;
                        chn.nPan = 128;
                        break;
                    case 0x08: // S98: reverb off
                        chn.dwFlags &= ~ChannelFlags.CHN_REVERB;
                        chn.dwFlags |= ChannelFlags.CHN_NOREVERB;
                        break;
                    case 0x09: // S99: reverb on
                        chn.dwFlags &= ~ChannelFlags.CHN_NOREVERB;
                        chn.dwFlags |= ChannelFlags.CHN_REVERB;
                        break;
                    case 0x0A: // S9A: 2-channel surround mode
                        m_PlayState.m_flags &= ~PlayFlags.SONG_SURROUNDPAN;
                        break;
                    case 0x0B: // S9B: 4-channel surround mode
                        m_PlayState.m_flags |= PlayFlags.SONG_SURROUNDPAN;
                        break;
                    case 0x0C: // S9C: IT filter mode
                        m_PlayState.m_flags &= ~PlayFlags.SONG_MPTFILTERMODE;
                        break;
                    case 0x0D: // S9D: MPT filter mode
                        m_PlayState.m_flags |= PlayFlags.SONG_MPTFILTERMODE;
                        break;
                }
                break;

            case 0xA0: // SAx: set 64k offset
                if (firstTick)
                    chn.nOldHiOffset = (byte)(param & 0x0F);
                break;

            case 0xB0: // SBx: pattern loop
                if (firstTick)
                    PatternLoop(chn, (byte)(param & 0x0F));
                break;

            case 0xC0: // SCx: note cut
                uint scTick = (uint)(param & 0x0F);
                if (scTick == 0)
                {
                    // IT compatibility: SC0 == SC1; ST3 ignores SC0.
                    if (GetType() == ModType.IT)
                        scTick = 1;
                    else if (GetType() == ModType.S3M)
                        return;
                }
                NoteCut(chn, scTick,
                    m_playBehaviour[(int)PlayBehaviour.kITSCxStopsSample] || GetType() == ModType.S3M);
                break;

            case 0x70: // S7x: envelope / instrument control
                if (!firstTick)
                    break;
                int s7xIndex = GetChannelIndex(chn);
                switch (param & 0x0F)
                {
                    case 0:
                    case 1:
                    case 2:
                        for (int i = GetNumChannels(); i < m_PlayState.Chn.Length; i++)
                        {
                            ModChannel bkChn = m_PlayState.Chn[i];
                            if (bkChn.nMasterChn != s7xIndex + 1)
                                continue;
                            if ((param & 0x0F) == 1)
                                KeyOff(bkChn);
                            else if ((param & 0x0F) == 2)
                                bkChn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
                            else
                            {
                                bkChn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
                                bkChn.nFadeOutVol = 0;
                            }
                        }
                        break;
                    case 3: chn.nNNA = NewNoteAction.NoteCut; break;
                    case 4: chn.nNNA = NewNoteAction.Continue; break;
                    case 5: chn.nNNA = NewNoteAction.NoteOff; break;
                    case 6: chn.nNNA = NewNoteAction.NoteFade; break;
                    case 7: chn.VolEnv.flags &= ~EnvelopeFlags.ENV_ENABLED; break;
                    case 8: chn.VolEnv.flags |= EnvelopeFlags.ENV_ENABLED; break;
                    case 9: chn.PanEnv.flags &= ~EnvelopeFlags.ENV_ENABLED; break;
                    case 10: chn.PanEnv.flags |= EnvelopeFlags.ENV_ENABLED; break;
                    case 11: chn.PitchEnv.flags &= ~EnvelopeFlags.ENV_ENABLED; break;
                    case 12: chn.PitchEnv.flags |= EnvelopeFlags.ENV_ENABLED; break;
                }
                break;

            case 0xE0: // SEx: pattern delay for x rows
                if (firstTick && m_PlayState.m_nPatternDelay == 0
                    && (GetType() != ModType.S3M || (param & 0x0F) != 0))
                {
                    m_PlayState.m_nPatternDelay = 1 + (uint)(param & 0x0F);
                }
                break;
        }
    }

    private void ProcessArpeggio(ushort chnIndex, ref int period)
    {
        ModChannel chn = m_PlayState.Chn[chnIndex];
        if (chn.nCommand != (byte)EffectCommand.CMD_ARPEGGIO)
            return;

        // FastTracker 2 "Swedish" arpeggio: the nibble order depends on the
        // remaining ticks in the row, not simply on tick % 3.
        if (!m_playBehaviour[(int)PlayBehaviour.kITArpeggio]
            && m_playBehaviour[(int)PlayBehaviour.kFT2Arpeggio])
        {
            if ((m_PlayState.m_flags & PlayFlags.SONG_FIRSTTICK) == 0
                && m_PlayState.m_nMusicSpeed != 0)
            {
                int arpPos = (int)m_PlayState.m_nMusicSpeed
                             - (int)(m_PlayState.m_nTickCount % m_PlayState.m_nMusicSpeed);
                if (arpPos > 16)
                    arpPos = 2;
                else if (arpPos == 16)
                    arpPos = 0;
                else
                    arpPos %= 3;

                uint arp = 0;
                switch (arpPos)
                {
                    case 1: arp = (uint)(chn.nArpeggio >> 4); break;
                    case 2: arp = (uint)(chn.nArpeggio & 0x0F); break;
                }
                if (arpPos != 0)
                {
                    uint arpNote = arp + GetNoteFromPeriod((uint)period, chn.nFineTune, (uint)chn.nC5Speed);
                    period = (int)GetPeriodFromNote(arpNote, chn.nFineTune, (uint)chn.nC5Speed);
                    if (arpNote >= 108 + ModCommand.NOTE_MIN)
                    {
                        period = Math.Max(period,
                            (int)GetPeriodFromNote((uint)(108 + ModCommand.NOTE_MIN), 0, (uint)chn.nC5Speed));
                    }
                }
            }
            return;
        }

        uint tick = m_PlayState.m_nTickCount;
        byte note = (byte)(GetType() != ModType.MOD
            ? chn.nNote
            : GetNoteFromPeriod((uint)period, chn.nFineTune, (uint)chn.nC5Speed));

        switch (tick % 3)
        {
            case 1: note += (byte)(chn.nArpeggio >> 4); break;
            case 2: note += (byte)(chn.nArpeggio & 0x0F); break;
        }

        if (note != chn.nNote)
        {
            if ((m_SongFlags & SongFlags.SONG_PT_MODE) != 0)
            {
                if (note == ModCommand.NOTE_MIDDLEC + 24)
                {
                    period = 65536;
                    return;
                }
                if (note > ModCommand.NOTE_MIDDLEC + 24)
                    note -= 37;
            }
            period = (int)GetPeriodFromNote(note, chn.nFineTune, (uint)chn.nC5Speed);
        }
    }

    private void ResetNoteVibrato(ModChannel chn)
    {
        // Native NoteChange re-initialises the vibrato/tremolo phase when a
        // new note retriggers the waveform.
        bool itVib = m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello];
        if (chn.nVibratoType < 4)
        {
            if (!itVib && (GetType() & (ModType.IT | ModType.MPT)) != 0
                && (m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) == 0)
                chn.nVibratoPos = 0x10;
            else if (GetType() == ModType.MTM)
                chn.nVibratoPos = 0x20;
            else if ((GetType() & (ModType.DIGI | ModType.DBM)) == 0)
                chn.nVibratoPos = 0;
        }
        if (!itVib && chn.nTremoloType < 4)
            chn.nTremoloPos = 0;
    }

    private void ProcessVibrato(ushort chnIndex, ref int period)
    {
        ModChannel chn = m_PlayState.Chn[chnIndex];
        if ((chn.dwFlags & ChannelFlags.CHN_VIBRATO) == 0)
            return;

        // Native ProcessVibrato: IT advances the position even on the first
        // tick (unless old effects are enabled) and pre-increments it by
        // 4 * speed using its own precise tables.
        bool itVib = m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello];
        bool advancePosition = !chn.isFirstTick
            || ((GetType() & (ModType.IT | ModType.MPT | ModType.MED)) != 0
                && (m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) == 0);

        if (advancePosition && itVib)
            chn.nVibratoPos = unchecked((byte)(chn.nVibratoPos + 4 * chn.nVibratoSpeed));

        int vdelta = GetVibratoDelta(chn.nVibratoType, chn.nVibratoPos);

        if ((m_SongFlags & SongFlags.SONG_PT_MODE) != 0 && chn.isFirstTick)
            return;
        if ((GetType() & (ModType.XM | ModType.MOD)) != 0 && (chn.nVibratoType & 0x03) == 1)
            vdelta = -vdelta;

        int vdepth;
        if (itVib)
        {
            if ((m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) != 0)
            {
                vdepth = 5;
            }
            else
            {
                vdepth = 6;
                vdelta = -vdelta;
            }
        }
        else
        {
            if ((m_SongFlags & SongFlags.SONG_S3MOLDVIBRATO) != 0)
                vdepth = 5;
            else if (GetType() == ModType.DTM)
                vdepth = 8;
            else if ((GetType() & (ModType.DBM | ModType.MTM)) != 0)
                vdepth = 7;
            else if ((GetType() & (ModType.IT | ModType.MPT)) != 0
                     && (m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) == 0)
                vdepth = 7;
            else
                vdepth = 6;

            if (m_playBehaviour[(int)PlayBehaviour.kST3VibratoMemory]
                && chn.rowCommand.command == EffectCommand.CMD_FINEVIBRATO)
                vdepth += 2;
        }

        vdelta = (-vdelta * chn.nVibratoDepth) / (1 << vdepth);
        DoFreqSlide(chn, ref period, vdelta);

        if (advancePosition && !itVib)
            chn.nVibratoPos = unchecked((byte)(chn.nVibratoPos + chn.nVibratoSpeed));
    }

    private void ProcessPanbrello(ModChannel chn)
    {
        int pdelta = chn.nPanbrelloOffset;
        if (chn.rowCommand.command == EffectCommand.CMD_PANBRELLO)
        {
            uint panpos;
            if (m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello])
                panpos = chn.nPanbrelloPos;
            else
                panpos = (uint)((chn.nPanbrelloPos + 0x10) >> 2);
            pdelta = GetVibratoDelta(chn.nPanbrelloType, (int)panpos);

            // IT compatibility: sample-and-hold random panbrello.
            if (m_playBehaviour[(int)PlayBehaviour.kITSampleAndHoldPanbrello] && chn.nPanbrelloType == 3)
            {
                if (chn.nPanbrelloPos == 0 || chn.nPanbrelloPos >= chn.nPanbrelloSpeed)
                {
                    chn.nPanbrelloPos = 0;
                    chn.nPanbrelloRandomMemory = unchecked((sbyte)pdelta);
                }
                chn.nPanbrelloPos++;
                pdelta = chn.nPanbrelloRandomMemory;
            }
            else
            {
                chn.nPanbrelloPos = unchecked((byte)(chn.nPanbrelloPos + chn.nPanbrelloSpeed));
            }
            // IT compatibility: panbrello effect is active until the next note
            // or panning command.
            if (m_playBehaviour[(int)PlayBehaviour.kITPanbrelloHold])
                chn.nPanbrelloOffset = unchecked((sbyte)pdelta);
        }
        if (pdelta != 0)
        {
            pdelta = ((pdelta * chn.nPanbrelloDepth) + 2) / 8;
            pdelta += chn.nRealPan;
            chn.nRealPan = Util.Clip(pdelta, 0, 256);
        }
    }

    private void ProcessTremolo(ModChannel chn, ref int volume)
    {
        if ((chn.dwFlags & ChannelFlags.CHN_TREMOLO) == 0)
            return;

        bool itVib = m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello];
        if ((m_SongFlags & SongFlags.SONG_PT_MODE) != 0 && chn.isFirstTick)
            return;

        if (volume > 0 || itVib)
        {
            int attenuation = ((GetType() & (ModType.XM | ModType.MOD)) != 0 || itVib) ? 5 : 6;
            int delta = GetVibratoDelta(chn.nTremoloType, chn.nTremoloPos);
            volume += (delta * chn.nTremoloDepth) / (1 << attenuation);
        }

        bool advance = !chn.isFirstTick
            || ((GetType() & (ModType.IT | ModType.MPT)) != 0
                && (m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) == 0);
        if (advance)
        {
            int step = itVib ? 4 * chn.nTremoloSpeed : chn.nTremoloSpeed;
            chn.nTremoloPos = unchecked((byte)(chn.nTremoloPos + step));
        }
    }

    private void ProcessTremor(ModChannel chn, ref int volume)
    {
        if (chn.nCommand != (byte)EffectCommand.CMD_TREMOR)
            return;

        if (m_playBehaviour[(int)PlayBehaviour.kITTremor])
        {
            if ((chn.nTremorCount & 0x80) != 0 && chn.nLength != 0)
            {
                if (chn.nTremorCount == 0x80)
                    chn.nTremorCount = (byte)((chn.nTremorParam >> 4) | 0xC0);
                else if (chn.nTremorCount == 0xC0)
                    chn.nTremorCount = (byte)((chn.nTremorParam & 0x0F) | 0x80);
                else
                    chn.nTremorCount--;
            }

            if ((chn.nTremorCount & 0xC0) == 0x80)
                volume = 0;
        }
        else if (m_playBehaviour[(int)PlayBehaviour.kFT2Tremor])
        {
            if ((chn.nTremorCount & 0x80) != 0)
            {
                if ((m_PlayState.m_flags & PlayFlags.SONG_FIRSTTICK) == 0)
                {
                    chn.nTremorCount &= 0xBF;
                    if (chn.nTremorCount == 0x80)
                        chn.nTremorCount = (byte)((chn.nTremorParam >> 4) | 0xC0);
                    else if (chn.nTremorCount == 0xC0)
                        chn.nTremorCount = (byte)((chn.nTremorParam & 0x0F) | 0x80);
                    else
                        chn.nTremorCount--;
                    chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                }

                if ((chn.nTremorCount & 0xE0) == 0x80)
                    volume = 0;
            }
        }
        else
        {
            uint onTime = (uint)(chn.nTremorParam >> 4);
            uint cycle = onTime + (uint)(chn.nTremorParam & 0x0F);
            if ((GetType() & (ModType.IT | ModType.MPT)) == 0
                || (m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) != 0)
            {
                cycle += 2;
                onTime++;
            }

            uint tremCount = chn.nTremorCount;
            if (GetType() != ModType.XM)
            {
                if (tremCount >= cycle)
                    tremCount = 0;
                if (tremCount >= onTime)
                    volume = 0;
                chn.nTremorCount = (byte)(tremCount + 1);
            }
            else
            {
                if ((m_PlayState.m_flags & PlayFlags.SONG_FIRSTTICK) != 0)
                {
                    if (tremCount > 0)
                        tremCount--;
                }
                else
                {
                    chn.nTremorCount = (byte)(tremCount + 1);
                }
                if (cycle != 0 && tremCount % cycle >= onTime)
                    volume = 0;
            }
        }

        chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
    }

    private int GetVibratoDelta(byte type, int position)
    {
        // IT uses its own, more precise tables and a full 256-step phase.
        if (m_playBehaviour[(int)PlayBehaviour.kITVibratoTremoloPanbrello])
        {
            position &= 0xFF;
            switch (type & 0x03)
            {
                case 0:
                default:
                    return Tables.ITSinusTable[position];
                case 1:
                    return 64 - (position + 1) / 2;
                case 2:
                    return position < 128 ? 64 : 0;
                case 3:
                    return _autoVibRandom.Next(0, 128) - 0x40;
            }
        }

        position &= 0x3F;
        switch (type & 0x03)
        {
            case 0:
            default:
                return Tables.ModSinusTable[position];
            case 1:
                return (position < 32 ? 0 : 255) - position * 4;
            case 2:
                return position < 32 ? 127 : -127;
            case 3:
                return Tables.ModRandomTable[position];
        }
    }

    private void DoFreqSlide(ModChannel chn, ref int period, int amount, bool isTonePorta = false)
    {
        if (period == 0 || amount == 0)
            return;

        bool periodsAreHertz = m_playBehaviour[(int)PlayBehaviour.kPeriodsAreHertz];
        if ((m_SongFlags & SongFlags.SONG_LINEARSLIDES) != 0
            && (GetType() & (ModType.XM | ModType.MOD)) == 0)
        {
            // IT linear slides use exponential frequency tables.
            int oldPeriod = period;
            uint absAmount = (uint)Math.Abs(amount);
            if (absAmount < 16)
            {
                int table = amount > 0
                    ? (int)(periodsAreHertz ? Tables.FineLinearSlideUpTable[absAmount] : Tables.FineLinearSlideDownTable[absAmount])
                    : (int)(periodsAreHertz ? Tables.FineLinearSlideDownTable[absAmount] : Tables.FineLinearSlideUpTable[absAmount]);
                period = Util.MulDivR(period, table, 65536);
            }
            else
            {
                absAmount /= 4;
                while (absAmount > 0)
                {
                    uint n = Math.Min(absAmount, (uint)(Tables.LinearSlideUpTable.Length - 1));
                    int table = amount > 0
                        ? (int)(periodsAreHertz ? Tables.LinearSlideUpTable[n] : Tables.LinearSlideDownTable[n])
                        : (int)(periodsAreHertz ? Tables.LinearSlideDownTable[n] : Tables.LinearSlideUpTable[n]);
                    period = Util.MulDivR(period, table, 65536);
                    absAmount -= n;
                }
            }

            if (period == oldPeriod)
            {
                bool incPeriod = periodsAreHertz == (amount > 0);
                if (incPeriod && period < int.MaxValue)
                    period++;
                else if (!incPeriod && period > 1)
                    period--;
            }
        }
        else if ((m_SongFlags & SongFlags.SONG_LINEARSLIDES) == 0 && periodsAreHertz)
        {
            // IT Amiga slides.
            long constant = 1712L * 8363;
            if (amount < 0)
            {
                long denom = (long)period * -amount + constant;
                period = denom > 0 ? (int)(constant * period / denom) : 0;
            }
            else
            {
                long denom = constant - (long)period * amount;
                if (denom <= 0)
                {
                    if (isTonePorta)
                    {
                        period = int.MaxValue;
                        return;
                    }
                    period = 0;
                    chn.nFadeOutVol = 0;
                    chn.dwFlags |= ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_FASTVOLRAMP;
                    return;
                }
                period = (int)(constant * period / denom);
            }
        }
        else
        {
            period -= amount;
        }

        if (period < 1)
        {
            period = 1;
            if (GetType() == ModType.S3M && !isTonePorta)
            {
                chn.nFadeOutVol = 0;
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_FASTVOLRAMP;
            }
        }
    }

    private void ApplyAmigaLimits(ModChannel chn, ref int period)
    {
        if ((m_SongFlags & (SongFlags.SONG_AMIGALIMITS | SongFlags.SONG_PT_MODE)) == 0
            || period == int.MaxValue)
        {
            return;
        }

        int limitLow = 113 * 4;
        int limitHigh = 856 * 4;
        if (GetType() != ModType.S3M)
        {
            int tableOffset = Tables.XM2MODFineTune(chn.nFineTune) * 12;
            if (tableOffset < 0)
                tableOffset = 0;
            if (tableOffset + 11 < Tables.ProTrackerTunedPeriods.Length)
                limitLow = Tables.ProTrackerTunedPeriods[tableOffset + 11] / 2;
            limitHigh = Tables.ProTrackerTunedPeriods[tableOffset] * 2;
            if (limitLow < 113 * 4)
                limitLow = 113 * 4;
        }

        period = Util.Clip(period, limitLow, limitHigh);
        chn.nPeriod = Util.Clip(chn.nPeriod, limitLow, limitHigh);
    }

    public uint GetNoteFromPeriod(uint period, int nFineTune, uint nC5Speed)
    {
        if (period == 0)
            return 0;

        uint minNote = ModCommand.NOTE_MIN;
        uint maxNote = ModCommand.NOTE_MAX;
        uint count = maxNote - minNote + 1;
        bool periodIsFreq = PeriodsAreFrequencies();

        while (count > 0)
        {
            uint step = count / 2;
            uint midNote = minNote + step;
            uint n = GetPeriodFromNote(midNote, nFineTune, nC5Speed);
            if ((n > period && !periodIsFreq) || (n < period && periodIsFreq) || n == 0)
            {
                minNote = midNote + 1;
                count -= step + 1;
            }
            else
            {
                count = step;
            }
        }

        return minNote;
    }

    private void UpdateS3MEffectMemory(ModChannel chn, byte param)
    {
        chn.nOldVolumeSlide = param;
        chn.nOldPortaUp = param;
        chn.nOldPortaDown = param;
        chn.nTremorParam = param;
        chn.nArpeggio = param;
        chn.nRetrigParam = param;
        chn.nTremoloDepth = (byte)((param & 0x0F) << 2);
        chn.nTremoloSpeed = (byte)((param >> 4) & 0x0F);
        chn.nOldCmdEx = param;
    }

    private void ProcessSampleOffset(ModChannel chn, byte param)
    {
        uint offset = (uint)param << 8;
        if (offset != 0)
            chn.oldOffset = offset;
        else
            offset = chn.oldOffset;

        uint highOffset = (uint)chn.nOldHiOffset << 16;
        SampleOffset(chn, offset + highOffset);
    }

    private void SampleOffset(ModChannel chn, uint param)
    {
        Util.LimitMax(ref param, SndDefs.MAX_SAMPLE_LENGTH);

        if (m_playBehaviour[(int)PlayBehaviour.kST3OffsetWithoutInstrument] || GetType() == ModType.MED)
            chn.prevNoteOffset = 0;

        chn.prevNoteOffset += param;

        if (param >= chn.nLoopEnd
            && (GetType() & (ModType.S3M | ModType.MTM)) != 0
            && (chn.dwFlags & ChannelFlags.CHN_LOOP) != 0
            && chn.nLoopEnd > 0)
        {
            uint loopLength = chn.nLoopEnd - chn.nLoopStart;
            if (loopLength != 0)
                param = (param - chn.nLoopStart) % loopLength + chn.nLoopStart;
        }

        if (ModCommand.IsNote(chn.rowCommand.note)
            || m_playBehaviour[(int)PlayBehaviour.kApplyOffsetWithoutNote])
        {
            if ((m_SongFlags & SongFlags.SONG_PT_MODE) != 0)
            {
                // ProTracker 1/2 "funky" 9xx: use the running offset and add
                // this row's offset to the memory again.
                chn.position.SetInt((int)chn.prevNoteOffset);
                chn.prevNoteOffset += param;
            }
            else
            {
                chn.position.Set((int)param);
            }

            if (chn.position.GetUInt() >= chn.nLength
                || ((chn.dwFlags & ChannelFlags.CHN_LOOP) != 0 && chn.position.GetUInt() >= chn.nLoopEnd))
            {
                if (m_playBehaviour[(int)PlayBehaviour.kFT2ST3OffsetOutOfRange] || GetType() == ModType.MTM)
                {
                    chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
                    chn.nPeriod = 0;
                }
                else if ((GetType() & (ModType.XM | ModType.MT2 | ModType.MOD)) == 0)
                {
                    if (m_playBehaviour[(int)PlayBehaviour.kITOffset])
                    {
                        chn.position.Set((chn.nLength > 0 && (m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) != 0)
                            ? (int)chn.nLength
                            : 0);
                    }
                    else
                    {
                        chn.position.Set((int)chn.nLoopStart);
                        if ((m_SongFlags & SongFlags.SONG_ITOLDEFFECTS) != 0 && chn.nLength > 4)
                            chn.position.Set((int)chn.nLength - 2);
                    }
                }
            }
        }
    }

    private void NoteCut(ModChannel chn, uint tick, bool cutSample)
    {
        uint tickCount = m_PlayState.m_nTickCount;

        // IT compatibility: a note cut next to a note + tone portamento is
        // ignored unless the row is repeated by a pattern delay.
        if (m_playBehaviour[(int)PlayBehaviour.kITNoteCutWithPorta]
            && chn.rowCommand.IsNote() && chn.rowCommand.IsTonePortamento())
        {
            uint rowLength = m_PlayState.m_nMusicSpeed + m_PlayState.m_nFrameDelay;
            if (m_PlayState.m_nTickCount < rowLength)
                return;
            if (m_PlayState.m_nPatternDelay != 0 && m_PlayState.m_nTickCount >= rowLength)
                tickCount %= rowLength;
        }

        if (tickCount == tick)
        {
            if (cutSample)
            {
                if (m_playBehaviour[(int)PlayBehaviour.kITNoteCutWithPorta])
                    chn.nPeriod = 0;
                chn.increment.Set(0);
                chn.nFadeOutVol = 0;
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
            }
            else
            {
                chn.nVolume = 0;
            }
            chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        }
    }

    private static void RestorePanAndFilter(ModChannel chn)
    {
        // Native ModChannel::RestorePanAndFilter: undo temporary sample /
        // instrument panning (and filter changes) on the next note.
        if (chn.nRestorePanOnNewNote > 0)
        {
            chn.nPan = (chn.nRestorePanOnNewNote & 0x7FFF) - 1;
            if ((chn.nRestorePanOnNewNote & 0x8000) != 0)
                chn.dwFlags |= ChannelFlags.CHN_SURROUND;
            chn.nRestorePanOnNewNote = 0;
        }
        if (chn.nRestoreResonanceOnNewNote > 0)
        {
            chn.nResonance = (byte)(chn.nRestoreResonanceOnNewNote - 1);
            chn.nRestoreResonanceOnNewNote = 0;
        }
        if (chn.nRestoreCutoffOnNewNote > 0)
        {
            chn.nCutOff = (byte)(chn.nRestoreCutoffOnNewNote - 1);
            chn.nRestoreCutoffOnNewNote = 0;
        }
    }

    private void KeyOff(ModChannel chn)
    {
        bool keyIsOn = (chn.dwFlags & ChannelFlags.CHN_KEYOFF) == 0;
        chn.dwFlags |= ChannelFlags.CHN_KEYOFF;

        // Native KeyOff(): fades a note that has an instrument but no volume
        // envelope, and (for XM/MT2/MDL or a looping envelope) starts the
        // instrument fade-out when the instrument has a fade-out value.
        if (chn.pModInstrument != null
            && (chn.VolEnv.flags & EnvelopeFlags.ENV_ENABLED) == 0)
        {
            chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
        }
        if (chn.nLength == 0)
            return;

        // Release a sustain loop back to the normal loop.
        if ((chn.dwFlags & ChannelFlags.CHN_SUSTAINLOOP) != 0 && chn.pModSample != null && keyIsOn)
        {
            ModSample smp = chn.pModSample;
            if ((smp.uFlags & SampleFlags.CHN_LOOP) != 0)
            {
                if ((smp.uFlags & SampleFlags.CHN_PINGPONGLOOP) != 0)
                    chn.dwFlags |= ChannelFlags.CHN_PINGPONGLOOP;
                else
                    chn.dwFlags &= ~(ChannelFlags.CHN_PINGPONGLOOP | ChannelFlags.CHN_PINGPONGFLAG);
                chn.dwFlags |= ChannelFlags.CHN_LOOP;
                chn.nLength = smp.nLength;
                chn.nLoopStart = smp.nLoopStart;
                chn.nLoopEnd = smp.nLoopEnd;
                if (chn.nLength > chn.nLoopEnd)
                    chn.nLength = chn.nLoopEnd;
                if (chn.nLoopEnd > chn.nLoopStart && chn.position.GetUInt() > chn.nLength)
                {
                    int len = (int)chn.nLoopEnd - (int)chn.nLoopStart;
                    int rel = chn.position.GetInt() - (int)chn.nLoopStart;
                    chn.position.SetInt((int)chn.nLoopStart + rel % len);
                }
            }
            else
            {
                chn.dwFlags &= ~(ChannelFlags.CHN_LOOP | ChannelFlags.CHN_PINGPONGLOOP | ChannelFlags.CHN_PINGPONGFLAG);
                chn.nLength = smp.nLength;
            }
        }

        if (chn.pModInstrument != null)
        {
            ModInstrument pIns = chn.pModInstrument;
            if (((pIns.VolEnv.dwFlags & EnvelopeFlags.ENV_LOOP) != 0
                 || GetType() == ModType.XM || GetType() == ModType.MT2 || GetType() == ModType.MDL)
                && pIns.nFadeOut != 0)
            {
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
            }

            if (pIns.VolEnv.nReleaseNode != EnvelopeConstants.ENV_RELEASE_NODE_UNSET
                && chn.VolEnv.nEnvValueAtReleaseJump == -1)
            {
                chn.VolEnv.nEnvValueAtReleaseJump =
                    (short)pIns.VolEnv.GetValueFromPosition((int)chn.VolEnv.nEnvPosition, 256);
                if (pIns.VolEnv.nReleaseNode < pIns.VolEnv.Count)
                    chn.VolEnv.nEnvPosition = pIns.VolEnv[pIns.VolEnv.nReleaseNode].tick;
            }
        }
    }

    private void Retrigger(ModChannel chn, byte param)
    {
        int retrigSpeed = param & 0x0F;
        uint tick = m_PlayState.m_nTickCount % m_PlayState.m_nMusicSpeed;
        bool doRetrig = false;
        if (m_playBehaviour[(int)PlayBehaviour.kITRetrigger])
        {
            // IT retrigger is counter-based (not tick-modulo).
            if (tick == 0 && chn.rowCommand.note != 0)
            {
                chn.nRetrigCount = (byte)(param & 0x0F);
            }
            else if (chn.nRetrigCount == 0 || --chn.nRetrigCount == 0)
            {
                chn.nRetrigCount = (byte)(param & 0x0F);
                doRetrig = true;
            }
        }
        else
        {
            if (tick == 0 && chn.rowCommand.IsNote())
                return;
            if (retrigSpeed != 0 && tick % (uint)retrigSpeed == 0)
                doRetrig = true;
        }

        if (!doRetrig)
            return;

        int dv = (param >> 4) & 0x0F;
        int volume = chn.nVolume;
        if (dv != 0)
        {
            if (Tables.RetrigTable1[dv] != 0)
                volume = (volume * Tables.RetrigTable1[dv]) / 16;
            else
                volume += Tables.RetrigTable2[dv] * 4;
            volume = Util.Clip(volume, 0, 256);
            chn.dwFlags |= ChannelFlags.CHN_FASTVOLRAMP;
        }

        // Native RetrigNote moves the note that is about to be restarted to an
        // NNA channel (with forceCut) before retriggering it. The old volume is
        // copied to the fading channel, so it must be assigned afterwards.
        if (ModCommand.IsNote(chn.nNewNote) && chn.nLength != 0
            && GetType() != ModType.S3M)
            CheckNna(GetChannelIndex(chn), 0, chn.nNewNote, true);

        // The NNA cut stopped the pattern channel. Native RetrigNote then calls
        // NoteChange with portamento, which restarts the sample because its
        // length was zeroed (ReadNote/NoteChange "!chn.nLength" branch).
        if (chn.nLength == 0 && chn.pModSample != null)
        {
            ModSample sample = chn.pModSample;
            chn.nLength = sample.nLength;
            chn.nLoopStart = 0;
            chn.nLoopEnd = sample.nLength;
            chn.dwFlags = (chn.dwFlags & SndDefs.CHN_CHANNELFLAGS) | (ChannelFlags)sample.uFlags;
            chn.dwFlags &= ~ChannelFlags.CHN_PORTAMENTO;
            if ((chn.dwFlags & ChannelFlags.CHN_LOOP) != 0)
            {
                chn.nLoopStart = sample.nLoopStart;
                if (m_playBehaviour[(int)PlayBehaviour.kMODOneShotLoops] && chn.nLoopStart == 0)
                    chn.nLoopEnd = sample.nLength;
                else
                    chn.nLoopEnd = sample.nLoopEnd;
                if (chn.nLength > chn.nLoopEnd)
                    chn.nLength = chn.nLoopEnd;
            }
            chn.swapSampleIndex = chn.nNewIns = 0;
        }

        chn.position.Set(0);
        chn.nVolume = volume;
    }

    private void SetSpeed(uint param)
    {
        if (param > 0)
            m_PlayState.m_nMusicSpeed = param;
    }

    private void SetTempo(ModChannel chn, uint param)
    {
        if ((GetType() & (ModType.S3M | ModType.IT | ModType.MPT)) != 0)
        {
            if (param != 0)
                chn.nOldTempo = (byte)param;
            else
                param = chn.nOldTempo;
        }

        uint minTempo = (GetType() & (ModType.MDL | ModType.MED | ModType.XM | ModType.MOD)) != 0 ? 1u : 32u;
        uint maxTempo = m_playBehaviour[(int)PlayBehaviour.kTempoClamp] ? 255u : 512u;
        uint raw = param * Tempo.FractFact;
        bool firstTick = (m_PlayState.m_flags & PlayFlags.SONG_FIRSTTICK) != 0;

        if (param >= minTempo && firstTick == !m_playBehaviour[(int)PlayBehaviour.kMODTempoOnSecondTick])
        {
            m_PlayState.m_nMusicTempo = new Tempo(Math.Min(param, maxTempo) * Tempo.FractFact);
        }
        else if (param < minTempo && !firstTick)
        {
            // Tempo slide.
            uint diff = param & 0x0F;
            uint tempo = m_PlayState.m_nMusicTempo.GetInt();
            if ((param & 0xF0) == 0x10)
                tempo += diff;
            else
                tempo -= diff;
            uint tempoMin = 32;
            tempo = Util.Clamp(tempo, tempoMin, Math.Min(255u, maxTempo));
            m_PlayState.m_nMusicTempo = new Tempo(tempo * Tempo.FractFact);
        }
        _ = raw;
    }
}













