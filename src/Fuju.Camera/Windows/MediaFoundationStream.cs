using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Fuju.Camera.Windows;

/// <summary>
/// One camera capturing through an asynchronous Media Foundation source reader on a D3D11 device of its own, on the
/// adapter of the window's renderer. The reader gives NV12, as the camera does or through its video processor, and the
/// frames stay NV12 all the way: a sample's own texture is published as it is when it is shared (see
/// <see cref="MediaFoundationFrames.Classify"/>), held until the window gave the frame back; otherwise it is copied on
/// the GPU, NV12 to NV12, into one of a ring of shared keyed-mutex textures, one per pooled frame, written again only
/// after the window gave its frame back. A sample in memory is published as NV12 planes. Opening, the reader's
/// callbacks and stopping run on thread pool and Media Foundation threads, one at a time.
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
    private readonly nint[] _mutexes = new nint[Pool];
    private readonly bool[] _locked2D = new bool[Pool];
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
    private VideoColorimetry _colorimetry;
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
        if ((hr = SelectNativeType()) < 0 || (hr = SelectOutputType()) < 0)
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
    /// Asks the reader for NV12 (mfapi.h: MFVideoFormat_NV12): the camera's own where it gives it, else what the
    /// reader's video processor (enabled with <c>MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING</c>) converts to on
    /// the GPU. With <see cref="Deliver"/>, the seam of the frames' format. The type it answers carries the
    /// colorimetry (<c>MF_MT_YUV_MATRIX</c>, <c>MF_MT_VIDEO_NOMINAL_RANGE</c>).
    /// </summary>
    private int SelectOutputType()
    {
        nint type = 0;
        int hr = Native.MFCreateMediaType(&type);
        if (hr < 0)
            return hr;
        Com.SetGuid(type, Guids.MajorType, Guids.MediaTypeVideo);
        Com.SetGuid(type, Guids.Subtype, Guids.Video(Guids.Nv12));
        Com.SetUInt64(type, Guids.FrameSize, ((ulong)(uint)_format.Width << 32) | (uint)_format.Height);
        hr = Com.ReaderSetCurrentMediaType(_reader, WinConstants.SourceReaderFirstVideoStream, type);
        Com.Release(type);
        if (hr < 0)
            return hr;
        if ((hr = Com.ReaderGetCurrentMediaType(_reader, WinConstants.SourceReaderFirstVideoStream, out nint current)) < 0)
            return hr;
        Com.GetUInt64(current, Guids.FrameSize, out ulong size);
        _width = (int)(size >> 32);
        _height = (int)(uint)size;
        _stride = Com.GetUInt32(current, Guids.DefaultStride, out uint stride) >= 0 && (int)stride > 0 ? (int)stride : _width;
        Com.GetUInt32(current, Guids.YuvMatrix, out uint matrix); // Left 0, unknown, where the type does not say.
        Com.GetUInt32(current, Guids.VideoNominalRange, out uint range);
        _colorimetry = MediaFoundationFrames.Colorimetry(matrix, range, _height);
        Com.Release(current);
        return _width > 0 && _height > 0 ? 0 : WinConstants.MfEInvalidMediaType;
    }

    // Why the reader's textures are rarely shared, and nothing here asks them to be: MF_SA_D3D11_SHARED and
    // MF_SA_D3D11_SHARED_WITHOUT_MUTEX (mftransform.h) are documented, on Microsoft Learn (MicrosoftDocs/win32
    // desktop-src/medfound/mf-sa-d3d11-shared.md and ...-shared-without-mutex.md), only as attributes of the video sample
    // allocator, "in the IMFVideoSampleAllocatorEx::InitializeSampleAllocatorEx method". The sibling hints
    // MF_SA_D3D11_BINDFLAGS and MF_SA_D3D11_USAGE are documented on an MFT's output stream attributes, which the pages
    // of the two shared attributes do not say; an IMFSourceReader allocates through no allocator of ours, and no page
    // gives a route to set either for its output. So a texture is published as it is only when it happens to be shared
    // (MediaFoundationFrames.Classify), and otherwise copied NV12 to NV12.

    /// <summary>
    /// Creates the ring of NV12 textures the frames that cannot be published as they are are copied into, once, when the
    /// first needs it: shared with a keyed mutex (<c>D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX</c>, d3d11.h), which the window
    /// acquires to read; under the lock.
    /// </summary>
    private int EnsureTextures()
    {
        if (_textures[0] != 0)
            return 0;
        var desc = new Texture2DDesc
        {
            Width = (uint)_width,
            Height = (uint)_height,
            MipLevels = 1,
            ArraySize = 1,
            Format = WinConstants.DxgiFormatNv12,
            SampleCount = 1,
            Usage = WinConstants.D3D11UsageDefault,
            BindFlags = WinConstants.D3D11BindShaderResource,
            MiscFlags = WinConstants.D3D11ResourceMiscSharedKeyedMutex,
        };
        for (int i = 0; i < Pool; i++)
        {
            int hr = Com.DeviceCreateTexture2D(_device, desc, out _textures[i]);
            if (hr < 0)
                return hr;
            if ((hr = Com.QueryInterface(_textures[i], Guids.IDXGIKeyedMutex, out _mutexes[i])) < 0)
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

    /// <summary>Publishes a sample's NV12 frame, the cheapest way it can be; under the lock.</summary>
    private void Deliver(nint sample)
    {
        int slot = Rent();
        if (slot < 0 || Com.SampleGetBufferByIndex(sample, 0, out nint buffer) < 0)
        {
            if (slot >= 0)
                Return(slot);
            return; // Every frame is held by the window: this one is dropped.
        }

        CameraFrame frame = _frames[slot];
        frame.Reset();
        frame.Width = _width;
        frame.Height = _height;
        frame.Mirrored = _mirrored;
        frame.Colorimetry = _colorimetry;
        bool published;
        try
        {
            published = Com.QueryInterface(buffer, Guids.IMFDXGIBuffer, out nint dxgi) >= 0
                ? PublishTexture(dxgi, sample, slot, frame)
                : PublishMemory(buffer, sample, slot, frame);
        }
        finally
        {
            Com.Release(buffer);
        }

        if (!published)
        {
            Return(slot);
            return;
        }

        _mailbox.Publish(frame);
    }

    /// <summary>Takes ownership of <paramref name="dxgi"/>.</summary>
    private bool PublishTexture(nint dxgi, nint sample, int slot, CameraFrame frame)
    {
        try
        {
            if (Com.DxgiBufferGetResource(dxgi, Guids.ID3D11Texture2D, out nint texture) < 0)
                return false;
            Com.DxgiBufferGetSubresourceIndex(dxgi, out uint subresource);
            Texture2DDesc desc = Com.Texture2DGetDesc(texture);
            var route = MediaFoundationFrames.Classify(desc.Format, desc.ArraySize, subresource, desc.MiscFlags);
            if (route != MediaFoundationFrames.Route.Copy && Com.QueryInterface(texture, Guids.IDXGIResource, out nint resource) >= 0)
            {
                int hr = Com.DxgiResourceGetSharedHandle(resource, out nint handle);
                Com.Release(resource);
                if (hr >= 0 && handle != 0)
                {
                    // The sample, and so its texture, is held until the window gives the frame back: Media Foundation
                    // writes it again only after that.
                    Com.AddRef(sample);
                    frame.Token = sample;
                    frame.Token2 = texture; // Ours now.
                    frame.SurfaceKind = ExternalTextureKind.D3D11SharedHandle;
                    frame.Surface = handle;
                    frame.SurfaceFormat = ExternalTexturePixelFormat.Nv12;
                    frame.SurfaceSync = MediaFoundationFrames.Sync(route);
                    if (route == MediaFoundationFrames.Route.Direct)
                        Com.ContextFlush(_context); // No mutex orders the writes: the GPU commands must be queued before another device reads.
                    return true;
                }
            }

            try
            {
                return CopyTexture(texture, subresource, slot, frame);
            }
            finally
            {
                Com.Release(texture);
            }
        }
        finally
        {
            Com.Release(dxgi);
        }
    }

    /// <summary>
    /// Copies a texture, NV12 to NV12 on the GPU, into the slot's shared texture, holding its keyed mutex for the write
    /// (dxgi.h: <c>IDXGIKeyedMutex::AcquireSync</c> returns <c>S_OK</c> once it is held). A mutex the window still holds,
    /// which it does not while the frame is out, drops the frame.
    /// </summary>
    private bool CopyTexture(nint source, uint subresource, int slot, CameraFrame frame)
    {
        if (EnsureTextures() < 0 || Com.KeyedMutexAcquireSync(_mutexes[slot], MediaFoundationFrames.MutexKey, 0) != 0)
            return false;
        var box = new D3D11Box { Right = (uint)_width, Bottom = (uint)_height, Back = 1 };
        Com.ContextCopySubresourceRegion(_context, _textures[slot], source, subresource, box);
        Com.ContextFlush(_context);
        Com.KeyedMutexReleaseSync(_mutexes[slot], MediaFoundationFrames.MutexKey);
        frame.SurfaceKind = ExternalTextureKind.D3D11SharedHandle;
        frame.Surface = _shared[slot];
        frame.SurfaceFormat = ExternalTexturePixelFormat.Nv12;
        frame.SurfaceSync = MediaFoundationFrames.Sync(MediaFoundationFrames.Route.DirectKeyedMutex);
        return true;
    }

    /// <summary>
    /// Publishes a sample held in memory as its NV12 planes, locked until the window gives the frame back: the luma
    /// rows, then the interleaved chroma rows at the same pitch (Media Foundation's NV12 layout, "Recommended 8-Bit YUV
    /// Formats for Video Rendering").
    /// </summary>
    private bool PublishMemory(nint buffer, nint sample, int slot, CameraFrame frame)
    {
        byte* scanline0;
        int pitch;
        if (Com.QueryInterface(buffer, Guids.IMF2DBuffer, out nint buffer2D) >= 0)
        {
            if (Com.Buffer2DLock(buffer2D, out scanline0, out pitch) < 0)
            {
                Com.Release(buffer2D);
                return false;
            }

            frame.Token2 = buffer2D;
            _locked2D[slot] = true;
        }
        else
        {
            if (Com.BufferLock(buffer, out scanline0) < 0)
                return false;
            pitch = _stride;
            Com.AddRef(buffer);
            frame.Token2 = buffer;
            _locked2D[slot] = false;
        }

        if (pitch <= 0)
        {
            Unlock(slot, frame);
            return false; // Rows that run bottom up are not NV12's.
        }

        Com.AddRef(sample);
        frame.Token = sample;
        frame.Memory = CameraFrameMemory.Nv12;
        frame.Plane0 = (nint)scanline0;
        frame.Stride0 = pitch;
        frame.Plane1 = (nint)(scanline0 + ((long)pitch * _height));
        frame.Stride1 = pitch;
        return true;
    }

    private void Unlock(int slot, CameraFrame frame)
    {
        if (_locked2D[slot])
            Com.Buffer2DUnlock(frame.Token2);
        else
            Com.BufferUnlock(frame.Token2);
        Com.Release(frame.Token2);
        frame.Token2 = 0;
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

    void ICameraFrameOwner.Release(CameraFrame frame)
    {
        int slot = Array.IndexOf(_frames, frame);
        if (frame.Memory != CameraFrameMemory.None)
            Unlock(slot, frame);
        else
            Com.Release(frame.Token2); // A sample's own texture, if that was published.
        Com.Release(frame.Token);
        frame.Token = frame.Token2 = 0;
        Return(slot);
    }

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba)
    {
        lock (_gate)
        {
            int slot = Array.IndexOf(_frames, frame);
            nint texture = frame.Token2 != 0 ? frame.Token2 : slot >= 0 ? _textures[slot] : 0;
            if (_released || _device == 0 || texture == 0)
                return false;
            if (_staging == 0)
            {
                var desc = new Texture2DDesc
                {
                    Width = (uint)_width,
                    Height = (uint)_height,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = WinConstants.DxgiFormatNv12,
                    SampleCount = 1,
                    Usage = WinConstants.D3D11UsageStaging,
                    CpuAccessFlags = WinConstants.D3D11CpuAccessRead,
                };
                if (Com.DeviceCreateTexture2D(_device, desc, out _staging) < 0)
                    return false;
            }

            Com.ContextCopyResource(_context, _staging, texture);
            if (Com.ContextMap(_context, _staging, out MappedSubresource mapped) < 0)
                return false;
            try
            {
                // Source: Microsoft Learn, DXGI_FORMAT enumeration (sdk-api dxgiformat/ne-dxgiformat-dxgi_format.md),
                // DXGI_FORMAT_NV12: "Direct3D 11 staging resources and initData parameters for this format use
                // (rowPitch * (height + (height / 2))) bytes. The first (SysMemPitch * height) bytes are the Y plane, the
                // remaining (SysMemPitch * (height / 2)) bytes are the UV plane": the chroma plane follows RowPitch times
                // the height, at the same pitch. Width and height are even there.
                int pitch = (int)mapped.RowPitch;
                var luma = new ReadOnlySpan<byte>(mapped.Data, (pitch * (_height - 1)) + _width);
                var chroma = new ReadOnlySpan<byte>((byte*)mapped.Data + ((long)pitch * _height), (pitch * (((_height + 1) / 2) - 1)) + (((_width + 1) / 2) * 2));
                PixelConversion.Nv12ToRgba(luma, pitch, chroma, pitch, _width, _height, frame.Colorimetry, rgba);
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
            Com.Release(_mutexes[i]);
            _mutexes[i] = 0;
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
