// Port of soundlib/modcommand.h and the predicate helpers in modcommand.cpp
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal enum VolumeCommand : byte
{
    VOLCMD_NONE = 0,
    VOLCMD_VOLUME = 1,
    VOLCMD_PANNING = 2,
    VOLCMD_VOLSLIDEUP = 3,
    VOLCMD_VOLSLIDEDOWN = 4,
    VOLCMD_FINEVOLUP = 5,
    VOLCMD_FINEVOLDOWN = 6,
    VOLCMD_VIBRATOSPEED = 7,
    VOLCMD_VIBRATODEPTH = 8,
    VOLCMD_PANSLIDELEFT = 9,
    VOLCMD_PANSLIDERIGHT = 10,
    VOLCMD_TONEPORTAMENTO = 11,
    VOLCMD_PORTAUP = 12,
    VOLCMD_PORTADOWN = 13,
    VOLCMD_PLAYCONTROL = 14,
    VOLCMD_OFFSET = 15,
    MAX_VOLCMDS = 16,
}

internal enum EffectCommand : byte
{
    CMD_NONE = 0,
    CMD_ARPEGGIO = 1,
    CMD_PORTAMENTOUP = 2,
    CMD_PORTAMENTODOWN = 3,
    CMD_TONEPORTAMENTO = 4,
    CMD_VIBRATO = 5,
    CMD_TONEPORTAVOL = 6,
    CMD_VIBRATOVOL = 7,
    CMD_TREMOLO = 8,
    CMD_PANNING8 = 9,
    CMD_OFFSET = 10,
    CMD_VOLUMESLIDE = 11,
    CMD_POSITIONJUMP = 12,
    CMD_VOLUME = 13,
    CMD_PATTERNBREAK = 14,
    CMD_RETRIG = 15,
    CMD_SPEED = 16,
    CMD_TEMPO = 17,
    CMD_TREMOR = 18,
    CMD_MODCMDEX = 19,
    CMD_S3MCMDEX = 20,
    CMD_CHANNELVOLUME = 21,
    CMD_CHANNELVOLSLIDE = 22,
    CMD_GLOBALVOLUME = 23,
    CMD_GLOBALVOLSLIDE = 24,
    CMD_KEYOFF = 25,
    CMD_FINEVIBRATO = 26,
    CMD_PANBRELLO = 27,
    CMD_XFINEPORTAUPDOWN = 28,
    CMD_PANNINGSLIDE = 29,
    CMD_SETENVPOSITION = 30,
    CMD_MIDI = 31,
    CMD_SMOOTHMIDI = 32,
    CMD_DELAYCUT = 33,
    CMD_XPARAM = 34,
    CMD_FINETUNE = 35,
    CMD_FINETUNE_SMOOTH = 36,
    CMD_DUMMY = 37,
    CMD_NOTESLIDEUP = 38,
    CMD_NOTESLIDEDOWN = 39,
    CMD_NOTESLIDEUPRETRIG = 40,
    CMD_NOTESLIDEDOWNRETRIG = 41,
    CMD_REVERSEOFFSET = 42,
    CMD_DBMECHO = 43,
    CMD_OFFSETPERCENTAGE = 44,
    CMD_DIGIREVERSESAMPLE = 45,
    CMD_VOLUME8 = 46,
    CMD_HMN_MEGA_ARP = 47,
    CMD_MED_SYNTH_JUMP = 48,
    CMD_AUTO_VOLUMESLIDE = 49,
    CMD_AUTO_PORTAUP = 50,
    CMD_AUTO_PORTADOWN = 51,
    CMD_AUTO_PORTAUP_FINE = 52,
    CMD_AUTO_PORTADOWN_FINE = 53,
    CMD_AUTO_PORTAMENTO_FC = 54,
    CMD_TONEPORTA_DURATION = 55,
    CMD_VOLUMEDOWN_DURATION = 56,
    CMD_VOLUMEDOWN_ETX = 57,
    MAX_EFFECTS = 58,
}

