using System.Runtime.InteropServices;

namespace Fuju.Camera.Android;

/// <summary>
/// One camera capturing into an <c>AImageReader</c>: opened and closed on the thread pool (the NDK's calls block for a
/// moment), its images received on the reader's own thread. A frame keeps its image, and so its hardware buffer, until
/// the window gives it back with the fence of its last read. The reader lives until every frame is back.
/// </summary>
internal sealed unsafe class AndroidCaptureStream : IDisposable, ICameraFrameOwner
{
    private const int Pool = 4;

    private readonly nint _manager;
    private readonly byte[] _id;
    private readonly int _width;
    private readonly int _height;
    private readonly int _minRate;
    private readonly int _maxRate;
    private readonly int _rotation;
    private readonly bool _mirrored;
    private readonly FrameMailbox _mailbox;
    private readonly ICameraStreamListener _listener;
    private readonly CameraFrame[] _frames = new CameraFrame[Pool];
    private readonly int[] _inUse = new int[Pool];
    private readonly nint[] _copies = new nint[Pool];
    private readonly nuint[] _copyCapacities = new nuint[Pool];
    private readonly object _gate = new();
    private readonly VideoColorimetry _colorimetry = new(VideoColorMatrix.Bt601, VideoColorRange.Full); // JFIF, as Camera2's YUV is
    private GCHandle _self;
    private Ndk.DeviceCallbacks* _deviceCallbacks;
    private Ndk.SessionCallbacks* _sessionCallbacks;
    private Ndk.ImageListener* _imageListener;
    private nint _reader;
    private nint _device;
    private nint _container;
    private nint _output;
    private nint _target;
    private nint _request;
    private nint _session;
    private int _stopped;
    private int _closed;
    private int _failed;
    private int _outstanding;
    private int _callbacks;
    private int _readerClosing;
    private int _finished;

    public AndroidCaptureStream(AndroidCameraBackend backend, CameraDevice device, CameraFormat format, FrameMailbox mailbox,
        ICameraStreamListener listener)
    {
        _manager = backend.Manager;
        _id = Ndk.Id(device.Id);
        _width = format.Width;
        _height = format.Height;
        _minRate = (int)Math.Round(format.MinFrameRate);
        _maxRate = (int)Math.Round(format.MaxFrameRate);
        _rotation = device.Rotation;
        _mirrored = device.Position == CameraPosition.Front;
        _mailbox = mailbox;
        _listener = listener;
        for (int i = 0; i < Pool; i++)
            _frames[i] = new CameraFrame(this);
        _self = GCHandle.Alloc(this);
        ThreadPool.UnsafeQueueUserWorkItem(static stream => stream.Start(), this, preferLocal: false);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
            return;
        ThreadPool.UnsafeQueueUserWorkItem(static stream => stream.Stop(), this, preferLocal: false);
    }

    private void Start()
    {
        lock (_gate)
        {
            try
            {
                if (Volatile.Read(ref _stopped) == 0)
                    Open();
            }
            catch (Exception)
            {
                Fail(CameraFailure.Other);
            }
        }
    }

