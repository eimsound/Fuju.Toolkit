using System.Runtime.InteropServices;

namespace Fuju.Camera.Apple;

/// <summary>
/// The cameras of macOS and iOS through AVFoundation: <c>AVCaptureDeviceDiscoverySession</c> lists them,
/// <c>AVCaptureDevice</c> asks for permission and its notifications follow hot-plug, and a capture session with a video
/// data output delivers IOSurface-backed NV12 pixel buffers ('420v' or '420f'), which the window draws as they are (an external texture
/// over the IOSurface): no copy.
/// </summary>
internal sealed unsafe class AppleCameraBackend : ICameraBackend, ICameraPermission
{
    private static class Sel
    {
        public static readonly nint DiscoverySession = ObjC.Sel("discoverySessionWithDeviceTypes:mediaType:position:"u8);
        public static readonly nint Devices = ObjC.Sel("devices"u8);
        public static readonly nint DefaultDevice = ObjC.Sel("defaultDeviceWithMediaType:"u8);
        public static readonly nint UniqueId = ObjC.Sel("uniqueID"u8);
        public static readonly nint LocalizedName = ObjC.Sel("localizedName"u8);
        public static readonly nint Position = ObjC.Sel("position"u8);
        public static readonly nint DeviceType = ObjC.Sel("deviceType"u8);
        public static readonly nint Formats = ObjC.Sel("formats"u8);
        public static readonly nint FormatDescription = ObjC.Sel("formatDescription"u8);
        public static readonly nint FrameRateRanges = ObjC.Sel("videoSupportedFrameRateRanges"u8);
        public static readonly nint MinFrameRate = ObjC.Sel("minFrameRate"u8);
        public static readonly nint MaxFrameRate = ObjC.Sel("maxFrameRate"u8);
        public static readonly nint AuthorizationStatus = ObjC.Sel("authorizationStatusForMediaType:"u8);
        public static readonly nint RequestAccess = ObjC.Sel("requestAccessForMediaType:completionHandler:"u8);
        public static readonly nint DefaultCenter = ObjC.Sel("defaultCenter"u8);
        public static readonly nint AddObserver = ObjC.Sel("addObserverForName:object:queue:usingBlock:"u8);
        public static readonly nint ArrayWithObjectsCount = ObjC.Sel("arrayWithObjects:count:"u8);
        public static readonly nint MainBundle = ObjC.Sel("mainBundle"u8);
        public static readonly nint ObjectForInfoDictionaryKey = ObjC.Sel("objectForInfoDictionaryKey:"u8);
    }

    private readonly nint _mediaTypeVideo;
    private readonly nint _deviceTypes;
    private readonly nint _external;
    private readonly nint _externalUnknown;
    private readonly nint _continuity;

    private AppleCameraBackend(nint mediaTypeVideo, nint deviceTypes, nint external, nint externalUnknown, nint continuity)
    {
        _mediaTypeVideo = mediaTypeVideo;
        _deviceTypes = deviceTypes;
        _external = external;
        _externalUnknown = externalUnknown;
        _continuity = continuity;
    }

