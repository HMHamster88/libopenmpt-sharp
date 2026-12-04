using System;
using System.IO;
using LibOpenMPT.SoundLib;

namespace LibOpenMPT;

/// <summary>
/// Public entry point for the pure-C# libopenmpt translation. Loads and renders
/// MOD, S3M, XM and IT modules, including the UMX container, with the
/// libopenmpt default mixer profile.
/// </summary>
/// <remarks>
/// The default overloads render 48 kHz interleaved stereo float32. Rendering is
/// sample-accurate with native libopenmpt for every deterministic file in the
/// test corpus, and the library has no native dependencies. Seeking restarts
/// playback and discards audio; <see cref="DurationSeconds"/> measures one pass
/// through the order list, capped at 30 minutes for looping songs.
/// </remarks>
public sealed class Module : IDisposable
{
    private const int DurationFrameCap = 48000 * 60 * 30; // 30 minutes

    private readonly CSoundFile _sndFile;
    private readonly int _sampleRate;
    private readonly byte[]? _data;
    private double? _durationSeconds;
    private bool _disposed;

    private Module(CSoundFile sndFile, int sampleRate, byte[]? data)
    {
        _sndFile = sndFile;
        _sampleRate = sampleRate;
        _data = data;
        _sndFile.InitPlayback(sampleRate, 2);
    }

    /// <summary>Default output sample rate, matching the primary parity target.</summary>
    public const int DefaultSampleRate = 48000;

    /// <summary>Loads a module from memory at <see cref="DefaultSampleRate"/>.</summary>
    /// <param name="data">The complete module file contents.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedModuleException">The format is not supported or the data is malformed.</exception>
    public static Module Load(byte[] data) => Load(data, DefaultSampleRate);

