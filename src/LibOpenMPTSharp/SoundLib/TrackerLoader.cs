// Loader dispatch (OpenMPT Loaders.h analogue). BSD-3-Clause; see
// LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

public sealed class UnsupportedModuleException : Exception
{
    public UnsupportedModuleException(string message) : base(message)
    {
    }
}

public static class TrackerLoader
{
    public static CSoundFile Load(byte[] data)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data));
        if (data.Length < 4)
            throw new UnsupportedModuleException("file is too short to contain a module");

        var file = new FileReader(data);

        // UMX (Unreal Music) container: extract the embedded "music" object.
        if (data.Length >= 40 && data[0] == 0xC1 && data[1] == 0x83 && data[2] == 0x2A && data[3] == 0x9E)
        {
            if (UmxContainer.TryExtract(data, out byte[] embedded) && embedded.Length > 0)
                return Load(embedded);
        }

        // XM: "Extended Module: " at offset 0.
        if (data.Length >= 80 && data[0] == (byte)'E' && data[1] == (byte)'x'
            && data[2] == (byte)'t' && data[3] == (byte)'e')
        {
            var xmFile = new CSoundFile();
            file.Seek(0);
            if (xmFile.ReadXM(file))
                return xmFile;
        }

        file.Seek(1080);
        byte[] magic = file.ReadBytes(4);

        if (magic.Length == 4 && CSoundFile.CheckMODMagic(magic, out _))
        {
            var sndFile = new CSoundFile();
            file.Seek(0);
            if (sndFile.ReadMOD(file))
                return sndFile;
        }

        // S3M: "SCRM" at offset 44, file type 0x10.
        if (data.Length >= 96 && data[44] == (byte)'S' && data[45] == (byte)'C'
            && data[46] == (byte)'R' && data[47] == (byte)'M')
        {
            var sndFile = new CSoundFile();
            file.Seek(0);
            if (sndFile.ReadS3M(file))
                return sndFile;
        }

        // IT: "IMPM" at offset 0.
        if (data.Length >= 192 && data[0] == (byte)'I' && data[1] == (byte)'M'
            && data[2] == (byte)'P' && data[3] == (byte)'M')
        {
            var sndFile = new CSoundFile();
            file.Seek(0);
            if (sndFile.ReadIT(file))
                return sndFile;
        }

        throw new UnsupportedModuleException("unsupported module format (MOD, S3M, XM and IT are implemented so far)");
    }

    public static CSoundFile LoadFromFile(string path) => Load(System.IO.File.ReadAllBytes(path));
}

