using System.Runtime.InteropServices;

namespace Fuju.Camera.Linux;

/// <summary>The parts of <c>linux/videodev2.h</c> the V4L2 capture uses, laid out for 64-bit Linux.</summary>
internal static unsafe class V4L2
{
    public const uint CapVideoCapture = 0x1;
    public const uint CapStreaming = 0x04000000;
    public const uint CapDeviceCaps = 0x80000000;
    public const uint BufTypeVideoCapture = 1;
    public const uint MemoryMmap = 1;
    public const uint FieldAny = 0;
    public const uint FrameSizeDiscrete = 1;
    public const uint FrameIntervalDiscrete = 1; // Source: linux/videodev2.h, V4L2_FRMIVAL_TYPE_DISCRETE
    public const uint CapTimePerFrame = 0x1000;
    public const uint ColorspaceSrgb = 8;
    public const uint YCbCr601 = 1;
    public const uint YCbCr709 = 2;
    public const uint YCbCrBt2020 = 4;
    public const uint QuantizationFull = 1;
    public const uint QuantizationLimited = 2;

    public static readonly uint Nv12 = FourCC('N', 'V', '1', '2');
    public static readonly uint Yuyv = FourCC('Y', 'U', 'Y', 'V');
    public static readonly uint Mjpeg = FourCC('M', 'J', 'P', 'G');

    public static readonly nuint QueryCap = Ior(0, sizeof(Capability));
    public static readonly nuint EnumFmt = Iowr(2, sizeof(FmtDesc));
    public static readonly nuint SFmt = Iowr(5, sizeof(Format));
    public static readonly nuint ReqBufs = Iowr(8, sizeof(RequestBuffers));
    public static readonly nuint QueryBuf = Iowr(9, sizeof(Buffer));
    public static readonly nuint QBuf = Iowr(15, sizeof(Buffer));
    public static readonly nuint DqBuf = Iowr(17, sizeof(Buffer));
    public static readonly nuint StreamOn = Iow(18, sizeof(int));
    public static readonly nuint StreamOff = Iow(19, sizeof(int));
    public static readonly nuint SParm = Iowr(22, sizeof(StreamParm));
    public static readonly nuint EnumFrameSizes = Iowr(74, sizeof(FrameSizeEnum));
    public static readonly nuint EnumFrameIntervals = Iowr(75, sizeof(FrameIntervalEnum));

    private static uint FourCC(char a, char b, char c, char d) => a | ((uint)b << 8) | ((uint)c << 16) | ((uint)d << 24);

    // _IOC(dir, 'V', nr, size): direction in bits 30-31 (1 write, 2 read), size in 16-29, type in 8-15.
    private static nuint Ioc(uint direction, uint number, int size) => (nuint)((direction << 30) | ((uint)size << 16) | ('V' << 8) | number);

    private static nuint Ior(uint number, int size) => Ioc(2, number, size);

    private static nuint Iow(uint number, int size) => Ioc(1, number, size);

    private static nuint Iowr(uint number, int size) => Ioc(3, number, size);

    /// <summary>The pixel format a V4L2 four-character code stands for here.</summary>
    public static CameraPixelFormat PixelFormat(uint fourcc) =>
        fourcc == Nv12 ? CameraPixelFormat.Nv12 : fourcc == Yuyv ? CameraPixelFormat.Yuy2 : fourcc == Mjpeg ? CameraPixelFormat.Mjpeg : CameraPixelFormat.Unknown;

    public static uint FourCC(CameraPixelFormat format) => format switch
    {
        CameraPixelFormat.Nv12 => Nv12,
        CameraPixelFormat.Yuy2 => Yuyv,
        _ => Mjpeg,
    };

    /// <summary><c>struct v4l2_capability</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Capability
    {
        public fixed byte Driver[16];
        public fixed byte Card[32];
        public fixed byte BusInfo[32];
        public uint Version;
        public uint Capabilities;
        public uint DeviceCaps;
        public fixed uint Reserved[3];
    }

