using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fuju.Camera.Linux;

namespace Fuju.Camera.Tests;

/// <summary>
/// Native layouts and request codes from the Linux v6.12 UAPI, PipeWire and SPA 0.3.64 and libdbus 1.14.10.
/// The mirror structs follow the C declarations so the compiler computes offsets independently of the backend.
/// </summary>
[TestClass]
public sealed class LinuxInteropTests
{
    private static int Offset<T>(string field) => (int)Marshal.OffsetOf<T>(field);

    /// <summary>Asserts that a value in the code is the header's.</summary>
    private static void Header<T>(T header, T code, string? what = null) => Assert.AreEqual(header, code, what);

    // struct v4l2_buffer, videodev2.h v6.12, field by field (struct timeval is two longs on 64-bit Linux).
    [StructLayout(LayoutKind.Sequential)]
    private struct V4L2BufferMirror
    {
        public uint Index, Type, BytesUsed, Flags, Field;
        public long TimestampSeconds, TimestampMicroseconds;
        public uint TimecodeType, TimecodeFlags;
        public byte Frames, Seconds, Minutes, Hours, User0, User1, User2, User3;
        public uint Sequence, Memory;
        public nint M; // union { __u32 offset; unsigned long userptr; struct v4l2_plane *planes; __s32 fd; }
        public uint Length, Reserved2, RequestFd;
    }

    // struct v4l2_format, videodev2.h v6.12: its union fmt is raw_data[200] and holds struct v4l2_window's pointers.
    [StructLayout(LayoutKind.Explicit, Size = 200)]
    private struct V4L2FormatUnionMirror
    {
        [FieldOffset(0)] public uint Width;
        [FieldOffset(16)] public nint WindowClips; // struct v4l2_window { v4l2_rect w; field; chromakey; clips; ... }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct V4L2FormatMirror
    {
        public uint Type;
        public V4L2FormatUnionMirror Fmt;
    }

    // struct spa_interface { const char *type; uint32_t version; struct spa_callbacks { funcs; data; } cb; }, spa/utils/hook.h 0.3.64.
    [StructLayout(LayoutKind.Sequential)]
    private struct SpaInterfaceMirror
    {
        public nint Type;
        public uint Version;
        public nint Funcs, Data;
    }

    // struct spa_hook { struct spa_list link { next; prev; }; struct spa_callbacks cb; removed; priv; }, spa/utils/hook.h 0.3.64.
    [StructLayout(LayoutKind.Sequential)]
    private struct SpaHookMirror
    {
        public nint Next, Prev, Funcs, Data, Removed, Priv;
    }

    // struct spa_dict { uint32_t flags; uint32_t n_items; items; } and spa_dict_item { key; value; }, spa/utils/dict.h 0.3.64.
    [StructLayout(LayoutKind.Sequential)]
    private struct SpaDictMirror
    {
        public uint Flags, NItems;
        public nint Items;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpaDictItemMirror
    {
        public nint Key, Value;
    }

