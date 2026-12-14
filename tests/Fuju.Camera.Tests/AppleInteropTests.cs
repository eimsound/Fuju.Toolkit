using Fuju.Graphics;
using System.Runtime.InteropServices;
using System.Text;
using Fuju.Camera.Apple;

namespace Fuju.Camera.Tests;

/// <summary>
/// The Apple backend's declarations against the macOS SDK 27.2 headers, the Objective-C runtime's type encodings on
/// macOS 27.2 and clang's Block ABI (https://clang.llvm.org/docs/Block-ABI-Apple.html): each expected value is theirs.
/// </summary>
[TestClass]
public sealed class AppleInteropTests
{
    // Compared at run time: the analyzers would otherwise fold two constants.
    private static void Header(long header, long declared) => Assert.AreEqual(header, declared);

    private static void Header(string header, ReadOnlySpan<byte> declared) => Assert.AreEqual(header, Encoding.ASCII.GetString(declared).TrimEnd('\0'));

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

        // BLOCK_HAS_COPY_DISPOSE (1 << 25), BLOCK_HAS_SIGNATURE (1 << 30).
        Header(0x02000000, Blocks.HasCopyDispose);
        Header(0x40000000, Blocks.HasSignature);

        // What clang emits for ^(BOOL granted){...} and ^(NSNotification *n){...} capturing an object, on arm64.
        Header("v12@?0B8", Blocks.BooleanSignature);
        Header("v16@?0@8", Blocks.ObjectSignature);
    }

    [TestMethod]
    public void DelegateMethodIsTheProtocols()
    {
        // protocol_getMethodDescription(AVCaptureVideoDataOutputSampleBufferDelegate,
        // captureOutput:didOutputSampleBuffer:fromConnection:) gives v40@0:8@16^{opaqueCMSampleBuffer=}24@32.
        Header("v@:@^{opaqueCMSampleBuffer=}@", AppleCaptureStream.DelegateMethodTypes);
    }

    [TestMethod]
    public void ConstantsAreTheHeaders()
    {
        Header(0x34323076, CoreMedia.PixelFormat420Video); // kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange = '420v'
        Header(0x34323066, CoreMedia.PixelFormat420Full); // kCVPixelFormatType_420YpCbCr8BiPlanarFullRange = '420f'
        Header(1, (long)CoreMedia.LockReadOnly); // kCVPixelBufferLock_ReadOnly
        Header(2, ObjC.RtldNow); // RTLD_NOW in dlfcn.h

        // AVFoundation/AVError.h.
        Header(-11804, AVError.DeviceAlreadyUsedByAnotherSession);
        Header(-11814, AVError.DeviceNotConnected);
        Header(-11815, AVError.DeviceInUseByAnotherApplication);
        Header(-11818, AVError.SessionWasInterrupted);
        Header(-11852, AVError.ApplicationIsNotAuthorizedToUseDevice);

        // AVFoundation/AVCaptureSession.h: AVCaptureSessionInterruptionReason.
        Header(3, AVError.InterruptionVideoDeviceInUseByAnotherClient);
        Header(4, AVError.InterruptionVideoDeviceNotAvailableWithMultipleForegroundApps);

        // AVFoundation/AVCaptureDevice.h: AVAuthorizationStatus and AVCaptureDevicePosition.
        Header(0, AVError.AuthorizationNotDetermined);
        Header(1, AVError.AuthorizationRestricted);
        Header(2, AVError.AuthorizationDenied);
        Header(3, AVError.AuthorizationAuthorized);
        Header(0, AVError.PositionUnspecified);
        Header(1, AVError.PositionBack);
        Header(2, AVError.PositionFront);
    }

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
        Assert.IsFalse(AppleCaptureStream.IsInUse(2)); // AudioDeviceInUseByAnotherClient
    }

    [TestMethod]
    public void CaptureFormatFollowsTheDeviceAndColorimetryTheBuffer()
    {
        Assert.AreEqual(CoreMedia.PixelFormat420Video, AppleCaptureStream.CapturePixelFormat(CoreMedia.PixelFormat420Video));
        Assert.AreEqual(CoreMedia.PixelFormat420Full, AppleCaptureStream.CapturePixelFormat(CoreMedia.PixelFormat420Full));
        Assert.AreEqual(CoreMedia.PixelFormat420Full, AppleCaptureStream.CapturePixelFormat(0x79757679)); // '2vuy', converted

        var none = AppleCaptureStream.MatrixAttachment.None;
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt601, VideoColorRange.Limited),
            AppleCaptureStream.Colorimetry(CoreMedia.PixelFormat420Video, none, 480));
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Full),
            AppleCaptureStream.Colorimetry(CoreMedia.PixelFormat420Full, none, 1080));
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt601, VideoColorRange.Full),
            AppleCaptureStream.Colorimetry(CoreMedia.PixelFormat420Full, AppleCaptureStream.MatrixAttachment.Bt601, 1080));
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Limited),
            AppleCaptureStream.Colorimetry(CoreMedia.PixelFormat420Video, AppleCaptureStream.MatrixAttachment.Bt709, 480));
        Assert.AreEqual(VideoColorMatrix.Bt2020,
            AppleCaptureStream.Colorimetry(CoreMedia.PixelFormat420Video, AppleCaptureStream.MatrixAttachment.Bt2020, 480).Matrix);
    }
}