    /// <summary><c>struct v4l2_fmtdesc</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FmtDesc
    {
        public uint Index;
        public uint Type;
        public uint Flags;
        public fixed byte Description[32];
        public uint PixelFormat;
        public uint MbusCode;
        public fixed uint Reserved[3];
    }

    /// <summary><c>struct v4l2_frmsizeenum</c>: discrete width and height, or the stepwise bounds.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FrameSizeEnum
    {
        public uint Index;
        public uint PixelFormat;
        public uint Type;
        public uint Width; // Discrete width, or the minimum width.
        public uint Height; // Discrete height, or the maximum width.
        public uint StepWidth;
        public uint MinHeight;
        public uint MaxHeight;
        public uint StepHeight;
        public fixed uint Reserved[2];
    }

    /// <summary><c>struct v4l2_frmivalenum</c>: a discrete interval, or the stepwise bounds.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FrameIntervalEnum
    {
        public uint Index;
        public uint PixelFormat;
        public uint Width;
        public uint Height;
        public uint Type;
        public uint Numerator; // Discrete, or the minimum interval.
        public uint Denominator;
        public uint MaxNumerator;
        public uint MaxDenominator;
        public uint StepNumerator;
        public uint StepDenominator;
        public fixed uint Reserved[2];
    }

    /// <summary><c>struct v4l2_format</c> holding a <c>v4l2_pix_format</c>: its union is 8-aligned, 200 bytes.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 208)]
    public struct Format
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public uint Width;
        [FieldOffset(12)] public uint Height;
        [FieldOffset(16)] public uint PixelFormat;
        [FieldOffset(20)] public uint Field;
        [FieldOffset(24)] public uint BytesPerLine;
        [FieldOffset(28)] public uint SizeImage;
        [FieldOffset(32)] public uint Colorspace;
        [FieldOffset(36)] public uint Priv;
        [FieldOffset(40)] public uint Flags;
        [FieldOffset(44)] public uint YCbCrEncoding;
        [FieldOffset(48)] public uint Quantization;
        [FieldOffset(52)] public uint TransferFunction;
    }

    /// <summary><c>struct v4l2_streamparm</c> holding a <c>v4l2_captureparm</c>.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 204)]
    public struct StreamParm
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(4)] public uint Capability;
        [FieldOffset(8)] public uint CaptureMode;
        [FieldOffset(12)] public uint Numerator;
        [FieldOffset(16)] public uint Denominator;
    }

    /// <summary><c>struct v4l2_requestbuffers</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct RequestBuffers
    {
        public uint Count;
        public uint Type;
        public uint Memory;
        public uint Capabilities;
        public uint Flags; // A byte of flags and three reserved.
    }

    /// <summary><c>struct v4l2_buffer</c> on 64-bit Linux: the timestamp is a 16-byte <c>timeval</c> at 24.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 88)]
    public struct Buffer
    {
        [FieldOffset(0)] public uint Index;
        [FieldOffset(4)] public uint Type;
        [FieldOffset(8)] public uint BytesUsed;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(16)] public uint Field;
        [FieldOffset(56)] public uint Sequence;
        [FieldOffset(60)] public uint Memory;
        [FieldOffset(64)] public uint Offset;
        [FieldOffset(72)] public uint Length;
    }
}

/// <summary>A V4L2 capture node: its path, what it is called, where it faces, and its formats.</summary>
internal sealed record V4L2Node(string Path);

