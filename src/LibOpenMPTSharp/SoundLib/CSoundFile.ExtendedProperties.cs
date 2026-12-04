// Port of LoadExtendedSongProperties and the tempo-mode helpers
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

/// <summary>Port of TempoMode (SoundFilePlayConfig.h). Values are file-format contract.</summary>
internal enum TempoMode : byte
{
    Classic = 0,
    Alternative = 1,
    Modern = 2,
    NumModes
}

internal sealed partial class CSoundFile
{
    private static uint MagicBE(string id) =>
        ((uint)id[0] << 24) | ((uint)id[1] << 16) | ((uint)id[2] << 8) | id[3];

    private static uint MagicLE(string id) =>
        ((uint)id[3] << 24) | ((uint)id[2] << 16) | ((uint)id[1] << 8) | id[0];

    /// <summary>
    /// Port of PlayState::UpdateTimeSignature: the current pattern may override
    /// the module's default rows-per-beat/measure.
    /// </summary>
    private void UpdateTimeSignature()
    {
        Pattern? pattern = (int)m_PlayState.m_nPattern < Patterns.Count
            ? Patterns[(int)m_PlayState.m_nPattern]
            : null;
        if (pattern == null || !pattern.GetOverrideSignature())
        {
            m_PlayState.m_nCurrentRowsPerBeat = m_nDefaultRowsPerBeat;
            m_PlayState.m_nCurrentRowsPerMeasure = m_nDefaultRowsPerMeasure;
        }
        else
        {
            m_PlayState.m_nCurrentRowsPerBeat = pattern.RowsPerBeat;
            m_PlayState.m_nCurrentRowsPerMeasure = pattern.RowsPerMeasure;
        }
    }

    private TempoSwing GetTempoSwing(PlayState playState)
    {
        if ((int)playState.m_nPattern < Patterns.Count)
        {
            Pattern pattern = Patterns[(int)playState.m_nPattern];
            if (pattern.IsValid() && pattern.HasTempoSwing())
                return pattern.TempoSwing;
        }
        return m_tempoSwing;
    }

    private static void SkipLengthPrefixedChunk(FileReader file)
    {
        if (!file.CanRead(4))
            return;
        uint size = file.ReadUInt32LE();
        if (size > (uint)file.BytesLeft)
            size = (uint)file.BytesLeft;
        file.Skip((int)size);
    }

    /// <summary>
    /// Skips the optional MPT chunks (song message, MIDI config, pattern and
    /// channel names, extended instrument properties) that may follow the
    /// sample data and precede the extended song properties.
    /// </summary>
    /// <summary>
    /// Skips the MPT mix-plugin chunk section (LoadMixPlugins) without applying
    /// plugin state. Stops before IMPI/IMPS/XTPM/STPM so the caller can parse
    /// the following extension blocks.
    /// </summary>
    private static void SkipMixPlugins(FileReader file)
    {
        while (file.CanRead(8))
        {
            int start = file.Position;
            byte[] code = file.ReadBytes(4);
            uint size = file.ReadUInt32LE();
            bool terminator = (code[0] == 'I' && code[1] == 'M' && code[2] == 'P')
                              || (code[0] == 'X' && code[1] == 'T' && code[2] == 'P' && code[3] == 'M')
                              || (code[0] == 'S' && code[1] == 'T' && code[2] == 'P' && code[3] == 'M');
            if (terminator || size > (uint)file.BytesLeft)
            {
                file.Seek(start);
                break;
            }
            file.Skip((int)size);
        }
    }

    private void ReadPostSampleChunks(FileReader file)
    {
        while (file.CanRead(4))
        {
            int start = file.Position;
            if (file.ReadMagic("text"))
            {
                SkipLengthPrefixedChunk(file);
                continue;
            }
            if (file.ReadMagic("MIDI"))
            {
                SkipLengthPrefixedChunk(file);
                continue;
            }
            if (file.ReadMagic("PNAM"))
            {
                SkipLengthPrefixedChunk(file);
                continue;
            }
            if (file.ReadMagic("CNAM"))
            {
                SkipLengthPrefixedChunk(file);
                continue;
            }

            // Mix-plugin chunks (CHFX / FXnn / MODU / ...) may follow.
            int pluginStart = file.Position;
            SkipMixPlugins(file);
            if (file.Position != pluginStart)
                continue;

            if (file.ReadMagic("XTPM"))
            {
                // Extended instrument properties: code (4) + size (2) chunks,
                // terminated by the song-properties magic "STPM" in the file.
                while (file.CanRead(6))
                {
                    uint code = file.ReadUInt32LE();
                    ushort size = file.ReadUInt16LE();
                    if (code == MagicBE("MPTS"))
                    {
                        file.Seek(file.Position - 6);
                        break;
                    }
                    if (size > file.BytesLeft)
                        break;
                    file.Skip(size);
                }
                continue;
            }
            file.Seek(start);
            break;
        }
    }

    /// <summary>
    /// Port of LoadExtendedSongProperties (Load_it.cpp): the OpenMPT "MPTS"/STPM
    /// extended song-property block that may follow the module data, including
    /// tempo mode, rows per beat/measure and tempo swing.
    /// </summary>
    private bool LoadExtendedSongProperties(FileReader file)
    {
        if (!file.ReadMagic("STPM"))
            return false;

        while (file.CanRead(6))
        {
            uint code = file.ReadUInt32LE();
            ushort size = file.ReadUInt16LE();
            if (size > file.BytesLeft)
                break;

            FileReader chunk = file.GetChunk(size);

            if (code == MagicBE("RPB."))
                m_nDefaultRowsPerBeat = chunk.ReadUInt32LE();
            else if (code == MagicBE("RPM."))
                m_nDefaultRowsPerMeasure = chunk.ReadUInt32LE();
            else if (code == MagicBE("TM.."))
                m_nTempoMode = (TempoMode)chunk.ReadUInt8();
            else if (code == MagicBE("DT.."))
                Order.Current.SetDefaultTempo(new Tempo(chunk.ReadUInt32LE(), Order.Current.DefaultTempo.GetFract()));
            else if (code == MagicLE("DTFR"))
                Order.Current.SetDefaultTempo(new Tempo(Order.Current.DefaultTempo.GetInt(), chunk.ReadUInt32LE()));
            else if (code == MagicBE("SPA."))
                m_nSamplePreAmp = Math.Min(chunk.ReadUInt32LE(), SndDefs.MAX_PREAMP);
            else if (code == MagicBE("DGV."))
                m_nDefaultGlobalVolume = Math.Min(chunk.ReadUInt32LE(), SndDefs.MAX_GLOBAL_VOLUME);
            else if (code == MagicLE("SWNG"))
            {
                if (size > 2)
                {
                    int count = chunk.ReadUInt16LE();
                    var swing = new TempoSwing();
                    for (int i = 0; i < count && chunk.CanRead(4); i++)
                        swing.Add(chunk.ReadUInt32LE());
                    swing.Normalize();
                    m_tempoSwing = swing;
                }
            }
        }

        if (m_nTempoMode >= TempoMode.NumModes)
            m_nTempoMode = TempoMode.Classic;
        if (m_nDefaultRowsPerBeat == 0 && m_nTempoMode == TempoMode.Modern)
            m_nDefaultRowsPerBeat = 1;
        if (m_nDefaultRowsPerMeasure < m_nDefaultRowsPerBeat)
            m_nDefaultRowsPerMeasure = m_nDefaultRowsPerBeat;
        return true;
    }
}