    private void Open()
    {
        nint context = GCHandle.ToIntPtr(_self);
        _deviceCallbacks = (Ndk.DeviceCallbacks*)NativeMemory.AllocZeroed((nuint)sizeof(Ndk.DeviceCallbacks));
        _deviceCallbacks->Context = context;
        _deviceCallbacks->OnDisconnected = &OnDisconnected;
        _deviceCallbacks->OnError = &OnError;
        _sessionCallbacks = (Ndk.SessionCallbacks*)NativeMemory.AllocZeroed((nuint)sizeof(Ndk.SessionCallbacks));
        _sessionCallbacks->Context = context;
        _sessionCallbacks->OnClosed = &OnSessionState;
        _sessionCallbacks->OnReady = &OnSessionState;
        _sessionCallbacks->OnActive = &OnSessionState;
        _imageListener = (Ndk.ImageListener*)NativeMemory.AllocZeroed((nuint)sizeof(Ndk.ImageListener));
        _imageListener->Context = context;
        _imageListener->OnImageAvailable = &OnImageAvailable;

        // Images the GPU samples and the CPU can still read for a still; where the device cannot sample YUV images on
        // the GPU, images the CPU reads, copied into planes.
        nint reader = 0;
        if (Ndk.AImageReader_newWithUsage(_width, _height, Ndk.ImageFormatYuv420, Ndk.UsageGpuSampledImage | Ndk.UsageCpuReadRarely, Pool + 2, &reader) != Ndk.Ok)
        {
            reader = 0;
            if (Ndk.AImageReader_newWithUsage(_width, _height, Ndk.ImageFormatYuv420, Ndk.UsageCpuReadOften, Pool + 2, &reader) != Ndk.Ok)
            {
                Fail(CameraFailure.Other);
                return;
            }
        }

        _reader = reader;
        nint window = 0;
        if (Ndk.AImageReader_getWindow(reader, &window) != Ndk.Ok || Ndk.AImageReader_setImageListener(reader, _imageListener) != Ndk.Ok)
        {
            Fail(CameraFailure.Other);
            return;
        }

        nint device = 0;
        int status;
        fixed (byte* id = _id)
            status = Ndk.ACameraManager_openCamera(_manager, id, _deviceCallbacks, &device);
        if (status != Ndk.Ok)
        {
            Fail(Classify(status));
            return;
        }

        _device = device;
        nint container = 0, output = 0, target = 0, request = 0, session = 0;
        if (Ndk.ACaptureSessionOutputContainer_create(&container) != Ndk.Ok)
        {
            Fail(CameraFailure.Other);
            return;
        }

        _container = container;
        if (Ndk.ACaptureSessionOutput_create(window, &output) != Ndk.Ok)
        {
            Fail(CameraFailure.Other);
            return;
        }

        _output = output;
        Ndk.ACaptureSessionOutputContainer_add(container, output);
        if (Ndk.ACameraOutputTarget_create(window, &target) != Ndk.Ok)
        {
            Fail(CameraFailure.Other);
            return;
        }

        _target = target;
        if ((status = Ndk.ACameraDevice_createCaptureRequest(device, Ndk.TemplatePreview, &request)) != Ndk.Ok)
        {
            Fail(Classify(status));
            return;
        }

        _request = request;
        Ndk.ACaptureRequest_addTarget(request, target);
        if (_maxRate > 0)
        {
            int* fps = stackalloc int[2] { _minRate, _maxRate };
            Ndk.ACaptureRequest_setEntry_i32(request, Ndk.TagControlAeTargetFpsRange, 2, fps);
        }

        if ((status = Ndk.ACameraDevice_createCaptureSession(device, container, _sessionCallbacks, &session)) != Ndk.Ok)
        {
            Fail(Classify(status));
            return;
        }

        _session = session;
        if ((status = Ndk.ACameraCaptureSession_setRepeatingRequest(session, 0, 1, &request, null)) != Ndk.Ok)
            Fail(Classify(status));
    }

    private static CameraFailure Classify(int status) => status switch
    {
        Ndk.ErrorCameraInUse or Ndk.ErrorMaxCameraInUse => CameraFailure.InUse,
        Ndk.ErrorCameraDisabled or Ndk.ErrorPermissionDenied => CameraFailure.Denied,
        Ndk.ErrorCameraDisconnected => CameraFailure.Disconnected,
        _ => CameraFailure.Other,
    };

    private void Fail(CameraFailure failure)
    {
        if (Interlocked.Exchange(ref _failed, 1) == 0 && Volatile.Read(ref _stopped) == 0)
            _listener.OnFailed(failure);
    }

    private static AndroidCaptureStream? From(nint context) =>
        context == 0 ? null : GCHandle.FromIntPtr(context).Target as AndroidCaptureStream;

    [UnmanagedCallersOnly]
    private static void OnDisconnected(nint context, nint device)
    {
        try
        {
            From(context)?.Fail(CameraFailure.Disconnected);
        }
        catch (Exception)
        {
            // Nothing may unwind into the camera's thread.
        }
    }

    [UnmanagedCallersOnly]
    private static void OnError(nint context, nint device, int error)
    {
        try
        {
            From(context)?.Fail(error switch
            {
                Ndk.DeviceErrorCameraInUse or Ndk.DeviceErrorMaxCamerasInUse => CameraFailure.InUse,
                Ndk.DeviceErrorCameraDisabled => CameraFailure.Denied,
                _ => CameraFailure.Other,
            });
        }
        catch (Exception)
        {
            // As above.
        }
    }

    [UnmanagedCallersOnly]
    private static void OnSessionState(nint context, nint session)
    {
        // The device's callbacks report what matters; a session's states change nothing here.
    }

    [UnmanagedCallersOnly]
    private static void OnImageAvailable(nint context, nint reader)
    {
        try
        {
            From(context)?.Acquire();
        }
        catch (Exception)
        {
            // An image that cannot be delivered is dropped.
        }
    }