/// <summary>Lists the cameras of <c>/dev/video*</c> and follows them with inotify.</summary>
internal static unsafe class V4L2Devices
{
    /// <summary>The capture nodes now; whether some node exists that the user may not open.</summary>
    public static CameraDevice[] List(out bool accessDenied)
    {
        accessDenied = false;
        var list = new List<CameraDevice>();
        string[] paths;
        try
        {
            paths = Directory.GetFiles("/dev", "video*");
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }

        Array.Sort(paths, static (a, b) => Number(a).CompareTo(Number(b)));
        bool anyOpened = false, anyDenied = false;
        foreach (string path in paths)
        {
            int fd = Libc.Open(path, Libc.ORdWr | Libc.ONonBlock | Libc.OCloExec);
            if (fd < 0)
            {
                int error = Libc.Errno;
                anyDenied |= error is Libc.EAcces or Libc.EPerm;
                continue;
            }

            anyOpened = true;
            try
            {
                if (Describe(fd, path) is { } device)
                    list.Add(device);
            }
            finally
            {
                Libc.Close(fd);
            }
        }

        accessDenied = anyDenied && !anyOpened;
        return [.. list];
    }

    private static int Number(string path) => int.TryParse(path.AsSpan("/dev/video".Length), out int n) ? n : int.MaxValue;

    private static CameraDevice? Describe(int fd, string path)
    {
        V4L2.Capability capability;
        if (Libc.Ioctl(fd, V4L2.QueryCap, &capability) != 0)
            return null;
        uint caps = (capability.Capabilities & V4L2.CapDeviceCaps) != 0 ? capability.DeviceCaps : capability.Capabilities;
        // Only single-planar capture nodes that stream: a camera's metadata node and multi-planar ISP nodes are left out.
        if ((caps & V4L2.CapVideoCapture) == 0 || (caps & V4L2.CapStreaming) == 0)
            return null;

        CameraFormat[] formats = Formats(fd);
        if (formats.Length == 0)
            return null;
        string name = RuntimeLibrary.String(capability.Card) ?? path;
        return new CameraDevice("v4l2:" + path, name.Length == 0 ? path : name, Position(path), 0, formats, new V4L2Node(path));
    }

    /// <summary>
    /// Where a node faces, from the USB device's <c>removable</c> attribute: a fixed camera is a laptop's own, facing
    /// its user; a removable one is plugged in.
    /// </summary>
    private static CameraPosition Position(string path)
    {
        try
        {
            string node = System.IO.Path.GetFileName(path);
            string attribute = $"/sys/class/video4linux/{node}/device/../removable";
            if (!File.Exists(attribute))
                return CameraPosition.Unknown;
            string value = File.ReadAllText(attribute).Trim();
            return value == "fixed" ? CameraPosition.Front : value == "removable" ? CameraPosition.External : CameraPosition.Unknown;
        }
        catch (IOException)
        {
            return CameraPosition.Unknown;
        }
        catch (UnauthorizedAccessException)
        {
            return CameraPosition.Unknown;
        }
    }

    private static CameraFormat[] Formats(int fd)
    {
        var list = new List<CameraFormat>();
        V4L2.FmtDesc description = default;
        description.Type = V4L2.BufTypeVideoCapture;
        for (description.Index = 0; Libc.Ioctl(fd, V4L2.EnumFmt, &description) == 0; description.Index++)
        {
            CameraPixelFormat pixelFormat = V4L2.PixelFormat(description.PixelFormat);
            if (pixelFormat == CameraPixelFormat.Unknown)
                continue;
            V4L2.FrameSizeEnum size = default;
            size.PixelFormat = description.PixelFormat;
            for (size.Index = 0; Libc.Ioctl(fd, V4L2.EnumFrameSizes, &size) == 0; size.Index++)
            {
                if (size.Type == V4L2.FrameSizeDiscrete)
                {
                    AddSize(fd, list, description.PixelFormat, pixelFormat, size.Width, size.Height);
                    continue;
                }

                // Stepwise or continuous: the largest size, and the usual ones within the bounds.
                uint minWidth = size.Width, maxWidth = size.Height, minHeight = size.MinHeight, maxHeight = size.MaxHeight;
                AddSize(fd, list, description.PixelFormat, pixelFormat, maxWidth, maxHeight);
                foreach ((uint w, uint h) in (ReadOnlySpan<(uint, uint)>)[(1920, 1080), (1280, 720), (640, 480)])
                {
                    if (w >= minWidth && w < maxWidth && h >= minHeight && h <= maxHeight)
                        AddSize(fd, list, description.PixelFormat, pixelFormat, w, h);
                }

                break;
            }
        }

        return [.. list];
    }