internal enum EffectType : byte
{
    Normal = 0,
    Global = 1,
    Volume = 2,
    Panning = 3,
    Pitch = 4,
    NumTypes = 5,
}

internal struct ModCommand
{
    public const byte NOTE_NONE = 0;
    public const byte NOTE_MIN = 1;
    public const byte NOTE_MAX = 128;
    public const byte NOTE_MIDDLEC = 5 * 12 + NOTE_MIN;
    public const byte NOTE_KEYOFF = 0xFF;
    public const byte NOTE_NOTECUT = 0xFE;
    public const byte NOTE_FADE = 0xFD;
    public const byte NOTE_PC = 0xFC;
    public const byte NOTE_PCS = 0xFB;
    public const byte NOTE_MIN_SPECIAL = NOTE_PCS;
    public const byte NOTE_MAX_SPECIAL = NOTE_KEYOFF;

    public const int MaxColumnValue = 999;

    public byte note;
    public byte instr;
    public VolumeCommand volcmd;
    public EffectCommand command;
    public byte vol;
    public byte param;

    public ModCommand()
    {
    }

    public ModCommand(byte note, byte instr, VolumeCommand volcmd, byte vol, EffectCommand command, byte param)
    {
        this.note = note;
        this.instr = instr;
        this.volcmd = volcmd;
        this.vol = vol;
        this.command = command;
        this.param = param;
    }

    public void Set(byte n, byte ins, ushort volCol, ushort effectCol)
    {
        note = n;
        instr = ins;
        SetValueVolCol(volCol);
        SetValueEffectCol(effectCol);
    }

    public void Clear()
    {
        note = NOTE_NONE;
        instr = 0;
        volcmd = VolumeCommand.VOLCMD_NONE;
        vol = 0;
        command = EffectCommand.CMD_NONE;
        param = 0;
    }

    public bool IsEmpty() =>
        note == NOTE_NONE && instr == 0 && volcmd == VolumeCommand.VOLCMD_NONE && command == EffectCommand.CMD_NONE;

    public static bool IsPcNote(byte note) => note == NOTE_PC || note == NOTE_PCS;
    public bool IsPcNote() => IsPcNote(note);

    public static bool IsNote(byte note) => note >= NOTE_MIN && note <= NOTE_MAX;
    public bool IsNote() => IsNote(note);

    public static bool IsSpecialNote(byte note) => note >= NOTE_MIN_SPECIAL && note <= NOTE_MAX_SPECIAL;
    public bool IsSpecialNote() => IsSpecialNote(note);

    public static bool IsNoteOrEmpty(byte note) => note == NOTE_NONE || IsNote(note);
    public bool IsNoteOrEmpty() => IsNoteOrEmpty(note);

    public bool IsTonePortamento() =>
        command == EffectCommand.CMD_TONEPORTAMENTO
        || command == EffectCommand.CMD_TONEPORTAVOL
        || command == EffectCommand.CMD_TONEPORTA_DURATION
        || volcmd == VolumeCommand.VOLCMD_TONEPORTAMENTO;

    public bool IsNormalVolumeSlide() =>
        command == EffectCommand.CMD_VOLUMESLIDE
        || command == EffectCommand.CMD_VIBRATOVOL
        || command == EffectCommand.CMD_TONEPORTAVOL;

    public static bool IsAmigaNote(byte note) =>
        !IsNote(note) || (note >= NOTE_MIDDLEC - 12 && note < NOTE_MIDDLEC + 24);

    public bool IsAmigaNote() => IsAmigaNote(note);

    public ushort GetValueVolCol() => GetValueVolCol((byte)volcmd, vol);
    public static ushort GetValueVolCol(byte volcmd, byte vol) => (ushort)((volcmd << 8) + vol);

