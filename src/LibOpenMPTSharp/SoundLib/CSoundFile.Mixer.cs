// Port of the scalar int fixed-point mixer path from Fastmix.cpp,
// MixerInterface.h, IntMixer.h and MixerLoops.cpp
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    private const int MixBufferSize = 512;
    private const int MixingFractionalBits = 27;
    private const float MixingScale = 134217728.0f; // 1 << 27
    private const int VolumeRampPrecision = 12;
    private const int OfsDecayShift = 8;
    private const int OfsDecayMask = 0xFF;

    private readonly int[] _mixBuffer = new int[MixBufferSize * 2];
    private int _dryLOfsVol;
    private int _dryROfsVol;
    private int _nMixStat;

    /// <summary>Renders interleaved stereo float frames. Returns frames written.</summary>
    public int Read(int frames, Span<float> output)
    {
        if (frames < 0)
            throw new ArgumentOutOfRangeException(nameof(frames));
        if (output.Length < frames * 2)
            throw new ArgumentException("output buffer too small", nameof(output));

        int rendered = 0;
        while (rendered < frames)
        {
            if ((m_PlayState.m_flags & PlayFlags.SONG_ENDREACHED) != 0)
                break;

            if (m_PlayState.m_nBufferCount == 0)
            {
                if (!ReadNote())
                {
                    m_PlayState.m_flags |= PlayFlags.SONG_ENDREACHED;
                    break;
                }
            }

            int chunk = Math.Min(MixBufferSize, Math.Min((int)m_PlayState.m_nBufferCount, frames - rendered));
            if (chunk <= 0)
                break;

            CreateStereoMix(chunk);

            Span<float> destination = output.Slice(rendered * 2, chunk * 2);
            for (int i = 0; i < destination.Length; i++)
                destination[i] = _mixBuffer[i] * (1.0f / MixingScale);

            rendered += chunk;
            m_PlayState.m_nBufferCount -= (uint)chunk;
            m_PlayState.m_lTotalSampleCount = unchecked(m_PlayState.m_lTotalSampleCount + (uint)chunk);
        }

        return rendered;
    }

    /// <summary>
    /// Renders interleaved stereo 16-bit PCM using the native fixed-point
    /// conversion (dither disabled): round and saturate the 2^27 mix buffer.
    /// </summary>
    public int ReadInt16(int frames, Span<short> output)
    {
        if (frames < 0)
            throw new ArgumentOutOfRangeException(nameof(frames));
        if (output.Length < frames * 2)
            throw new ArgumentException("output buffer too small", nameof(output));

        int rendered = 0;
        while (rendered < frames)
        {
            if ((m_PlayState.m_flags & PlayFlags.SONG_ENDREACHED) != 0)
                break;

            if (m_PlayState.m_nBufferCount == 0)
            {
                if (!ReadNote())
                {
                    m_PlayState.m_flags |= PlayFlags.SONG_ENDREACHED;
                    break;
                }
            }

            int chunk = Math.Min(MixBufferSize, Math.Min((int)m_PlayState.m_nBufferCount, frames - rendered));
            if (chunk <= 0)
                break;

            CreateStereoMix(chunk);

            Span<short> destination = output.Slice(rendered * 2, chunk * 2);
            for (int i = 0; i < destination.Length; i++)
                destination[i] = ConvertMixToInt16(_mixBuffer[i]);

            rendered += chunk;
            m_PlayState.m_nBufferCount -= (uint)chunk;
            m_PlayState.m_lTotalSampleCount = unchecked(m_PlayState.m_lTotalSampleCount + (uint)chunk);
        }

        return rendered;
    }

    private static short ConvertMixToInt16(int value)
    {
        // SC::ConvertFixedPoint<int16, int32, 27> with dither mode None:
        // shiftBits = 27 + 1 - 16 = 12.
        int scaled = unchecked(value + (1 << 11)) >> 12;
        if (scaled < short.MinValue)
            scaled = short.MinValue;
        else if (scaled > short.MaxValue)
            scaled = short.MaxValue;
        return (short)scaled;
    }

    private void CreateStereoMix(int count)
    {
        if (count <= 0)
            return;

        StereoFill(count);

        for (int i = 0; i < m_nMixChannels; i++)
            MixChannel(count, m_PlayState.Chn[m_PlayState.ChnMix[i]]);

        if (m_PlayConfig.GlobalVolumeAppliesToMaster)
            ProcessGlobalVolume(count);

        if (count > _nMixStat)
            _nMixStat = count;
    }

    private void ProcessGlobalVolume(int count)
    {
        // Port of ProcessGlobalVolume / ApplyGlobalVolumeWithRamping
        // (Sndmix.cpp): global volume changes are applied to the mix buffer
        // with a short ramp instead of jumping to the new value.
        int globalVolume = m_PlayState.m_nGlobalVolume;
        int destination = m_PlayState.m_nGlobalVolumeDestination;
        int samplesToDest = m_PlayState.m_nSamplesToGlobalVolRampDest;
        int highRes = m_PlayState.m_lHighResRampingGlobalVolume;
        int rampAmount = m_PlayState.m_nGlobalVolumeRampAmount;

        if (m_PlayState.m_lTotalSampleCount == 0)
        {
            // Do not ramp at song start.
            destination = globalVolume;
            samplesToDest = 0;
            rampAmount = 0;
        }
        else if (destination != globalVolume)
        {
            bool rampUp = globalVolume > destination;
            destination = globalVolume;
            int rampLength = rampUp
                ? m_MixerSettings.GetVolumeRampUpSamples()
                : m_MixerSettings.GetVolumeRampDownSamples();
            samplesToDest = rampLength;
            rampAmount = rampLength;
        }

        int step = 0;
        if (samplesToDest > 0)
        {
            int highResDestination = destination << VolumeRampPrecision;
            int delta = highResDestination - highRes;
            step = delta / samplesToDest;
        }

        int denomRamped = (int)SndDefs.MAX_GLOBAL_VOLUME << VolumeRampPrecision;
        for (int i = 0; i < count; i++)
        {
            if (samplesToDest > 0)
            {
                highRes += step;
                _mixBuffer[i * 2] = Util.MulDiv(_mixBuffer[i * 2], highRes, denomRamped);
                _mixBuffer[i * 2 + 1] = Util.MulDiv(_mixBuffer[i * 2 + 1], highRes, denomRamped);
                samplesToDest--;
            }
            else
            {
                _mixBuffer[i * 2] = Util.MulDiv(_mixBuffer[i * 2], globalVolume, (int)SndDefs.MAX_GLOBAL_VOLUME);
                _mixBuffer[i * 2 + 1] = Util.MulDiv(_mixBuffer[i * 2 + 1], globalVolume, (int)SndDefs.MAX_GLOBAL_VOLUME);
                highRes = globalVolume << VolumeRampPrecision;
            }
        }

        m_PlayState.m_nGlobalVolumeDestination = destination;
        m_PlayState.m_nSamplesToGlobalVolRampDest = samplesToDest;
        m_PlayState.m_lHighResRampingGlobalVolume = highRes;
        m_PlayState.m_nGlobalVolumeRampAmount = rampAmount;
    }

    private void StereoFill(int count)
    {
        if (_dryLOfsVol == 0 && _dryROfsVol == 0)
        {
            Array.Clear(_mixBuffer, 0, count * 2);
            return;
        }

        int lofs = _dryLOfsVol;
        int rofs = _dryROfsVol;
        for (int i = 0; i < count; i++)
        {
            int xL = (lofs + ((-lofs >> 31) & OfsDecayMask)) >> OfsDecayShift;
            int xR = (rofs + ((-rofs >> 31) & OfsDecayMask)) >> OfsDecayShift;
            lofs -= xL;
            rofs -= xR;
            _mixBuffer[i * 2] = lofs;
            _mixBuffer[i * 2 + 1] = rofs;
        }
        _dryLOfsVol = lofs;
        _dryROfsVol = rofs;
    }

    private static void EndChannelOfs(int[] buffer, int startSample, int count, ref int lOfs, ref int rOfs)
    {
        if (lOfs == 0 && rOfs == 0)
            return;

        for (int i = startSample; i < count; i++)
        {
            int xL = (lOfs + ((-lOfs >> 31) & OfsDecayMask)) >> OfsDecayShift;
            int xR = (rOfs + ((-rOfs >> 31) & OfsDecayMask)) >> OfsDecayShift;
            lOfs -= xL;
            rOfs -= xR;
            buffer[i * 2] = unchecked(buffer[i * 2] + lOfs);
            buffer[i * 2 + 1] = unchecked(buffer[i * 2 + 1] + rOfs);
        }
    }

    private bool MixChannel(int count, ModChannel chn)
    {
        // Mutes requested at runtime take effect immediately, including inside
        // a mixer block; SetupMixerChannels only rebuilds the list per row.
        if ((chn.dwFlags & (ChannelFlags.CHN_MUTE | ChannelFlags.CHN_SYNCMUTE)) != 0)
            return true;

        if (chn.pCurrentSample == null)
        {
            // Stopped channel: emit any remaining EndChannelOfs offset over the
            // whole chunk and hand the decayed rest to the global dry offsets,
            // exactly like native's stop/pause path.
            if (chn.nLOfs != 0 || chn.nROfs != 0)
            {
                EndChannelOfs(_mixBuffer, 0, count, ref chn.nLOfs, ref chn.nROfs);
                _dryLOfsVol += chn.nLOfs;
                _dryROfsVol += chn.nROfs;
                chn.nLOfs = chn.nROfs = 0;
            }
            return false;
        }

        int position = (int)chn.position.GetUInt();
        uint fract = chn.position.GetFract();
        long positionRaw = chn.position.GetRaw();
        long inc = chn.increment.GetRaw();

        int lVol = chn.leftVol;
        int rVol = chn.rightVol;
        int lRamp = chn.rampLeftVol;
        int rRamp = chn.rampRightVol;
        uint rampLength = chn.nRampLength;

        bool looping = (chn.dwFlags & ChannelFlags.CHN_LOOP) != 0
                       && chn.nLoopEnd > chn.nLoopStart;
        bool pingpong = looping && (chn.dwFlags & ChannelFlags.CHN_PINGPONGLOOP) != 0;

        int i = 0;
        bool stopAfterRamp = false;
        // Native keeps the channel's last-sample contribution across mixer
        // chunks (chn.nLOfs/nROfs); it is used when the sample ends exactly at
        // a chunk boundary so the EndChannelOfs tail is not lost.
        int lastAddL = chn.nLOfs, lastAddR = chn.nROfs;
        for (; i < count; i++)
        {
            if (looping)
            {
                if (pingpong)
                {
                    long loopStartRaw = (long)chn.nLoopStart << 32;
                    long lengthRaw = (long)chn.nLength << 32;
                    if (inc > 0 && positionRaw >= lengthRaw)
                    {
                        uint diff = m_playBehaviour[(int)PlayBehaviour.kITPingPongMode] ? 1u : 0u;
                        long overshoot = positionRaw - lengthRaw;
                        long loopLengthRaw = (long)(chn.nLoopEnd - chn.nLoopStart - diff) << 32;
                        positionRaw = overshoot < loopLengthRaw
                            ? lengthRaw - ((long)diff << 32) - overshoot
                            : loopStartRaw;
                        inc = -inc;
                        chn.dwFlags ^= ChannelFlags.CHN_PINGPONGFLAG;
                    }
                    else if (inc < 0 && positionRaw < loopStartRaw)
                    {
                        positionRaw = loopStartRaw + (loopStartRaw - positionRaw);
                        inc = -inc;
                        chn.dwFlags ^= ChannelFlags.CHN_PINGPONGFLAG;
                    }
                    if (positionRaw < 0)
                        positionRaw = 0;
                    position = (int)((ulong)positionRaw >> 32);
                    fract = (uint)positionRaw;
                }
                else if (position >= (int)chn.nLoopEnd)
                {
                    // The swap preserves the current fractional position, so
                    // sync the mid-chunk position before applying it.
                    chn.position = new SamplePosition(positionRaw);
                    if (ApplyPendingSampleSwap(chn))
                    {
                        // Native swaps the sample after mixing the frame that
                        // reached the end, and the very next frame already
                        // plays the new sample. Do not consume this frame.
                        looping = (chn.dwFlags & ChannelFlags.CHN_LOOP) != 0
                                  && chn.nLoopEnd > chn.nLoopStart
                                  && chn.nLength != 0;
                        positionRaw = chn.position.GetRaw();
                        position = (int)((ulong)positionRaw >> 32);
                        fract = (uint)positionRaw;
                    }
                    else
                    {
                        uint loopLength = chn.nLoopEnd - chn.nLoopStart;
                        long relative = positionRaw - ((long)chn.nLoopStart << 32);
                        long wrapped = relative % ((long)loopLength << 32);
                        if (wrapped < 0)
                            wrapped += (long)loopLength << 32;
                        positionRaw = ((long)chn.nLoopStart << 32) + wrapped;
                        position = (int)((ulong)positionRaw >> 32);
                        fract = (uint)positionRaw;
                        // Native's ProTracker one-shot loop path (loop start 0)
                        // wraps without setting the back-wrap interpolation flag
                        // and switches the channel to the sample's real loop.
                        if (m_playBehaviour[(int)PlayBehaviour.kMODOneShotLoops]
                            && chn.nLoopStart == 0)
                        {
                            if (chn.pModSample != null)
                                chn.nLoopEnd = chn.nLength = chn.pModSample.nLoopEnd;
                        }
                        else
                        {
                            chn.dwFlags |= ChannelFlags.CHN_WRAPPED_LOOP;
                        }
                    }
                }
            }
            else
            {
                if (position < 0 || position >= (int)chn.nLength)
                {
                    // Native's pastSampleEnd excludes NNA/virtual channels
                    // (nMasterChn != 0), so they stop without applying the swap.
                    if (chn.nMasterChn != 0)
                        break;
                    chn.position = new SamplePosition(positionRaw);
                    if (ApplyPendingSampleSwap(chn))
                    {
                        // See above: the swap must not swallow this frame.
                        looping = (chn.dwFlags & ChannelFlags.CHN_LOOP) != 0
                                  && chn.nLoopEnd > chn.nLoopStart
                                  && chn.nLength != 0;
                        if (!looping && chn.nLength == 0)
                            break;
                        positionRaw = chn.position.GetRaw();
                        position = (int)((ulong)positionRaw >> 32);
                        fract = (uint)positionRaw;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            // Native clears the wrap flag whenever the position is outside the
            // interpolation window right after the loop start. Positions before
            // the loop start matter too: a fresh note can start ahead of a
            // delayed loop (nLoopStart > 0) while the flag is still set from the
            // previous note, which would wrongly enable back-wrap interpolation.
            if (position < (int)chn.nLoopStart || position >= (int)chn.nLoopStart + 16)
                chn.dwFlags &= ~ChannelFlags.CHN_WRAPPED_LOOP;

            // Native only enables loop lookahead interpolation when the
            // channel's active loop is the sample's own loop (or sustain
            // loop). ProTracker one-shot loops (loop start 0, end = length)
            // therefore read padded data past the end instead of wrapping the
            // interpolation taps.
            ModSample? loopSample = chn.pModSample;
            bool sampleLoopLookahead = loopSample != null
                && ((chn.nLoopStart == loopSample.nLoopStart
                     && chn.nLoopEnd == loopSample.nLoopEnd)
                    || (((chn.dwFlags & ChannelFlags.CHN_SUSTAINLOOP) != 0)
                        && chn.nLoopStart == loopSample.nSustainStart
                        && chn.nLoopEnd == loopSample.nSustainEnd));
            bool interpolationLooping = looping && sampleLoopLookahead;
            var (outL, outR) = InterpolateSample(chn, position, fract, interpolationLooping, inc);
            if ((chn.dwFlags & ChannelFlags.CHN_FILTER) != 0)
            {
                outL = ApplyResonantFilter(chn, outL, 0);
                outR = ApplyResonantFilter(chn, outR, 1);
            }

            if (rampLength > 0)
            {
                lRamp += chn.leftRamp;
                rRamp += chn.rightRamp;
                lVol = lRamp >> VolumeRampPrecision;
                rVol = rRamp >> VolumeRampPrecision;
                rampLength--;
                if (rampLength == 0)
                {
                    chn.leftVol = chn.newLeftVol;
                    chn.rightVol = chn.newRightVol;
                    chn.leftRamp = chn.rightRamp = 0;
                    // Native stops a note that finishes its fade-out as soon as
                    // the ramp ends, which emits the EndChannelOfs click tail.
                    if ((chn.dwFlags & ChannelFlags.CHN_NOTEFADE) != 0 && chn.nFadeOutVol == 0)
                    {
                        chn.nLength = 0;
                        chn.pCurrentSample = null;
                        stopAfterRamp = true;
                    }
                }
            }
            else
            {
                // Native splits the mix at the ramp boundary and uses the
                // exact target volume (NoRamp) for the samples after it in the
                // same chunk. Keep using the last ramp value otherwise.
                lVol = chn.leftVol;
                rVol = chn.rightVol;
            }

            _mixBuffer[i * 2] = unchecked(_mixBuffer[i * 2] + outL * lVol);
            _mixBuffer[i * 2 + 1] = unchecked(_mixBuffer[i * 2 + 1] + outR * rVol);
            lastAddL = outL * lVol;
            lastAddR = outR * rVol;

            positionRaw = unchecked(positionRaw + inc);
            position = (int)((ulong)positionRaw >> 32);
            fract = (uint)positionRaw;

            if (stopAfterRamp)
            {
                // The fade-out ramp ended on this sample; the remaining samples
                // of the chunk get the EndChannelOfs tail (native stops here).
                i++;
                break;
            }
        }

        chn.position = new SamplePosition(positionRaw);
        chn.increment = new SamplePosition(inc);
        chn.rampLeftVol = lRamp;
        chn.rampRightVol = rRamp;
        chn.nRampLength = rampLength;
        if (rampLength > 0)
        {
            // Native's Ramp mixer writes the current ramp volume back to
            // leftVol/rightVol after every mixer call, so per-tick code (e.g.
            // the CHN_NOTEFADE silent-channel check) sees the ramped value.
            chn.leftVol = lRamp >> VolumeRampPrecision;
            chn.rightVol = rRamp >> VolumeRampPrecision;
        }

        if (i < count)
        {
            // Sample ended (non-looping): fade out the DC step so the channel
            // tail decays like native EndChannelOfs.
            chn.nLOfs = lastAddL;
            chn.nROfs = lastAddR;
            EndChannelOfs(_mixBuffer, i, count, ref chn.nLOfs, ref chn.nROfs);
            _dryLOfsVol += chn.nLOfs;
            _dryROfsVol += chn.nROfs;
            chn.nLOfs = chn.nROfs = 0;

            chn.pCurrentSample = null;
            chn.nLength = 0;
            chn.position.Set(0);
            chn.nRampLength = 0;
            chn.dwFlags &= ~ChannelFlags.CHN_PINGPONGFLAG;
            return false;
        }

        // Still playing: remember this chunk's last-sample contribution, like
        // native's per-segment nROfs/nLOfs bookkeeping.
        chn.nLOfs = lastAddL;
        chn.nROfs = lastAddR;
        return true;
    }

    private bool ApplyPendingSampleSwap(ModChannel chn)
    {
        ushort swap = chn.swapSampleIndex;
        if (swap == 0 || swap >= Samples.Count)
            return false;

        ModSample sample = Samples[swap];
        if (chn.pModSample == sample)
        {
            chn.swapSampleIndex = 0;
            return false;
        }

        chn.pModSample = sample;
        chn.pCurrentSample = sample;
        chn.dwFlags = (chn.dwFlags & SndDefs.CHN_CHANNELFLAGS) | (ChannelFlags)sample.uFlags;

        if ((sample.uFlags & SampleFlags.CHN_LOOP) != 0)
            chn.nLength = sample.nLoopEnd;
        else if (!m_playBehaviour[(int)PlayBehaviour.kMODOneShotLoops])
            chn.nLength = sample.nLength;
        else
            chn.nLength = 0;

        chn.nLoopStart = sample.nLoopStart;
        chn.nLoopEnd = sample.nLoopEnd;
        chn.position.SetInt((int)chn.nLoopStart);
        chn.swapSampleIndex = 0;
        return true;
    }

    private (int left, int right) InterpolateSample(ModChannel chn, int position, uint fract, bool looping, long increment)
    {
        bool is16Bit = (chn.dwFlags & ChannelFlags.CHN_16BIT) != 0;
        bool isStereo = (chn.dwFlags & ChannelFlags.CHN_STEREO) != 0;
        // The integer mixer switches to coarser sinc tables for very high
        // playback rates (IntMixer.h PolyphaseInterpolation).
        const long DownsampleThreshold = 0x130000000L;
        const long Downsample13Threshold = 0x180000000L;
        short[] sincTable = CResampler.GKaiserSinc;
        if (increment > DownsampleThreshold || increment < -DownsampleThreshold)
        {
            // Native uses gDownsample2x for the highest rates and gDownsample13x
            // for the intermediate range (IntMixer.h PolyphaseInterpolation).
            sincTable = (increment > Downsample13Threshold || increment < -Downsample13Threshold)
                ? CResampler.GDownsample2x
                : CResampler.GDownsample13x;
        }
        bool backWrap = looping
                        && (chn.dwFlags & ChannelFlags.CHN_PINGPONGLOOP) == 0
                        && (chn.dwFlags & ChannelFlags.CHN_WRAPPED_LOOP) != 0
                        && position < (int)chn.nLoopStart + 16;
        bool pingpong = looping && (chn.dwFlags & ChannelFlags.CHN_PINGPONGLOOP) != 0;

        // Native uses no interpolation (nearest-neighbour with rounding) when
        // the channel plays at exactly the mixing rate, unless vibrato shifts
        // the pitch. Test case: any sample whose C5Speed equals the mix rate.
        if ((increment == (1L << 32) || increment == -(1L << 32))
            && (chn.dwFlags & ChannelFlags.CHN_VIBRATO) == 0
            && chn.nAutoVibDepth == 0)
        {
            int index = position + (fract >= 0x80000000u ? 1 : 0);
            index = ReadSampleIndex(chn, index, looping, is16Bit, backWrap, pingpong);
            if (index < 0)
                return (0, 0);
            if (is16Bit)
            {
                short[] data = chn.pModSample!.Data16!;
                int valueL = data[index * (isStereo ? 2 : 1)];
                int valueR = isStereo ? data[index * 2 + 1] : valueL;
                return (valueL, valueR);
            }
            else
            {
                sbyte[] data = chn.pModSample!.Data8!;
                int valueL = data[index * (isStereo ? 2 : 1)] << 8;
                int valueR = isStereo ? data[index * 2 + 1] << 8 : valueL;
                return (valueL, valueR);
            }
        }

        int lutOffset = (int)((fract >> (32 - CResampler.SincPhasesBits)) & CResampler.SincMask) * CResampler.SincWidth;
        int sumL = 0;
        int sumR = 0;
        for (int k = 0; k < 8; k++)
        {
            int index = ReadSampleIndex(chn, position - 3 + k, looping, is16Bit, backWrap, pingpong);
            if (index < 0)
                continue;
            int valueL;
            int valueR;
            if (is16Bit)
            {
                short[] data = chn.pModSample!.Data16!;
                valueL = data[index * (isStereo ? 2 : 1)];
                valueR = isStereo ? data[index * 2 + 1] : valueL;
            }
            else
            {
                sbyte[] data = chn.pModSample!.Data8!;
                valueL = data[index * (isStereo ? 2 : 1)] << 8;
                valueR = isStereo ? data[index * 2 + 1] << 8 : valueL;
            }
            int coeff = sincTable[lutOffset + k];
            sumL = unchecked(sumL + coeff * valueL);
            sumR = unchecked(sumR + coeff * valueR);
        }
        return (sumL / (1 << CResampler.SincQuantShift), sumR / (1 << CResampler.SincQuantShift));
    }

    private int ReadSampleIndex(ModChannel chn, int index, bool looping, bool is16Bit, bool backWrap, bool pingpong)
    {
        ModSample? sample = chn.pModSample;
        if (sample == null || (is16Bit ? sample.Data16 == null : sample.Data8 == null))
            return -1;

        // OpenMPT pads the sample with its first value before the start and
        // its last value after the end to avoid interpolation pops. For
        // looping samples the pre-start taps must be handled by the loop
        // logic below first (they wrap to the loop end after a loop wrap).
        if (looping)
        {
            int loopStart = (int)chn.nLoopStart;
            int loopEnd = (int)chn.nLoopEnd;
            int loopLength = loopEnd - loopStart;
            if (loopLength > 0)
            {
                if (pingpong && index >= loopEnd)
                {
                    // Match the precomputed loop fold for taps past the loop
                    // end. IT skips the duplicated end sample, other formats
                    // do not.
                    int period = 2 * loopLength - (m_playBehaviour[(int)PlayBehaviour.kITPingPongMode] ? 2 : 1);
                    if (period <= 0)
                        period = 1;
                    int relative = index - loopStart;
                    int r = ((relative % period) + period) % period;
                    index = loopStart + (r < loopLength ? r : period - r);
                }
                else if (!pingpong && index >= loopEnd)
                {
                    int relative = index - loopStart;
                    index = loopStart + ((relative % loopLength) + loopLength) % loopLength;
                }
                else if (backWrap && index < loopStart)
                {
                    // After wrapping, the interpolation taps just before the
                    // loop start read the precomputed loop-end data.
                    index += loopLength;
                    if (index < loopStart)
                        index = loopStart + (((index - loopStart) % loopLength) + loopLength) % loopLength;
                }
            }
        }
        else if (chn.nLength > 0 && index >= (int)chn.nLength)
        {
            index = (int)chn.nLength - 1;
        }

        if (index < 0)
            index = 0;

        if (index < 0 || index >= (int)chn.nLength)
            return -1;
        int sampleCount = is16Bit ? sample.Data16!.Length : sample.Data8!.Length;
        int channels = ((chn.dwFlags & ChannelFlags.CHN_STEREO) != 0) ? 2 : 1;
        if (index * channels >= sampleCount)
            return -1;
        return index;
    }

    private void ProcessRamping(ModChannel chn)
    {
        chn.leftRamp = chn.rightRamp = 0;
        chn.newLeftVol = Math.Min(chn.newLeftVol, int.MaxValue >> VolumeRampPrecision);
        chn.newRightVol = Math.Min(chn.newRightVol, int.MaxValue >> VolumeRampPrecision);

        if ((chn.dwFlags & ChannelFlags.CHN_VOLUMERAMP) != 0
            && (chn.leftVol != chn.newLeftVol || chn.rightVol != chn.newRightVol))
        {
            bool rampUp = chn.newLeftVol > chn.leftVol || chn.newRightVol > chn.rightVol;
            int rampLength = rampUp
                ? m_MixerSettings.GetVolumeRampUpSamples()
                : m_MixerSettings.GetVolumeRampDownSamples();
            int globalRampLength = rampLength;

            if (m_playBehaviour[(int)PlayBehaviour.kFT2VolumeRamping] && GetType() == ModType.XM)
            {
                // FT2-style super-soft volume ramping (5 ms).
                rampLength = globalRampLength = Util.MulDivR(5, (int)m_MixerSettings.gdwMixingFreq, 1000);
            }

            if (rampLength == 0)
                rampLength = 1;

            int leftDelta = unchecked((chn.newLeftVol - chn.leftVol) * (1 << VolumeRampPrecision));
            int rightDelta = unchecked((chn.newRightVol - chn.rightVol) * (1 << VolumeRampPrecision));

            if ((chn.leftVol | chn.rightVol) != 0
                && (chn.newLeftVol | chn.newRightVol) != 0
                && (chn.dwFlags & ChannelFlags.CHN_FASTVOLRAMP) == 0)
            {
                rampLength = (int)m_PlayState.m_nBufferCount;
                rampLength = Util.Clip(rampLength, globalRampLength, 1 << (VolumeRampPrecision - 1));
            }

            chn.leftRamp = leftDelta / rampLength;
            chn.rightRamp = rightDelta / rampLength;
            chn.leftVol = chn.newLeftVol - ((chn.leftRamp * rampLength) / (1 << VolumeRampPrecision));
            chn.rightVol = chn.newRightVol - ((chn.rightRamp * rampLength) / (1 << VolumeRampPrecision));

            if ((chn.leftRamp | chn.rightRamp) != 0)
            {
                chn.nRampLength = (uint)rampLength;
            }
            else
            {
                chn.dwFlags &= ~ChannelFlags.CHN_VOLUMERAMP;
                chn.leftVol = chn.newLeftVol;
                chn.rightVol = chn.newRightVol;
            }
        }
        else
        {
            chn.dwFlags &= ~ChannelFlags.CHN_VOLUMERAMP;
            chn.leftVol = chn.newLeftVol;
            chn.rightVol = chn.newRightVol;
        }

        chn.rampLeftVol = chn.leftVol * (1 << VolumeRampPrecision);
        chn.rampRightVol = chn.rightVol * (1 << VolumeRampPrecision);
        chn.dwFlags &= ~ChannelFlags.CHN_FASTVOLRAMP;
    }
}