    private static void AddSize(int fd, List<CameraFormat> list, uint fourcc, CameraPixelFormat pixelFormat, uint width, uint height)
    {
        double min = double.MaxValue, max = 0;
        V4L2.FrameIntervalEnum interval = default;
        interval.PixelFormat = fourcc;
        interval.Width = width;
        interval.Height = height;
        for (interval.Index = 0; Libc.Ioctl(fd, V4L2.EnumFrameIntervals, &interval) == 0; interval.Index++)
        {
            if (interval.Type == V4L2.FrameIntervalDiscrete)
            {
                Include(ref min, ref max, interval.Numerator, interval.Denominator);
                continue;
            }

            // Stepwise or continuous: the shortest interval is the highest rate.
            Include(ref min, ref max, interval.Numerator, interval.Denominator);
            Include(ref min, ref max, interval.MaxNumerator, interval.MaxDenominator);
            break;
        }

        if (max == 0)
            min = max = 30; // The driver does not say: the rate the camera runs at by default.
        list.Add(new CameraFormat((int)width, (int)height, min, max, pixelFormat));

        static void Include(ref double min, ref double max, uint numerator, uint denominator)
        {
            if (numerator == 0 || denominator == 0)
                return;
            double rate = (double)denominator / numerator;
            min = Math.Min(min, rate);
            max = Math.Max(max, rate);
        }
    }

    /// <summary>Calls <paramref name="changed"/> on a thread of its own whenever a <c>/dev/video*</c> node comes, goes or changes access.</summary>
    public static void Watch(Action changed)
    {
        int fd = Libc.InotifyInit();
        if (fd < 0 || Libc.InotifyAddWatch(fd, "/dev", Libc.InCreate | Libc.InDelete | Libc.InAttrib) < 0)
        {
            if (fd >= 0)
                Libc.Close(fd);
            return;
        }

        var thread = new Thread(() => WatchLoop(fd, changed)) { IsBackground = true, Name = "Camera hot-plug" };
        thread.Start();
    }

    private static void WatchLoop(int fd, Action changed)
    {
        byte* buffer = stackalloc byte[4096];
        while (true)
        {
            nint read = Libc.Read(fd, buffer, 4096);
            if (read < 0)
            {
                if (Libc.Errno == Libc.EIntr)
                    continue;
                return;
            }

            // struct inotify_event: wd, mask, cookie, len, then the name padded to len.
            bool video = false;
            for (nint offset = 0; offset + 16 <= read;)
            {
                uint length = *(uint*)(buffer + offset + 12);
                string? name = length == 0 ? null : RuntimeLibrary.String(buffer + offset + 16);
                video |= name is not null && name.StartsWith("video", StringComparison.Ordinal);
                offset += 16 + (nint)length;
            }

            if (video)
                changed();
        }
    }
}

/// <summary>
/// One V4L2 camera capturing into memory-mapped buffers on a thread of its own, which also opens and configures it so
/// that <see cref="ICameraBackend.Open"/> does not block. An NV12 frame is published as the driver's own buffer and
/// handed back to the driver when the window releases it; a YUY2 frame is converted into NV12 memory of the frame's
/// own and its buffer handed back at once.
/// </summary>
internal sealed unsafe class V4L2Stream : IDisposable, ICameraFrameOwner
{
    private const int Pool = 3;
    private const int Buffers = 5;

