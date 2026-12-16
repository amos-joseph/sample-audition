using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace SampleAudition.Desktop.Audio.Mac;

/// <summary>
/// The small slice of Apple's AudioToolbox and CoreFoundation C APIs the macOS backend needs:
/// ExtAudioFile for decoding, and the default-output Audio Unit for playback.
/// </summary>
[SupportedOSPlatform("macos")]
internal static unsafe partial class CoreAudioInterop
{
    private const string AudioToolbox = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    // ---------------------------------------------------------------- Structs

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioStreamBasicDescription
    {
        public double SampleRate;
        public uint FormatId;
        public uint FormatFlags;
        public uint BytesPerPacket;
        public uint FramesPerPacket;
        public uint BytesPerFrame;
        public uint ChannelsPerFrame;
        public uint BitsPerChannel;
        public uint Reserved;

        /// <summary>Interleaved native-endian 32-bit float PCM.</summary>
        public static AudioStreamBasicDescription Float32(double sampleRate, int channels) => new()
        {
            SampleRate = sampleRate,
            FormatId = FormatLinearPcm,
            FormatFlags = FormatFlagsNativeFloatPacked,
            BytesPerPacket = (uint)(sizeof(float) * channels),
            FramesPerPacket = 1,
            BytesPerFrame = (uint)(sizeof(float) * channels),
            ChannelsPerFrame = (uint)channels,
            BitsPerChannel = 32,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioBuffer
    {
        public uint NumberChannels;
        public uint DataByteSize;
        public void* Data;
    }

    /// <summary>An AudioBufferList with room for one buffer, which is all interleaved audio needs.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AudioBufferList
    {
        public uint NumberBuffers;
        public AudioBuffer Buffer0;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioComponentDescription
    {
        public uint ComponentType;
        public uint ComponentSubType;
        public uint ComponentManufacturer;
        public uint ComponentFlags;
        public uint ComponentFlagsMask;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AURenderCallbackStruct
    {
        public delegate* unmanaged<void*, uint*, void*, uint, uint, AudioBufferList*, int> InputProc;
        public void* InputProcRefCon;
    }

    // ---------------------------------------------------------------- Constants

    public static readonly uint FormatLinearPcm = FourCC("lpcm");
    public const uint FormatFlagIsFloat = 1;
    public const uint FormatFlagIsPacked = 8;
    public const uint FormatFlagsNativeFloatPacked = FormatFlagIsFloat | FormatFlagIsPacked;

    public static readonly uint ExtAudioFileProperty_FileDataFormat = FourCC("ffmt");
    public static readonly uint ExtAudioFileProperty_ClientDataFormat = FourCC("cfmt");
    public static readonly uint ExtAudioFileProperty_FileLengthFrames = FourCC("#frm");

    public static readonly uint AudioUnitType_Output = FourCC("auou");
    /// <summary>Plays on the system default output device and follows it when the user changes it.</summary>
    public static readonly uint AudioUnitSubType_DefaultOutput = FourCC("def ");
    public static readonly uint AudioUnitManufacturer_Apple = FourCC("appl");

    public const uint AudioUnitProperty_StreamFormat = 8;
    public const uint AudioUnitProperty_SetRenderCallback = 23;
    public const uint AudioUnitScope_Input = 1;

    /// <summary>Set in a render callback's action flags when the buffer is all silence.</summary>
    public const uint AudioUnitRenderAction_OutputIsSilence = 1 << 4;

    // ---------------------------------------------------------------- CoreFoundation

    [LibraryImport(CoreFoundation)]
    private static partial IntPtr CFURLCreateFromFileSystemRepresentation(
        IntPtr allocator, byte* buffer, nint bufLen, [MarshalAs(UnmanagedType.U1)] bool isDirectory);

    [LibraryImport(CoreFoundation)]
    public static partial void CFRelease(IntPtr cf);

    /// <summary>A CFURLRef for a file path. The caller must CFRelease it.</summary>
    public static IntPtr CreateFileUrl(string path)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(path);
        fixed (byte* p = utf8)
        {
            IntPtr url = CFURLCreateFromFileSystemRepresentation(IntPtr.Zero, p, utf8.Length, false);
            if (url == IntPtr.Zero) throw new IOException($"Invalid path: {path}");
            return url;
        }
    }

    // ---------------------------------------------------------------- ExtAudioFile

    [LibraryImport(AudioToolbox)]
    public static partial int ExtAudioFileOpenURL(IntPtr url, out IntPtr file);

    [LibraryImport(AudioToolbox)]
    public static partial int ExtAudioFileGetProperty(IntPtr file, uint propertyId, ref uint size, void* data);

    [LibraryImport(AudioToolbox)]
    public static partial int ExtAudioFileSetProperty(IntPtr file, uint propertyId, uint size, void* data);

    [LibraryImport(AudioToolbox)]
    public static partial int ExtAudioFileRead(IntPtr file, ref uint frames, AudioBufferList* data);

    [LibraryImport(AudioToolbox)]
    public static partial int ExtAudioFileSeek(IntPtr file, long frameOffset);

    [LibraryImport(AudioToolbox)]
    public static partial int ExtAudioFileTell(IntPtr file, out long frameOffset);

    [LibraryImport(AudioToolbox)]
    public static partial int ExtAudioFileDispose(IntPtr file);

    // ---------------------------------------------------------------- Audio Units

    [LibraryImport(AudioToolbox)]
    public static partial IntPtr AudioComponentFindNext(IntPtr component, AudioComponentDescription* description);

    [LibraryImport(AudioToolbox)]
    public static partial int AudioComponentInstanceNew(IntPtr component, out IntPtr instance);

    [LibraryImport(AudioToolbox)]
    public static partial int AudioComponentInstanceDispose(IntPtr instance);

    [LibraryImport(AudioToolbox)]
    public static partial int AudioUnitSetProperty(IntPtr unit, uint propertyId, uint scope, uint element, void* data, uint size);

    [LibraryImport(AudioToolbox)]
    public static partial int AudioUnitInitialize(IntPtr unit);

    [LibraryImport(AudioToolbox)]
    public static partial int AudioUnitUninitialize(IntPtr unit);

    [LibraryImport(AudioToolbox)]
    public static partial int AudioOutputUnitStart(IntPtr unit);

    [LibraryImport(AudioToolbox)]
    public static partial int AudioOutputUnitStop(IntPtr unit);

    // ---------------------------------------------------------------- Errors

    /// <summary>Throws when an OSStatus isn't noErr.</summary>
    public static void Check(int status, string operation)
    {
        if (status != 0) throw new CoreAudioException(status, operation);
    }

    public static uint FourCC(string code) =>
        (uint)code[0] << 24 | (uint)code[1] << 16 | (uint)code[2] << 8 | code[3];
}

/// <summary>A failed Core Audio call, with the OSStatus turned into something readable.</summary>
internal sealed class CoreAudioException(int status, string operation)
    : IOException($"{Describe(status)} ({operation} failed: {FormatStatus(status)})")
{
    public int Status { get; } = status;

    private static string Describe(int status) => FormatStatus(status) switch
    {
        "typ?" => "Unsupported file type",
        "fmt?" => "Unsupported audio format",
        "dta?" or "!dat" => "The file is damaged or isn't valid audio",
        "pty?" or "!pkd" => "The file is damaged or isn't valid audio",
        "!wht" or "wht?" => "Unrecognised audio file",
        "perm" or "-54" => "Access denied",
        "-43" => "The file no longer exists",
        "-50" => "Invalid parameter",
        _ => "Core Audio error",
    };

    /// <summary>OSStatus codes are often four printable characters ('typ?'); otherwise show the number.</summary>
    private static string FormatStatus(int status)
    {
        Span<char> chars = [(char)((status >> 24) & 0xFF), (char)((status >> 16) & 0xFF), (char)((status >> 8) & 0xFF), (char)(status & 0xFF)];
        foreach (char c in chars)
        {
            if (c < 0x20 || c > 0x7E) return status.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return new string(chars);
    }
}
