using System.Runtime.InteropServices;

namespace Fuju.Camera.Apple;

/// <summary>
/// One camera capturing through an <c>AVCaptureSession</c>, configured, started and stopped on a serial dispatch queue
/// of its own (starting blocks for a moment), which also receives the frames. Each frame retains its pixel buffer until
/// the window gives it back.
/// </summary>
internal sealed unsafe class AppleCaptureStream : IDisposable, ICameraFrameOwner
{
    private const int Pool = 6;

    private static class Sel
    {
        public static readonly nint DeviceWithUniqueId = ObjC.Sel("deviceWithUniqueID:"u8);
        public static readonly nint Formats = ObjC.Sel("formats"u8);
        public static readonly nint FormatDescription = ObjC.Sel("formatDescription"u8);
        public static readonly nint FrameRateRanges = ObjC.Sel("videoSupportedFrameRateRanges"u8);
        public static readonly nint MinFrameRate = ObjC.Sel("minFrameRate"u8);
        public static readonly nint MaxFrameRate = ObjC.Sel("maxFrameRate"u8);
        public static readonly nint MinFrameDuration = ObjC.Sel("minFrameDuration"u8);
        public static readonly nint MaxFrameDuration = ObjC.Sel("maxFrameDuration"u8);
        public static readonly nint DeviceInputWithDevice = ObjC.Sel("deviceInputWithDevice:error:"u8);
        public static readonly nint BeginConfiguration = ObjC.Sel("beginConfiguration"u8);
        public static readonly nint CommitConfiguration = ObjC.Sel("commitConfiguration"u8);
        public static readonly nint CanAddInput = ObjC.Sel("canAddInput:"u8);
        public static readonly nint AddInput = ObjC.Sel("addInput:"u8);
        public static readonly nint CanAddOutput = ObjC.Sel("canAddOutput:"u8);
        public static readonly nint AddOutput = ObjC.Sel("addOutput:"u8);
        public static readonly nint SetVideoSettings = ObjC.Sel("setVideoSettings:"u8);
        public static readonly nint SetDiscardsLate = ObjC.Sel("setAlwaysDiscardsLateVideoFrames:"u8);
        public static readonly nint SetDelegate = ObjC.Sel("setSampleBufferDelegate:queue:"u8);
        public static readonly nint LockForConfiguration = ObjC.Sel("lockForConfiguration:"u8);
        public static readonly nint UnlockForConfiguration = ObjC.Sel("unlockForConfiguration"u8);
        public static readonly nint SetActiveFormat = ObjC.Sel("setActiveFormat:"u8);
        public static readonly nint SetMinFrameDuration = ObjC.Sel("setActiveVideoMinFrameDuration:"u8);
        public static readonly nint SetMaxFrameDuration = ObjC.Sel("setActiveVideoMaxFrameDuration:"u8);
        public static readonly nint StartRunning = ObjC.Sel("startRunning"u8);
        public static readonly nint StopRunning = ObjC.Sel("stopRunning"u8);
        public static readonly nint IsRunning = ObjC.Sel("isRunning"u8);
        public static readonly nint DefaultCenter = ObjC.Sel("defaultCenter"u8);
        public static readonly nint AddObserver = ObjC.Sel("addObserverForName:object:queue:usingBlock:"u8);
        public static readonly nint RemoveObserver = ObjC.Sel("removeObserver:"u8);
        public static readonly nint NumberWithUnsignedInt = ObjC.Sel("numberWithUnsignedInt:"u8);
        public static readonly nint DictionaryWithObjectsForKeys = ObjC.Sel("dictionaryWithObjects:forKeys:count:"u8);
        public static readonly nint Dictionary = ObjC.Sel("dictionary"u8);
        public static readonly nint DidOutput = ObjC.Sel("captureOutput:didOutputSampleBuffer:fromConnection:"u8);
    }

    /// <summary>
    /// The type encoding of <c>captureOutput:didOutputSampleBuffer:fromConnection:</c>: what the Objective-C runtime gives
    /// for the method of <c>AVCaptureVideoDataOutputSampleBufferDelegate</c> (macOS 27.2, without the offsets):
    /// <c>v40@0:8@16^{opaqueCMSampleBuffer=}24@32</c>.
    /// </summary>
    internal static ReadOnlySpan<byte> DelegateMethodTypes => "v@:@^{opaqueCMSampleBuffer=}@\0"u8;