    private void Acquire()
    {
        Interlocked.Increment(ref _callbacks);
        try
        {
            if (Volatile.Read(ref _readerClosing) != 0 || Volatile.Read(ref _stopped) != 0 || Rent() is not { } frame)
                return; // Every frame is held by the window: the image waits in the reader, and the newest is taken next time.

            nint image = 0;
            if (Ndk.AImageReader_acquireLatestImage(_reader, &image) != Ndk.Ok || image == 0)
            {
                Return(frame);
                return;
            }

            Interlocked.Increment(ref _outstanding);
            Fill(frame, image);
            _mailbox.Publish(frame);
        }
        finally
        {
            Interlocked.Decrement(ref _callbacks);
        }
    }

    private void Fill(CameraFrame frame, nint image)
    {
        int width = 0, height = 0;
        Ndk.AImage_getWidth(image, &width);
        Ndk.AImage_getHeight(image, &height);
        frame.Token = image;
        frame.Width = width;
        frame.Height = height;
        frame.Rotation = _rotation;
        frame.Mirrored = _mirrored;
        frame.Colorimetry = _colorimetry;

        // The hardware buffer, drawn as it is; where the image has none, its planes, read by the CPU.
        nint buffer = 0;
        if (Ndk.AImage_getHardwareBuffer(image, &buffer) == Ndk.Ok && buffer != 0)
            frame.HardwareBuffer = buffer;
        else
            MapPlanes(frame, image, Array.IndexOf(_frames, frame));
    }

    /// <summary>
    /// Points the frame at the image's planes where they are NV12 already (Cb and Cr interleaved, Cb first), and
    /// copies them into NV12 otherwise.
    /// </summary>
    private void MapPlanes(CameraFrame frame, nint image, int slot)
    {
        byte* y = null, u = null, v = null;
        int length = 0, yStride = 0, uStride = 0, vStride = 0, uPixel = 0, vPixel = 0;
        if (Ndk.AImage_getPlaneData(image, 0, &y, &length) != Ndk.Ok ||
            Ndk.AImage_getPlaneData(image, 1, &u, &length) != Ndk.Ok ||
            Ndk.AImage_getPlaneData(image, 2, &v, &length) != Ndk.Ok)
            return;
        Ndk.AImage_getPlaneRowStride(image, 0, &yStride);
        Ndk.AImage_getPlaneRowStride(image, 1, &uStride);
        Ndk.AImage_getPlaneRowStride(image, 2, &vStride);
        Ndk.AImage_getPlanePixelStride(image, 1, &uPixel);
        Ndk.AImage_getPlanePixelStride(image, 2, &vPixel);

        frame.Memory = CameraFrameMemory.Nv12;
        frame.Plane0 = (nint)y;
        frame.Stride0 = yStride;
        if (uPixel == 2 && vPixel == 2 && v == u + 1 && uStride == vStride)
        {
            frame.Plane1 = (nint)u;
            frame.Stride1 = uStride;
            return;
        }

        int chromaWidth = (frame.Width + 1) / 2, chromaHeight = (frame.Height + 1) / 2;
        nint copy = _copies[slot] = NativeBuffer.Ensure(_copies[slot], ref _copyCapacities[slot], (nuint)(chromaWidth * 2 * chromaHeight));
        byte* cbcr = (byte*)copy;
        for (int row = 0; row < chromaHeight; row++)
        {
            byte* uRow = u + (row * uStride), vRow = v + (row * vStride), outRow = cbcr + (row * chromaWidth * 2);
            for (int x = 0; x < chromaWidth; x++)
            {
                outRow[x * 2] = uRow[x * uPixel];
                outRow[(x * 2) + 1] = vRow[x * vPixel];
            }
        }

        frame.Plane1 = copy;
        frame.Stride1 = chromaWidth * 2;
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

    private void Return(CameraFrame frame) => Volatile.Write(ref _inUse[Array.IndexOf(_frames, frame)], 0);

    void ICameraFrameOwner.Release(CameraFrame frame)
    {
        nint image = frame.Token;
        int fence = frame.ReleaseFence;
        frame.Token = 0;
        frame.ReleaseFence = -1;
        if (image != 0)
        {
            // The image goes back to the reader once the GPU signals that it has read the buffer.
            if (fence >= 0)
                Ndk.AImage_deleteAsync(image, fence);
            else
                Ndk.AImage_delete(image);
        }

        Return(frame);
        if (Interlocked.Decrement(ref _outstanding) == 0 && Volatile.Read(ref _closed) != 0)
            ThreadPool.UnsafeQueueUserWorkItem(static stream => stream.Finish(), this, preferLocal: false);
    }

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba)
    {
        nint image = frame.Token;
        byte* y = null, u = null, v = null;
        int length = 0, yStride = 0, uStride = 0, vStride = 0, uPixel = 0, vPixel = 0;
        if (image == 0 ||
            Ndk.AImage_getPlaneData(image, 0, &y, &length) != Ndk.Ok ||
            Ndk.AImage_getPlaneData(image, 1, &u, &length) != Ndk.Ok ||
            Ndk.AImage_getPlaneData(image, 2, &v, &length) != Ndk.Ok)
            return false;
        Ndk.AImage_getPlaneRowStride(image, 0, &yStride);
        Ndk.AImage_getPlaneRowStride(image, 1, &uStride);
        Ndk.AImage_getPlaneRowStride(image, 2, &vStride);
        Ndk.AImage_getPlanePixelStride(image, 1, &uPixel);
        Ndk.AImage_getPlanePixelStride(image, 2, &vPixel);

        Span<float> m = stackalloc float[12];
        frame.Colorimetry.ToRgbMatrix(m);
        int width = frame.Width;
        for (int row = 0; row < frame.Height; row++)
        {
            byte* yRow = y + (row * yStride), uRow = u + ((row >> 1) * uStride), vRow = v + ((row >> 1) * vStride);
            Span<byte> outRow = rgba.Slice(row * width * 4, width * 4);
            for (int x = 0; x < width; x++)
            {
                float l = yRow[x] / 255f, cb = uRow[(x >> 1) * uPixel] / 255f, cr = vRow[(x >> 1) * vPixel] / 255f;
                outRow[(x * 4) + 0] = ToByte((m[0] * l) + (m[1] * cb) + (m[2] * cr) + m[3]);
                outRow[(x * 4) + 1] = ToByte((m[4] * l) + (m[5] * cb) + (m[6] * cr) + m[7]);
                outRow[(x * 4) + 2] = ToByte((m[8] * l) + (m[9] * cb) + (m[10] * cr) + m[11]);
                outRow[(x * 4) + 3] = 255;
            }
        }

        return true;
    }

