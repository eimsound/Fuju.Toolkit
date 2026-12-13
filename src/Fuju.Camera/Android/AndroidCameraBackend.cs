using System.Runtime.InteropServices;

namespace Fuju.Camera.Android;

/// <summary>
/// The cameras of Android through the NDK's Camera2: the camera manager lists them and follows them coming and going,
/// and an image reader receives YUV 4:2:0 images whose hardware buffers the window draws as video textures, with no
/// copy. The permission and the activities' lifecycle come from the Android bindings (<see cref="AndroidPermission"/>,
/// <see cref="AndroidActivities"/>).
/// </summary>
internal sealed unsafe class AndroidCameraBackend : ICameraBackend
{
    private readonly nint _manager;
    private Ndk.AvailabilityCallbacks* _availability;

    private AndroidCameraBackend(nint manager) => _manager = manager;

    /// <summary>The backend, or <see langword="null"/> where the NDK's camera libraries are missing.</summary>
    public static ICameraBackend? Create()
    {
        if (!Ndk.Load())
            return null;
        nint manager = Ndk.ACameraManager_create();
        if (manager == 0)
            return null;
        AndroidActivities.Start();
        return new AndroidCameraBackend(manager);
    }

    public nint Manager => _manager;

    public CameraPermission Permission => AndroidPermission.Current;

    public Task<CameraPermission> RequestPermissionAsync() => AndroidPermission.RequestAsync();

    public void Watch(Action changed)
    {
        AndroidActivities.Changed = changed;
        _availability = (Ndk.AvailabilityCallbacks*)NativeMemory.Alloc((nuint)sizeof(Ndk.AvailabilityCallbacks));
        _availability->Context = GCHandle.ToIntPtr(GCHandle.Alloc(changed)); // Kept for the life of the process.
        _availability->OnAvailable = &OnAvailabilityChanged;
        _availability->OnUnavailable = &OnAvailabilityChanged;
        Ndk.ACameraManager_registerAvailabilityCallback(_manager, _availability);
    }

    /// <summary>A camera came or went, or another application opened or closed one.</summary>
    [UnmanagedCallersOnly]
    private static void OnAvailabilityChanged(nint context, byte* cameraId)
    {
        try
        {
            if (GCHandle.FromIntPtr(context).Target is Action changed)
                changed();
        }
        catch (Exception)
        {
            // Nothing may unwind into the camera service's thread.
        }
    }

    public CameraDevice[] ListDevices()
    {
        Ndk.IdList* ids = null;
        if (Ndk.ACameraManager_getCameraIdList(_manager, &ids) != Ndk.Ok || ids == null)
            return [];
        try
        {
            var list = new List<CameraDevice>(ids->Count);
            for (int i = 0; i < ids->Count; i++)
            {
                if (Describe(ids->Ids[i]) is { } device)
                    list.Add(device);
            }

            return [.. list];
        }
        finally
        {
            Ndk.ACameraManager_deleteCameraIdList(ids);
        }
    }

    private CameraDevice? Describe(byte* idBytes)
    {
        nint metadata = 0;
        if (Ndk.ACameraManager_getCameraCharacteristics(_manager, idBytes, &metadata) != Ndk.Ok || metadata == 0)
            return null;
        try
        {
            string id = Marshal.PtrToStringUTF8((nint)idBytes) ?? "";
            Ndk.MetadataEntry facing = Ndk.Entry(metadata, Ndk.TagLensFacing);
            CameraPosition position = facing.Count == 0 ? CameraPosition.Unknown : *(byte*)facing.Data switch
            {
                Ndk.LensFacingFront => CameraPosition.Front,
                Ndk.LensFacingBack => CameraPosition.Back,
                Ndk.LensFacingExternal => CameraPosition.External,
                _ => CameraPosition.Unknown,
            };

            // The sensor's orientation: how far its images are turned clockwise from the device in its natural
            // orientation. The frames keep it; turning them is the drawing's.
            Ndk.MetadataEntry orientation = Ndk.Entry(metadata, Ndk.TagSensorOrientation);
            int rotation = orientation.Count == 0 ? 0 : ((*(int*)orientation.Data % 360) + 360) % 360;

            string name = position switch
            {
                CameraPosition.Front => $"Front camera ({id})",
                CameraPosition.Back => $"Back camera ({id})",
                CameraPosition.External => $"External camera ({id})",
                _ => $"Camera {id}",
            };
            return new CameraDevice(id, name, position, rotation, Formats(metadata));
        }
        finally
        {
            Ndk.ACameraMetadata_free(metadata);
        }
    }

    /// <summary>
    /// The YUV 4:2:0 output sizes, each with every auto-exposure frame rate range the size can reach (its minimum
    /// frame duration bounds it).
    /// </summary>
    private static CameraFormat[] Formats(nint metadata)
    {
        Ndk.MetadataEntry configurations = Ndk.Entry(metadata, Ndk.TagScalerAvailableStreamConfigurations);
        Ndk.MetadataEntry durations = Ndk.Entry(metadata, Ndk.TagScalerAvailableMinFrameDurations);
        Ndk.MetadataEntry ranges = Ndk.Entry(metadata, Ndk.TagControlAeAvailableTargetFpsRanges);
        var list = new List<CameraFormat>();
        int* config = (int*)configurations.Data;
        int* range = (int*)ranges.Data;
        int rangeCount = (int)ranges.Count / 2;
        for (int i = 0; i + 3 < configurations.Count; i += 4)
        {
            if (config[i] != Ndk.ImageFormatYuv420 || config[i + 3] != Ndk.StreamConfigurationOutput) // Outputs only.
                continue;
            int width = config[i + 1], height = config[i + 2];
            double sizeMax = MaxRate(durations, width, height);
            int added = 0;
            double lowest = double.MaxValue;
            for (int r = 0; r < rangeCount; r++)
            {
                lowest = Math.Min(lowest, range[(r * 2)]);
                if (range[(r * 2) + 1] > sizeMax + 0.5)
                    continue;
                list.Add(new CameraFormat(width, height, range[r * 2], range[(r * 2) + 1], CameraPixelFormat.Yuv420));
                added++;
            }

            if (added == 0)
            {
                double max = double.IsFinite(sizeMax) ? sizeMax : 30;
                list.Add(new CameraFormat(width, height, Math.Min(lowest == double.MaxValue ? max : lowest, max), max, CameraPixelFormat.Yuv420));
            }
        }

        return [.. list];
    }

    private static double MaxRate(Ndk.MetadataEntry durations, int width, int height)
    {
        long* duration = (long*)durations.Data;
        for (int i = 0; i + 3 < durations.Count; i += 4)
        {
            if (duration[i] == Ndk.ImageFormatYuv420 && duration[i + 1] == width && duration[i + 2] == height && duration[i + 3] > 0)
                return 1e9 / duration[i + 3];
        }

        return double.PositiveInfinity;
    }

    /// <summary>Every format is the camera's own YUV 4:2:0, drawn from its hardware buffer.</summary>
    public int PixelFormatCost(CameraPixelFormat format) => format == CameraPixelFormat.Yuv420 ? 0 : -1;

    public IDisposable Open(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener) =>
        new AndroidCaptureStream(this, device, format, mailbox, listener);
}