    private static nint s_matrixKey;
    private static nint s_matrix601;
    private static nint s_matrix709;
    private static nint s_matrix2020;

    /// <summary>
    /// The pixel format AVFoundation is asked for: the biplanar 4:2:0 format of the active format's own samples, so that
    /// it converts nothing: '420v' when the device's format is video range, '420f' otherwise (the format of a camera
    /// whose own subtype is another, which AVFoundation converts to full range). CoreVideo/CVPixelBuffer.h
    /// (kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange and ...FullRange) and CMFormatDescription.h
    /// (<c>CMFormatDescriptionGetMediaSubType</c>, the codec type of a video format description, a pixel format for
    /// uncompressed video).
    /// </summary>
    internal static uint CapturePixelFormat(uint deviceSubType) =>
        deviceSubType == CoreMedia.PixelFormat420Video ? CoreMedia.PixelFormat420Video : CoreMedia.PixelFormat420Full;

    /// <summary>Which matrix a buffer's <c>kCVImageBufferYCbCrMatrixKey</c> attachment names.</summary>
    internal enum MatrixAttachment : byte
    {
        None,
        Bt601,
        Bt709,
        Bt2020,
        Other,
    }

    /// <summary>
    /// How the samples of a buffer map to RGB: the range is the pixel format's (CVPixelBuffer.h: '420v' is luma 16..235
    /// and chroma 16..240, '420f' is luma 0..255 and chroma 1..255); the matrix is the buffer's attachment
    /// (CVImageBuffer.h: kCVImageBufferYCbCrMatrix_ITU_R_601_4, _709_2, _2020), and without one the default of
    /// <see cref="VideoColorimetry.Default"/>, BT.709 from 720 rows up and BT.601 below, as CVImageBuffer.h's text for
    /// a buffer without the attachment leaves to the reader. A matrix Fuju has no name for (SMPTE 240M) takes the same default.
    /// </summary>
    internal static VideoColorimetry Colorimetry(uint pixelFormat, MatrixAttachment matrix, int height)
    {
        VideoColorRange range = pixelFormat == CoreMedia.PixelFormat420Full ? VideoColorRange.Full : VideoColorRange.Limited;
        VideoColorMatrix m = matrix switch
        {
            MatrixAttachment.Bt601 => VideoColorMatrix.Bt601,
            MatrixAttachment.Bt709 => VideoColorMatrix.Bt709,
            MatrixAttachment.Bt2020 => VideoColorMatrix.Bt2020,
            _ => VideoColorimetry.Default(height).Matrix,
        };
        return new VideoColorimetry(m, range);
    }

    private static void LoadMatrixSymbols()
    {
        if (s_matrixKey != 0)
            return;
        s_matrix601 = ObjC.PointerSymbol("kCVImageBufferYCbCrMatrix_ITU_R_601_4"u8);
        s_matrix709 = ObjC.PointerSymbol("kCVImageBufferYCbCrMatrix_ITU_R_709_2"u8);
        s_matrix2020 = ObjC.PointerSymbol("kCVImageBufferYCbCrMatrix_ITU_R_2020"u8);
        s_matrixKey = ObjC.PointerSymbol("kCVImageBufferYCbCrMatrixKey"u8);
    }

    private static MatrixAttachment ReadMatrix(nint pixels)
    {
        if (s_matrixKey == 0)
            return MatrixAttachment.None;
        nint value = CoreMedia.CVBufferCopyAttachment(pixels, s_matrixKey, 0);
        if (value == 0)
            return MatrixAttachment.None;
        try
        {
            if (s_matrix709 != 0 && CoreMedia.CFEqual(value, s_matrix709))
                return MatrixAttachment.Bt709;
            if (s_matrix601 != 0 && CoreMedia.CFEqual(value, s_matrix601))
                return MatrixAttachment.Bt601;
            if (s_matrix2020 != 0 && CoreMedia.CFEqual(value, s_matrix2020))
                return MatrixAttachment.Bt2020;
            return MatrixAttachment.Other;
        }
        finally
        {
            CoreMedia.CFRelease(value);
        }
    }

    private static nint s_delegateClass;
    private static nint s_handleOffset;

