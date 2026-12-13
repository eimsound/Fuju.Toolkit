using System.Runtime.InteropServices;

namespace Fuju.Camera.Android;

/// <summary>
/// The NDK's Camera2 (<c>libcamera2ndk.so</c>) and image reader (<c>libmediandk.so</c>), opened at run time: the
/// functions are read from the libraries once, as unmanaged function pointers.
/// </summary>
internal static unsafe class Ndk
{
    public const int Ok = 0;

    // camera_status_t
    public const int ErrorCameraDisconnected = -10002;
    public const int ErrorCameraInUse = -10010;
    public const int ErrorMaxCameraInUse = -10011;
    public const int ErrorCameraDisabled = -10012;
    public const int ErrorPermissionDenied = -10013;

    // ACameraDevice_StateCallbacks.onError
    public const int DeviceErrorCameraInUse = 1;
    public const int DeviceErrorMaxCamerasInUse = 2;
    public const int DeviceErrorCameraDisabled = 3;

    public const int TemplatePreview = 1;

    // Metadata tags: section << 16 | index (NdkCameraMetadataTags.h).
    public const uint TagControlAeTargetFpsRange = (1u << 16) + 5;
    public const uint TagControlAeAvailableTargetFpsRanges = (1u << 16) + 20;
    public const uint TagLensFacing = (8u << 16) + 5;
    public const uint TagScalerAvailableStreamConfigurations = (13u << 16) + 10;
    public const uint TagScalerAvailableMinFrameDurations = (13u << 16) + 11; // Source: NdkCameraMetadataTags.h, ACAMERA_SCALER_START + 11
    public const uint TagSensorOrientation = (14u << 16) + 14;

    public const byte LensFacingFront = 0;
    public const byte LensFacingBack = 1;
    public const byte LensFacingExternal = 2;

    public const int ImageFormatYuv420 = 0x23; // AIMAGE_FORMAT_YUV_420_888
    public const ulong UsageCpuReadRarely = 2;
    public const ulong UsageCpuReadOften = 3;
    public const ulong UsageGpuSampledImage = 1ul << 8;

    /// <summary><c>ACameraMetadata_const_entry</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MetadataEntry
    {
        public uint Tag;
        public byte Type;
        public uint Count;
        public void* Data;
    }

    /// <summary><c>ACameraIdList</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct IdList
    {
        public int Count;
        public byte** Ids;
    }

    /// <summary><c>ACameraManager_AvailabilityCallbacks</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AvailabilityCallbacks
    {
        public nint Context;
        public delegate* unmanaged<nint, byte*, void> OnAvailable;
        public delegate* unmanaged<nint, byte*, void> OnUnavailable;
    }

    /// <summary><c>ACameraDevice_StateCallbacks</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceCallbacks
    {
        public nint Context;
        public delegate* unmanaged<nint, nint, void> OnDisconnected;
        public delegate* unmanaged<nint, nint, int, void> OnError;
    }

    /// <summary><c>ACameraCaptureSession_stateCallbacks</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SessionCallbacks
    {
        public nint Context;
        public delegate* unmanaged<nint, nint, void> OnClosed;
        public delegate* unmanaged<nint, nint, void> OnReady;
        public delegate* unmanaged<nint, nint, void> OnActive;
    }

    /// <summary><c>AImageReader_ImageListener</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ImageListener
    {
        public nint Context;
        public delegate* unmanaged<nint, nint, void> OnImageAvailable;
    }

    public static delegate* unmanaged<nint> ACameraManager_create;
    public static delegate* unmanaged<nint, IdList**, int> ACameraManager_getCameraIdList;
    public static delegate* unmanaged<IdList*, void> ACameraManager_deleteCameraIdList;
    public static delegate* unmanaged<nint, byte*, nint*, int> ACameraManager_getCameraCharacteristics;
    public static delegate* unmanaged<nint, AvailabilityCallbacks*, int> ACameraManager_registerAvailabilityCallback;
    public static delegate* unmanaged<nint, byte*, DeviceCallbacks*, nint*, int> ACameraManager_openCamera;
    public static delegate* unmanaged<nint, uint, MetadataEntry*, int> ACameraMetadata_getConstEntry;
    public static delegate* unmanaged<nint, void> ACameraMetadata_free;
    public static delegate* unmanaged<nint, int> ACameraDevice_close;
    public static delegate* unmanaged<nint, int, nint*, int> ACameraDevice_createCaptureRequest;
    public static delegate* unmanaged<nint, nint, SessionCallbacks*, nint*, int> ACameraDevice_createCaptureSession;
    public static delegate* unmanaged<nint*, int> ACaptureSessionOutputContainer_create;
    public static delegate* unmanaged<nint, nint, int> ACaptureSessionOutputContainer_add;
    public static delegate* unmanaged<nint, void> ACaptureSessionOutputContainer_free;
    public static delegate* unmanaged<nint, nint*, int> ACaptureSessionOutput_create;
    public static delegate* unmanaged<nint, void> ACaptureSessionOutput_free;
    public static delegate* unmanaged<nint, nint*, int> ACameraOutputTarget_create;
    public static delegate* unmanaged<nint, void> ACameraOutputTarget_free;
    public static delegate* unmanaged<nint, nint, int> ACaptureRequest_addTarget;
    public static delegate* unmanaged<nint, uint, uint, int*, int> ACaptureRequest_setEntry_i32;
    public static delegate* unmanaged<nint, void> ACaptureRequest_free;
    public static delegate* unmanaged<nint, nint, int, nint*, int*, int> ACameraCaptureSession_setRepeatingRequest;
    public static delegate* unmanaged<nint, int> ACameraCaptureSession_stopRepeating;
    public static delegate* unmanaged<nint, void> ACameraCaptureSession_close;