    private readonly string _path;
    private readonly CameraFormat _format;
    private readonly double _frameRate;
    private readonly bool _mirrored;
    private readonly FrameMailbox _mailbox;
    private readonly ICameraStreamListener _listener;
    private readonly CameraFrame[] _frames = new CameraFrame[Pool];
    private readonly int[] _inUse = new int[Pool];
    private readonly nint[] _converted = new nint[Pool];
    private readonly nuint[] _convertedCapacity = new nuint[Pool];
    private readonly nint[] _maps = new nint[Buffers];
    private readonly nuint[] _mapLengths = new nuint[Buffers];
    private readonly Lock _lock = new();
    private readonly int _wake;
    private int _fd = -1;
    private int _bufferCount;
    private int _outstanding;
    private bool _ended;
    private int _stopped;
    private int _failed;
    private int _width, _height, _stride;
    private uint _fourcc;
    private VideoColorimetry _colorimetry;

    public V4L2Stream(V4L2Node node, CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        _path = node.Path;
        _format = format;
        _frameRate = frameRate;
        _mirrored = device.Position == CameraPosition.Front;
        _mailbox = mailbox;
        _listener = listener;
        for (int i = 0; i < Pool; i++)
            _frames[i] = new CameraFrame(this);
        _wake = Libc.EventFd();
        var thread = new Thread(Run) { IsBackground = true, Name = "Camera capture" };
        thread.Start();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
            return;
        lock (_lock)
        {
            if (!_ended && _wake >= 0)
                Libc.Signal(_wake); // Wakes the capture thread's poll; it ends the capture.
        }
    }

    private void Run()
    {
        try
        {
            int error = Start();
            if (error != 0)
                Fail(Classify(error));
            else
                Capture();
        }
        catch (Exception)
        {
            Fail(CameraFailure.Other);
        }
        finally
        {
            End();
        }
    }

    private int Start()
    {
        _fd = Libc.Open(_path, Libc.ORdWr | Libc.ONonBlock | Libc.OCloExec);
        if (_fd < 0)
            return Libc.Errno;

        V4L2.Format format = default;
        format.Type = V4L2.BufTypeVideoCapture;
        format.Width = (uint)_format.Width;
        format.Height = (uint)_format.Height;
        format.PixelFormat = V4L2.FourCC(_format.PixelFormat);
        format.Field = V4L2.FieldAny;
        int error = Libc.Ioctl(_fd, V4L2.SFmt, &format);
        if (error != 0)
            return error;
        _width = (int)format.Width;
        _height = (int)format.Height;
        _fourcc = format.PixelFormat;
        _stride = (int)(format.BytesPerLine != 0 ? format.BytesPerLine : format.Width * (format.PixelFormat == V4L2.Yuyv ? 2u : 1u));
        _colorimetry = Colorimetry(format);
        if (_fourcc != V4L2.Nv12 && _fourcc != V4L2.Yuyv)
            return Libc.EInval; // The driver substituted a format nothing here draws.

        V4L2.StreamParm parm = default;
        parm.Type = V4L2.BufTypeVideoCapture;
        if (_frameRate > 0)
        {
            bool whole = Math.Abs(_frameRate - Math.Round(_frameRate)) < 0.001;
            parm.Numerator = whole ? 1u : 1000u;
            parm.Denominator = (uint)Math.Round(whole ? _frameRate : _frameRate * 1000);
            Libc.Ioctl(_fd, V4L2.SParm, &parm); // A driver without frame rate control keeps its own.
        }

        V4L2.RequestBuffers request = default;
        request.Count = Buffers;
        request.Type = V4L2.BufTypeVideoCapture;
        request.Memory = V4L2.MemoryMmap;
        error = Libc.Ioctl(_fd, V4L2.ReqBufs, &request);
        if (error != 0)
            return error;
        _bufferCount = (int)Math.Min(request.Count, Buffers);
        for (int i = 0; i < _bufferCount; i++)
        {
            V4L2.Buffer buffer = default;
            buffer.Type = V4L2.BufTypeVideoCapture;
            buffer.Memory = V4L2.MemoryMmap;
            buffer.Index = (uint)i;
            error = Libc.Ioctl(_fd, V4L2.QueryBuf, &buffer);
            if (error != 0)
                return error;
            void* map = Libc.Mmap(buffer.Length, Libc.ProtRead | Libc.ProtWrite, Libc.MapShared, _fd, buffer.Offset);
            if (map == (void*)-1)
                return Libc.Errno;
            _maps[i] = (nint)map;
            _mapLengths[i] = buffer.Length;
            error = Libc.Ioctl(_fd, V4L2.QBuf, &buffer);
            if (error != 0)
                return error;
        }

        int type = (int)V4L2.BufTypeVideoCapture;
        return Libc.Ioctl(_fd, V4L2.StreamOn, &type);
    }