    private readonly AppleCameraBackend _backend;
    private readonly string _deviceId;
    private readonly CameraFormat _format;
    private readonly double _frameRate;
    private readonly bool _mirrored;
    private readonly int _rotation;
    private readonly FrameMailbox _mailbox;
    private readonly ICameraStreamListener _listener;
    private readonly CameraFrame[] _frames = new CameraFrame[Pool];
    private readonly int[] _inUse = new int[Pool];
    private readonly nint _queue;
    private GCHandle _self;
    private nint _session;
    private nint _delegate;
    private nint _device;
    private nint _errorObserver;
    private nint _interruptObserver;
    private nint _disconnectObserver;
    private int _stopped;
    private int _failed;
    private uint _capturePixelFormat = CoreMedia.PixelFormat420Full;

    public AppleCaptureStream(AppleCameraBackend backend, CameraDevice device, CameraFormat format, double frameRate,
        FrameMailbox mailbox, ICameraStreamListener listener)
    {
        _backend = backend;
        _deviceId = device.Id;
        _format = format;
        _frameRate = frameRate;
        _mirrored = device.Position == CameraPosition.Front;
        _rotation = device.Rotation;
        _mailbox = mailbox;
        _listener = listener;
        for (int i = 0; i < Pool; i++)
            _frames[i] = new CameraFrame(this);
        fixed (byte* label = "camera.capture"u8)
            _queue = ObjC.dispatch_queue_create(label, 0);
        _self = GCHandle.Alloc(this);
        ObjC.dispatch_async_f(_queue, (void*)GCHandle.ToIntPtr(_self), &StartOnQueue);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
            return;
        ObjC.dispatch_async_f(_queue, (void*)GCHandle.ToIntPtr(_self), &StopOnQueue);
    }

    [UnmanagedCallersOnly]
    private static void StartOnQueue(void* context)
    {
        var stream = (AppleCaptureStream)GCHandle.FromIntPtr((nint)context).Target!;
        try
        {
            using var pool = ObjC.Pool();
            stream.Start();
        }
        catch (Exception)
        {
            stream.Fail(CameraFailure.Other);
        }
    }

