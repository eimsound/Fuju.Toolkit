using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Fuju.Camera.Windows;

/// <summary>
/// The cameras of Windows through Media Foundation: <c>MFEnumDeviceSources</c> lists them, the configuration manager
/// follows hot-plug, and a source reader converts each camera's frames to BGRA on the GPU, which are copied on the GPU
/// into shared D3D11 textures the window draws as external textures. Windows asks no permission of a desktop
/// application in advance: access refused by the privacy settings shows when the camera is opened.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class MediaFoundationBackend : ICameraBackend
{
    private readonly Dictionary<string, CameraFormat[]> _formats = [];
    private readonly List<nint> _notifications = [];

    private MediaFoundationBackend()
    {
    }

    /// <summary>The backend, or <see langword="null"/> off Windows or where Media Foundation is missing (Windows N without its media pack).</summary>
    public static ICameraBackend? Create()
    {
        if (!OperatingSystem.IsWindows() || !Native.Load() || Native.MFStartup(WinConstants.MfVersion, WinConstants.MfStartupLite) < 0)
            return null;
        return new MediaFoundationBackend();
    }

    public CameraPermission Permission => CameraPermission.Granted;

    public Task<CameraPermission> RequestPermissionAsync() => Task.FromResult(CameraPermission.Granted);

    public void Watch(Action changed)
    {
        nint context = GCHandle.ToIntPtr(GCHandle.Alloc(changed)); // Kept for the life of the process, as the registrations are.
        foreach (Guid category in (ReadOnlySpan<Guid>)[Guids.VideoCameraInterface, Guids.CaptureInterface])
        {
            CmNotifyFilter filter = default;
            filter.Size = (uint)sizeof(CmNotifyFilter);
            filter.FilterType = WinConstants.CmNotifyFilterTypeDeviceInterface;
            filter.ClassGuid = category;
            nint registration = 0;
            if (Native.CM_Register_Notification(&filter, context, &OnDeviceChange, &registration) == 0)
                _notifications.Add(registration);
        }
    }

    [UnmanagedCallersOnly]
    private static uint OnDeviceChange(nint notification, nint context, int action, nint data, uint size)
    {
        try
        {
            if (action is WinConstants.CmNotifyActionDeviceInterfaceArrival or WinConstants.CmNotifyActionDeviceInterfaceRemoval && GCHandle.FromIntPtr(context).Target is Action changed) // Interface arrival or removal.
                changed();
        }
        catch (Exception)
        {
            // Nothing may unwind into the configuration manager's thread.
        }

        return 0;
    }

    public CameraDevice[] ListDevices()
    {
        nint attributes = 0;
        if (Native.MFCreateAttributes(&attributes, 1) < 0)
            return [];
        nint* activates = null;
        uint count = 0;
        try
        {
            Com.SetGuid(attributes, Guids.SourceType, Guids.SourceTypeVideoCapture);
            if (Native.MFEnumDeviceSources(attributes, (nint*)&activates, &count) < 0 || activates == null)
                return [];
            var devices = new List<CameraDevice>((int)count);
            for (int i = 0; i < count; i++)
            {
                string name = Com.GetString(activates[i], Guids.FriendlyName);
                string link = Com.GetString(activates[i], Guids.SymbolicLink);
                Com.Release(activates[i]);
                if (link.Length == 0)
                    continue;
                if (!_formats.TryGetValue(link, out CameraFormat[]? formats))
                {
                    formats = Probe(link);
                    if (formats.Length > 0)
                        _formats[link] = formats;
                }

                devices.Add(new CameraDevice(link, name, Position(link), 0, formats));
            }

            return [.. devices];
        }
        finally
        {
            if (activates != null)
                Native.CoTaskMemFree(activates);
            Com.Release(attributes);
        }
    }

    /// <summary>Media Foundation converts every format but compressed ones on the GPU; decoding Motion JPEG costs more.</summary>
    public int PixelFormatCost(CameraPixelFormat format) => format switch
    {
        CameraPixelFormat.Nv12 or CameraPixelFormat.Bgra => 0,
        CameraPixelFormat.Yuy2 => 1,
        CameraPixelFormat.Mjpeg => 2,
        _ => -1,
    };

    public IDisposable Open(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener) =>
        new MediaFoundationStream(device, format, frameRate, mailbox, listener);

    /// <summary>Creates the media source of a camera by its symbolic link.</summary>
    public static int CreateSource(string link, out nint source)
    {
        source = 0;
        nint attributes = 0;
        int hr = Native.MFCreateAttributes(&attributes, 2);
        if (hr < 0)
            return hr;
        try
        {
            Com.SetGuid(attributes, Guids.SourceType, Guids.SourceTypeVideoCapture);
            Com.SetString(attributes, Guids.SymbolicLink, link);
            nint created = 0;
            hr = Native.MFCreateDeviceSource(attributes, &created);
            source = hr >= 0 ? created : 0;
            return hr;
        }
        finally
        {
            Com.Release(attributes);
        }
    }

    /// <summary>A native media type as a format: size, frame rates and pixel format.</summary>
    public static bool Describe(nint type, out CameraFormat format)
    {
        format = default;
        if (Com.GetGuid(type, Guids.Subtype, out Guid subtype) < 0 || Com.GetUInt64(type, Guids.FrameSize, out ulong size) < 0)
            return false;
        double rate = Com.GetUInt64(type, Guids.FrameRate, out ulong r) >= 0 ? Rate(r) : 0;
        double min = Com.GetUInt64(type, Guids.FrameRateMin, out ulong lo) >= 0 ? Rate(lo) : rate;
        double max = Com.GetUInt64(type, Guids.FrameRateMax, out ulong hi) >= 0 ? Rate(hi) : rate;
        format = new CameraFormat((int)(size >> 32), (int)(uint)size, Math.Min(min, max), Math.Max(min, max), Guids.PixelFormat(subtype));
        return format.Width > 0 && format.Height > 0;
    }

    /// <summary>A frame rate from <c>MF_MT_FRAME_RATE</c>'s packed numerator and denominator.</summary>
    public static double Rate(ulong packed)
    {
        uint denominator = (uint)packed;
        return denominator == 0 ? 0 : (packed >> 32) / (double)denominator;
    }

    /// <summary>The formats a camera's source offers, read through a source reader without starting it.</summary>
    private static CameraFormat[] Probe(string link)
    {
        if (CreateSource(link, out nint source) < 0)
            return [];
        nint reader = 0;
        try
        {
            if (Native.MFCreateSourceReaderFromMediaSource(source, 0, &reader) < 0)
                return [];
            var formats = new List<CameraFormat>();
            for (uint i = 0; Com.ReaderGetNativeMediaType(reader, WinConstants.SourceReaderFirstVideoStream, i, out nint type) >= 0; i++)
            {
                if (Describe(type, out CameraFormat format))
                    formats.Add(format);
                Com.Release(type);
            }

            return [.. formats];
        }
        finally
        {
            Com.Release(reader);
            Com.MediaSourceShutdown(source);
            Com.Release(source);
        }
    }

    /// <summary>
    /// Where a camera sits, from the ACPI physical location (<c>_PLD</c>) of its device: a built-in camera has one, on
    /// the front or back panel; a camera without one is taken for an external camera.
    /// </summary>
    private static CameraPosition Position(string link)
    {
        const int Capacity = 512;
        byte* buffer = stackalloc byte[Capacity];
        uint type = 0, size = Capacity;
        var instanceKey = new DevPropKey { FormatId = Guids.InstanceIdKey, PropertyId = WinConstants.DevPKeyDeviceInstanceIdPid };
        fixed (char* interfaceName = link)
        {
            if (Native.CM_Get_Device_Interface_PropertyW(interfaceName, &instanceKey, &type, buffer, &size, 0) != 0)
                return CameraPosition.Unknown;
        }

        uint node = 0;
        if (Native.CM_Locate_DevNodeW(&node, (char*)buffer, 0) != 0)
            return CameraPosition.Unknown;
        var locationKey = new DevPropKey { FormatId = Guids.PhysicalLocationKey, PropertyId = WinConstants.DevPKeyDevicePhysicalDeviceLocationPid };
        size = Capacity;
        if (Native.CM_Get_DevNode_PropertyW(node, &locationKey, &type, buffer, &size, 0) != 0 || size <= WinConstants.PldPanelByte)
            return CameraPosition.External;
        return ((buffer[WinConstants.PldPanelByte] >> WinConstants.PldPanelShift) & 7) switch // The _PLD panel.
        {
            WinConstants.PldPanelFront => CameraPosition.Front,
            WinConstants.PldPanelBack => CameraPosition.Back,
            _ => CameraPosition.Unknown,
        };
    }
}