    // struct spa_buffer, spa_data and spa_chunk, spa/buffer/buffer.h 0.3.64.
    [StructLayout(LayoutKind.Sequential)]
    private struct SpaBufferMirror
    {
        public uint NMetas, NDatas;
        public nint Metas, Datas;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpaDataMirror
    {
        public uint Type, Flags;
        public long Fd;
        public uint MapOffset, MaxSize;
        public nint Data, Chunk;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpaChunkMirror
    {
        public uint Offset, Size;
        public int Stride, Flags;
    }

    // struct pw_core_methods, pw_registry_methods and pw_node_methods: a uint32_t version, then function pointers
    // (pipewire/core.h and node.h 0.3.64).
    [StructLayout(LayoutKind.Sequential)]
    private struct PwCoreMethodsMirror
    {
        public uint Version;
        public nint AddListener, Hello, Sync, Pong, Error, GetRegistry, CreateObject, Destroy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PwRegistryMethodsMirror
    {
        public uint Version;
        public nint AddListener, Bind, Destroy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PwNodeMethodsMirror
    {
        public uint Version;
        public nint AddListener, SubscribeParams, EnumParams, SetParam, SendCommand;
    }

    // struct DBusMessageIter and struct DBusError, dbus/dbus-message.h and dbus-errors.h 1.14.10 (the five one-bit
    // fields share one unsigned int).
    [StructLayout(LayoutKind.Sequential)]
    private struct DBusMessageIterMirror
    {
        public nint Dummy1, Dummy2;
        public uint Dummy3;
        public int Dummy4, Dummy5, Dummy6, Dummy7, Dummy8, Dummy9, Dummy10, Dummy11, Pad1;
        public nint Pad2, Pad3;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DBusErrorMirror
    {
        public nint Name, Message;
        public uint Bits;
        public nint Padding1;
    }

    [TestMethod]
    public void V4L2StructuresHaveTheHeadersSizes()
    {
        Header(104, Unsafe.SizeOf<V4L2.Capability>(), "struct v4l2_capability");
        Header(64, Unsafe.SizeOf<V4L2.FmtDesc>(), "struct v4l2_fmtdesc");
        Header(44, Unsafe.SizeOf<V4L2.FrameSizeEnum>(), "struct v4l2_frmsizeenum");
        Header(52, Unsafe.SizeOf<V4L2.FrameIntervalEnum>(), "struct v4l2_frmivalenum");
        Header(204, Unsafe.SizeOf<V4L2.StreamParm>(), "struct v4l2_streamparm");
        Header(20, Unsafe.SizeOf<V4L2.RequestBuffers>(), "struct v4l2_requestbuffers");
        Header(Unsafe.SizeOf<V4L2BufferMirror>(), Unsafe.SizeOf<V4L2.Buffer>(), "v4l2_buffer as declared field by field");
        Header(Unsafe.SizeOf<V4L2FormatMirror>(), Unsafe.SizeOf<V4L2.Format>(), "v4l2_format as declared field by field");
    }

    [TestMethod]
    public void V4L2FieldsLieAtTheHeadersOffsets()
    {
        Header(80, Offset<V4L2.Capability>(nameof(V4L2.Capability.Version)));
        Header(84, Offset<V4L2.Capability>(nameof(V4L2.Capability.Capabilities)));
        Header(88, Offset<V4L2.Capability>(nameof(V4L2.Capability.DeviceCaps)));
        Header(44, Offset<V4L2.FmtDesc>(nameof(V4L2.FmtDesc.PixelFormat)));
        Header(48, Offset<V4L2.FmtDesc>(nameof(V4L2.FmtDesc.MbusCode)));

        // v4l2_frmsizeenum's union at 12: discrete { width; height } or stepwise { min_width; max_width; step_width;
        // min_height; max_height; step_height }.
        Header(12, Offset<V4L2.FrameSizeEnum>(nameof(V4L2.FrameSizeEnum.Width)));
        Header(16, Offset<V4L2.FrameSizeEnum>(nameof(V4L2.FrameSizeEnum.Height)));
        Header(12, Offset<V4L2.FrameSizeEnum>(nameof(V4L2.FrameSizeEnum.MinWidth)));
        Header(16, Offset<V4L2.FrameSizeEnum>(nameof(V4L2.FrameSizeEnum.MaxWidth)));
        Header(24, Offset<V4L2.FrameSizeEnum>(nameof(V4L2.FrameSizeEnum.MinHeight)));
        Header(28, Offset<V4L2.FrameSizeEnum>(nameof(V4L2.FrameSizeEnum.MaxHeight)));

        // v4l2_frmivalenum's union at 20: a fraction, or stepwise { min; max; step } fractions.
        Header(16, Offset<V4L2.FrameIntervalEnum>(nameof(V4L2.FrameIntervalEnum.Type)));
        Header(20, Offset<V4L2.FrameIntervalEnum>(nameof(V4L2.FrameIntervalEnum.Numerator)));
        Header(28, Offset<V4L2.FrameIntervalEnum>(nameof(V4L2.FrameIntervalEnum.MaxNumerator)));

        Header(Offset<V4L2FormatMirror>(nameof(V4L2FormatMirror.Fmt)), Offset<V4L2.Format>(nameof(V4L2.Format.Width)), "fmt.pix.width");
        Header(8 + 8, Offset<V4L2.Format>(nameof(V4L2.Format.PixelFormat)));
        Header(8 + 16, Offset<V4L2.Format>(nameof(V4L2.Format.BytesPerLine)));
        Header(8 + 36, Offset<V4L2.Format>(nameof(V4L2.Format.YCbCrEncoding)));
        Header(8 + 40, Offset<V4L2.Format>(nameof(V4L2.Format.Quantization)));
        Header(12, Offset<V4L2.StreamParm>(nameof(V4L2.StreamParm.Numerator)), "parm.capture.timeperframe");

        Header(Offset<V4L2BufferMirror>(nameof(V4L2BufferMirror.BytesUsed)), Offset<V4L2.Buffer>(nameof(V4L2.Buffer.BytesUsed)));
        Header(Offset<V4L2BufferMirror>(nameof(V4L2BufferMirror.Sequence)), Offset<V4L2.Buffer>(nameof(V4L2.Buffer.Sequence)));
        Header(Offset<V4L2BufferMirror>(nameof(V4L2BufferMirror.Memory)), Offset<V4L2.Buffer>(nameof(V4L2.Buffer.Memory)));
        Header(Offset<V4L2BufferMirror>(nameof(V4L2BufferMirror.M)), Offset<V4L2.Buffer>(nameof(V4L2.Buffer.Offset)));
        Header(Offset<V4L2BufferMirror>(nameof(V4L2BufferMirror.Length)), Offset<V4L2.Buffer>(nameof(V4L2.Buffer.Length)));
    }

    [TestMethod]
    public void V4L2RequestNumbersAreTheHeadersOnSixtyFourBitLinux()
    {
        // _IOC(dir, 'V', nr, sizeof(arg)) with the sizes above (asm-generic/ioctl.h v6.12).
        Header((nuint)0x80685600, V4L2.QueryCap, "VIDIOC_QUERYCAP");
        Header((nuint)0xC0405602, V4L2.EnumFmt, "VIDIOC_ENUM_FMT");
        Header((nuint)0xC0D05605, V4L2.SFmt, "VIDIOC_S_FMT");
        Header((nuint)0xC0145608, V4L2.ReqBufs, "VIDIOC_REQBUFS");
        Header((nuint)0xC0585609, V4L2.QueryBuf, "VIDIOC_QUERYBUF");
        Header((nuint)0xC058560F, V4L2.QBuf, "VIDIOC_QBUF");
        Header((nuint)0xC0585611, V4L2.DqBuf, "VIDIOC_DQBUF");
        Header((nuint)0x40045612, V4L2.StreamOn, "VIDIOC_STREAMON");
        Header((nuint)0x40045613, V4L2.StreamOff, "VIDIOC_STREAMOFF");
        Header((nuint)0xC0CC5616, V4L2.SParm, "VIDIOC_S_PARM");
        Header((nuint)0xC02C564A, V4L2.EnumFrameSizes, "VIDIOC_ENUM_FRAMESIZES");
        Header((nuint)0xC034564B, V4L2.EnumFrameIntervals, "VIDIOC_ENUM_FRAMEINTERVALS");
    }

    [TestMethod]
    public void V4L2PixelCodesAndBt2020MatchTheKernel()
    {
        Header(0x3231564Eu, V4L2.Nv12, "V4L2_PIX_FMT_NV12 'NV12'");
        Header(0x56595559u, V4L2.Yuyv, "V4L2_PIX_FMT_YUYV 'YUYV'");
        Header(0x47504A4Du, V4L2.Mjpeg, "V4L2_PIX_FMT_MJPEG 'MJPG'");
        Header(6u, V4L2.YCbCrBt2020, "V4L2_YCBCR_ENC_BT2020 (4 is XV709)");
    }

    [TestMethod]
    public void PollFdMatchesTheNativeLayout()
    {
        Header(8, Unsafe.SizeOf<Libc.PollFd>(), "struct pollfd");
        Header(4, Offset<Libc.PollFd>(nameof(Libc.PollFd.Events)));
        Header(6, Offset<Libc.PollFd>(nameof(Libc.PollFd.Revents)));
    }

    [TestMethod]
    public void PipeWireOffsetsFollowTheHeadersDeclarations()
    {
        Header(Offset<SpaInterfaceMirror>(nameof(SpaInterfaceMirror.Funcs)), PW.InterfaceFuncs);
        Header(Offset<SpaInterfaceMirror>(nameof(SpaInterfaceMirror.Data)), PW.InterfaceData);
        Header(Unsafe.SizeOf<SpaHookMirror>(), PW.HookSize);
        Header(Offset<SpaDictMirror>(nameof(SpaDictMirror.NItems)), PW.DictItemCount);
        Header(Offset<SpaDictMirror>(nameof(SpaDictMirror.Items)), PW.DictItems);
        Header(Unsafe.SizeOf<SpaDictItemMirror>(), PW.DictItemSize);
        Header(Offset<SpaBufferMirror>(nameof(SpaBufferMirror.NDatas)), PW.BufferNDatas);
        Header(Offset<SpaBufferMirror>(nameof(SpaBufferMirror.Datas)), PW.BufferDatas);
        Header(Unsafe.SizeOf<SpaDataMirror>(), PW.DataSize);
        Header(Offset<SpaDataMirror>(nameof(SpaDataMirror.Data)), PW.DataData);
        Header(Offset<SpaDataMirror>(nameof(SpaDataMirror.Chunk)), PW.DataChunk);
        Header(Offset<SpaChunkMirror>(nameof(SpaChunkMirror.Offset)), PW.ChunkOffset);
        Header(Offset<SpaChunkMirror>(nameof(SpaChunkMirror.Stride)), PW.ChunkStride);
        Header(Offset<SpaChunkMirror>(nameof(SpaChunkMirror.Flags)), PW.ChunkFlags);

        Header(Offset<PwCoreMethodsMirror>(nameof(PwCoreMethodsMirror.AddListener)), PW.CoreAddListener);
        Header(Offset<PwCoreMethodsMirror>(nameof(PwCoreMethodsMirror.Sync)), PW.CoreSync);
        Header(Offset<PwCoreMethodsMirror>(nameof(PwCoreMethodsMirror.GetRegistry)), PW.CoreGetRegistry);
        Header(Offset<PwRegistryMethodsMirror>(nameof(PwRegistryMethodsMirror.AddListener)), PW.RegistryAddListener);
        Header(Offset<PwRegistryMethodsMirror>(nameof(PwRegistryMethodsMirror.Bind)), PW.RegistryBind);
        Header(Offset<PwNodeMethodsMirror>(nameof(PwNodeMethodsMirror.AddListener)), PW.NodeAddListener);
        Header(Offset<PwNodeMethodsMirror>(nameof(PwNodeMethodsMirror.EnumParams)), PW.NodeEnumParams);
    }

    [TestMethod]
    public void PipeWireCallbackSlotsAndTableSizesMatchTheHeaders()
    {
        // The native event tables start with the version in slot zero. Each tuple ends with the
        // allocation size in slots, including bound_props on pw_core_events since PipeWire 1.2.
        Header((2, 4, 10), (PW.CoreEventDone, PW.CoreEventError, PW.CoreEventsSlots), "pw_core_events");
        Header((1, 2, 3), (PW.RegistryEventGlobal, PW.RegistryEventGlobalRemove, PW.RegistryEventsSlots), "pw_registry_events");
        Header((2, 3), (PW.NodeEventParam, PW.NodeEventsSlots), "pw_node_events");
        Header((2, 5, 8, 12), (PW.StreamEventStateChanged, PW.StreamEventParamChanged, PW.StreamEventProcess, PW.StreamEventsSlots),
            "pw_stream_events");
    }

    [TestMethod]
    public void TheFormatPodIsLaidOutAsSpaPodHAndReadsBack()
    {
        byte[] pod = new byte[256];
        int length = SpaPod.WriteFormat(pod, SpaPod.VideoFormatNv12, 1280, 720, 30);
        uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(pod[at..]);

        // spa_pod_object: { size, SPA_TYPE_Object }, { SPA_TYPE_OBJECT_Format, SPA_PARAM_EnumFormat }.
        Header((uint)(length - 8), U32(0));
        Header((15u, 0x40003u, 3u), (U32(4), U32(8), U32(12)));

        // spa_pod_prop { key, flags, { size, type } } then the value padded to 8: mediaType Id video.
        Header((1u, 0u, 4u, 3u, 2u), (U32(16), U32(20), U32(24), U32(28), U32(32)));
        Header((2u, 1u), (U32(40), U32(56))); // mediaSubtype = raw
        Header((0x20001u, 23u), (U32(64), U32(80))); // videoFormat = NV12
        Header((0x20003u, 8u, 10u, 1280u, 720u), (U32(88), U32(96), U32(100), U32(104), U32(108)));

        // The frame rate: a spa_pod_choice { { size, SPA_TYPE_Choice }, { SPA_CHOICE_Range, flags, { 8, Fraction } } }
        // with default, minimum and maximum.
        Header((0x20004u, 40u, 19u), (U32(112), U32(120), U32(124)));
        Header((1u, 8u, 11u), (U32(128), U32(136), U32(140)));
        Header((30u, 1u, 1u, 1u, 240u, 1u), (U32(144), U32(148), U32(152), U32(156), U32(160), U32(164)));
        Header(168, length);

        Assert.IsTrue(SpaPod.ReadFormat(pod.AsSpan(0, length), out uint format, out int width, out int height));
        Header((SpaPod.VideoFormatNv12, 1280, 720), (format, width, height));
    }

    [TestMethod]
    public void AnEnumFormatPodGivesItsFormatsSizesAndRatesAndATruncatedOneNothing()
    {
        // Built by hand as spa/pod/pod.h lays it out: video/raw, format Enum { default NV12; NV12, YUY2 }, size Range
        // { 1280x720; 320x240 .. 1920x1080 }, framerate Range { 30/1; 1/1 .. 60/1 }.
        var bytes = new List<byte>();
        void U32(uint v) => bytes.AddRange(BitConverter.GetBytes(v));
        U32(0);
        U32(SpaPod.TypeObject);
        U32(SpaPod.ObjectFormat);
        U32(SpaPod.ParamEnumFormat);
        U32(SpaPod.KeyMediaType); U32(0); U32(4); U32(SpaPod.TypeId); U32(SpaPod.MediaTypeVideo); U32(0);
        U32(SpaPod.KeyMediaSubtype); U32(0); U32(4); U32(SpaPod.TypeId); U32(SpaPod.MediaSubtypeRaw); U32(0);
        U32(SpaPod.KeyVideoFormat); U32(0); U32(16 + (3 * 4)); U32(SpaPod.TypeChoice); U32(3); U32(0); U32(4); U32(SpaPod.TypeId); // SPA_CHOICE_Enum
        U32(23); U32(23); U32(4); U32(0); // NV12, NV12, YUY2, padding.
        U32(SpaPod.KeyVideoSize); U32(0); U32(16 + (3 * 8)); U32(SpaPod.TypeChoice); U32(SpaPod.ChoiceRange); U32(0); U32(8); U32(SpaPod.TypeRectangle);
        U32(1280); U32(720); U32(320); U32(240); U32(1920); U32(1080);
        U32(SpaPod.KeyVideoFramerate); U32(0); U32(16 + (3 * 8)); U32(SpaPod.TypeChoice); U32(SpaPod.ChoiceRange); U32(0); U32(8); U32(SpaPod.TypeFraction);
        U32(30); U32(1); U32(1); U32(1); U32(60); U32(1);
        byte[] pod = [.. bytes];
        BinaryPrimitives.WriteUInt32LittleEndian(pod, (uint)(pod.Length - 8));

        var formats = new List<CameraFormat>();
        SpaPod.ReadEnumFormat(pod, formats);
        CollectionAssert.AreEquivalent(
            new[]
            {
                (CameraPixelFormat.Nv12, 1920, 1080), (CameraPixelFormat.Nv12, 1280, 720), (CameraPixelFormat.Nv12, 640, 480),
                (CameraPixelFormat.Yuy2, 1920, 1080), (CameraPixelFormat.Yuy2, 1280, 720), (CameraPixelFormat.Yuy2, 640, 480),
            },
            formats.Select(f => (f.PixelFormat, f.Width, f.Height)).ToArray());
        Assert.IsTrue(formats.All(f => f.MinFrameRate == 1 && f.MaxFrameRate == 60));

        // The object says it is longer than what follows: nothing is read past the end.
        var truncated = new List<CameraFormat>();
        SpaPod.ReadEnumFormat(pod.AsSpan(0, pod.Length - 24), truncated);
        Header(0, truncated.Count);

        // An object that ends inside its last property (the frame rate, 56 bytes at 168): that property is not read,
        // and the rate falls back to 30 frames a second.
        byte[] cut = (byte[])pod.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(cut, (uint)(cut.Length - 8 - 48));
        var partial = new List<CameraFormat>();
        SpaPod.ReadEnumFormat(cut, partial);
        Header(6, partial.Count);
        Assert.IsTrue(partial.All(f => f.MaxFrameRate == 30));
    }

    [TestMethod]
    public void DBusBuffersHoldTheNativeStructures()
    {
        Assert.IsTrue(CameraPortal.IterWords * sizeof(ulong) >= Unsafe.SizeOf<DBusMessageIterMirror>());
        Assert.IsTrue(CameraPortal.ErrorWords * sizeof(ulong) >= Unsafe.SizeOf<DBusErrorMirror>());
    }
}