    private static byte ToByte(float value) => (byte)Math.Clamp((int)((value * 255f) + 0.5f), 0, 255);

    private void Stop()
    {
        lock (_gate)
        {
            try
            {
                if (_session != 0)
                {
                    Ndk.ACameraCaptureSession_stopRepeating(_session);
                    Ndk.ACameraCaptureSession_close(_session);
                    _session = 0;
                }

                if (_device != 0)
                {
                    Ndk.ACameraDevice_close(_device);
                    _device = 0;
                }

                if (_request != 0)
                    Ndk.ACaptureRequest_free(_request);
                if (_target != 0)
                    Ndk.ACameraOutputTarget_free(_target);
                if (_output != 0)
                    Ndk.ACaptureSessionOutput_free(_output);
                if (_container != 0)
                    Ndk.ACaptureSessionOutputContainer_free(_container);
                _request = _target = _output = _container = 0;
            }
            catch (Exception)
            {
                // Stopping reports nothing: the preview has gone.
            }
        }

        _mailbox.Close();
        Volatile.Write(ref _closed, 1);
        if (Volatile.Read(ref _outstanding) == 0)
            Finish();
    }

    /// <summary>Deletes the reader once the camera is closed and every frame is back, then frees the rest.</summary>
    private void Finish()
    {
        if (Volatile.Read(ref _outstanding) != 0 || Interlocked.Exchange(ref _finished, 1) != 0)
            return;
        Volatile.Write(ref _readerClosing, 1);
        SpinWait spin = default;
        while (Volatile.Read(ref _callbacks) != 0)
            spin.SpinOnce();

        lock (_gate)
        {
            if (_reader != 0)
            {
                Ndk.AImageReader_setImageListener(_reader, null);
                Ndk.AImageReader_delete(_reader);
                _reader = 0;
            }

            NativeMemory.Free(_deviceCallbacks);
            NativeMemory.Free(_sessionCallbacks);
            NativeMemory.Free(_imageListener);
            _deviceCallbacks = null;
            _sessionCallbacks = null;
            _imageListener = null;
            for (int i = 0; i < Pool; i++)
                NativeBuffer.Free(ref _copies[i], ref _copyCapacities[i]);
            _self.Free();
        }
    }
}