    private static VideoColorimetry Colorimetry(in V4L2.Format format)
    {
        VideoColorimetry fallback = VideoColorimetry.Default((int)format.Height);
        VideoColorMatrix matrix = format.YCbCrEncoding switch
        {
            V4L2.YCbCr601 => VideoColorMatrix.Bt601,
            V4L2.YCbCr709 => VideoColorMatrix.Bt709,
            V4L2.YCbCrBt2020 => VideoColorMatrix.Bt2020,
            _ => fallback.Matrix,
        };
        VideoColorRange range = format.Quantization switch
        {
            V4L2.QuantizationFull => VideoColorRange.Full,
            V4L2.QuantizationLimited => VideoColorRange.Limited,
            _ => fallback.Range,
        };
        return new VideoColorimetry(matrix, range);
    }

    private void Capture()
    {
        Libc.PollFd* fds = stackalloc Libc.PollFd[2];
        while (Volatile.Read(ref _stopped) == 0)
        {
            fds[0] = new Libc.PollFd { Fd = _fd, Events = Libc.PollIn };
            fds[1] = new Libc.PollFd { Fd = _wake, Events = Libc.PollIn };
            if (Libc.Poll(fds, _wake >= 0 ? 2 : 1, _wake >= 0 ? -1 : 250) < 0)
            {
                if (Libc.Errno == Libc.EIntr)
                    continue;
                Fail(CameraFailure.Other);
                return;
            }

            if (Volatile.Read(ref _stopped) != 0)
                return;
            if ((fds[0].Revents & (Libc.PollErr | Libc.PollHup)) != 0)
            {
                Fail(CameraFailure.Disconnected);
                return;
            }

            if ((fds[0].Revents & Libc.PollIn) == 0)
                continue;

            V4L2.Buffer buffer = default;
            buffer.Type = V4L2.BufTypeVideoCapture;
            buffer.Memory = V4L2.MemoryMmap;
            int error = Libc.Ioctl(_fd, V4L2.DqBuf, &buffer);
            if (error == Libc.EAgain)
                continue;
            if (error != 0)
            {
                Fail(error is Libc.ENoDev or Libc.EIo or Libc.ENxIo ? CameraFailure.Disconnected : CameraFailure.Other);
                return;
            }

            Deliver(ref buffer);
        }
    }

