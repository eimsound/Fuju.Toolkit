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
    [TestMethod]
    public void StructLayoutsAreTheHeadersOn64Bit()
    {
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