    public void SetValueVolCol(ushort value)
    {
        volcmd = (VolumeCommand)(value >> 8);
        vol = (byte)(value & 0xFF);
    }

    public ushort GetValueEffectCol() => GetValueEffectCol((byte)command, param);
    public static ushort GetValueEffectCol(byte command, byte param) => (ushort)((command << 8) + param);

    public void SetValueEffectCol(ushort value)
    {
        command = (EffectCommand)(value >> 8);
        param = (byte)(value & 0xFF);
    }

    public EffectType GetEffectType() => GetEffectType(command);
    public EffectType GetVolumeEffectType() => GetVolumeEffectType(volcmd);

    public static EffectType GetEffectType(EffectCommand cmd)
    {
        int index = (int)cmd;
        return index >= 0 && index < EffectTypes.Length ? EffectTypes[index] : EffectType.Normal;
    }

    public static EffectType GetVolumeEffectType(VolumeCommand volcmd)
    {
        int index = (int)volcmd;
        return index >= 0 && index < VolumeEffectTypes.Length ? VolumeEffectTypes[index] : EffectType.Normal;
    }

    private static readonly EffectType[] EffectTypes =
    {
        EffectType.Normal, EffectType.Normal, EffectType.Pitch, EffectType.Pitch,
        EffectType.Pitch, EffectType.Pitch, EffectType.Volume, EffectType.Volume,
        EffectType.Volume, EffectType.Panning, EffectType.Normal, EffectType.Volume,
        EffectType.Global, EffectType.Volume, EffectType.Global, EffectType.Normal,
        EffectType.Global, EffectType.Global, EffectType.Normal, EffectType.Normal,
        EffectType.Normal, EffectType.Volume, EffectType.Volume, EffectType.Global,
        EffectType.Global, EffectType.Normal, EffectType.Pitch, EffectType.Panning,
        EffectType.Pitch, EffectType.Panning, EffectType.Normal, EffectType.Normal,
        EffectType.Normal, EffectType.Normal, EffectType.Normal, EffectType.Pitch,
        EffectType.Pitch, EffectType.Normal, EffectType.Pitch, EffectType.Pitch,
        EffectType.Pitch, EffectType.Pitch, EffectType.Normal, EffectType.Normal,
        EffectType.Normal, EffectType.Normal, EffectType.Volume, EffectType.Normal,
        EffectType.Normal, EffectType.Volume, EffectType.Pitch, EffectType.Pitch,
        EffectType.Pitch, EffectType.Pitch, EffectType.Pitch, EffectType.Pitch,
        EffectType.Volume, EffectType.Volume,
    };

    private static readonly EffectType[] VolumeEffectTypes =
    {
        EffectType.Normal, EffectType.Volume, EffectType.Panning, EffectType.Volume,
        EffectType.Volume, EffectType.Volume, EffectType.Volume, EffectType.Pitch,
        EffectType.Pitch, EffectType.Panning, EffectType.Panning, EffectType.Pitch,
        EffectType.Pitch, EffectType.Pitch, EffectType.Normal, EffectType.Normal,
    };

    public bool IsAnyPitchSlide()
    {
        switch (command)
        {
            case EffectCommand.CMD_PORTAMENTOUP:
            case EffectCommand.CMD_PORTAMENTODOWN:
            case EffectCommand.CMD_TONEPORTAMENTO:
            case EffectCommand.CMD_TONEPORTAVOL:
            case EffectCommand.CMD_NOTESLIDEUP:
            case EffectCommand.CMD_NOTESLIDEDOWN:
            case EffectCommand.CMD_NOTESLIDEUPRETRIG:
            case EffectCommand.CMD_NOTESLIDEDOWNRETRIG:
            case EffectCommand.CMD_AUTO_PORTAUP:
            case EffectCommand.CMD_AUTO_PORTADOWN:
            case EffectCommand.CMD_AUTO_PORTAUP_FINE:
            case EffectCommand.CMD_AUTO_PORTADOWN_FINE:
            case EffectCommand.CMD_AUTO_PORTAMENTO_FC:
            case EffectCommand.CMD_TONEPORTA_DURATION:
                return true;
            case EffectCommand.CMD_MODCMDEX:
            case EffectCommand.CMD_XFINEPORTAUPDOWN:
                if (param >= 0x10 && param <= 0x2F)
                    return true;
                break;
        }

        switch (volcmd)
        {
            case VolumeCommand.VOLCMD_TONEPORTAMENTO:
            case VolumeCommand.VOLCMD_PORTAUP:
            case VolumeCommand.VOLCMD_PORTADOWN:
                return true;
        }

        return false;
    }

