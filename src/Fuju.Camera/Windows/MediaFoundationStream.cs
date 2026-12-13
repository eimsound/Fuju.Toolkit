using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Fuju.Camera.Windows;

/// <summary>
/// One camera capturing through an asynchronous Media Foundation source reader on a D3D11 device of its own, on the
/// adapter of the window's renderer. The reader converts the camera's format to BGRA on the GPU; each frame is copied
/// on the GPU into one of a ring of shared textures, one per pooled frame, so a texture is written again only after the
/// window gave its frame back. Opening, the reader's callbacks and stopping run on thread pool and Media Foundation
/// threads, one at a time.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class MediaFoundationStream : IDisposable, ICameraFrameOwner
{
    private const int Pool = 5;

    private readonly object _gate = new();
    private readonly string _link;
    private readonly CameraFormat _format;
    private readonly double _frameRate;
    private readonly bool _mirrored;
    private readonly FrameMailbox _mailbox;
    private readonly ICameraStreamListener _listener;
    private readonly CameraFrame[] _frames = new CameraFrame[Pool];
    private readonly int[] _inUse = new int[Pool];
    private readonly nint[] _textures = new nint[Pool];
    private readonly nint[] _shared = new nint[Pool];
    private nint _adapter;
    private nint _device;
    private nint _context;
    private nint _manager;
    private nint _source;
    private nint _reader;
    private nint _callback;
    private nint _staging;
    private int _width;
    private int _height;
    private int _stride;
    private int _outstanding;
    private int _stopped;
    private int _failed;
    private bool _released;

    public MediaFoundationStream(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        _link = device.Id;
        _format = format;
        _frameRate = frameRate;
        _mirrored = device.Position == CameraPosition.Front;
        _mailbox = mailbox;
        _listener = listener;
        for (int i = 0; i < Pool; i++)
            _frames[i] = new CameraFrame(this);
        _adapter = RendererAdapter();
        ThreadPool.UnsafeQueueUserWorkItem(static stream => stream.Run(), this, preferLocal: false);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
            return;
        ThreadPool.UnsafeQueueUserWorkItem(static stream => stream.Stop(), this, preferLocal: false);
    }

    /// <summary>The adapter of the window's renderer when it draws with Direct3D 11, so that its textures open there; read on the UI thread.</summary>
    private static nint RendererAdapter()
    {
        if (!AppWindow.TryGetCurrent(out AppWindow? window) || window is null)
            return 0;
        NativeGraphicsDevice graphics = window.GraphicsDevice;
        if (graphics.Api != NativeGraphicsApi.Direct3D11 || graphics.Handle == 0 ||
            Com.QueryInterface(graphics.Handle, Guids.IDXGIDevice, out nint dxgi) < 0)
            return 0;
        Com.DxgiDeviceGetAdapter(dxgi, out nint adapter);
        Com.Release(dxgi);
        return adapter;
    }

    private void Run()
    {
        lock (_gate)
        {
            if (Volatile.Read(ref _stopped) != 0)
                return;
            int hr;
            try
            {
                hr = Start();
            }
            catch (Exception)
            {
                hr = -1;
            }

            if (hr < 0)
                Fail(Classify(hr));
        }
    }

    private int Start()
    {
        int hr = CreateDevice();
        if (hr < 0)
            return hr;

        uint token = 0;
        nint manager = 0;
        if ((hr = Native.MFCreateDXGIDeviceManager(&token, &manager)) < 0)
            return hr;
        _manager = manager;
        if ((hr = Com.ManagerResetDevice(_manager, _device, token)) < 0)
            return hr;

        if ((hr = MediaFoundationBackend.CreateSource(_link, out _source)) < 0)
            return hr;

        _callback = ReaderCallback.Create(this);
        nint attributes = 0;
        if ((hr = Native.MFCreateAttributes(&attributes, 4)) < 0)
            return hr;
        nint reader = 0;
        try
        {
            Com.SetUnknown(attributes, Guids.AsyncCallback, _callback);
            Com.SetUnknown(attributes, Guids.D3DManager, _manager);
            Com.SetUInt32(attributes, Guids.HardwareTransforms, 1);
            Com.SetUInt32(attributes, Guids.AdvancedVideoProcessing, 1);
            hr = Native.MFCreateSourceReaderFromMediaSource(_source, attributes, &reader);
        }
        finally
        {
            Com.Release(attributes);
        }

        if (hr < 0)
            return hr;
        _reader = reader;
        if ((hr = SelectNativeType()) < 0 || (hr = SelectOutputType()) < 0 || (hr = CreateTextures()) < 0)
            return hr;
        return Com.ReaderReadSampleAsync(_reader, WinConstants.SourceReaderFirstVideoStream);
    }

    private int CreateDevice()
    {
        int* levels = stackalloc int[] { WinConstants.D3DFeatureLevel11_1, WinConstants.D3DFeatureLevel11_0 };
        nint device = 0, context = 0;
        int level = 0;
        const uint Flags = WinConstants.D3D11CreateDeviceVideoSupport | WinConstants.D3D11CreateDeviceBgraSupport;
        int hr = Native.D3D11CreateDevice(_adapter, _adapter != 0 ? WinConstants.D3DDriverTypeUnknown : WinConstants.D3DDriverTypeHardware, 0, Flags,
            levels, 2, WinConstants.D3D11SdkVersion, &device, &level, &context);
        if (hr < 0)
            return hr;
        _device = device;
        _context = context;

        // Media Foundation uses the device on its own threads: its immediate context takes a lock.
        if (Com.QueryInterface(_device, Guids.ID3D10Multithread, out nint multithread) >= 0)
        {
            Com.MultithreadSetProtected(multithread, true);
            Com.Release(multithread);
        }

        return 0;
    }

    /// <summary>Sets the camera to the native type of the chosen format, at the frame rate asked for.</summary>
    private int SelectNativeType()
    {
        int hr = Com.QueryInterface(_reader, Guids.IMFSourceReaderEx, out nint readerEx);
        if (hr < 0)
            return hr;
        try
        {
            nint chosen = 0;
            for (uint i = 0; Com.ReaderGetNativeMediaType(_reader, WinConstants.SourceReaderFirstVideoStream, i, out nint type) >= 0; i++)
            {
                if (chosen == 0 && MediaFoundationBackend.Describe(type, out CameraFormat format) &&
                    format.Width == _format.Width && format.Height == _format.Height &&
                    (_format.PixelFormat == CameraPixelFormat.Unknown || format.PixelFormat == _format.PixelFormat) &&
                    _frameRate >= format.MinFrameRate - 0.01 && _frameRate <= format.MaxFrameRate + 0.01)
                {
                    chosen = type;
                    continue;
                }

                Com.Release(type);
            }

            if (chosen == 0)
                return WinConstants.MfEInvalidMediaType;
            if (Com.GetUInt64(chosen, Guids.FrameRate, out ulong current) < 0 || Math.Abs(MediaFoundationBackend.Rate(current) - _frameRate) > 0.01)
                Com.SetUInt64(chosen, Guids.FrameRate, ((ulong)Math.Round(_frameRate * 1000) << 32) | 1000);
            hr = Com.ReaderSetNativeMediaType(readerEx, WinConstants.SourceReaderFirstVideoStream, chosen);
            Com.Release(chosen);
            return hr;
        }
        finally
        {
            Com.Release(readerEx);
        }
    }

    /// <summary>
    /// Asks the reader for BGRA with alpha, or without where its video processor gives no alpha. With
    /// <see cref="Deliver"/>, the seam of the frames' format: BGRA and a copy into a shared texture of this stream's,
    /// because D3D11 windows import no NV12 texture and no fence; with those, the reader's own NV12 textures would be
    /// published as they are.
    /// </summary>
    private int SelectOutputType()
    {
        int hr = 0;
        foreach (uint subtype in (ReadOnlySpan<uint>)[Guids.Argb32, Guids.Rgb32])
        {
            nint type = 0;
            if ((hr = Native.MFCreateMediaType(&type)) < 0)
                return hr;
            Com.SetGuid(type, Guids.MajorType, Guids.MediaTypeVideo);
            Com.SetGuid(type, Guids.Subtype, Guids.Video(subtype));
            Com.SetUInt64(type, Guids.FrameSize, ((ulong)(uint)_format.Width << 32) | (uint)_format.Height);
            hr = Com.ReaderSetCurrentMediaType(_reader, WinConstants.SourceReaderFirstVideoStream, type);
            Com.Release(type);
            if (hr >= 0)
                break;
        }

        if (hr < 0)
            return hr;
        if ((hr = Com.ReaderGetCurrentMediaType(_reader, WinConstants.SourceReaderFirstVideoStream, out nint current)) < 0)
            return hr;
        Com.GetUInt64(current, Guids.FrameSize, out ulong size);
        _width = (int)(size >> 32);
        _height = (int)(uint)size;
        _stride = Com.GetUInt32(current, Guids.DefaultStride, out uint stride) >= 0 ? (int)stride : _width * 4;
        Com.Release(current);
        return _width > 0 && _height > 0 ? 0 : WinConstants.MfEInvalidMediaType;
    }

    private int CreateTextures()
    {
        var desc = new Texture2DDesc
        {
            Width = (uint)_width,
            Height = (uint)_height,
            MipLevels = 1,
            ArraySize = 1,
            Format = WinConstants.DxgiFormatB8G8R8A8Unorm,
            SampleCount = 1,
            Usage = WinConstants.D3D11UsageDefault,
            BindFlags = WinConstants.D3D11BindShaderResource | WinConstants.D3D11BindRenderTarget,
            MiscFlags = WinConstants.D3D11ResourceMiscShared,
        };
        for (int i = 0; i < Pool; i++)
        {
            int hr = Com.DeviceCreateTexture2D(_device, desc, out _textures[i]);
            if (hr < 0)
                return hr;
            if ((hr = Com.QueryInterface(_textures[i], Guids.IDXGIResource, out nint resource)) < 0)
                return hr;
            hr = Com.DxgiResourceGetSharedHandle(resource, out _shared[i]);
            Com.Release(resource);
            if (hr < 0)
                return hr;
        }

        return 0;
    }

    /// <summary>A sample arrived, or the reader failed; on a Media Foundation thread.</summary>
    private void OnReadSample(int status, uint flags, nint sample)
    {
        if (status < 0)
        {
            Fail(Classify(status));
            return;
        }

        if ((flags & WinConstants.SourceReaderFlagError) != 0)
        {
            Fail(CameraFailure.Other);
            return;
        }

        if ((flags & WinConstants.SourceReaderFlagEndOfStream) != 0)
        {
            Fail(CameraFailure.Disconnected);
            return;
        }

        lock (_gate)
        {
            if (Volatile.Read(ref _stopped) != 0 || _reader == 0)
                return;
            if (sample != 0)
                Deliver(sample);
            int hr = Com.ReaderReadSampleAsync(_reader, WinConstants.SourceReaderFirstVideoStream);
            if (hr < 0)
                Fail(Classify(hr));
        }
    }

    private void OnEvent(nint mediaEvent)
    {
        if (mediaEvent == 0)
            return;
        Com.EventGetType(mediaEvent, out uint type);
        if (type == WinConstants.EventVideoCaptureDeviceRemoved)
            Fail(CameraFailure.Disconnected);
        else if (type == WinConstants.EventVideoCaptureDevicePreempted)
            Fail(CameraFailure.InUse);
        else if (Com.EventGetStatus(mediaEvent, out int status) >= 0 && status < 0)
            Fail(Classify(status));
    }

    /// <summary>Copies a sample into the next free texture and publishes it; under the lock.</summary>
    private void Deliver(nint sample)
    {
        int slot = Rent();
        if (slot < 0 || Com.SampleGetBufferByIndex(sample, 0, out nint buffer) < 0)
        {
            if (slot >= 0)
                Return(slot);
            return; // Every frame is held by the window: this one is dropped.
        }

        bool copied;
        try
        {
            copied = Copy(buffer, _textures[slot]);
        }
        finally
        {
            Com.Release(buffer);
        }

        if (!copied)
        {
            Return(slot);
            return;
        }

        Com.ContextFlush(_context);
        CameraFrame frame = _frames[slot];
        frame.Reset();
        frame.Width = _width;
        frame.Height = _height;
        frame.SurfaceKind = ExternalTextureKind.D3D11SharedHandle;
        frame.Surface = _shared[slot];
        frame.SurfaceFormat = ExternalTexturePixelFormat.Bgra8Unorm;
        frame.Mirrored = _mirrored;
        _mailbox.Publish(frame);
    }

    /// <summary>
    /// Copies a buffer's frame into a texture: on the GPU from the reader's own texture, else from memory, row by row
    /// where the rows run bottom up.
    /// </summary>
    private bool Copy(nint buffer, nint texture)
    {
        if (Com.QueryInterface(buffer, Guids.IMFDXGIBuffer, out nint dxgi) >= 0)
        {
            try
            {
                if (Com.DxgiBufferGetResource(dxgi, Guids.ID3D11Texture2D, out nint source) < 0)
                    return false;
                Com.DxgiBufferGetSubresourceIndex(dxgi, out uint subresource);
                var box = new D3D11Box { Right = (uint)_width, Bottom = (uint)_height, Back = 1 };
                Com.ContextCopySubresourceRegion(_context, texture, source, subresource, box);
                Com.Release(source);
                return true;
            }
            finally
            {
                Com.Release(dxgi);
            }
        }

        if (Com.QueryInterface(buffer, Guids.IMF2DBuffer, out nint buffer2D) >= 0)
        {
            try
            {
                if (Com.Buffer2DLock(buffer2D, out byte* scanline0, out int pitch) < 0)
                    return false;
                Upload(texture, scanline0, pitch);
                Com.Buffer2DUnlock(buffer2D);
                return true;
            }
            finally
            {
                Com.Release(buffer2D);
            }
        }

        if (Com.BufferLock(buffer, out byte* data) < 0)
            return false;
        Upload(texture, _stride < 0 ? data + ((long)-_stride * (_height - 1)) : data, _stride);
        Com.BufferUnlock(buffer);
        return true;
    }

    private void Upload(nint texture, byte* scanline0, int pitch)
    {
        if (pitch > 0)
        {
            Com.ContextUpdateSubresource(_context, texture, null, scanline0, (uint)pitch);
            return;
        }

        for (int y = 0; y < _height; y++)
        {
            var row = new D3D11Box { Top = (uint)y, Right = (uint)_width, Bottom = (uint)y + 1, Back = 1 };
            Com.ContextUpdateSubresource(_context, texture, &row, scanline0 + ((long)y * pitch), (uint)(_width * 4));
        }
    }

    private int Rent()
    {
        for (int i = 0; i < Pool; i++)
        {
            if (Interlocked.CompareExchange(ref _inUse[i], 1, 0) == 0)
            {
                Interlocked.Increment(ref _outstanding);
                return i;
            }
        }

        return -1;
    }

    private void Return(int slot)
    {
        Volatile.Write(ref _inUse[slot], 0);
        if (Interlocked.Decrement(ref _outstanding) == 0 && Volatile.Read(ref _stopped) != 0)
        {
            lock (_gate)
                ReleaseGpu();
        }
    }

    void ICameraFrameOwner.Release(CameraFrame frame) => Return(Array.IndexOf(_frames, frame));

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba)
    {
        lock (_gate)
        {
            int slot = Array.IndexOf(_frames, frame);
            if (_released || _device == 0 || slot < 0 || _textures[slot] == 0)
                return false;
            if (_staging == 0)
            {
                var desc = new Texture2DDesc
                {
                    Width = (uint)_width,
                    Height = (uint)_height,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = WinConstants.DxgiFormatB8G8R8A8Unorm,
                    SampleCount = 1,
                    Usage = WinConstants.D3D11UsageStaging,
                    CpuAccessFlags = WinConstants.D3D11CpuAccessRead,
                };
                if (Com.DeviceCreateTexture2D(_device, desc, out _staging) < 0)
                    return false;
            }

            Com.ContextCopyResource(_context, _staging, _textures[slot]);
            if (Com.ContextMap(_context, _staging, out MappedSubresource mapped) < 0)
                return false;
            try
            {
                int pitch = (int)mapped.RowPitch;
                var bgra = new ReadOnlySpan<byte>(mapped.Data, (pitch * (_height - 1)) + (_width * 4));
                PixelConversion.BgraToRgba(bgra, pitch, _width, _height, rgba);
                return true;
            }
            finally
            {
                Com.ContextUnmap(_context, _staging);
            }
        }
    }

    private void Stop()
    {
        lock (_gate)
        {
            Com.Release(_reader);
            _reader = 0;
            if (_source != 0)
            {
                Com.MediaSourceShutdown(_source);
                Com.Release(_source);
                _source = 0;
            }

            Com.Release(_manager);
            _manager = 0;
            Com.Release(_callback); // The reader's own reference goes with the reader; a callback still in flight finds the stream stopped.
            _callback = 0;
            _mailbox.Close();
            if (Volatile.Read(ref _outstanding) == 0)
                ReleaseGpu();
        }
    }

    /// <summary>Releases the textures and the device once stopped with no frame out; under the lock.</summary>
    private void ReleaseGpu()
    {
        if (_released || _reader != 0 || Volatile.Read(ref _outstanding) != 0)
            return;
        _released = true;
        for (int i = 0; i < Pool; i++)
        {
            Com.Release(_textures[i]);
            _textures[i] = 0;
            _shared[i] = 0;
        }

        Com.Release(_staging);
        Com.Release(_context);
        Com.Release(_device);
        Com.Release(_adapter);
        _staging = _context = _device = _adapter = 0;
    }

    /// <summary>What a Media Foundation error means for the preview.</summary>
    private static CameraFailure Classify(int hr) => hr switch
    {
        WinConstants.EAccessDenied => CameraFailure.Denied, // The privacy settings refuse the camera.
        WinConstants.MfEVideoRecordingDeviceInvalidated or WinConstants.ErrorDeviceNotConnected or WinConstants.ErrorNotFound => CameraFailure.Disconnected,
        WinConstants.MfEVideoRecordingDevicePreempted or WinConstants.ErrorSharingViolation => CameraFailure.InUse,
        WinConstants.MfEHwMftFailedStartStreaming => CameraFailure.InUse, // Another application streams from the camera.
        _ => CameraFailure.Other,
    };

    private void Fail(CameraFailure failure)
    {
        if (Interlocked.Exchange(ref _failed, 1) == 0 && Volatile.Read(ref _stopped) == 0)
            _listener.OnFailed(failure);
    }

    /// <summary>
    /// <c>IMFSourceReaderCallback</c> as a COM object in native memory: a vtable of <c>[UnmanagedCallersOnly]</c>
    /// methods, a reference count, and a handle to the stream, freed with the last reference.
    /// </summary>
    private static class ReaderCallback
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Instance
        {
            public void** Vtable;
            public int References;
            public nint Stream;
        }

        private static void** s_vtable;

        public static nint Create(MediaFoundationStream stream)
        {
            if (s_vtable == null)
            {
                void** vtable = (void**)NativeMemory.Alloc((nuint)(Slots.CallbackCount * sizeof(void*))); // mfreadwrite.h: IMFSourceReaderCallbackVtbl
                vtable[Slots.QueryInterface] = (delegate* unmanaged<Instance*, Guid*, nint*, int>)&QueryInterface;
                vtable[Slots.AddRef] = (delegate* unmanaged<Instance*, uint>)&AddRef;
                vtable[Slots.Release] = (delegate* unmanaged<Instance*, uint>)&Release;
                // mfreadwrite.h: OnReadSample(HRESULT, DWORD, DWORD, LONGLONG, IMFSample*), OnFlush(DWORD), OnEvent(DWORD, IMFMediaEvent*)
                vtable[Slots.CallbackOnReadSample] = (delegate* unmanaged<Instance*, int, uint, uint, long, nint, int>)&OnReadSample;
                vtable[Slots.CallbackOnFlush] = (delegate* unmanaged<Instance*, uint, int>)&OnFlush;
                vtable[Slots.CallbackOnEvent] = (delegate* unmanaged<Instance*, uint, nint, int>)&OnEvent;
                s_vtable = vtable;
            }

            var instance = (Instance*)NativeMemory.Alloc((nuint)sizeof(Instance));
            instance->Vtable = s_vtable;
            instance->References = 1;
            instance->Stream = GCHandle.ToIntPtr(GCHandle.Alloc(stream));
            return (nint)instance;
        }

        private static MediaFoundationStream? Stream(Instance* self) =>
            GCHandle.FromIntPtr(self->Stream).Target as MediaFoundationStream;

        [UnmanagedCallersOnly]
        private static int QueryInterface(Instance* self, Guid* iid, nint* result)
        {
            if (*iid == Guids.IUnknown || *iid == Guids.IMFSourceReaderCallback)
            {
                Interlocked.Increment(ref self->References);
                *result = (nint)self;
                return 0;
            }

            *result = 0;
            return WinConstants.ENoInterface;
        }

        [UnmanagedCallersOnly]
        private static uint AddRef(Instance* self) => (uint)Interlocked.Increment(ref self->References);

        [UnmanagedCallersOnly]
        private static uint Release(Instance* self)
        {
            int left = Interlocked.Decrement(ref self->References);
            if (left == 0)
            {
                GCHandle.FromIntPtr(self->Stream).Free();
                NativeMemory.Free(self);
            }

            return (uint)left;
        }

        [UnmanagedCallersOnly]
        private static int OnReadSample(Instance* self, int status, uint stream, uint flags, long timestamp, nint sample)
        {
            try
            {
                Stream(self)?.OnReadSample(status, flags, sample);
            }
            catch (Exception)
            {
                // A frame that cannot be delivered is dropped; nothing may unwind into Media Foundation.
            }

            return 0;
        }

        [UnmanagedCallersOnly]
        private static int OnFlush(Instance* self, uint stream) => 0;

        [UnmanagedCallersOnly]
        private static int OnEvent(Instance* self, uint stream, nint mediaEvent)
        {
            try
            {
                Stream(self)?.OnEvent(mediaEvent);
            }
            catch (Exception)
            {
                // As above.
            }

            return 0;
        }
    }
}