    /// <summary>The backend, or <see langword="null"/> where AVFoundation or its capture classes are missing.</summary>
    public static AppleCameraBackend? Create()
    {
        if (!ObjC.Load(AppleLibraries.AVFoundation) || ObjC.Class("AVCaptureDeviceDiscoverySession"u8) == 0)
            return null;
        nint video = ObjC.PointerSymbol("AVMediaTypeVideo"u8);
        if (video == 0)
            return null;

        // Every kind of camera this system names: the names a newer system adds are probed, not assumed.
        nint external = ObjC.PointerSymbol("AVCaptureDeviceTypeExternal"u8);
        nint externalUnknown = ObjC.PointerSymbol("AVCaptureDeviceTypeExternalUnknown"u8);
        nint continuity = ObjC.PointerSymbol("AVCaptureDeviceTypeContinuityCamera"u8);
        Span<nint> types = stackalloc nint[8];
        int count = 0;
        Add(types, ref count, ObjC.PointerSymbol("AVCaptureDeviceTypeBuiltInWideAngleCamera"u8));
        Add(types, ref count, ObjC.PointerSymbol("AVCaptureDeviceTypeBuiltInUltraWideCamera"u8));
        Add(types, ref count, ObjC.PointerSymbol("AVCaptureDeviceTypeBuiltInTelephotoCamera"u8));
        Add(types, ref count, ObjC.PointerSymbol("AVCaptureDeviceTypeBuiltInTrueDepthCamera"u8));
        Add(types, ref count, external != 0 ? external : externalUnknown);
        Add(types, ref count, continuity);
        Add(types, ref count, ObjC.PointerSymbol("AVCaptureDeviceTypeDeskViewCamera"u8));
        if (count == 0)
            return null;

        nint array;
        fixed (nint* items = types)
            array = Msg.Id(ObjC.Class("NSArray"u8), Sel.ArrayWithObjectsCount, (nint)items, (nuint)count);
        return new AppleCameraBackend(video, ObjC.objc_retain(array), external, externalUnknown, continuity);

        static void Add(Span<nint> types, ref int count, nint type)
        {
            if (type != 0)
                types[count++] = type;
        }
    }

    public nint MediaTypeVideo => _mediaTypeVideo;

    /// <summary>
    /// Whether the application's Info.plist says why it uses the camera (<c>NSCameraUsageDescription</c>). Without it the
    /// system ends the process the moment it asks for the camera, so the backend never asks: a permission the user has
    /// not been asked for reads as denied, and one the system already has (a program run from a terminal the user let
    /// use the camera) as it is.
    /// </summary>
    public bool HasUsageDescription { get; } = ReadUsageDescription();

    private static bool ReadUsageDescription()
    {
        using var pool = ObjC.Pool();
        nint bundle = Msg.Id(ObjC.Class("NSBundle"u8), Sel.MainBundle);
        return bundle != 0 && Msg.Id(bundle, Sel.ObjectForInfoDictionaryKey, ObjC.String("NSCameraUsageDescription")) != 0;
    }

    // macOS; iOS' platform has the application's page of Settings.
    private static readonly Uri s_settings = new("x-apple.systempreferences:com.apple.preference.security?Privacy_Camera");

    public PermissionSource? PermissionSource => _source ??= new CameraPermissionSource(this, s_settings);

    private PermissionSource? _source;

    public PermissionStatus Query()
    {
        long status = Msg.Long(ObjC.Class("AVCaptureDevice"u8), Sel.AuthorizationStatus, _mediaTypeVideo);
        return status switch
        {
            AVError.AuthorizationAuthorized => PermissionStatus.Granted,
            // Asking without a usage description would end the process.
            AVError.AuthorizationNotDetermined => HasUsageDescription ? PermissionStatus.NotDetermined : PermissionStatus.Denied,
            AVError.AuthorizationRestricted => PermissionStatus.Restricted,
            _ => PermissionStatus.Denied,
        };
    }

    public Task<PermissionStatus> RequestAsync()
    {
        if (Query() != PermissionStatus.NotDetermined)
            return Task.FromResult(Query());
        var answer = new TaskCompletionSource<PermissionStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        nint block = Blocks.WithBoolean(granted => answer.TrySetResult(granted ? PermissionStatus.Granted : PermissionStatus.Denied));
        Msg.Void(ObjC.Class("AVCaptureDevice"u8), Sel.RequestAccess, _mediaTypeVideo, block);
        Blocks.Release(block);
        return answer.Task;
    }

    public void Watch(Action changed)
    {
        using var pool = ObjC.Pool();
        nint center = Msg.Id(ObjC.Class("NSNotificationCenter"u8), Sel.DefaultCenter);
        nint block = Blocks.WithObject(_ => changed());
        foreach (nint name in (ReadOnlySpan<nint>)[
            ObjC.PointerSymbol("AVCaptureDeviceWasConnectedNotification"u8),
            ObjC.PointerSymbol("AVCaptureDeviceWasDisconnectedNotification"u8)])
        {
            if (name != 0)
                ObjC.objc_retain(Msg.Id(center, Sel.AddObserver, name, 0, 0, block)); // Kept for the life of the process.
        }

        Blocks.Release(block);
    }