    private void Deliver(ref V4L2.Buffer buffer)
    {
        int slot = Rent();
        if (slot < 0)
        {
            Requeue(buffer.Index); // Every frame is held by the window: this one is dropped.
            return;
        }

        CameraFrame frame = _frames[slot];
        frame.Width = _width;
        frame.Height = _height;
        frame.Mirrored = _mirrored;
        frame.Colorimetry = _colorimetry;
        frame.Memory = CameraFrameMemory.Nv12;
        byte* data = (byte*)_maps[buffer.Index];
        if (_fourcc == V4L2.Nv12)
        {
            frame.Token = (nint)buffer.Index + 1; // Held: handed back to the driver on release.
            frame.Plane0 = (nint)data;
            frame.Stride0 = _stride;
            frame.Plane1 = (nint)(data + (_stride * _height));
            frame.Stride1 = _stride;
        }
        else
        {
            int lumaStride = (_width + 1) & ~1;
            int chromaRows = (_height + 1) / 2;
            nuint bytes = (nuint)(lumaStride * (_height + chromaRows));
            _converted[slot] = NativeBuffer.Ensure(_converted[slot], ref _convertedCapacity[slot], bytes);
            byte* luma = (byte*)_converted[slot];
            byte* chroma = luma + (lumaStride * _height);
            PixelConversion.Yuy2ToNv12(new ReadOnlySpan<byte>(data, (int)Math.Min(buffer.BytesUsed != 0 ? buffer.BytesUsed : _mapLengths[buffer.Index], _mapLengths[buffer.Index])),
                _stride, _width, _height, new Span<byte>(luma, lumaStride * _height), lumaStride,
                new Span<byte>(chroma, lumaStride * chromaRows), lumaStride);
            Requeue(buffer.Index);
            frame.Plane0 = (nint)luma;
            frame.Stride0 = lumaStride;
            frame.Plane1 = (nint)chroma;
            frame.Stride1 = lumaStride;
        }

        _mailbox.Publish(frame);
    }

    private void Requeue(uint index)
    {
        lock (_lock)
        {
            if (_ended)
                return;
            V4L2.Buffer buffer = default;
            buffer.Type = V4L2.BufTypeVideoCapture;
            buffer.Memory = V4L2.MemoryMmap;
            buffer.Index = index;
            Libc.Ioctl(_fd, V4L2.QBuf, &buffer);
        }
    }

    private int Rent()
    {
        for (int i = 0; i < Pool; i++)
        {
            if (Interlocked.CompareExchange(ref _inUse[i], 1, 0) == 0)
            {
                _frames[i].Reset();
                Interlocked.Increment(ref _outstanding);
                return i;
            }
        }

        return -1;
    }

    void ICameraFrameOwner.Release(CameraFrame frame)
    {
        if (frame.Token != 0)
            Requeue((uint)(frame.Token - 1));
        frame.Token = 0;
        int slot = Array.IndexOf(_frames, frame);
        Volatile.Write(ref _inUse[slot], 0);
        if (Interlocked.Decrement(ref _outstanding) == 0)
            FreeIfEnded();
    }

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba) => false; // Every frame has CPU memory.

    private void Fail(CameraFailure failure)
    {
        if (Interlocked.Exchange(ref _failed, 1) == 0 && Volatile.Read(ref _stopped) == 0)
            _listener.OnFailed(failure);
    }

    private static CameraFailure Classify(int error) => error switch
    {
        Libc.EBusy => CameraFailure.InUse,
        Libc.EAcces or Libc.EPerm => CameraFailure.Denied,
        Libc.ENoEnt or Libc.ENoDev or Libc.ENxIo or Libc.EIo => CameraFailure.Disconnected,
        _ => CameraFailure.Other,
    };

    /// <summary>Stops the driver and closes the node; the mapped buffers go once the window has released every frame.</summary>
    private void End()
    {
        _mailbox.Close();
        lock (_lock)
        {
            if (_fd >= 0)
            {
                int type = (int)V4L2.BufTypeVideoCapture;
                Libc.Ioctl(_fd, V4L2.StreamOff, &type);
                Libc.Close(_fd); // The mappings stay valid after the descriptor closes.
                _fd = -1;
            }

            if (_wake >= 0)
                Libc.Close(_wake);
            _ended = true;
        }

        if (Volatile.Read(ref _outstanding) == 0)
            FreeIfEnded();
    }

    private void FreeIfEnded()
    {
        lock (_lock)
        {
            if (!_ended || Volatile.Read(ref _outstanding) != 0)
                return;
            for (int i = 0; i < Buffers; i++)
            {
                if (_maps[i] != 0)
                    Libc.Munmap((void*)_maps[i], _mapLengths[i]);
                _maps[i] = 0;
            }

            for (int i = 0; i < Pool; i++)
                NativeBuffer.Free(ref _converted[i], ref _convertedCapacity[i]);
        }
    }
}
