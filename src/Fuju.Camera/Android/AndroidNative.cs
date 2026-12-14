using System.Runtime.InteropServices;

namespace Fuju.Camera.Android;

/// <summary>
/// The NDK's Camera2 (<c>libcamera2ndk.so</c>) and image reader (<c>libmediandk.so</c>), opened at run time: the
/// functions are read from the libraries once, as unmanaged function pointers.
/// </summary>
/// <remarks>
/// Every declaration here was checked against the headers of NDK r30 (30.0.16248370), <c>sysroot/usr/include</c>:
/// <c>camera/NdkCameraError.h</c>, <c>NdkCameraDevice.h</c>, <c>NdkCameraManager.h</c>, <c>NdkCameraMetadata.h</c>,
/// <c>NdkCameraMetadataTags.h</c>, <c>NdkCameraCaptureSession.h</c>, <c>NdkCaptureRequest.h</c>,
/// <c>media/NdkImage.h</c>, <c>media/NdkImageReader.h</c>, <c>media/NdkMediaError.h</c> and
/// <c>android/hardware_buffer.h</c>. C enums (<c>camera_status_t</c>, <c>media_status_t</c>,
/// <c>ACameraDevice_request_template</c>) are <c>int</c>. tests/Fuju.Camera.Tests/AndroidInteropTests.cs checks the
/// values and the 64-bit layouts.
/// </remarks>
internal static unsafe class Ndk
{
    public const int Ok = 0; // Source: NdkCameraError.h ACAMERA_OK, NdkMediaError.h AMEDIA_OK (NDK r30)

    // camera_status_t. Source: NdkCameraError.h (NDK r30), ACAMERA_ERROR_BASE (-10000) minus 2, 10, 11, 12, 13.
    public const int ErrorCameraDisconnected = -10002; // ACAMERA_ERROR_CAMERA_DISCONNECTED
    public const int ErrorCameraInUse = -10010; // ACAMERA_ERROR_CAMERA_IN_USE
    public const int ErrorMaxCameraInUse = -10011; // ACAMERA_ERROR_MAX_CAMERA_IN_USE
    public const int ErrorCameraDisabled = -10012; // ACAMERA_ERROR_CAMERA_DISABLED
    public const int ErrorPermissionDenied = -10013; // ACAMERA_ERROR_PERMISSION_DENIED

    // The error of ACameraDevice_StateCallbacks.onError. Source: NdkCameraDevice.h (NDK r30), the anonymous enum of ERROR_CAMERA_*.
    public const int DeviceErrorCameraInUse = 1; // ERROR_CAMERA_IN_USE
    public const int DeviceErrorMaxCamerasInUse = 2; // ERROR_MAX_CAMERAS_IN_USE
    public const int DeviceErrorCameraDisabled = 3; // ERROR_CAMERA_DISABLED

    public const int TemplatePreview = 1; // Source: NdkCameraDevice.h ACameraDevice_request_template TEMPLATE_PREVIEW (NDK r30)

    // Metadata tags: section << 16 | index. Source: NdkCameraMetadataTags.h (NDK r30), acamera_metadata_section
    // (ACAMERA_CONTROL 1, ACAMERA_LENS 8, ACAMERA_SCALER 13, ACAMERA_SENSOR 14) and acamera_metadata_tag.
    public const uint TagControlAeTargetFpsRange = (1u << 16) + 5; // ACAMERA_CONTROL_AE_TARGET_FPS_RANGE, int32[2] (min, max)
    public const uint TagControlAeAvailableTargetFpsRanges = (1u << 16) + 20; // ACAMERA_CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES, int32[2*n]
    public const uint TagLensFacing = (8u << 16) + 5; // ACAMERA_LENS_FACING, byte
    public const uint TagScalerAvailableStreamConfigurations = (13u << 16) + 10; // ACAMERA_SCALER_AVAILABLE_STREAM_CONFIGURATIONS, int32[n*4] (format, width, height, input?)
    public const uint TagScalerAvailableMinFrameDurations = (13u << 16) + 11; // ACAMERA_SCALER_AVAILABLE_MIN_FRAME_DURATIONS, int64[4*n]; the tuple order (format, width, height, ns) is not in the NDK header: Source: AOSP system/media camera/docs/metadata_definitions.xml (main), android.scaler.availableMinFrameDurations, units "(format, width, height, ns) x n"
    public const uint TagSensorOrientation = (14u << 16) + 14; // ACAMERA_SENSOR_ORIENTATION, int32

