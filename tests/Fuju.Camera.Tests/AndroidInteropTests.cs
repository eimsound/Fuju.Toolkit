using System.Runtime.InteropServices;
using Fuju.Camera.Android;

namespace Fuju.Camera.Tests;

/// <summary>
/// The NDK declarations of the Android backend against the headers of NDK r30 (30.0.16248370), on 64-bit (arm64 and
/// x86_64, Android's 64-bit ABIs): each expected value is the header's.
/// </summary>
[TestClass]
public sealed class AndroidInteropTests
{
    // Compared at run time: the analyzers would otherwise fold two constants.
    private static void Header(ulong header, ulong declared) => Assert.AreEqual(header, declared);

    private static void Header(long header, long declared) => Assert.AreEqual(header, declared);

    [TestMethod]
    public void StatusAndErrorCodesAreTheHeaders()
    {
        // camera/NdkCameraError.h: ACAMERA_OK 0, ACAMERA_ERROR_BASE -10000.
        Header(0, Ndk.Ok);
        Header(-10000 - 2, Ndk.ErrorCameraDisconnected); // ACAMERA_ERROR_CAMERA_DISCONNECTED = ACAMERA_ERROR_BASE - 2
        Header(-10000 - 10, Ndk.ErrorCameraInUse); // ACAMERA_ERROR_CAMERA_IN_USE = ACAMERA_ERROR_BASE - 10
        Header(-10000 - 11, Ndk.ErrorMaxCameraInUse); // ACAMERA_ERROR_MAX_CAMERA_IN_USE = ACAMERA_ERROR_BASE - 11
        Header(-10000 - 12, Ndk.ErrorCameraDisabled); // ACAMERA_ERROR_CAMERA_DISABLED = ACAMERA_ERROR_BASE - 12
        Header(-10000 - 13, Ndk.ErrorPermissionDenied); // ACAMERA_ERROR_PERMISSION_DENIED = ACAMERA_ERROR_BASE - 13

        // camera/NdkCameraDevice.h: ERROR_CAMERA_IN_USE 1, ERROR_MAX_CAMERAS_IN_USE 2, ERROR_CAMERA_DISABLED 3; TEMPLATE_PREVIEW 1.
        Header(1, Ndk.DeviceErrorCameraInUse);
        Header(2, Ndk.DeviceErrorMaxCamerasInUse);
        Header(3, Ndk.DeviceErrorCameraDisabled);
        Header(1, Ndk.TemplatePreview);
    }

    [TestMethod]
    public void MetadataTagsAreTheHeaders()
    {
        // camera/NdkCameraMetadataTags.h: ACAMERA_<SECTION>_START = section << 16, with ACAMERA_CONTROL 1,
        // ACAMERA_LENS 8, ACAMERA_SCALER 13, ACAMERA_SENSOR 14 in acamera_metadata_section.
        Header(0x0001_0005u, Ndk.TagControlAeTargetFpsRange); // ACAMERA_CONTROL_START + 5
        Header(0x0001_0014u, Ndk.TagControlAeAvailableTargetFpsRanges); // ACAMERA_CONTROL_START + 20
        Header(0x0008_0005u, Ndk.TagLensFacing); // ACAMERA_LENS_START + 5
        Header(0x000D_000Au, Ndk.TagScalerAvailableStreamConfigurations); // ACAMERA_SCALER_START + 10
        Header(0x000D_000Bu, Ndk.TagScalerAvailableMinFrameDurations); // ACAMERA_SCALER_START + 11
        Header(0x000E_000Eu, Ndk.TagSensorOrientation); // ACAMERA_SENSOR_START + 14

        Header(0, Ndk.LensFacingFront);
        Header(1, Ndk.LensFacingBack);
        Header(2, Ndk.LensFacingExternal);
        Header(0, Ndk.StreamConfigurationOutput);
    }

    [TestMethod]
    public void ImageFormatAndUsageAreTheHeaders()
    {
        Header(0x23, Ndk.ImageFormatYuv420); // media/NdkImage.h AIMAGE_FORMAT_YUV_420_888
        Header(2ul, Ndk.UsageCpuReadRarely); // android/hardware_buffer.h AHARDWAREBUFFER_USAGE_CPU_READ_RARELY
        Header(3ul, Ndk.UsageCpuReadOften); // AHARDWAREBUFFER_USAGE_CPU_READ_OFTEN
        Header(0x100ul, Ndk.UsageGpuSampledImage); // AHARDWAREBUFFER_USAGE_GPU_SAMPLED_IMAGE = 1UL << 8
    }

    [TestMethod]
    public void StructLayoutsAreTheHeadersOn64Bit()
    {
        Assert.AreEqual(8, IntPtr.Size, "The layouts below are those of Android's 64-bit ABIs.");

        // camera/NdkCameraMetadata.h: { uint32_t tag; uint8_t type; uint32_t count; union { const T* ... } data; }.
        Assert.AreEqual(24, Marshal.SizeOf<Ndk.MetadataEntry>());
        Assert.AreEqual(0, (int)Marshal.OffsetOf<Ndk.MetadataEntry>("Tag"));
        Assert.AreEqual(4, (int)Marshal.OffsetOf<Ndk.MetadataEntry>("Type"));
        Assert.AreEqual(8, (int)Marshal.OffsetOf<Ndk.MetadataEntry>("Count"));
        Assert.AreEqual(16, (int)Marshal.OffsetOf<Ndk.MetadataEntry>("Data"));

        // camera/NdkCameraDevice.h: { int numCameras; const char** cameraIds; }.
        Assert.AreEqual(16, Marshal.SizeOf<Ndk.IdList>());
        Assert.AreEqual(8, (int)Marshal.OffsetOf<Ndk.IdList>("Ids"));

        // Callback structs: a context pointer, then function pointers, in the headers' order.
        Assert.AreEqual(24, Marshal.SizeOf<Ndk.AvailabilityCallbacks>()); // NdkCameraManager.h: context, onCameraAvailable, onCameraUnavailable
        Assert.AreEqual(8, (int)Marshal.OffsetOf<Ndk.AvailabilityCallbacks>("OnAvailable"));
        Assert.AreEqual(16, (int)Marshal.OffsetOf<Ndk.AvailabilityCallbacks>("OnUnavailable"));
        Assert.AreEqual(24, Marshal.SizeOf<Ndk.DeviceCallbacks>()); // NdkCameraDevice.h: context, onDisconnected, onError
        Assert.AreEqual(8, (int)Marshal.OffsetOf<Ndk.DeviceCallbacks>("OnDisconnected"));
        Assert.AreEqual(16, (int)Marshal.OffsetOf<Ndk.DeviceCallbacks>("OnError"));
        Assert.AreEqual(32, Marshal.SizeOf<Ndk.SessionCallbacks>()); // NdkCameraCaptureSession.h: context, onClosed, onReady, onActive
        Assert.AreEqual(8, (int)Marshal.OffsetOf<Ndk.SessionCallbacks>("OnClosed"));
        Assert.AreEqual(16, (int)Marshal.OffsetOf<Ndk.SessionCallbacks>("OnReady"));
        Assert.AreEqual(24, (int)Marshal.OffsetOf<Ndk.SessionCallbacks>("OnActive"));
        Assert.AreEqual(16, Marshal.SizeOf<Ndk.ImageListener>()); // NdkImageReader.h: context, onImageAvailable
        Assert.AreEqual(8, (int)Marshal.OffsetOf<Ndk.ImageListener>("OnImageAvailable"));
    }
}