    public bool IsContinuousCommand(ModType type)
    {
        switch (command)
        {
            case EffectCommand.CMD_ARPEGGIO:
            case EffectCommand.CMD_TONEPORTAMENTO:
            case EffectCommand.CMD_VIBRATO:
            case EffectCommand.CMD_TREMOLO:
            case EffectCommand.CMD_RETRIG:
            case EffectCommand.CMD_TREMOR:
            case EffectCommand.CMD_FINEVIBRATO:
            case EffectCommand.CMD_PANBRELLO:
            case EffectCommand.CMD_SMOOTHMIDI:
            case EffectCommand.CMD_NOTESLIDEUP:
            case EffectCommand.CMD_NOTESLIDEDOWN:
            case EffectCommand.CMD_NOTESLIDEUPRETRIG:
            case EffectCommand.CMD_NOTESLIDEDOWNRETRIG:
            case EffectCommand.CMD_HMN_MEGA_ARP:
            case EffectCommand.CMD_AUTO_VOLUMESLIDE:
            case EffectCommand.CMD_AUTO_PORTAUP:
            case EffectCommand.CMD_AUTO_PORTADOWN:
            case EffectCommand.CMD_AUTO_PORTAUP_FINE:
            case EffectCommand.CMD_AUTO_PORTADOWN_FINE:
            case EffectCommand.CMD_AUTO_PORTAMENTO_FC:
                return true;
            case EffectCommand.CMD_PORTAMENTOUP:
            case EffectCommand.CMD_PORTAMENTODOWN:
                if (param == 0 && type == ModType.MOD)
                    return false;
                if ((type & (ModType.MOD | ModType.XM | ModType.MT2 | ModType.MED | ModType.AMF0 | ModType.DIGI | ModType.STP | ModType.DTM)) != 0)
                    return true;
                if (param >= 0xF0)
                    return false;
                if (param >= 0xE0 && type != ModType.DBM)
                    return false;
                return true;
            case EffectCommand.CMD_VOLUMESLIDE:
            case EffectCommand.CMD_TONEPORTAVOL:
            case EffectCommand.CMD_VIBRATOVOL:
            case EffectCommand.CMD_GLOBALVOLSLIDE:
            case EffectCommand.CMD_CHANNELVOLSLIDE:
            case EffectCommand.CMD_PANNINGSLIDE:
                if (param == 0 && type == ModType.MOD)
                    return false;
                if ((type & (ModType.MOD | ModType.XM | ModType.AMF0 | ModType.MED | ModType.DIGI)) != 0)
                    return true;
                if ((param & 0xF0) == 0xF0 && (param & 0x0F) != 0)
                    return false;
                if ((param & 0x0F) == 0x0F && (param & 0xF0) != 0)
                    return false;
                return true;
            case EffectCommand.CMD_TEMPO:
                return param < 0x20;
            default:
                return false;
        }
    }

