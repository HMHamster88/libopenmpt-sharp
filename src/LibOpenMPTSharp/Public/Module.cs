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