    public CameraDevice[] ListDevices()
    {
        using var pool = ObjC.Pool();
        nint session = Msg.IdLong(ObjC.Class("AVCaptureDeviceDiscoverySession"u8), Sel.DiscoverySession, _deviceTypes, _mediaTypeVideo, 0);
        nint devices = session == 0 ? 0 : Msg.Id(session, Sel.Devices);
        int count = devices == 0 ? 0 : (int)Msg.UInt(devices, Sels.Count);
        nint preferred = Msg.Id(ObjC.Class("AVCaptureDevice"u8), Sel.DefaultDevice, _mediaTypeVideo);
        var list = new List<CameraDevice>(count);
        for (int i = 0; i < count; i++)
        {
            nint device = Msg.IdIndex(devices, Sels.ObjectAtIndex, (nuint)i);
            CameraDevice camera = Describe(device);
            if (preferred != 0 && Msg.Bool(device, Sels.IsEqual, preferred) != 0)
                list.Insert(0, camera);
            else
                list.Add(camera);
        }

        return [.. list];
    }

    private CameraDevice Describe(nint device)
    {
        string id = ObjC.ToManaged(Msg.Id(device, Sel.UniqueId));
        string name = ObjC.ToManaged(Msg.Id(device, Sel.LocalizedName));
        nint type = Msg.Id(device, Sel.DeviceType);
        CameraPosition position;
        if (type != 0 && (Same(type, _external) || Same(type, _externalUnknown) || Same(type, _continuity)))
            position = CameraPosition.External;
        else
        {
            position = Msg.Long(device, Sel.Position) switch
            {
                AVError.PositionBack => CameraPosition.Back,
                AVError.PositionFront => CameraPosition.Front,
                _ => OperatingSystem.IsMacOS() ? CameraPosition.Front : CameraPosition.Unknown, // A Mac's built-in camera faces its user.
            };
        }

        // iOS sensors deliver landscape frames, to be turned a quarter clockwise for a portrait phone. Mac cameras are upright.
        int rotation = OperatingSystem.IsIOS() && position != CameraPosition.External ? 90 : 0;
        return new CameraDevice(id, name, position, rotation, Formats(device));
    }

    private static bool Same(nint a, nint b) => b != 0 && Msg.Bool(a, Sels.IsEqual, b) != 0;

    private static CameraFormat[] Formats(nint device)
    {
        nint formats = Msg.Id(device, Sel.Formats);
        int count = formats == 0 ? 0 : (int)Msg.UInt(formats, Sels.Count);
        var list = new List<CameraFormat>(count);
        for (int i = 0; i < count; i++)
        {
            nint format = Msg.IdIndex(formats, Sels.ObjectAtIndex, (nuint)i);
            CMVideoDimensions size = CoreMedia.CMVideoFormatDescriptionGetDimensions(Msg.Id(format, Sel.FormatDescription));
            nint ranges = Msg.Id(format, Sel.FrameRateRanges);
            int rangeCount = ranges == 0 ? 0 : (int)Msg.UInt(ranges, Sels.Count);
            for (int r = 0; r < rangeCount; r++)
            {
                nint range = Msg.IdIndex(ranges, Sels.ObjectAtIndex, (nuint)r);
                list.Add(new CameraFormat(size.Width, size.Height, Msg.Double(range, Sel.MinFrameRate), Msg.Double(range, Sel.MaxFrameRate)));
            }
        }

        return [.. list];
    }

    /// <summary>AVFoundation converts whatever the camera delivers into the biplanar 4:2:0 format asked for: every format costs the same.</summary>
    public int PixelFormatCost(CameraPixelFormat format) => 0;

    public IDisposable Open(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener) =>
        new AppleCaptureStream(this, device, format, frameRate, mailbox, listener);
}