    public bool IsContinuousVolColCommand()
    {
        switch (volcmd)
        {
            case VolumeCommand.VOLCMD_VOLSLIDEUP:
            case VolumeCommand.VOLCMD_VOLSLIDEDOWN:
            case VolumeCommand.VOLCMD_VIBRATOSPEED:
            case VolumeCommand.VOLCMD_VIBRATODEPTH:
            case VolumeCommand.VOLCMD_PANSLIDELEFT:
            case VolumeCommand.VOLCMD_PANSLIDERIGHT:
            case VolumeCommand.VOLCMD_TONEPORTAMENTO:
            case VolumeCommand.VOLCMD_PORTAUP:
            case VolumeCommand.VOLCMD_PORTADOWN:
                return true;
            default:
                return false;
        }
    }

    public bool IsSlideUpDownCommand()
    {
        switch (command)
        {
            case EffectCommand.CMD_VOLUMESLIDE:
            case EffectCommand.CMD_TONEPORTAVOL:
            case EffectCommand.CMD_VIBRATOVOL:
            case EffectCommand.CMD_GLOBALVOLSLIDE:
            case EffectCommand.CMD_CHANNELVOLSLIDE:
            case EffectCommand.CMD_PANNINGSLIDE:
            case EffectCommand.CMD_AUTO_VOLUMESLIDE:
                return true;
            default:
                return false;
        }
    }

    public bool IsGlobalCommand() => IsGlobalCommand(command, param);

    public static bool IsGlobalCommand(EffectCommand command, byte param)
    {
        switch (command)
        {
            case EffectCommand.CMD_POSITIONJUMP:
            case EffectCommand.CMD_PATTERNBREAK:
            case EffectCommand.CMD_SPEED:
            case EffectCommand.CMD_TEMPO:
            case EffectCommand.CMD_GLOBALVOLUME:
            case EffectCommand.CMD_GLOBALVOLSLIDE:
            case EffectCommand.CMD_MIDI:
            case EffectCommand.CMD_SMOOTHMIDI:
            case EffectCommand.CMD_DBMECHO:
                return true;
            case EffectCommand.CMD_MODCMDEX:
                switch (param & 0xF0)
                {
                    case 0x00:
                    case 0x60:
                    case 0xE0:
                        return true;
                    default:
                        return false;
                }
            case EffectCommand.CMD_XFINEPORTAUPDOWN:
            case EffectCommand.CMD_S3MCMDEX:
                switch (param & 0xF0)
                {
                    case 0x60:
                    case 0x90:
                    case 0xB0:
                    case 0xE0:
                        return true;
                    default:
                        return false;
                }
            default:
                return false;
        }
    }

    public bool CommandHasTwoNibbles() => CommandHasTwoNibbles(command);

    public static bool CommandHasTwoNibbles(EffectCommand command)
    {
        switch (command)
        {
            case EffectCommand.CMD_ARPEGGIO:
            case EffectCommand.CMD_VIBRATO:
            case EffectCommand.CMD_TONEPORTAVOL:
            case EffectCommand.CMD_VIBRATOVOL:
            case EffectCommand.CMD_TREMOLO:
            case EffectCommand.CMD_VOLUMESLIDE:
            case EffectCommand.CMD_RETRIG:
            case EffectCommand.CMD_TREMOR:
            case EffectCommand.CMD_MODCMDEX:
            case EffectCommand.CMD_S3MCMDEX:
            case EffectCommand.CMD_CHANNELVOLSLIDE:
            case EffectCommand.CMD_GLOBALVOLSLIDE:
            case EffectCommand.CMD_FINEVIBRATO:
            case EffectCommand.CMD_PANBRELLO:
            case EffectCommand.CMD_XFINEPORTAUPDOWN:
            case EffectCommand.CMD_PANNINGSLIDE:
            case EffectCommand.CMD_DELAYCUT:
            case EffectCommand.CMD_NOTESLIDEUP:
            case EffectCommand.CMD_NOTESLIDEDOWN:
            case EffectCommand.CMD_NOTESLIDEUPRETRIG:
            case EffectCommand.CMD_NOTESLIDEDOWNRETRIG:
            case EffectCommand.CMD_AUTO_VOLUMESLIDE:
                return true;
            default:
                return false;
        }
    }