    // Source: NdkCameraMetadataTags.h acamera_metadata_enum_android_lens_facing_t (NDK r30).
    public const byte LensFacingFront = 0; // ACAMERA_LENS_FACING_FRONT
    public const byte LensFacingBack = 1; // ACAMERA_LENS_FACING_BACK
    public const byte LensFacingExternal = 2; // ACAMERA_LENS_FACING_EXTERNAL

    // Source: NdkCameraMetadataTags.h ACAMERA_SCALER_AVAILABLE_STREAM_CONFIGURATIONS_OUTPUT (NDK r30).
    public const int StreamConfigurationOutput = 0;

    public const int ImageFormatYuv420 = 0x23; // Source: media/NdkImage.h AIMAGE_FORMAT_YUV_420_888 (NDK r30)

    // Source: android/hardware_buffer.h AHardwareBuffer_UsageFlags (NDK r30).
    public const ulong UsageCpuReadRarely = 2; // AHARDWAREBUFFER_USAGE_CPU_READ_RARELY
    public const ulong UsageCpuReadOften = 3; // AHARDWAREBUFFER_USAGE_CPU_READ_OFTEN
    public const ulong UsageGpuSampledImage = 1ul << 8; // AHARDWAREBUFFER_USAGE_GPU_SAMPLED_IMAGE

    /// <summary><c>ACameraMetadata_const_entry</c>: uint32_t tag, uint8_t type, uint32_t count, a union of const pointers. Source: camera/NdkCameraMetadata.h (NDK r30).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MetadataEntry
    {
        public uint Tag;
        public byte Type;
        public uint Count;
        public void* Data;
    }

    /// <summary><c>ACameraIdList</c>: int numCameras, const char** cameraIds. Source: camera/NdkCameraDevice.h (NDK r30).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct IdList
    {
        public int Count;
        public byte** Ids;
    }

    /// <summary><c>ACameraManager_AvailabilityCallbacks</c>: context, then two <c>void (*)(void* context, const char* cameraId)</c>. Source: camera/NdkCameraManager.h (NDK r30).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AvailabilityCallbacks
    {
        public nint Context;
        public delegate* unmanaged<nint, byte*, void> OnAvailable;
        public delegate* unmanaged<nint, byte*, void> OnUnavailable;
    }

    /// <summary><c>ACameraDevice_StateCallbacks</c>: context, <c>onDisconnected(void*, ACameraDevice*)</c>, <c>onError(void*, ACameraDevice*, int)</c>. Source: camera/NdkCameraDevice.h (NDK r30).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceCallbacks
    {
        public nint Context;
        public delegate* unmanaged<nint, nint, void> OnDisconnected;
        public delegate* unmanaged<nint, nint, int, void> OnError;
    }

    /// <summary><c>ACameraCaptureSession_stateCallbacks</c>: context, <c>onClosed</c>, <c>onReady</c>, <c>onActive</c>, each <c>void (*)(void*, ACameraCaptureSession*)</c>. Source: camera/NdkCameraCaptureSession.h (NDK r30).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SessionCallbacks
    {
        public nint Context;
        public delegate* unmanaged<nint, nint, void> OnClosed;
        public delegate* unmanaged<nint, nint, void> OnReady;
        public delegate* unmanaged<nint, nint, void> OnActive;
    }

    /// <summary><c>AImageReader_ImageListener</c>: context, <c>onImageAvailable(void*, AImageReader*)</c>. Source: media/NdkImageReader.h (NDK r30).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ImageListener
    {
        public nint Context;
        public delegate* unmanaged<nint, nint, void> OnImageAvailable;
    }

    // The functions, in the order of their headers' declarations; each signature as there (pointers as nint, int32_t
    // and int as int, uint32_t as uint, uint64_t as ulong). Source: camera/NdkCameraManager.h, NdkCameraMetadata.h,
    // NdkCameraDevice.h, NdkCaptureRequest.h, NdkCameraCaptureSession.h, media/NdkImageReader.h, media/NdkImage.h (NDK r30).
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
