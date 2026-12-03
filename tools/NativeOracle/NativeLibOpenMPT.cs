using System;
using System.IO;
using System.Runtime.InteropServices;

namespace LibOpenMPT.Tools.NativeOracle;

/// <summary>
/// Dev-only P/Invoke wrapper around a native libopenmpt build. This is never
/// referenced by the shipped LibOpenMPTSharp assembly; it exists solely so the
/// managed port can be compared against the reference implementation.
/// </summary>
internal sealed class NativeLibOpenMPT : IDisposable
{
    // libopenmpt.h render params
    public const int RenderMasterGainMillibel = 1;
    public const int RenderStereoSeparationPercent = 2;
    public const int RenderInterpolationFilterLength = 3;
    public const int RenderVolumeRampingStrength = 4;

    private readonly IntPtr _library;

    private readonly CreateFromMemory2Delegate _createFromMemory2;
    private readonly DestroyDelegate _destroy;
    private readonly SetRenderParamDelegate _setRenderParam;
    private readonly SetRepeatCountDelegate _setRepeatCount;
    private readonly CtlSetTextDelegate _ctlSetText;
    private readonly CtlSetIntegerDelegate _ctlSetInteger;
    private readonly ReadFloatStereoDelegate _readFloatStereo;
    private readonly ReadInt16StereoDelegate _readInt16Stereo;
    private readonly GetDurationDelegate _getDurationSeconds;
    private readonly GetPositionDelegate _getPositionSeconds;
    private readonly SetPositionDelegate _setPositionSeconds;
    private readonly GetIntDelegate _getCurrentOrder;
    private readonly GetIntDelegate _getCurrentPattern;
    private readonly GetIntDelegate _getCurrentRow;
    private readonly GetIntDelegate _getCurrentSpeed;
    private readonly GetDoubleDelegate _getCurrentTempo2;
    private readonly GetIntDelegate _getNumChannels;
    private readonly GetIntDelegate _getNumOrders;
    private readonly GetIntDelegate _getNumPatterns;
    private readonly GetIntDelegate _getNumSamples;
    private readonly GetIntDelegate _getNumInstruments;
    private readonly GetIntDelegate _getNumSubsongs;
    private readonly GetPatternRowsDelegate _getPatternNumRows;
    private readonly GetPatternCellDelegate _getPatternRowChannelCommand;
    private readonly GetOrderPatternDelegate _getOrderPattern;
    private readonly GetFloatChannelDelegate _getChannelVuLeft;
    private readonly GetFloatChannelDelegate _getChannelVuRight;
    private readonly GetMetadataDelegate _getMetadata;
    private readonly FreeStringDelegate _freeString;

    private NativeLibOpenMPT(IntPtr library)
    {
        _library = library;
        _createFromMemory2 = Get<CreateFromMemory2Delegate>("openmpt_module_create_from_memory2");
        _destroy = Get<DestroyDelegate>("openmpt_module_destroy");
        _setRenderParam = Get<SetRenderParamDelegate>("openmpt_module_set_render_param");
        _setRepeatCount = Get<SetRepeatCountDelegate>("openmpt_module_set_repeat_count");
        _ctlSetText = Get<CtlSetTextDelegate>("openmpt_module_ctl_set_text");
        _ctlSetInteger = Get<CtlSetIntegerDelegate>("openmpt_module_ctl_set_integer");
        _readFloatStereo = Get<ReadFloatStereoDelegate>("openmpt_module_read_interleaved_float_stereo");
        _readInt16Stereo = Get<ReadInt16StereoDelegate>("openmpt_module_read_interleaved_stereo");
        _getDurationSeconds = Get<GetDurationDelegate>("openmpt_module_get_duration_seconds");
        _getPositionSeconds = Get<GetPositionDelegate>("openmpt_module_get_position_seconds");
        _setPositionSeconds = Get<SetPositionDelegate>("openmpt_module_set_position_seconds");
        _getCurrentOrder = Get<GetIntDelegate>("openmpt_module_get_current_order");
        _getCurrentPattern = Get<GetIntDelegate>("openmpt_module_get_current_pattern");
        _getCurrentRow = Get<GetIntDelegate>("openmpt_module_get_current_row");
        _getCurrentSpeed = Get<GetIntDelegate>("openmpt_module_get_current_speed");
        _getCurrentTempo2 = Get<GetDoubleDelegate>("openmpt_module_get_current_tempo2");
        _getNumChannels = Get<GetIntDelegate>("openmpt_module_get_num_channels");
        _getNumOrders = Get<GetIntDelegate>("openmpt_module_get_num_orders");
        _getNumPatterns = Get<GetIntDelegate>("openmpt_module_get_num_patterns");
        _getNumSamples = Get<GetIntDelegate>("openmpt_module_get_num_samples");
        _getNumInstruments = Get<GetIntDelegate>("openmpt_module_get_num_instruments");
        _getNumSubsongs = Get<GetIntDelegate>("openmpt_module_get_num_subsongs");
        _getPatternNumRows = Get<GetPatternRowsDelegate>("openmpt_module_get_pattern_num_rows");
        _getPatternRowChannelCommand = Get<GetPatternCellDelegate>("openmpt_module_get_pattern_row_channel_command");
        _getOrderPattern = Get<GetOrderPatternDelegate>("openmpt_module_get_order_pattern");
        _getChannelVuLeft = Get<GetFloatChannelDelegate>("openmpt_module_get_current_channel_vu_left");
        _getChannelVuRight = Get<GetFloatChannelDelegate>("openmpt_module_get_current_channel_vu_right");
        _getMetadata = Get<GetMetadataDelegate>("openmpt_module_get_metadata");
        _freeString = Get<FreeStringDelegate>("openmpt_free_string");
    }