    public static int GetEffectWeight(EffectCommand cmd)
    {
        for (int i = 0; i < EffectWeights.Length; i++)
        {
            if (EffectWeights[i] == cmd)
                return i;
        }
        return 0;
    }

    private static readonly EffectCommand[] EffectWeights =
    {
        EffectCommand.CMD_NONE,
        EffectCommand.CMD_DUMMY,
        EffectCommand.CMD_XPARAM,
        EffectCommand.CMD_SETENVPOSITION,
        EffectCommand.CMD_MED_SYNTH_JUMP,
        EffectCommand.CMD_KEYOFF,
        EffectCommand.CMD_TREMOLO,
        EffectCommand.CMD_FINEVIBRATO,
        EffectCommand.CMD_VIBRATO,
        EffectCommand.CMD_XFINEPORTAUPDOWN,
        EffectCommand.CMD_FINETUNE,
        EffectCommand.CMD_FINETUNE_SMOOTH,
        EffectCommand.CMD_PANBRELLO,
        EffectCommand.CMD_S3MCMDEX,
        EffectCommand.CMD_MODCMDEX,
        EffectCommand.CMD_DELAYCUT,
        EffectCommand.CMD_MIDI,
        EffectCommand.CMD_SMOOTHMIDI,
        EffectCommand.CMD_PANNINGSLIDE,
        EffectCommand.CMD_PANNING8,
        EffectCommand.CMD_NOTESLIDEUPRETRIG,
        EffectCommand.CMD_NOTESLIDEUP,
        EffectCommand.CMD_NOTESLIDEDOWNRETRIG,
        EffectCommand.CMD_NOTESLIDEDOWN,
        EffectCommand.CMD_PORTAMENTOUP,
        EffectCommand.CMD_AUTO_PORTAMENTO_FC,
        EffectCommand.CMD_AUTO_PORTAUP_FINE,
        EffectCommand.CMD_AUTO_PORTAUP,
        EffectCommand.CMD_PORTAMENTODOWN,
        EffectCommand.CMD_AUTO_PORTADOWN_FINE,
        EffectCommand.CMD_AUTO_PORTADOWN,
        EffectCommand.CMD_VOLUMESLIDE,
        EffectCommand.CMD_AUTO_VOLUMESLIDE,
        EffectCommand.CMD_VIBRATOVOL,
        EffectCommand.CMD_VOLUME,
        EffectCommand.CMD_VOLUME8,
        EffectCommand.CMD_DIGIREVERSESAMPLE,
        EffectCommand.CMD_REVERSEOFFSET,
        EffectCommand.CMD_OFFSETPERCENTAGE,
        EffectCommand.CMD_OFFSET,
        EffectCommand.CMD_TREMOR,
        EffectCommand.CMD_RETRIG,
        EffectCommand.CMD_HMN_MEGA_ARP,
        EffectCommand.CMD_ARPEGGIO,
        EffectCommand.CMD_TONEPORTA_DURATION,
        EffectCommand.CMD_TONEPORTAMENTO,
        EffectCommand.CMD_TONEPORTAVOL,
        EffectCommand.CMD_DBMECHO,
        EffectCommand.CMD_VOLUMEDOWN_DURATION,
        EffectCommand.CMD_VOLUMEDOWN_ETX,
        EffectCommand.CMD_CHANNELVOLSLIDE,
        EffectCommand.CMD_CHANNELVOLUME,
        EffectCommand.CMD_GLOBALVOLSLIDE,
        EffectCommand.CMD_GLOBALVOLUME,
        EffectCommand.CMD_TEMPO,
        EffectCommand.CMD_SPEED,
        EffectCommand.CMD_POSITIONJUMP,
        EffectCommand.CMD_PATTERNBREAK,
    };
}
