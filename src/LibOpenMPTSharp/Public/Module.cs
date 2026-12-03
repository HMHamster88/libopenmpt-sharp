using System;
using System.IO;
using LibOpenMPT.SoundLib;

namespace LibOpenMPT;

/// <summary>
/// Public entry point for the pure-C# libopenmpt translation.
/// Currently supports MOD, S3M and XM playback with the libopenmpt default
/// mixer profile (XM NNA and exact loop lookahead are still being ported).
/// Seeking restarts and discards audio; duration is one pass through the
/// order list (capped at 30 minutes for looping songs).
/// </summary>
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
    public static Module Load(byte[] data) => Load(data, DefaultSampleRate);

    /// <summary>Loads a module from memory at the given output sample rate.</summary>
    public static Module Load(byte[] data, int sampleRate)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data));
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        return new Module(TrackerLoader.Load(data), sampleRate, data);
    }

    /// <summary>Loads a module from a file at <see cref="DefaultSampleRate"/>.</summary>
    public static Module LoadFromFile(string path) => LoadFromFile(path, DefaultSampleRate);

    /// <summary>Loads a module from a file at the given output sample rate.</summary>
    public static Module LoadFromFile(string path, int sampleRate)
    {
        if (path == null)
            throw new ArgumentNullException(nameof(path));
        return Load(File.ReadAllBytes(path), sampleRate);
    }

    public int SampleRate => _sampleRate;
    public int Channels => 2;
    public string Title => _sndFile.m_songName;
    public int OrderCount => _sndFile.Order.Current.Count;
    public int PatternCount => _sndFile.GetNumPatterns();
    public int SampleCount => _sndFile.GetNumSamples();

    /// <summary>Renders interleaved stereo float frames. Returns the frame count written.</summary>
    public int Read(Span<float> interleavedStereo)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Module));
        return _sndFile.Read(interleavedStereo.Length / 2, interleavedStereo);
    }

    /// <summary>
    /// Renders interleaved stereo 16-bit PCM. Uses the native libopenmpt
    /// fixed-point conversion with dither disabled. Returns the frame count.
    /// </summary>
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

    public double PositionSeconds => _sndFile.PositionSeconds;

    public void Dispose()
    {
        _disposed = true;
    }
}