    public static NativeLibOpenMPT Load(string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("libopenmpt native build not found", fullPath);

        string dir = Path.GetDirectoryName(fullPath) ?? ".";
        string[] dependencies =
        {
            "openmpt-minimp3.dll",
            "openmpt-miniz.dll",
            "openmpt-stb_vorbis.dll",
        };
        foreach (string dependency in dependencies)
        {
            string dependencyPath = Path.Combine(dir, dependency);
            if (File.Exists(dependencyPath))
                NativeLibrary.Load(dependencyPath);
        }

        return new NativeLibOpenMPT(NativeLibrary.Load(fullPath));
    }

    private T Get<T>(string name) where T : Delegate
    {
        IntPtr address = NativeLibrary.GetExport(_library, name);
        return Marshal.GetDelegateForFunctionPointer<T>(address);
    }

    public ModuleHandle Create(byte[] fileData)
    {
        if (fileData == null)
            throw new ArgumentNullException(nameof(fileData));

        IntPtr data = Marshal.AllocHGlobal(fileData.Length);
        try
        {
            Marshal.Copy(fileData, 0, data, fileData.Length);
            IntPtr module = _createFromMemory2(
                data,
                (nuint)fileData.Length,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero,
                out int error,
                out IntPtr errorMessage,
                IntPtr.Zero);

            if (module == IntPtr.Zero)
            {
                string message = errorMessage != IntPtr.Zero
                    ? (Marshal.PtrToStringUTF8(errorMessage) ?? string.Empty)
                    : "error " + error;
                if (errorMessage != IntPtr.Zero)
                    _freeString(errorMessage);
                throw new InvalidOperationException("libopenmpt failed to load module: " + message);
            }

            return new ModuleHandle(this, module);
        }
        finally
        {
            Marshal.FreeHGlobal(data);
        }
    }

    internal void Destroy(IntPtr module) => _destroy(module);

    internal bool SetRenderParam(IntPtr module, int param, int value) => _setRenderParam(module, param, value) != 0;
    internal bool SetRepeatCount(IntPtr module, int repeatCount) => _setRepeatCount(module, repeatCount) != 0;
    internal bool CtlSetText(IntPtr module, string ctl, string value) => _ctlSetText(module, ctl, value) != 0;
    internal bool CtlSetInteger(IntPtr module, string ctl, long value) => _ctlSetInteger(module, ctl, value) != 0;

    internal int ReadFloatStereo(IntPtr module, int sampleRate, int frames, IntPtr buffer) =>
        checked((int)_readFloatStereo(module, sampleRate, (nuint)frames, buffer));

    internal int ReadInt16Stereo(IntPtr module, int sampleRate, int frames, IntPtr buffer) =>
        checked((int)_readInt16Stereo(module, sampleRate, (nuint)frames, buffer));

    internal double GetDurationSeconds(IntPtr module) => _getDurationSeconds(module);
    internal double GetPositionSeconds(IntPtr module) => _getPositionSeconds(module);
    internal double SetPositionSeconds(IntPtr module, double seconds) => _setPositionSeconds(module, seconds);
    internal int GetCurrentOrder(IntPtr module) => _getCurrentOrder(module);
    internal int GetCurrentPattern(IntPtr module) => _getCurrentPattern(module);
    internal int GetCurrentRow(IntPtr module) => _getCurrentRow(module);
    internal int GetCurrentSpeed(IntPtr module) => _getCurrentSpeed(module);
    internal double GetCurrentTempo2(IntPtr module) => _getCurrentTempo2(module);
    internal int GetNumChannels(IntPtr module) => _getNumChannels(module);
    internal int GetNumOrders(IntPtr module) => _getNumOrders(module);
    internal int GetNumPatterns(IntPtr module) => _getNumPatterns(module);
    internal int GetNumSamples(IntPtr module) => _getNumSamples(module);
    internal int GetNumInstruments(IntPtr module) => _getNumInstruments(module);
    internal int GetNumSubsongs(IntPtr module) => _getNumSubsongs(module);
    internal int GetPatternNumRows(IntPtr module, int pattern) => _getPatternNumRows(module, pattern);
    internal byte GetPatternRowChannelCommand(IntPtr module, int pattern, int row, int channel, int command) =>
        _getPatternRowChannelCommand(module, pattern, row, channel, command);
    internal int GetOrderPattern(IntPtr module, int order) => _getOrderPattern(module, order);
    internal float GetChannelVuLeft(IntPtr module, int channel) => _getChannelVuLeft(module, channel);
    internal float GetChannelVuRight(IntPtr module, int channel) => _getChannelVuRight(module, channel);