    /// <summary>Loads a module from memory at the given output sample rate.</summary>
    /// <param name="data">The complete module file contents.</param>
    /// <param name="sampleRate">Output sample rate in Hz.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sampleRate"/> is not positive.</exception>
    /// <exception cref="UnsupportedModuleException">The format is not supported or the data is malformed.</exception>
    public static Module Load(byte[] data, int sampleRate)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data));
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        return new Module(TrackerLoader.Load(data), sampleRate, data);
    }

    /// <summary>Loads a module from a file at <see cref="DefaultSampleRate"/>.</summary>
    /// <param name="path">Path to the module file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="UnsupportedModuleException">The format is not supported or the data is malformed.</exception>
    public static Module LoadFromFile(string path) => LoadFromFile(path, DefaultSampleRate);

    /// <summary>Loads a module from a file at the given output sample rate.</summary>
    /// <param name="path">Path to the module file.</param>
    /// <param name="sampleRate">Output sample rate in Hz.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sampleRate"/> is not positive.</exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="UnsupportedModuleException">The format is not supported or the data is malformed.</exception>
    public static Module LoadFromFile(string path, int sampleRate)
    {
        if (path == null)
            throw new ArgumentNullException(nameof(path));
        return Load(File.ReadAllBytes(path), sampleRate);
    }

    /// <summary>Output sample rate in Hz.</summary>
    public int SampleRate => _sampleRate;

    /// <summary>Number of output channels; always 2 (interleaved stereo).</summary>
    public int Channels => 2;

    /// <summary>Song title as stored in the module, or an empty string.</summary>
    public string Title => _sndFile.m_songName;

    /// <summary>Number of entries in the order list, including terminators.</summary>
    public int OrderCount => _sndFile.Order.Current.Count;

    /// <summary>Number of patterns in the module.</summary>
    public int PatternCount => _sndFile.GetNumPatterns();

    /// <summary>Number of samples in the module.</summary>
    public int SampleCount => _sndFile.GetNumSamples();

    /// <summary>Current order-list index.</summary>
    public int CurrentOrder => (int)_sndFile.CurrentOrder;

    /// <summary>Current pattern index.</summary>
    public int CurrentPattern => (int)_sndFile.CurrentPattern;

    /// <summary>Current row within the pattern.</summary>
    public int CurrentRow => (int)_sndFile.CurrentRow;

    /// <summary>Current speed in ticks per row.</summary>
    public int CurrentSpeed => (int)_sndFile.CurrentSpeed;

    /// <summary>Current tempo in beats per minute, rounded to the nearest integer.</summary>
    public int CurrentTempo => (int)Math.Round(_sndFile.CurrentTempo.ToDouble());

    /// <summary>
    /// True once playback has reached the end and repeat is disabled. With
    /// repeat enabled the engine wraps at the song's restart point instead.
    /// </summary>
    public bool Ended => _sndFile.IsEnded && !_sndFile.IsRepeatEnabled;

    /// <summary>
    /// Raised when a new row is about to be processed, before its audio is
    /// mixed. Arguments are (order, pattern, row). The event runs on the thread
    /// calling <see cref="Read"/> or <see cref="ReadInt16"/>.
    /// </summary>
    public event Action<int, int, int>? RowStarted
    {
        add => _sndFile.RowStarted += value;
        remove => _sndFile.RowStarted -= value;
    }

    /// <summary>
    /// Enables or disables wrapping at the song's restart point instead of
    /// stopping at the end.
    /// </summary>
    /// <param name="repeat">True to loop, false to stop at the end.</param>
    public void SetRepeat(bool repeat)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));
        _sndFile.SetRepeat(repeat);
    }

    /// <summary>
    /// Restarts playback at an order/row without re-parsing the module. The
    /// song position counter restarts at 0 and active notes are cleared.
    /// </summary>
    /// <param name="order">Target order-list index; clamped to the list.</param>
    /// <param name="row">Target row; clamped to the pattern.</param>
    /// <exception cref="ObjectDisposedException">The module has been disposed.</exception>
    public void SeekToOrderRow(int order, int row) => SeekToOrderRow(order, row, 0, 0);

    /// <summary>
    /// Restarts playback at an order/row with an explicit speed/tempo. Hosts
    /// that already know the values in effect at the target can pass them to
    /// avoid resetting to the module defaults (which changes the playback rate
    /// for sections that use a different speed).
    /// </summary>
    /// <param name="order">Target order-list index; clamped to the list.</param>
    /// <param name="row">Target row; clamped to the pattern.</param>
    /// <param name="speed">Ticks per row, or 0 to use the module default.</param>
    /// <param name="tempo">Tempo in beats per minute, or 0 to use the module default.</param>
    /// <exception cref="ObjectDisposedException">The module has been disposed.</exception>
    public void SeekToOrderRow(int order, int row, int speed, int tempo)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));
        _sndFile.SeekToOrderRow(order, row, speed, tempo);
    }

    /// <summary>Mutes or unmutes one pattern channel without stopping it.</summary>
    /// <param name="channel">Zero-based pattern channel.</param>
    /// <param name="muted">True to mute, false to unmute.</param>
    /// <exception cref="ObjectDisposedException">The module has been disposed.</exception>
    public void SetChannelMute(int channel, bool muted)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));
        _sndFile.SetChannelMute(channel, muted);
    }

    /// <summary>Returns the mute state for one pattern channel.</summary>
    /// <param name="channel">Zero-based pattern channel.</param>
    /// <returns>True when the channel is muted; false for an invalid channel.</returns>
    /// <exception cref="ObjectDisposedException">The module has been disposed.</exception>
    public bool GetChannelMute(int channel)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));
        return _sndFile.GetChannelMute(channel);
    }

    /// <summary>
    /// Reads a snapshot of one pattern channel's playback state.
    /// </summary>
    /// <param name="channel">Zero-based pattern channel.</param>
    /// <param name="state">Receives the channel state when the method returns true.</param>
    /// <returns>True for a valid channel; false when out of range.</returns>
    /// <exception cref="ObjectDisposedException">The module has been disposed.</exception>
    public bool TryGetChannelState(int channel, out ModuleChannelState state)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));

        if ((uint)channel >= _sndFile.GetNumChannels() || channel >= _sndFile.ChnSettings.Count)
        {
            state = default;
            return false;
        }

        ModChannel chn = _sndFile.m_PlayState.Chn[channel];
        int sampleNumber = 0;
        if (chn.pModSample != null)
        {
            int index = _sndFile.Samples.IndexOf(chn.pModSample);
            if (index > 0)
                sampleNumber = index;
        }

        bool muted = (_sndFile.ChnSettings[channel].dwFlags & ChannelFlags.CHN_MUTE) != 0
                     || (chn.dwFlags & (ChannelFlags.CHN_MUTE | ChannelFlags.CHN_SYNCMUTE)) != 0;

        state = new ModuleChannelState(
            note: chn.nNote,
            instrument: chn.nNewIns,
            period: chn.nPeriod,
            volume: Math.Clamp(chn.nVolume, 0, 256) / 4,
            pan: Math.Clamp(chn.nRealPan != 0 ? chn.nRealPan : chn.nPan, 0, 255),
            active: chn.nLength != 0,
            position: chn.position.GetRaw() >> 32,
            effectivePeriod: chn.nPeriod,
            sampleNumber: sampleNumber,
            muted: muted);
        return true;
    }

    /// <summary>
    /// Renders interleaved stereo float frames into <paramref name="interleavedStereo"/>.
    /// </summary>
    /// <param name="interleavedStereo">
    /// Destination buffer, laid out as L, R, L, R, ... An odd trailing element
    /// is ignored.
    /// </param>
    /// <returns>The number of frames written, or 0 when playback has ended.</returns>
    /// <exception cref="ObjectDisposedException">The module has been disposed.</exception>
    public int Read(Span<float> interleavedStereo)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));
        return _sndFile.Read(interleavedStereo.Length / 2, interleavedStereo);
    }

    /// <summary>
    /// Renders interleaved stereo 16-bit PCM. Uses the native libopenmpt
    /// fixed-point conversion with dither disabled.
    /// </summary>
    /// <param name="interleavedStereo">
    /// Destination buffer, laid out as L, R, L, R, ... An odd trailing element
    /// is ignored.
    /// </param>
    /// <returns>The number of frames written, or 0 when playback has ended.</returns>
    /// <exception cref="ObjectDisposedException">The module has been disposed.</exception>
    public int ReadInt16(Span<short> interleavedStereo)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));
        return _sndFile.ReadInt16(interleavedStereo.Length / 2, interleavedStereo);
    }

    /// <summary>
    /// Restarts playback and discards <paramref name="seconds"/> worth of audio.
    /// This is sample-accurate but runs the mixer from the beginning.
    /// </summary>
    /// <param name="seconds">Position to seek to, in seconds. Values at or below 0 restart playback.</param>
    /// <exception cref="ObjectDisposedException">The module has been disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> is <see cref="double.NaN"/>.</exception>
    public void SeekSeconds(double seconds)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));
        if (double.IsNaN(seconds))
            throw new ArgumentOutOfRangeException(nameof(seconds));

        _sndFile.InitPlayback(_sampleRate, 2);
        if (seconds <= 0)
            return;

        long remaining = (long)Math.Round(seconds * _sampleRate);
        var scratch = new float[4096 * 2];
        while (remaining > 0)
        {
            int chunk = (int)Math.Min(4096, remaining);
            Span<float> span = scratch.AsSpan(0, chunk * 2);
            int read = _sndFile.Read(chunk, span);
            if (read <= 0)
                break;
            remaining -= read;
        }
    }

    /// <summary>
    /// Length of the song in seconds, measured by rendering a separate copy
    /// until playback ends. Capped at 30 minutes for looping songs.
    /// </summary>
    public double DurationSeconds
    {
        get
        {
            if (_durationSeconds.HasValue)
                return _durationSeconds.Value;
            if (_disposed || _data == null)
                return 0;

            var probe = TrackerLoader.Load(_data);
            probe.InitPlayback(_sampleRate, 2);

            long frames = 0;
            const int chunkFrames = 64;
            var scratch = new float[chunkFrames * 2];
            Span<float> span = scratch;
            uint startOrder = probe.CurrentOrder;
            uint startRow = probe.CurrentRow;
            uint maxOrder = startOrder;
            bool leftStartRow = false;
            while (frames < DurationFrameCap)
            {
                int read = probe.Read(chunkFrames, span);
                if (read <= 0)
                    break;
                frames += read;

                // A full pass is complete when playback returns to the row it
                // started on after having left it, or when the order list wraps
                // back to an earlier position (restart / loop point).
                uint order = probe.CurrentOrder;
                uint row = probe.CurrentRow;
                if (order > maxOrder)
                    maxOrder = order;
                if (order != startOrder || row != startRow)
                    leftStartRow = true;

                if (leftStartRow && order < maxOrder)
                    break;
                if (leftStartRow && order == startOrder && row == startRow)
                    break;
            }

            _durationSeconds = frames / (double)_sampleRate;
            return _durationSeconds.Value;
        }
    }

    /// <summary>Current playback position in seconds.</summary>
    public double PositionSeconds => _sndFile.PositionSeconds;

    /// <summary>
    /// Releases playback state. The module cannot be used after disposal.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
    }
}