    [UnmanagedCallersOnly]
    private static void StopOnQueue(void* context)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)context);
        var stream = (AppleCaptureStream)handle.Target!;
        try
        {
            using var pool = ObjC.Pool();
            stream.Stop();
        }
        catch (Exception)
        {
            // Stopping reports nothing: the preview has gone.
        }
        finally
        {
            ObjC.dispatch_release(stream._queue);
            handle.Free(); // No callback comes after the session stopped on this queue.
        }
    }

    private void Start()
    {
        if (Volatile.Read(ref _stopped) != 0)
            return;
        nint device = Msg.Id(ObjC.Class("AVCaptureDevice"u8), Sel.DeviceWithUniqueId, ObjC.String(_deviceId));
        if (device == 0)
        {
            Fail(CameraFailure.Disconnected);
            return;
        }

        _device = ObjC.objc_retain(device);
        nint error = 0;
        nint input = Msg.Id(ObjC.Class("AVCaptureDeviceInput"u8), Sel.DeviceInputWithDevice, device, (nint)(&error));
        if (input == 0)
        {
            Fail(Classify(error));
            return;
        }

        _session = Msg.Id(Msg.Id(ObjC.Class("AVCaptureSession"u8), Sels.Alloc), Sels.Init);
        nint output = Msg.Id(Msg.Id(ObjC.Class("AVCaptureVideoDataOutput"u8), Sels.Alloc), Sels.Init);
        Msg.VoidBool(output, Sel.SetDiscardsLate, 1);
        _delegate = NewDelegate();
        Msg.Void(output, Sel.SetDelegate, _delegate, _queue);

        Msg.Void(_session, Sel.BeginConfiguration);
        if (Msg.Bool(_session, Sel.CanAddInput, input) == 0 || Msg.Bool(_session, Sel.CanAddOutput, output) == 0)
        {
            Msg.Void(_session, Sel.CommitConfiguration);
            ObjC.Release(output);
            Fail(CameraFailure.InUse);
            return;
        }

        Msg.Void(_session, Sel.AddInput, input);
        Msg.Void(_session, Sel.AddOutput, output);
        ObjC.Release(output);

        // The format and frame rate hold while the device stays locked across the start: the session's preset would
        // otherwise choose its own.
        bool locked = Msg.Bool(device, Sel.LockForConfiguration, (nint)(&error)) != 0;
        if (locked)
            ApplyFormat(device);
        // After the format: the pixel format asked for follows the device's own.
        LoadMatrixSymbols();
        Msg.Void(output, Sel.SetVideoSettings, VideoSettings(_capturePixelFormat));
        Msg.Void(_session, Sel.CommitConfiguration);
        ObserveSession();
        Msg.Void(_session, Sel.StartRunning);
        if (locked)
            Msg.Void(device, Sel.UnlockForConfiguration);
        if (Msg.Bool(_session, Sel.IsRunning) == 0 && Volatile.Read(ref _failed) == 0)
            Fail(CameraFailure.InUse);
    }

    private void ApplyFormat(nint device)
    {
        nint formats = Msg.Id(device, Sel.Formats);
        int count = formats == 0 ? 0 : (int)Msg.UInt(formats, Sels.Count);
        for (int i = 0; i < count; i++)
        {
            nint format = Msg.IdIndex(formats, Sels.ObjectAtIndex, (nuint)i);
            CMVideoDimensions size = CoreMedia.CMVideoFormatDescriptionGetDimensions(Msg.Id(format, Sel.FormatDescription));
            if (size.Width != _format.Width || size.Height != _format.Height)
                continue;
            nint ranges = Msg.Id(format, Sel.FrameRateRanges);
            int rangeCount = ranges == 0 ? 0 : (int)Msg.UInt(ranges, Sels.Count);
            for (int r = 0; r < rangeCount; r++)
            {
                nint range = Msg.IdIndex(ranges, Sels.ObjectAtIndex, (nuint)r);
                double min = Msg.Double(range, Sel.MinFrameRate), max = Msg.Double(range, Sel.MaxFrameRate);
                if (_frameRate < min - 0.01 || _frameRate > max + 0.01)
                    continue;
                Msg.Void(device, Sel.SetActiveFormat, format);
                _capturePixelFormat = CapturePixelFormat(CoreMedia.CMFormatDescriptionGetMediaSubType(Msg.Id(format, Sel.FormatDescription)));
                // A duration outside the range raises; at either end the range's own durations are used.
                CMTime duration = _frameRate >= max - 0.01 ? Msg.Time(range, Sel.MinFrameDuration)
                    : _frameRate <= min + 0.01 ? Msg.Time(range, Sel.MaxFrameDuration)
                    : new CMTime { Value = 1000, Timescale = (int)Math.Round(_frameRate * 1000), Flags = 1 };
                Msg.VoidTime(device, Sel.SetMinFrameDuration, duration);
                Msg.VoidTime(device, Sel.SetMaxFrameDuration, duration);
                return;
            }
        }
    }

    private static nint VideoSettings(uint pixelFormat)
    {
        nint pixelFormatKey = ObjC.PointerSymbol("kCVPixelBufferPixelFormatTypeKey"u8);
        nint surfaceKey = ObjC.PointerSymbol("kCVPixelBufferIOSurfacePropertiesKey"u8);
        nint* keys = stackalloc nint[2];
        nint* values = stackalloc nint[2];
        keys[0] = pixelFormatKey;
        values[0] = Msg.IdUInt(ObjC.Class("NSNumber"u8), Sel.NumberWithUnsignedInt, pixelFormat);
        keys[1] = surfaceKey;
        values[1] = Msg.Id(ObjC.Class("NSDictionary"u8), Sel.Dictionary);
        return Msg.Id(ObjC.Class("NSDictionary"u8), Sel.DictionaryWithObjectsForKeys, (nint)values, (nint)keys, (nuint)(surfaceKey != 0 ? 2 : 1));
    }

    private void ObserveSession()
    {
        nint center = Msg.Id(ObjC.Class("NSNotificationCenter"u8), Sel.DefaultCenter);
        _errorObserver = Observe(center, ObjC.PointerSymbol("AVCaptureSessionRuntimeErrorNotification"u8), _session, OnRuntimeError);
        _interruptObserver = Observe(center, ObjC.PointerSymbol("AVCaptureSessionWasInterruptedNotification"u8), _session, OnInterrupted);
        _disconnectObserver = Observe(center, ObjC.PointerSymbol("AVCaptureDeviceWasDisconnectedNotification"u8), _device,
            _ => Fail(CameraFailure.Disconnected));
    }

    private static nint Observe(nint center, nint name, nint target, Action<nint> handler)
    {
        if (name == 0)
            return 0;
        nint block = Blocks.WithObject(handler);
        nint observer = ObjC.objc_retain(Msg.Id(center, Sel.AddObserver, name, target, 0, block));
        Blocks.Release(block);
        return observer;
    }

    private void OnRuntimeError(nint notification)
    {
        nint info = Msg.Id(notification, Sels.UserInfo);
        nint key = ObjC.PointerSymbol("AVCaptureSessionErrorKey"u8);
        Fail(Classify(info == 0 || key == 0 ? 0 : Msg.Id(info, Sels.ObjectForKey, key)));
    }

    private void OnInterrupted(nint notification)
    {
        // Only another client holding the camera is reported; the system resumes the other interruptions by itself.
        // The reason is given on iOS only (AVCaptureSessionInterruptionReasonKey is API_UNAVAILABLE(macos)).
        nint info = Msg.Id(notification, Sels.UserInfo);
        nint key = ObjC.PointerSymbol("AVCaptureSessionInterruptionReasonKey"u8);
        nint reason = info == 0 || key == 0 ? 0 : Msg.Id(info, Sels.ObjectForKey, key);
        if (reason != 0 && IsInUse(Msg.Long(reason, Sels.IntegerValue)))
            Fail(CameraFailure.InUse);
    }

    /// <summary>Whether an <c>AVCaptureSessionInterruptionReason</c> means another client holds the camera.</summary>
    internal static bool IsInUse(long reason) =>
        reason is AVError.InterruptionVideoDeviceInUseByAnotherClient or AVError.InterruptionVideoDeviceNotAvailableWithMultipleForegroundApps;

    /// <summary>What an <c>NSError</c> of AVFoundation means for the preview.</summary>
    internal static CameraFailure Classify(nint error) => ClassifyCode(error == 0 ? 0 : Msg.Long(error, Sels.Code));

    /// <summary>The <c>AVError</c> codes of AVFoundation/AVError.h (macOS SDK 27.2).</summary>
    internal static CameraFailure ClassifyCode(long code) => code switch
    {
        AVError.ApplicationIsNotAuthorizedToUseDevice => CameraFailure.Denied,
        AVError.DeviceNotConnected => CameraFailure.Disconnected,
        AVError.DeviceAlreadyUsedByAnotherSession or AVError.DeviceInUseByAnotherApplication or AVError.SessionWasInterrupted => CameraFailure.InUse,
        _ => CameraFailure.Other,
    };

    private void Fail(CameraFailure failure)
    {
        if (Interlocked.Exchange(ref _failed, 1) == 0 && Volatile.Read(ref _stopped) == 0)
            _listener.OnFailed(failure);
    }

    private void Stop()
    {
        _mailbox.Close();
        nint center = Msg.Id(ObjC.Class("NSNotificationCenter"u8), Sel.DefaultCenter);
        foreach (nint observer in (ReadOnlySpan<nint>)[_errorObserver, _interruptObserver, _disconnectObserver])
        {
            if (observer != 0)
            {
                Msg.Void(center, Sel.RemoveObserver, observer);
                ObjC.Release(observer);
            }
        }

        if (_session != 0)
        {
            Msg.Void(_session, Sel.StopRunning);
            ObjC.Release(_session);
            _session = 0;
        }

        if (_delegate != 0)
            *(nint*)(_delegate + s_handleOffset) = 0; // A callback still queued finds no stream.
        ObjC.Release(_delegate);
        _delegate = 0;
        ObjC.Release(_device);
        _device = 0;
    }

    private nint NewDelegate()
    {
        if (s_delegateClass == 0)
        {
            s_delegateClass = ObjC.DefineClass("FujuCameraSampleDelegate"u8, "_stream"u8,
                [(Sel.DidOutput, (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&DidOutput)],
                DelegateMethodTypes, out s_handleOffset);
        }

        nint instance = Msg.Id(Msg.Id(s_delegateClass, Sels.Alloc), Sels.Init);
        *(nint*)(instance + s_handleOffset) = GCHandle.ToIntPtr(_self);
        return instance;
    }

    [UnmanagedCallersOnly]
    private static void DidOutput(nint self, nint selector, nint output, nint sampleBuffer, nint connection)
    {
        try
        {
            nint handle = *(nint*)(self + s_handleOffset);
            if (handle != 0 && GCHandle.FromIntPtr(handle).Target is AppleCaptureStream stream)
                stream.Deliver(sampleBuffer);
        }
        catch (Exception)
        {
            // A frame that cannot be delivered is dropped.
        }
    }

    private void Deliver(nint sampleBuffer)
    {
        if (Volatile.Read(ref _stopped) != 0)
            return;
        nint pixels = CoreMedia.CMSampleBufferGetImageBuffer(sampleBuffer);
        if (pixels == 0 || Rent() is not { } frame)
            return; // Every frame is held by the window: this one is dropped, as a late frame is.

        CoreMedia.CVPixelBufferRetain(pixels);
        frame.Token = pixels;
        frame.Width = (int)CoreMedia.CVPixelBufferGetWidth(pixels);
        frame.Height = (int)CoreMedia.CVPixelBufferGetHeight(pixels);
        frame.Rotation = _rotation;
        frame.Mirrored = _mirrored;
        uint format = CoreMedia.CVPixelBufferGetPixelFormatType(pixels);
        frame.Colorimetry = Colorimetry(format, ReadMatrix(pixels), frame.Height);
        nint surface = CoreMedia.CVPixelBufferGetIOSurface(pixels);
        if (surface != 0)
        {
            // The biplanar IOSurface itself: the window imports its two planes and converts them on the GPU.
            frame.SurfaceKind = ExternalTextureKind.IOSurface;
            frame.Surface = surface;
            frame.SurfaceFormat = ExternalTexturePixelFormat.Nv12;
        }
        else if (CoreMedia.CVPixelBufferLockBaseAddress(pixels, CoreMedia.LockReadOnly) == 0)
        {
            frame.Token2 = 1; // Locked: unlocked on release.
            frame.Memory = CameraFrameMemory.Nv12;
            frame.Plane0 = CoreMedia.CVPixelBufferGetBaseAddressOfPlane(pixels, 0);
            frame.Stride0 = (int)CoreMedia.CVPixelBufferGetBytesPerRowOfPlane(pixels, 0);
            frame.Plane1 = CoreMedia.CVPixelBufferGetBaseAddressOfPlane(pixels, 1);
            frame.Stride1 = (int)CoreMedia.CVPixelBufferGetBytesPerRowOfPlane(pixels, 1);
        }

        _mailbox.Publish(frame);
    }

    private CameraFrame? Rent()
    {
        for (int i = 0; i < Pool; i++)
        {
            if (Interlocked.CompareExchange(ref _inUse[i], 1, 0) == 0)
            {
                _frames[i].Reset();
                return _frames[i];
            }
        }

        return null;
    }

    void ICameraFrameOwner.Release(CameraFrame frame)
    {
        nint pixels = frame.Token;
        if (frame.Token2 != 0)
            CoreMedia.CVPixelBufferUnlockBaseAddress(pixels, CoreMedia.LockReadOnly);
        if (pixels != 0)
            CoreMedia.CVPixelBufferRelease(pixels);
        frame.Token = frame.Token2 = 0;
        Volatile.Write(ref _inUse[Array.IndexOf(_frames, frame)], 0);
    }

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba)
    {
        nint pixels = frame.Token;
        uint format = pixels == 0 ? 0 : CoreMedia.CVPixelBufferGetPixelFormatType(pixels);
        if (format is not (CoreMedia.PixelFormat420Video or CoreMedia.PixelFormat420Full) ||
            CoreMedia.CVPixelBufferLockBaseAddress(pixels, CoreMedia.LockReadOnly) != 0)
            return false;
        try
        {
            int lumaStride = (int)CoreMedia.CVPixelBufferGetBytesPerRowOfPlane(pixels, 0);
            int chromaStride = (int)CoreMedia.CVPixelBufferGetBytesPerRowOfPlane(pixels, 1);
            var luma = new ReadOnlySpan<byte>((void*)CoreMedia.CVPixelBufferGetBaseAddressOfPlane(pixels, 0), (lumaStride * (frame.Height - 1)) + frame.Width);
            var chroma = new ReadOnlySpan<byte>((void*)CoreMedia.CVPixelBufferGetBaseAddressOfPlane(pixels, 1),
                (chromaStride * (((frame.Height + 1) / 2) - 1)) + (((frame.Width + 1) / 2) * 2));
            PixelConversion.Nv12ToRgba(luma, lumaStride, chroma, chromaStride, frame.Width, frame.Height, frame.Colorimetry, rgba);
            return true;
        }
        finally
        {
            CoreMedia.CVPixelBufferUnlockBaseAddress(pixels, CoreMedia.LockReadOnly);
        }
    }
}
