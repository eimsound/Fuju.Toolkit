using System.Runtime.InteropServices;
using System.Text;
using Fuju.Camera.Apple;
using Fuju.Graphics;

namespace Fuju.Camera.Tests;

/// <summary>
/// The Apple backend's layouts against the macOS SDK 27.2 headers and clang's Block ABI
/// (https://clang.llvm.org/docs/Block-ABI-Apple.html), and its interpretation of native capture metadata.
/// </summary>
[TestClass]
public sealed partial class AppleInteropTests
{
    private static void Header(long header, long declared) => Assert.AreEqual(header, declared);

    [TestMethod]
    public void StructLayoutsAreTheHeaders()
    {
        // CoreMedia/CMTime.h: int64 value, int32 timescale, uint32 flags, int64 epoch.
        Header(24, Marshal.SizeOf<CMTime>());
        Header(0, Marshal.OffsetOf<CMTime>(nameof(CMTime.Value)));
        Header(8, Marshal.OffsetOf<CMTime>(nameof(CMTime.Timescale)));
        Header(12, Marshal.OffsetOf<CMTime>(nameof(CMTime.Flags)));
        Header(16, Marshal.OffsetOf<CMTime>(nameof(CMTime.Epoch)));

        // CoreMedia/CMFormatDescription.h: int32 width, int32 height.
        Header(8, Marshal.SizeOf<CMVideoDimensions>());
        Header(4, Marshal.OffsetOf<CMVideoDimensions>(nameof(CMVideoDimensions.Height)));
    }

    [TestMethod]
    public void BlocksAreTheBlockAbi()
    {
        // Block_literal_1: void *isa; int flags; int reserved; void (*invoke)(void *, ...); descriptor *; then captures.
        Header(40, Marshal.SizeOf<Blocks.Literal>());
        Header(8, Marshal.OffsetOf<Blocks.Literal>(nameof(Blocks.Literal.Flags)));
        Header(12, Marshal.OffsetOf<Blocks.Literal>(nameof(Blocks.Literal.Reserved)));
        Header(16, Marshal.OffsetOf<Blocks.Literal>(nameof(Blocks.Literal.Invoke)));
        Header(24, Marshal.OffsetOf<Blocks.Literal>(nameof(Blocks.Literal.Descriptor)));
        Header(32, Marshal.OffsetOf<Blocks.Literal>(nameof(Blocks.Literal.Handle)));

        // Block_descriptor_1: unsigned long reserved, size; copy and dispose helpers; const char *signature.
        Header(40, Marshal.SizeOf<Blocks.Descriptor>());
        Header(16, Marshal.OffsetOf<Blocks.Descriptor>(nameof(Blocks.Descriptor.Copy)));
        Header(24, Marshal.OffsetOf<Blocks.Descriptor>(nameof(Blocks.Descriptor.Dispose)));
        Header(32, Marshal.OffsetOf<Blocks.Descriptor>(nameof(Blocks.Descriptor.Signature)));
    }

    [TestMethod]
    public void DelegateMethodIsTheProtocols()
    {
        // The Objective-C runtime on macOS 27.2, including the byte offsets omitted by class_addMethod.
        string encoding = "v40@0:8@16^{opaqueCMSampleBuffer=}24@32";
        if (OperatingSystem.IsMacOS())
        {
            Assert.IsTrue(ObjC.Load(AppleLibraries.AVFoundation));
            nint protocol = objc_getProtocol("AVCaptureVideoDataOutputSampleBufferDelegate");
            Assert.AreNotEqual(0, protocol);
            nint selector = ObjC.Sel("captureOutput:didOutputSampleBuffer:fromConnection:"u8);
            MethodDescription method = protocol_getMethodDescription(protocol, selector, 0, 1);
            Assert.AreNotEqual(0, method.Types);
            encoding = Marshal.PtrToStringUTF8(method.Types)!;
        }

        string types = string.Concat(encoding.Where(static c => !char.IsAsciiDigit(c)));
        Assert.AreEqual(types + '\0', Encoding.ASCII.GetString(AppleCaptureStream.DelegateMethodTypes));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MethodDescription
    {
        public nint Name;
        public nint Types;
    }

    [LibraryImport(AppleLibraries.ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getProtocol(string name);

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial MethodDescription protocol_getMethodDescription(nint protocol, nint selector, byte required, byte instance);

    [TestMethod]
    public void ErrorsMeanWhatTheHeadersSay()
    {
        Assert.AreEqual(CameraFailure.Denied, AppleCaptureStream.ClassifyCode(-11852));
        Assert.AreEqual(CameraFailure.Disconnected, AppleCaptureStream.ClassifyCode(-11814));
        Assert.AreEqual(CameraFailure.InUse, AppleCaptureStream.ClassifyCode(-11804));
        Assert.AreEqual(CameraFailure.InUse, AppleCaptureStream.ClassifyCode(-11815));
        Assert.AreEqual(CameraFailure.InUse, AppleCaptureStream.ClassifyCode(-11818));
        Assert.AreEqual(CameraFailure.Other, AppleCaptureStream.ClassifyCode(-11800));
        Assert.IsTrue(AppleCaptureStream.IsInUse(3));
        Assert.IsTrue(AppleCaptureStream.IsInUse(4)); // VideoDeviceNotAvailableWithMultipleForegroundApps
        Assert.IsFalse(AppleCaptureStream.IsInUse(2)); // AudioDeviceInUseByAnotherClient
    }

    [TestMethod]
    public void CaptureFormatFollowsTheDeviceAndColorimetryTheBuffer()
    {
        const uint video = 0x34323076, full = 0x34323066; // CVPixelBuffer.h '420v' and '420f'.
        Assert.AreEqual(video, AppleCaptureStream.CapturePixelFormat(video));
        Assert.AreEqual(full, AppleCaptureStream.CapturePixelFormat(full));
        Assert.AreEqual(full, AppleCaptureStream.CapturePixelFormat(0x79757679)); // '2vuy', converted

        var none = AppleCaptureStream.MatrixAttachment.None;
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt601, VideoColorRange.Limited),
            AppleCaptureStream.Colorimetry(video, none, 480));
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Full),
            AppleCaptureStream.Colorimetry(full, none, 1080));
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt601, VideoColorRange.Full),
            AppleCaptureStream.Colorimetry(full, AppleCaptureStream.MatrixAttachment.Bt601, 1080));
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Limited),
            AppleCaptureStream.Colorimetry(video, AppleCaptureStream.MatrixAttachment.Bt709, 480));
        Assert.AreEqual(VideoColorMatrix.Bt2020,
            AppleCaptureStream.Colorimetry(video, AppleCaptureStream.MatrixAttachment.Bt2020, 480).Matrix);
    }
}