    public static delegate* unmanaged<int, int, int, ulong, int, nint*, int> AImageReader_newWithUsage;
    public static delegate* unmanaged<nint, nint*, int> AImageReader_getWindow;
    public static delegate* unmanaged<nint, ImageListener*, int> AImageReader_setImageListener;
    public static delegate* unmanaged<nint, nint*, int> AImageReader_acquireLatestImage;
    public static delegate* unmanaged<nint, void> AImageReader_delete;
    public static delegate* unmanaged<nint, void> AImage_delete;
    public static delegate* unmanaged<nint, int, void> AImage_deleteAsync;
    public static delegate* unmanaged<nint, nint*, int> AImage_getHardwareBuffer;
    public static delegate* unmanaged<nint, int*, int> AImage_getWidth;
    public static delegate* unmanaged<nint, int*, int> AImage_getHeight;
    public static delegate* unmanaged<nint, int, byte**, int*, int> AImage_getPlaneData;
    public static delegate* unmanaged<nint, int, int*, int> AImage_getPlaneRowStride;
    public static delegate* unmanaged<nint, int, int*, int> AImage_getPlanePixelStride;

    /// <summary>Opens the libraries and reads every function; whether all were there.</summary>
    public static bool Load()
    {
        if (!NativeLibrary.TryLoad("libcamera2ndk.so", out nint camera) || !NativeLibrary.TryLoad("libmediandk.so", out nint media))
            return false;
        bool ok = true;
        ACameraManager_create = (delegate* unmanaged<nint>)Get(camera, "ACameraManager_create", ref ok);
        ACameraManager_getCameraIdList = (delegate* unmanaged<nint, IdList**, int>)Get(camera, "ACameraManager_getCameraIdList", ref ok);
        ACameraManager_deleteCameraIdList = (delegate* unmanaged<IdList*, void>)Get(camera, "ACameraManager_deleteCameraIdList", ref ok);
        ACameraManager_getCameraCharacteristics = (delegate* unmanaged<nint, byte*, nint*, int>)Get(camera, "ACameraManager_getCameraCharacteristics", ref ok);
        ACameraManager_registerAvailabilityCallback = (delegate* unmanaged<nint, AvailabilityCallbacks*, int>)Get(camera, "ACameraManager_registerAvailabilityCallback", ref ok);
        ACameraManager_openCamera = (delegate* unmanaged<nint, byte*, DeviceCallbacks*, nint*, int>)Get(camera, "ACameraManager_openCamera", ref ok);
        ACameraMetadata_getConstEntry = (delegate* unmanaged<nint, uint, MetadataEntry*, int>)Get(camera, "ACameraMetadata_getConstEntry", ref ok);
        ACameraMetadata_free = (delegate* unmanaged<nint, void>)Get(camera, "ACameraMetadata_free", ref ok);
        ACameraDevice_close = (delegate* unmanaged<nint, int>)Get(camera, "ACameraDevice_close", ref ok);
        ACameraDevice_createCaptureRequest = (delegate* unmanaged<nint, int, nint*, int>)Get(camera, "ACameraDevice_createCaptureRequest", ref ok);
        ACameraDevice_createCaptureSession = (delegate* unmanaged<nint, nint, SessionCallbacks*, nint*, int>)Get(camera, "ACameraDevice_createCaptureSession", ref ok);
        ACaptureSessionOutputContainer_create = (delegate* unmanaged<nint*, int>)Get(camera, "ACaptureSessionOutputContainer_create", ref ok);
        ACaptureSessionOutputContainer_add = (delegate* unmanaged<nint, nint, int>)Get(camera, "ACaptureSessionOutputContainer_add", ref ok);
        ACaptureSessionOutputContainer_free = (delegate* unmanaged<nint, void>)Get(camera, "ACaptureSessionOutputContainer_free", ref ok);
        ACaptureSessionOutput_create = (delegate* unmanaged<nint, nint*, int>)Get(camera, "ACaptureSessionOutput_create", ref ok);
        ACaptureSessionOutput_free = (delegate* unmanaged<nint, void>)Get(camera, "ACaptureSessionOutput_free", ref ok);
        ACameraOutputTarget_create = (delegate* unmanaged<nint, nint*, int>)Get(camera, "ACameraOutputTarget_create", ref ok);
        ACameraOutputTarget_free = (delegate* unmanaged<nint, void>)Get(camera, "ACameraOutputTarget_free", ref ok);
        ACaptureRequest_addTarget = (delegate* unmanaged<nint, nint, int>)Get(camera, "ACaptureRequest_addTarget", ref ok);
        ACaptureRequest_setEntry_i32 = (delegate* unmanaged<nint, uint, uint, int*, int>)Get(camera, "ACaptureRequest_setEntry_i32", ref ok);
        ACaptureRequest_free = (delegate* unmanaged<nint, void>)Get(camera, "ACaptureRequest_free", ref ok);
        ACameraCaptureSession_setRepeatingRequest = (delegate* unmanaged<nint, nint, int, nint*, int*, int>)Get(camera, "ACameraCaptureSession_setRepeatingRequest", ref ok);
        ACameraCaptureSession_stopRepeating = (delegate* unmanaged<nint, int>)Get(camera, "ACameraCaptureSession_stopRepeating", ref ok);
        ACameraCaptureSession_close = (delegate* unmanaged<nint, void>)Get(camera, "ACameraCaptureSession_close", ref ok);

        AImageReader_newWithUsage = (delegate* unmanaged<int, int, int, ulong, int, nint*, int>)Get(media, "AImageReader_newWithUsage", ref ok);
        AImageReader_getWindow = (delegate* unmanaged<nint, nint*, int>)Get(media, "AImageReader_getWindow", ref ok);
        AImageReader_setImageListener = (delegate* unmanaged<nint, ImageListener*, int>)Get(media, "AImageReader_setImageListener", ref ok);
        AImageReader_acquireLatestImage = (delegate* unmanaged<nint, nint*, int>)Get(media, "AImageReader_acquireLatestImage", ref ok);
        AImageReader_delete = (delegate* unmanaged<nint, void>)Get(media, "AImageReader_delete", ref ok);
        AImage_delete = (delegate* unmanaged<nint, void>)Get(media, "AImage_delete", ref ok);
        AImage_deleteAsync = (delegate* unmanaged<nint, int, void>)Get(media, "AImage_deleteAsync", ref ok);
        AImage_getHardwareBuffer = (delegate* unmanaged<nint, nint*, int>)Get(media, "AImage_getHardwareBuffer", ref ok);
        AImage_getWidth = (delegate* unmanaged<nint, int*, int>)Get(media, "AImage_getWidth", ref ok);
        AImage_getHeight = (delegate* unmanaged<nint, int*, int>)Get(media, "AImage_getHeight", ref ok);
        AImage_getPlaneData = (delegate* unmanaged<nint, int, byte**, int*, int>)Get(media, "AImage_getPlaneData", ref ok);
        AImage_getPlaneRowStride = (delegate* unmanaged<nint, int, int*, int>)Get(media, "AImage_getPlaneRowStride", ref ok);
        AImage_getPlanePixelStride = (delegate* unmanaged<nint, int, int*, int>)Get(media, "AImage_getPlanePixelStride", ref ok);
        return ok;
    }

    private static nint Get(nint library, string name, ref bool ok)
    {
        if (NativeLibrary.TryGetExport(library, name, out nint function))
            return function;
        ok = false;
        return 0;
    }

    /// <summary>A metadata entry, or one with no data when the camera does not say.</summary>
    public static MetadataEntry Entry(nint metadata, uint tag)
    {
        MetadataEntry entry = default;
        if (ACameraMetadata_getConstEntry(metadata, tag, &entry) != Ok)
            entry = default;
        return entry;
    }

    /// <summary>A camera id as the NUL-terminated UTF-8 the NDK takes.</summary>
    public static byte[] Id(string id)
    {
        byte[] bytes = new byte[System.Text.Encoding.UTF8.GetByteCount(id) + 1];
        System.Text.Encoding.UTF8.GetBytes(id, bytes);
        return bytes;
    }
}
