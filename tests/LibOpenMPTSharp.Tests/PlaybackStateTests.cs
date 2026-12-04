using System;
using System.IO;
using LibOpenMPT;
using Xunit;

namespace LibOpenMPTSharp.Tests;

/// <summary>
/// Covers the playback-state surface used by host integrations (seek, repeat,
/// mute, row events and channel snapshots) without asserting audio hashes.
/// </summary>
public sealed class PlaybackStateTests
{
    private static string SampleNote => TestPaths.ResolveCorpusKey("synthetic/sample-note.mod");
    private static string LongModule => TestPaths.ResolveCorpusKey("rosinante/ELYSIUM.MOD");

    [Fact]
    public void SeekToOrderRowResetsPositionAndReportsTarget()
    {
        using var module = Module.LoadFromFile(LongModule);
        var buffer = new float[1024 * 2];

        Assert.True(module.Read(buffer) > 0);
        module.SeekToOrderRow(1, 2);

        Assert.Equal(1, module.CurrentOrder);
        Assert.Equal(2, module.CurrentRow);
        Assert.False(module.Ended);
        Assert.InRange(module.PositionSeconds, 0.0, 1e-9);
    }

    [Fact]
    public void RowStartedFiresOnTheAudioThread()
    {
        using var module = Module.LoadFromFile(SampleNote);
        var buffer = new float[1024 * 2];
        int rows = 0;
        module.RowStarted += (_, _, _) => rows++;

        int frames = module.Read(buffer);

        Assert.True(frames > 0);
        Assert.True(rows > 0);
        Assert.Equal(0, module.CurrentOrder);
    }

    [Fact]
    public void ChannelStateReportsThePlayingSample()
    {
        using var module = Module.LoadFromFile(SampleNote);
        var buffer = new float[4096 * 2];
        Assert.True(module.Read(buffer) > 0);

        Assert.True(module.TryGetChannelState(0, out ModuleChannelState state));
        Assert.True(state.Active);
        Assert.True(state.SampleNumber > 0);
        Assert.False(state.Muted);
        Assert.False(module.TryGetChannelState(-1, out _));
        Assert.False(module.TryGetChannelState(1000, out _));
    }

    [Fact]
    public void ChannelMuteRoundTrips()
    {
        using var module = Module.LoadFromFile(SampleNote);
        var buffer = new float[4096 * 2];
        Assert.True(module.Read(buffer) > 0);

        Assert.False(module.GetChannelMute(0));
        module.SetChannelMute(0, true);
        Assert.True(module.GetChannelMute(0));
        Assert.True(module.TryGetChannelState(0, out ModuleChannelState muted));
        Assert.True(muted.Muted);

        module.SetChannelMute(0, false);
        Assert.False(module.GetChannelMute(0));
    }

    [Fact]
    public void SeekToPortamentoRowInitializesPeriod()
    {
        // 2nd_pm.s3m order 44 row 10 starts with two S3M tone-portamento notes
        // on channels 3 and 4. Before a previous note exists, native NoteChange
        // assigns the target period; without it the channels slide from 0 and
        // the seeked audio is garbage.
        using var module = Module.LoadFromFile(TestPaths.ResolveCorpusKey("rosinante/2nd_pm.s3m"));
        module.SeekToOrderRow(44, 10);

        var buffer = new float[4096 * 2];
        Assert.True(module.Read(buffer) > 0);

        Assert.True(module.TryGetChannelState(3, out ModuleChannelState third));
        Assert.True(module.TryGetChannelState(4, out ModuleChannelState fourth));
        Assert.True(third.Period > 0, $"channel 3 period was {third.Period}");
        Assert.True(fourth.Period > 0, $"channel 4 period was {fourth.Period}");
    }

    [Fact]
    public void SeekAcceptsExplicitSpeedAndTempo()
    {
        // 2nd_pm.s3m reaches order 65 at speed 6 / tempo 130, while the module
        // defaults are speed 3 / tempo 130. Without the explicit values a seek
        // resets to speed 3 and plays the section twice as fast.
        using var module = Module.LoadFromFile(TestPaths.ResolveCorpusKey("rosinante/2nd_pm.s3m"));
        module.SeekToOrderRow(65, 0, 6, 130);

        int frames = (int)(48000 * 0.25);
        var buffer = new float[frames * 2];
        Assert.Equal(frames, module.Read(buffer));
        Assert.Equal(6, module.CurrentSpeed);
        Assert.Equal(130, module.CurrentTempo);
        Assert.InRange(module.CurrentRow, 1, 3);
    }

    [Fact]
    public void RepeatCanResumeAnEndedSong()
    {
        using var module = Module.LoadFromFile(SampleNote);
        var buffer = new float[4096 * 2];

        int guard = 0;
        while (module.Read(buffer) > 0 && guard++ < 4096)
        {
        }

        Assert.True(module.Ended);

        module.SetRepeat(true);
        Assert.False(module.Ended);
        Assert.True(module.Read(buffer) > 0);
        Assert.False(module.Ended);
    }
}