    internal string? GetMetadata(IntPtr module, string key)
    {
        IntPtr value = _getMetadata(module, key);
        if (value == IntPtr.Zero)
            return null;
        try
        {
            return Marshal.PtrToStringUTF8(value);
        }
        finally
        {
            _freeString(value);
        }
    }

    public void Dispose()
    {
        NativeLibrary.Free(_library);
    }

    internal sealed class ModuleHandle : IDisposable
    {
        private readonly NativeLibOpenMPT _api;
        private IntPtr _module;
        private bool _disposed;

        public ModuleHandle(NativeLibOpenMPT api, IntPtr module)
        {
            _api = api;
            _module = module;
            _api.CtlSetText(_module, "play.at_end", "stop");
            _api.SetRepeatCount(_module, 0);
        }

        public IntPtr Handle => _module;

        public bool SetRenderParam(int param, int value) => _api.SetRenderParam(_module, param, value);

        public bool SetDither(int mode) => _api.CtlSetInteger(_module, "dither", mode);

        public int ReadInt16Stereo(int sampleRate, int frames, short[] buffer)
        {
            if (buffer.Length < frames * 2)
                throw new ArgumentException("buffer too small", nameof(buffer));
            unsafe
            {
                fixed (short* pointer = buffer)
                {
                    return _api.ReadInt16Stereo(_module, sampleRate, frames, (IntPtr)pointer);
                }
            }
        }

        public int ReadFloatStereo(int sampleRate, int frames, float[] buffer)
        {
            if (buffer.Length < frames * 2)
                throw new ArgumentException("buffer too small", nameof(buffer));
            unsafe
            {
                fixed (float* pointer = buffer)
                {
                    return _api.ReadFloatStereo(_module, sampleRate, frames, (IntPtr)pointer);
                }
            }
        }

        public double DurationSeconds => _api.GetDurationSeconds(_module);
        public double PositionSeconds => _api.GetPositionSeconds(_module);
        public double SetPositionSeconds(double seconds) => _api.SetPositionSeconds(_module, seconds);
        public int CurrentOrder => _api.GetCurrentOrder(_module);
        public int CurrentPattern => _api.GetCurrentPattern(_module);
        public int CurrentRow => _api.GetCurrentRow(_module);
        public int CurrentSpeed => _api.GetCurrentSpeed(_module);
        public double CurrentTempo2 => _api.GetCurrentTempo2(_module);
        public int NumChannels => _api.GetNumChannels(_module);
        public int NumOrders => _api.GetNumOrders(_module);
        public int NumPatterns => _api.GetNumPatterns(_module);
        public int NumSamples => _api.GetNumSamples(_module);
        public int NumInstruments => _api.GetNumInstruments(_module);
        public int NumSubsongs => _api.GetNumSubsongs(_module);
        public int GetPatternNumRows(int pattern) => _api.GetPatternNumRows(_module, pattern);
        public byte GetPatternCell(int pattern, int row, int channel, int command) =>
            _api.GetPatternRowChannelCommand(_module, pattern, row, channel, command);
        public int GetOrderPattern(int order) => _api.GetOrderPattern(_module, order);
        public float ChannelVuLeft(int channel) => _api.GetChannelVuLeft(_module, channel);
        public float ChannelVuRight(int channel) => _api.GetChannelVuRight(_module, channel);
        public string? Metadata(string key) => _api.GetMetadata(_module, key);

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_module != IntPtr.Zero)
            {
                _api.Destroy(_module);
                _module = IntPtr.Zero;
            }
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr CreateFromMemory2Delegate(
        IntPtr fileData,
        nuint fileSize,
        IntPtr logFunc,
        IntPtr logUser,
        IntPtr errorFunc,
        IntPtr errorUser,
        out int error,
        out IntPtr errorMessage,
        IntPtr initialCtls);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DestroyDelegate(IntPtr module);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetRenderParamDelegate(IntPtr module, int param, int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetRepeatCountDelegate(IntPtr module, int repeatCount);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CtlSetTextDelegate(IntPtr module, string ctl, string value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CtlSetIntegerDelegate(IntPtr module, string ctl, long value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nuint ReadFloatStereoDelegate(IntPtr module, int sampleRate, nuint count, IntPtr interleavedStereo);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nuint ReadInt16StereoDelegate(IntPtr module, int sampleRate, nuint count, IntPtr interleavedStereo);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate double GetDurationDelegate(IntPtr module);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate double GetPositionDelegate(IntPtr module);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate double SetPositionDelegate(IntPtr module, double seconds);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetIntDelegate(IntPtr module);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate double GetDoubleDelegate(IntPtr module);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate float GetFloatChannelDelegate(IntPtr module, int channel);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetPatternRowsDelegate(IntPtr module, int pattern);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte GetPatternCellDelegate(IntPtr module, int pattern, int row, int channel, int command);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetOrderPatternDelegate(IntPtr module, int order);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GetMetadataDelegate(IntPtr module, string key);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void FreeStringDelegate(IntPtr value);
}
