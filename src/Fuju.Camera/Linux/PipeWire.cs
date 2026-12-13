using System.Runtime.InteropServices;

namespace Fuju.Camera.Linux;

/// <summary>
/// libpipewire, opened at run time. Its interfaces (core, registry, node) are <c>spa_interface</c> method tables,
/// called here through their layouts as the library's inline functions do. Source of every value, layout and
/// signature: PipeWire's headers at tag 0.3.64, the oldest release with everything used here (<c>target.object</c>
/// first appears in it); the same layouts hold at 1.2.0, where <c>pw_core_events</c> and <c>pw_buffer</c> only grew
/// at their ends. <c>tests/Fuju.Camera.Tests/LinuxInteropTests.cs</c> checks the numbers.
/// </summary>
internal static unsafe class PW
{
    public const uint IdCore = 0; // Source: pipewire/core.h 0.3.64, PW_ID_CORE
    public const uint IdAny = 0xFFFFFFFF; // Source: pipewire/core.h 0.3.64, PW_ID_ANY
    public const int DirectionInput = 0; // Source: spa/utils/defs.h 0.3.64, SPA_DIRECTION_INPUT (PW_DIRECTION_INPUT)
    public const int StreamFlagAutoconnect = 1 << 0; // Source: pipewire/stream.h 0.3.64, PW_STREAM_FLAG_AUTOCONNECT
    public const int StreamFlagMapBuffers = 1 << 2; // Source: pipewire/stream.h 0.3.64, PW_STREAM_FLAG_MAP_BUFFERS
    public const int StreamFlagDontReconnect = 1 << 7; // Source: pipewire/stream.h 0.3.64, PW_STREAM_FLAG_DONT_RECONNECT
    public const int StateError = -1; // Source: pipewire/stream.h 0.3.64, PW_STREAM_STATE_ERROR
    public const int StateUnconnected = 0; // Source: pipewire/stream.h 0.3.64, PW_STREAM_STATE_UNCONNECTED
    public const int StateStreaming = 3; // Source: pipewire/stream.h 0.3.64, PW_STREAM_STATE_STREAMING
    public const uint VersionRegistry = 3; // Source: pipewire/core.h 0.3.64, PW_VERSION_REGISTRY
    public const uint VersionNode = 3; // Source: pipewire/node.h 0.3.64, PW_VERSION_NODE
    public const uint VersionCoreEvents = 0; // Source: pipewire/core.h 0.3.64, PW_VERSION_CORE_EVENTS
    public const uint VersionRegistryEvents = 0; // Source: pipewire/core.h 0.3.64, PW_VERSION_REGISTRY_EVENTS
    public const uint VersionNodeEvents = 0; // Source: pipewire/node.h 0.3.64, PW_VERSION_NODE_EVENTS
    public const uint VersionStreamEvents = 2; // Source: pipewire/stream.h 0.3.64, PW_VERSION_STREAM_EVENTS
    public const string TypeInterfaceNode = "PipeWire:Interface:Node"; // Source: pipewire/node.h and pipewire/type.h 0.3.64, PW_TYPE_INTERFACE_Node

    // Byte offsets of the methods in their tables: a uint32_t version, then one function pointer each, 8-aligned.
    // Source: pipewire/core.h 0.3.64, struct pw_core_methods { version; add_listener; hello; sync; pong; error;
    // get_registry; create_object; destroy }.
    public const int CoreAddListener = 8;
    public const int CoreSync = 24;
    public const int CoreGetRegistry = 48;

    // Source: pipewire/core.h 0.3.64, struct pw_registry_methods { version; add_listener; bind; destroy }.
    public const int RegistryAddListener = 8;
    public const int RegistryBind = 16;

    // Source: pipewire/node.h 0.3.64, struct pw_node_methods { version; add_listener; subscribe_params; enum_params;
    // set_param; send_command }.
    public const int NodeAddListener = 8;
    public const int NodeEnumParams = 24;

    // Slots of the event tables, counting the version as slot 0.
    // Source: pipewire/core.h 0.3.64, struct pw_core_events { version; info; done; ping; error; remove_id; bound_id;
    // add_mem; remove_mem } (1.2.0 adds bound_props at the end).
    public const int CoreEventsSlots = 10;
    public const int CoreEventDone = 2;
    public const int CoreEventError = 4;

    // Source: pipewire/core.h 0.3.64, struct pw_registry_events { version; global; global_remove }.
    public const int RegistryEventsSlots = 3;
    public const int RegistryEventGlobal = 1;
    public const int RegistryEventGlobalRemove = 2;

    // Source: pipewire/node.h 0.3.64, struct pw_node_events { version; info; param }.
    public const int NodeEventsSlots = 3;
    public const int NodeEventParam = 2;

    // Source: pipewire/stream.h 0.3.64, struct pw_stream_events { version; destroy; state_changed; control_info;
    // io_changed; param_changed; add_buffer; remove_buffer; process; drained; command; trigger_done }.
    public const int StreamEventsSlots = 12;
    public const int StreamEventStateChanged = 2;
    public const int StreamEventParamChanged = 5;
    public const int StreamEventProcess = 8;

    // Source: spa/utils/hook.h 0.3.64, struct spa_interface { const char *type; uint32_t version; struct spa_callbacks
    // { const void *funcs; void *data; } cb; }.
    public const int InterfaceFuncs = 16;
    public const int InterfaceData = 24;

    // Source: spa/utils/hook.h 0.3.64, struct spa_hook { struct spa_list link; struct spa_callbacks cb;
    // void (*removed)(struct spa_hook *); void *priv; }: 48 bytes.
    public const int HookSize = 48;

    // Source: spa/utils/dict.h 0.3.64, struct spa_dict { uint32_t flags; uint32_t n_items; const struct spa_dict_item
    // *items; } and struct spa_dict_item { const char *key; const char *value; }.
    public const int DictItemCount = 4;
    public const int DictItems = 8;
    public const int DictItemSize = 16;

    // Source: pipewire/stream.h 0.3.64, struct pw_buffer { struct spa_buffer *buffer; ... }; spa/buffer/buffer.h
    // 0.3.64, struct spa_buffer { uint32_t n_metas; uint32_t n_datas; struct spa_meta *metas; struct spa_data *datas; },
    // struct spa_data { uint32_t type; uint32_t flags; int64_t fd; uint32_t mapoffset; uint32_t maxsize; void *data;
    // struct spa_chunk *chunk; } (40 bytes), struct spa_chunk { uint32_t offset; uint32_t size; int32_t stride;
    // int32_t flags; }.
    public const int BufferNDatas = 4;
    public const int BufferDatas = 16;
    public const int DataSize = 40;
    public const int DataData = 24;
    public const int DataChunk = 32;
    public const int ChunkOffset = 0;
    public const int ChunkStride = 8;
    public const int ChunkFlags = 12;
    public const int ChunkFlagCorrupted = 1 << 0; // Source: spa/buffer/buffer.h 0.3.64, SPA_CHUNK_FLAG_CORRUPTED

    // Signatures: pipewire/pipewire.h, thread-loop.h, context.h, core.h, properties.h, proxy.h and stream.h 0.3.64
    // (pw_init(int *, char ***); pw_thread_loop_new(const char *, const struct spa_dict *); pw_thread_loop_signal(loop,
    // bool); pw_thread_loop_timed_wait(loop, int); pw_context_new(struct pw_loop *, struct pw_properties *, size_t);
    // pw_context_connect(context, props, size_t); pw_context_connect_fd(context, int, props, size_t);
    // pw_stream_connect(stream, enum pw_direction, uint32_t, enum pw_stream_flags, const struct spa_pod **, uint32_t);
    // pw_stream_set_active(stream, bool); the rest take and return pointers or int).
    public static readonly delegate* unmanaged<int*, byte***, void> Init;
    public static readonly delegate* unmanaged<byte*, nint, nint> ThreadLoopNew;
    public static readonly delegate* unmanaged<nint, nint> ThreadLoopGetLoop;
    public static readonly delegate* unmanaged<nint, int> ThreadLoopStart;
    public static readonly delegate* unmanaged<nint, void> ThreadLoopStop;
    public static readonly delegate* unmanaged<nint, void> ThreadLoopDestroy;
    public static readonly delegate* unmanaged<nint, void> ThreadLoopLock;
    public static readonly delegate* unmanaged<nint, void> ThreadLoopUnlock;
    public static readonly delegate* unmanaged<nint, byte, void> ThreadLoopSignal;
    public static readonly delegate* unmanaged<nint, int, int> ThreadLoopTimedWait;
    public static readonly delegate* unmanaged<nint, nint, nuint, nint> ContextNew;
    public static readonly delegate* unmanaged<nint, void> ContextDestroy;
    public static readonly delegate* unmanaged<nint, nint, nuint, nint> ContextConnect;
    public static readonly delegate* unmanaged<nint, int, nint, nuint, nint> ContextConnectFd;
    public static readonly delegate* unmanaged<nint, int> CoreDisconnect;
    public static readonly delegate* unmanaged<byte*, nint> PropertiesNewString;
    public static readonly delegate* unmanaged<nint, void> ProxyDestroy;
    public static readonly delegate* unmanaged<nint, byte*, nint, nint> StreamNew;
    public static readonly delegate* unmanaged<nint, void*, void*, void*, void> StreamAddListener;
    public static readonly delegate* unmanaged<nint, int, uint, int, byte**, uint, int> StreamConnect;
    public static readonly delegate* unmanaged<nint, nint> StreamDequeueBuffer;
    public static readonly delegate* unmanaged<nint, nint, int> StreamQueueBuffer;
    public static readonly delegate* unmanaged<nint, byte, int> StreamSetActive;
    public static readonly delegate* unmanaged<nint, int> StreamDisconnect;
    public static readonly delegate* unmanaged<nint, void> StreamDestroy;

    /// <summary>Whether libpipewire 0.3 is there with every function used.</summary>
    public static readonly bool IsAvailable;

    static PW()
    {
        nint library = RuntimeLibrary.Open("libpipewire-0.3.so.0");
        if (library == 0)
            return;
        bool complete = true;
        Init = (delegate* unmanaged<int*, byte***, void>)RuntimeLibrary.Export(library, "pw_init", ref complete);
        ThreadLoopNew = (delegate* unmanaged<byte*, nint, nint>)RuntimeLibrary.Export(library, "pw_thread_loop_new", ref complete);
        ThreadLoopGetLoop = (delegate* unmanaged<nint, nint>)RuntimeLibrary.Export(library, "pw_thread_loop_get_loop", ref complete);
        ThreadLoopStart = (delegate* unmanaged<nint, int>)RuntimeLibrary.Export(library, "pw_thread_loop_start", ref complete);
        ThreadLoopStop = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "pw_thread_loop_stop", ref complete);
        ThreadLoopDestroy = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "pw_thread_loop_destroy", ref complete);
        ThreadLoopLock = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "pw_thread_loop_lock", ref complete);
        ThreadLoopUnlock = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "pw_thread_loop_unlock", ref complete);
        ThreadLoopSignal = (delegate* unmanaged<nint, byte, void>)RuntimeLibrary.Export(library, "pw_thread_loop_signal", ref complete);
        ThreadLoopTimedWait = (delegate* unmanaged<nint, int, int>)RuntimeLibrary.Export(library, "pw_thread_loop_timed_wait", ref complete);
        ContextNew = (delegate* unmanaged<nint, nint, nuint, nint>)RuntimeLibrary.Export(library, "pw_context_new", ref complete);
        ContextDestroy = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "pw_context_destroy", ref complete);
        ContextConnect = (delegate* unmanaged<nint, nint, nuint, nint>)RuntimeLibrary.Export(library, "pw_context_connect", ref complete);
        ContextConnectFd = (delegate* unmanaged<nint, int, nint, nuint, nint>)RuntimeLibrary.Export(library, "pw_context_connect_fd", ref complete);
        CoreDisconnect = (delegate* unmanaged<nint, int>)RuntimeLibrary.Export(library, "pw_core_disconnect", ref complete);
        PropertiesNewString = (delegate* unmanaged<byte*, nint>)RuntimeLibrary.Export(library, "pw_properties_new_string", ref complete);
        ProxyDestroy = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "pw_proxy_destroy", ref complete);
        StreamNew = (delegate* unmanaged<nint, byte*, nint, nint>)RuntimeLibrary.Export(library, "pw_stream_new", ref complete);
        StreamAddListener = (delegate* unmanaged<nint, void*, void*, void*, void>)RuntimeLibrary.Export(library, "pw_stream_add_listener", ref complete);
        StreamConnect = (delegate* unmanaged<nint, int, uint, int, byte**, uint, int>)RuntimeLibrary.Export(library, "pw_stream_connect", ref complete);
        StreamDequeueBuffer = (delegate* unmanaged<nint, nint>)RuntimeLibrary.Export(library, "pw_stream_dequeue_buffer", ref complete);
        StreamQueueBuffer = (delegate* unmanaged<nint, nint, int>)RuntimeLibrary.Export(library, "pw_stream_queue_buffer", ref complete);
        StreamSetActive = (delegate* unmanaged<nint, byte, int>)RuntimeLibrary.Export(library, "pw_stream_set_active", ref complete);
        StreamDisconnect = (delegate* unmanaged<nint, int>)RuntimeLibrary.Export(library, "pw_stream_disconnect", ref complete);
        StreamDestroy = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "pw_stream_destroy", ref complete);
        IsAvailable = complete;
    }

    /// <summary>
    /// A method of a <c>spa_interface</c> (<c>{ type, version, { funcs, data } }</c>): the function at
    /// <paramref name="offset"/> of its method table, and the object to pass it.
    /// </summary>
    public static void* Method(nint iface, int offset, out nint data)
    {
        void* funcs = *(void**)(iface + InterfaceFuncs);
        data = *(nint*)(iface + InterfaceData);
        return funcs == null ? null : *(void**)((byte*)funcs + offset);
    }

    /// <summary>A value of a <c>spa_dict</c>, or null.</summary>
    public static string? Lookup(void* dict, string key)
    {
        if (dict == null)
            return null;
        uint count = *(uint*)((byte*)dict + DictItemCount);
        byte* items = *(byte**)((byte*)dict + DictItems);
        for (uint i = 0; i < count; i++)
        {
            byte* item = items + (i * DictItemSize);
            if (RuntimeLibrary.String(*(byte**)item) == key)
                return RuntimeLibrary.String(*(byte**)(item + 8));
        }

        return null;
    }

    /// <summary>A zeroed <c>spa_hook</c>, which must stay where it is until its object goes.</summary>
    public static void* NewHook() => NativeMemory.AllocZeroed(HookSize);
}

/// <summary>Reads and writes the SPA pods of video formats.</summary>
/// <remarks>
/// The pod layouts are spa/pod/pod.h 0.3.64's: <c>struct spa_pod { uint32_t size; uint32_t type; }</c> (size of the
/// body); <c>struct spa_pod_object</c> = pod + <c>{ uint32_t type; uint32_t id; }</c>, then its properties;
/// <c>struct spa_pod_prop { uint32_t key; uint32_t flags; struct spa_pod value; }</c>, then the value's body, the next
/// property at the size rounded up to 8 (spa/pod/iter.h, <c>spa_pod_prop_next</c>); <c>struct spa_pod_choice</c> = pod
/// + <c>{ uint32_t type; uint32_t flags; struct spa_pod child; }</c>, then the values, each <c>child.size</c> bytes;
/// <c>spa_rectangle { width; height }</c> and <c>spa_fraction { num; denom }</c>, two <c>uint32_t</c> each.
/// </remarks>
internal static unsafe class SpaPod
{
    public const uint TypeId = 3; // Source: spa/utils/type.h 0.3.64, SPA_TYPE_Id
    public const uint TypeRectangle = 10; // Source: spa/utils/type.h 0.3.64, SPA_TYPE_Rectangle
    public const uint TypeFraction = 11; // Source: spa/utils/type.h 0.3.64, SPA_TYPE_Fraction
    public const uint TypeObject = 15; // Source: spa/utils/type.h 0.3.64, SPA_TYPE_Object
    public const uint TypeChoice = 19; // Source: spa/utils/type.h 0.3.64, SPA_TYPE_Choice
    public const uint ChoiceNone = 0; // Source: spa/pod/pod.h 0.3.64, SPA_CHOICE_None
    public const uint ChoiceRange = 1; // Source: spa/pod/pod.h 0.3.64, SPA_CHOICE_Range (default, min, max)
    public const uint ChoiceStep = 2; // Source: spa/pod/pod.h 0.3.64, SPA_CHOICE_Step (default, min, max, step)
    public const uint ChoiceEnum = 3; // Source: spa/pod/pod.h 0.3.64, SPA_CHOICE_Enum (default, alternatives...)
    public const uint ObjectFormat = 0x40003; // Source: spa/utils/type.h 0.3.64, SPA_TYPE_OBJECT_Format
    public const uint ParamEnumFormat = 3; // Source: spa/param/param.h 0.3.64, SPA_PARAM_EnumFormat
    public const uint ParamFormat = 4; // Source: spa/param/param.h 0.3.64, SPA_PARAM_Format
    public const uint KeyMediaType = 1; // Source: spa/param/format.h 0.3.64, SPA_FORMAT_mediaType
    public const uint KeyMediaSubtype = 2; // Source: spa/param/format.h 0.3.64, SPA_FORMAT_mediaSubtype
    public const uint KeyVideoFormat = 0x20001; // Source: spa/param/format.h 0.3.64, SPA_FORMAT_VIDEO_format
    public const uint KeyVideoSize = 0x20003; // Source: spa/param/format.h 0.3.64, SPA_FORMAT_VIDEO_size
    public const uint KeyVideoFramerate = 0x20004; // Source: spa/param/format.h 0.3.64, SPA_FORMAT_VIDEO_framerate
    public const uint KeyVideoMaxFramerate = 0x20005; // Source: spa/param/format.h 0.3.64, SPA_FORMAT_VIDEO_maxFramerate
    public const uint MediaTypeVideo = 2; // Source: spa/param/format.h 0.3.64, SPA_MEDIA_TYPE_video
    public const uint MediaSubtypeRaw = 1; // Source: spa/param/format.h 0.3.64, SPA_MEDIA_SUBTYPE_raw
    public const uint MediaSubtypeMjpg = 0x20002; // Source: spa/param/format.h 0.3.64, SPA_MEDIA_SUBTYPE_mjpg
    public const uint VideoFormatYuy2 = 4; // Source: spa/param/video/raw.h 0.3.64, SPA_VIDEO_FORMAT_YUY2
    public const uint VideoFormatNv12 = 23; // Source: spa/param/video/raw.h 0.3.64, SPA_VIDEO_FORMAT_NV12

    /// <summary>The camera formats of an <c>EnumFormat</c> object held in managed memory: see <see cref="ReadEnumFormat(byte*, List{CameraFormat})"/>.</summary>
    public static void ReadEnumFormat(ReadOnlySpan<byte> pod, List<CameraFormat> into)
    {
        if (pod.Length < 16 || 8 + System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(pod) > (uint)pod.Length)
            return;
        fixed (byte* p = pod)
            ReadEnumFormat(p, into);
    }

    /// <summary>The fixed format of a <c>Format</c> object held in managed memory: see <see cref="ReadFormat(byte*, out uint, out int, out int)"/>.</summary>
    public static bool ReadFormat(ReadOnlySpan<byte> pod, out uint videoFormat, out int width, out int height)
    {
        videoFormat = 0;
        width = height = 0;
        if (pod.Length < 16 || 8 + System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(pod) > (uint)pod.Length)
            return false;
        fixed (byte* p = pod)
            return ReadFormat(p, out videoFormat, out width, out height);
    }

    /// <summary>The camera formats an <c>EnumFormat</c> object offers, added to <paramref name="into"/>.</summary>
    public static void ReadEnumFormat(byte* pod, List<CameraFormat> into)
    {
        if (pod == null || *(uint*)(pod + 4) != TypeObject)
            return;
        uint mediaSubtype = MediaSubtypeRaw;
        Span<uint> formats = stackalloc uint[8];
        int formatCount = 0;
        var sizes = new List<(int Width, int Height)>();
        double minRate = double.MaxValue, maxRate = 0, maxFramerate = 0;
        byte* end = pod + 8 + *(uint*)pod;
        for (byte* prop = pod + 16; Inside(prop, end); prop = Next(prop))
        {
            uint key = *(uint*)prop;
            byte* value = prop + 8;
            Values(value, out uint choice, out byte* first, out int childSize, out int count, out uint childType);
            int start = choice == ChoiceEnum && count > 1 ? 1 : 0; // An enumeration's first value is its default.
            switch (key)
            {
                case KeyMediaSubtype when childType == TypeId:
                    mediaSubtype = *(uint*)first;
                    break;
                case KeyVideoFormat when childType == TypeId:
                    for (int i = start; i < count && formatCount < formats.Length; i++)
                        formats[formatCount++] = *(uint*)(first + (i * childSize));
                    break;
                case KeyVideoSize when childType == TypeRectangle:
                    if (choice is ChoiceRange or ChoiceStep && count >= 3)
                    {
                        // Default, minimum, maximum: the largest size and the usual ones within the bounds.
                        int minW = *(int*)(first + childSize), minH = *(int*)(first + childSize + 4);
                        int maxW = *(int*)(first + (2 * childSize)), maxH = *(int*)(first + (2 * childSize) + 4);
                        sizes.Add((maxW, maxH));
                        foreach ((int w, int h) in (ReadOnlySpan<(int, int)>)[(1920, 1080), (1280, 720), (640, 480)])
                        {
                            if (w >= minW && w < maxW && h >= minH && h <= maxH)
                                sizes.Add((w, h));
                        }
                    }
                    else
                    {
                        for (int i = start; i < count; i++)
                            sizes.Add((*(int*)(first + (i * childSize)), *(int*)(first + (i * childSize) + 4)));
                    }

                    break;
                case KeyVideoFramerate when childType == TypeFraction:
                case KeyVideoMaxFramerate when childType == TypeFraction:
                    for (int i = choice is ChoiceRange or ChoiceStep ? 1 : start; i < count && (choice is not (ChoiceRange or ChoiceStep) || i < 3); i++)
                    {
                        uint num = *(uint*)(first + (i * childSize)), den = *(uint*)(first + (i * childSize) + 4);
                        if (num == 0 || den == 0)
                            continue;
                        double rate = (double)num / den;
                        if (key == KeyVideoMaxFramerate)
                        {
                            maxFramerate = Math.Max(maxFramerate, rate);
                            continue;
                        }

                        minRate = Math.Min(minRate, rate);
                        maxRate = Math.Max(maxRate, rate);
                    }

                    break;
            }
        }

        if (maxRate == 0)
        {
            // A variable rate (0/1) says its ceiling as maxFramerate.
            maxRate = maxFramerate > 0 ? maxFramerate : 30;
            minRate = Math.Min(1, maxRate);
        }

        if (mediaSubtype == MediaSubtypeMjpg)
        {
            formats[0] = 0;
            formatCount = 1;
        }

        for (int f = 0; f < formatCount; f++)
        {
            CameraPixelFormat pixelFormat = mediaSubtype == MediaSubtypeMjpg ? CameraPixelFormat.Mjpeg
                : formats[f] == VideoFormatNv12 ? CameraPixelFormat.Nv12
                : formats[f] == VideoFormatYuy2 ? CameraPixelFormat.Yuy2
                : CameraPixelFormat.Unknown;
            if (pixelFormat == CameraPixelFormat.Unknown)
                continue;
            foreach ((int w, int h) in sizes)
            {
                if (w > 0 && h > 0)
                    into.Add(new CameraFormat(w, h, minRate, maxRate, pixelFormat));
            }
        }
    }

    /// <summary>The fixed video format, width and height of a negotiated <c>Format</c> object.</summary>
    public static bool ReadFormat(byte* pod, out uint videoFormat, out int width, out int height)
    {
        videoFormat = 0;
        width = height = 0;
        if (pod == null || *(uint*)(pod + 4) != TypeObject)
            return false;
        byte* end = pod + 8 + *(uint*)pod;
        for (byte* prop = pod + 16; Inside(prop, end); prop = Next(prop))
        {
            uint key = *(uint*)prop;
            Values(prop + 8, out _, out byte* first, out _, out int count, out uint childType);
            if (count == 0)
                continue;
            if (key == KeyVideoFormat && childType == TypeId)
                videoFormat = *(uint*)first;
            else if (key == KeyVideoSize && childType == TypeRectangle)
            {
                width = *(int*)first;
                height = *(int*)(first + 4);
            }
        }

        return videoFormat != 0 && width > 0 && height > 0;
    }

    /// <summary>Whether a property and its whole value lie within the object, as spa/pod/iter.h's <c>spa_pod_prop_is_inside</c> checks.</summary>
    private static bool Inside(byte* prop, byte* end) => prop + 16 <= end && prop + 16 + *(uint*)(prop + 8) <= end;

    private static byte* Next(byte* prop) => prop + 16 + Align(*(uint*)(prop + 8));

    private static int Align(uint size) => (int)((size + 7) & ~7u);

    /// <summary>A value as a list: a choice's values (default first), or the value itself.</summary>
    private static void Values(byte* value, out uint choice, out byte* first, out int childSize, out int count, out uint childType)
    {
        uint size = *(uint*)value, type = *(uint*)(value + 4);
        if (type == TypeChoice && size >= 16)
        {
            choice = *(uint*)(value + 8);
            childSize = (int)*(uint*)(value + 16);
            childType = *(uint*)(value + 20);
            first = value + 24;
            count = childSize == 0 ? 0 : (int)(size - 16) / childSize;
            return;
        }

        choice = ChoiceNone;
        childSize = (int)size;
        childType = type;
        first = value + 8;
        count = 1;
    }

    /// <summary>
    /// Writes the format a stream asks for: raw video in one pixel format at one size, at any rate between 1 and 240
    /// frames a second preferring <paramref name="frameRate"/>. Returns the pod's length.
    /// </summary>
    public static int WriteFormat(Span<byte> pod, uint videoFormat, int width, int height, double frameRate)
    {
        var writer = new Writer(pod);
        writer.U32(0);
        writer.U32(TypeObject);
        writer.U32(ObjectFormat);
        writer.U32(ParamEnumFormat);
        writer.IdProp(KeyMediaType, MediaTypeVideo);
        writer.IdProp(KeyMediaSubtype, MediaSubtypeRaw);
        writer.IdProp(KeyVideoFormat, videoFormat);
        writer.U32(KeyVideoSize);
        writer.U32(0);
        writer.U32(8);
        writer.U32(TypeRectangle);
        writer.U32((uint)width);
        writer.U32((uint)height);

        bool whole = Math.Abs(frameRate - Math.Round(frameRate)) < 0.001;
        uint num = (uint)Math.Round(whole ? frameRate : frameRate * 1000), den = whole ? 1u : 1000u;
        writer.U32(KeyVideoFramerate);
        writer.U32(0);
        writer.U32(16 + (3 * 8));
        writer.U32(TypeChoice);
        writer.U32(ChoiceRange);
        writer.U32(0);
        writer.U32(8);
        writer.U32(TypeFraction);
        writer.U32(num == 0 ? 30 : num);
        writer.U32(den);
        writer.U32(1);
        writer.U32(1);
        writer.U32(240);
        writer.U32(1);

        int length = writer.Position;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(pod, (uint)(length - 8));
        return length;
    }

    private ref struct Writer(Span<byte> buffer)
    {
        private readonly Span<byte> _buffer = buffer;

        public int Position;

        public void U32(uint value)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(_buffer[Position..], value);
            Position += 4;
        }

        public void IdProp(uint key, uint id)
        {
            U32(key);
            U32(0);
            U32(4);
            U32(TypeId);
            U32(id);
            U32(0); // Padding to 8 bytes.
        }
    }
}

/// <summary>A PipeWire camera node: its global id, and the serial a stream targets.</summary>
internal sealed record PipeWireNode(uint Id, string Serial);

/// <summary>
/// One connection to PipeWire (direct, or through the camera portal's remote): a thread loop, the registry's camera
/// nodes with their formats, and the streams opened on it. Every PipeWire call runs on the loop's thread or under its
/// lock.
/// </summary>
internal sealed unsafe class PipeWireCameras : IDisposable
{
    private static void* s_registryEvents;
    private static void* s_nodeEvents;
    private static void* s_coreEvents;

    private readonly nint _loop;
    private readonly nint _context;
    private readonly nint _core;
    private readonly nint _registry;
    private readonly void* _coreHook;
    private readonly void* _registryHook;
    private readonly GCHandle _self;
    private readonly Dictionary<uint, Node> _nodes = [];
    private readonly List<PipeWireStream> _streams = [];
    private int _initialSync = -1;
    private bool _initialDone;
    private bool _broken;

    private sealed class Node(uint id, string serial, string name, int priority, CameraPosition position, int rotation)
    {
        public readonly uint Id = id;
        public readonly string Serial = serial;
        public readonly string Name = name;
        public readonly int Priority = priority;
        public readonly CameraPosition Position = position;
        public readonly int Rotation = rotation;
        public readonly List<CameraFormat> Formats = [];
        public nint Proxy;
        public void* Hook;
        public GCHandle Handle;
        public int Sync = -1;
        public bool Ready;
        public CameraDevice? Device;
    }

    /// <summary>Called on the loop thread whenever the camera nodes change.</summary>
    public Action? Changed;

    private PipeWireCameras(nint loop, nint context, nint core)
    {
        _loop = loop;
        _context = context;
        _core = core;
        _self = GCHandle.Alloc(this);
        EnsureEvents();
        _coreHook = PW.NewHook();
        _registryHook = PW.NewHook();

        var addCoreListener = (delegate* unmanaged<nint, void*, void*, void*, int>)PW.Method(core, PW.CoreAddListener, out nint coreData);
        addCoreListener(coreData, _coreHook, s_coreEvents, (void*)GCHandle.ToIntPtr(_self));
        var getRegistry = (delegate* unmanaged<nint, uint, nuint, nint>)PW.Method(core, PW.CoreGetRegistry, out _);
        _registry = getRegistry(coreData, PW.VersionRegistry, 0);
        var addRegistryListener = (delegate* unmanaged<nint, void*, void*, void*, int>)PW.Method(_registry, PW.RegistryAddListener, out nint registryData);
        addRegistryListener(registryData, _registryHook, s_registryEvents, (void*)GCHandle.ToIntPtr(_self));
        _initialSync = Sync();
    }

    /// <summary>
    /// Connects, through <paramref name="fd"/> (the portal's remote, owned from then on) or directly with -1, and waits
    /// up to two seconds for the camera nodes and their formats; null when PipeWire is not running.
    /// </summary>
    public static PipeWireCameras? Connect(int fd)
    {
        if (!PW.IsAvailable)
            return null;
        PW.Init(null, null);
        nint loop;
        fixed (byte* name = "fuju-camera\0"u8)
            loop = PW.ThreadLoopNew(name, 0);
        if (loop == 0)
            return null;
        nint context = PW.ContextNew(PW.ThreadLoopGetLoop(loop), 0, 0);
        if (context == 0 || PW.ThreadLoopStart(loop) < 0)
        {
            if (context != 0)
                PW.ContextDestroy(context);
            PW.ThreadLoopDestroy(loop);
            return null;
        }

        PW.ThreadLoopLock(loop);
        nint core = fd >= 0 ? PW.ContextConnectFd(context, fd, 0, 0) : PW.ContextConnect(context, 0, 0);
        if (core == 0)
        {
            PW.ThreadLoopUnlock(loop);
            PW.ThreadLoopStop(loop);
            PW.ContextDestroy(context);
            PW.ThreadLoopDestroy(loop);
            return null;
        }

        var cameras = new PipeWireCameras(loop, context, core);
        for (int i = 0; i < 2 && !cameras.Settled; i++)
            PW.ThreadLoopTimedWait(loop, 1);
        PW.ThreadLoopUnlock(loop);
        return cameras;
    }

    /// <summary>Whether the first round of nodes and formats has arrived; under the lock.</summary>
    private bool Settled
    {
        get
        {
            if (!_initialDone)
                return false;
            foreach (Node node in _nodes.Values)
            {
                if (!node.Ready)
                    return false;
            }

            return true;
        }
    }

    public nint Core => _core;

    public void Lock() => PW.ThreadLoopLock(_loop);

    public void Unlock() => PW.ThreadLoopUnlock(_loop);

    /// <summary>The cameras, the session's preferred first (highest <c>priority.session</c>).</summary>
    public CameraDevice[] ListDevices()
    {
        Lock();
        try
        {
            var list = new List<Node>();
            foreach (Node node in _nodes.Values)
            {
                if (node.Ready && node.Formats.Count > 0)
                    list.Add(node);
            }

            list.Sort(static (a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : a.Id.CompareTo(b.Id));
            var devices = new CameraDevice[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                Node node = list[i];
                devices[i] = node.Device ??= new CameraDevice("pipewire:" + node.Serial, node.Name, node.Position, node.Rotation,
                    [.. node.Formats], new PipeWireNode(node.Id, node.Serial));
            }

            return devices;
        }
        finally
        {
            Unlock();
        }
    }

    /// <summary>Whether any camera node is listed.</summary>
    public bool HasCameras
    {
        get
        {
            Lock();
            try
            {
                foreach (Node node in _nodes.Values)
                {
                    if (node.Formats.Count > 0)
                        return true;
                }

                return false;
            }
            finally
            {
                Unlock();
            }
        }
    }

    public IDisposable Open(PipeWireNode node, CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        Lock();
        try
        {
            var stream = new PipeWireStream(this, node, device, format, frameRate, mailbox, listener);
            if (_broken || !stream.IsCreated)
                stream.Fail(CameraFailure.Other);
            else if (!_nodes.ContainsKey(node.Id))
                stream.Fail(CameraFailure.Disconnected);
            else
                _streams.Add(stream);
            return stream;
        }
        finally
        {
            Unlock();
        }
    }

    /// <summary>Forgets a stream that has gone; under the lock.</summary>
    internal void Forget(PipeWireStream stream) => _streams.Remove(stream);

    private int Sync()
    {
        var sync = (delegate* unmanaged<nint, uint, int, int>)PW.Method(_core, PW.CoreSync, out nint data);
        return sync(data, PW.IdCore, 0);
    }

    private static void EnsureEvents()
    {
        if (s_registryEvents != null)
            return;
        // Each table: a uint32_t version in the first 8-byte slot, then one function pointer a slot (see PW's slots).
        var registry = (nint*)NativeMemory.AllocZeroed(PW.RegistryEventsSlots * 8);
        *(uint*)registry = PW.VersionRegistryEvents;
        // global(void *data, uint32_t id, uint32_t permissions, const char *type, uint32_t version, const struct spa_dict *props)
        registry[PW.RegistryEventGlobal] = (nint)(delegate* unmanaged<void*, uint, uint, byte*, uint, void*, void>)&OnGlobal;
        // global_remove(void *data, uint32_t id)
        registry[PW.RegistryEventGlobalRemove] = (nint)(delegate* unmanaged<void*, uint, void>)&OnGlobalRemove;
        var node = (nint*)NativeMemory.AllocZeroed(PW.NodeEventsSlots * 8);
        *(uint*)node = PW.VersionNodeEvents;
        // param(void *data, int seq, uint32_t id, uint32_t index, uint32_t next, const struct spa_pod *param)
        node[PW.NodeEventParam] = (nint)(delegate* unmanaged<void*, int, uint, uint, uint, byte*, void>)&OnNodeParam;
        var core = (nint*)NativeMemory.AllocZeroed(PW.CoreEventsSlots * 8);
        *(uint*)core = PW.VersionCoreEvents;
        // done(void *data, uint32_t id, int seq)
        core[PW.CoreEventDone] = (nint)(delegate* unmanaged<void*, uint, int, void>)&OnCoreDone;
        // error(void *data, uint32_t id, int seq, int res, const char *message)
        core[PW.CoreEventError] = (nint)(delegate* unmanaged<void*, uint, int, int, byte*, void>)&OnCoreError;
        s_nodeEvents = node;
        s_coreEvents = core;
        s_registryEvents = registry;
    }

    private static PipeWireCameras? From(void* data) => data == null ? null : GCHandle.FromIntPtr((nint)data).Target as PipeWireCameras;

    [UnmanagedCallersOnly]
    private static void OnGlobal(void* data, uint id, uint permissions, byte* type, uint version, void* props)
    {
        try
        {
            From(data)?.AddNode(id, RuntimeLibrary.String(type), props);
        }
        catch (Exception)
        {
            // A node that cannot be read is left out.
        }
    }

    private void AddNode(uint id, string? type, void* props)
    {
        // Keys: pipewire/keys.h 0.3.64 (PW_KEY_MEDIA_CLASS, PW_KEY_DEVICE_API, PW_KEY_MEDIA_ROLE, PW_KEY_OBJECT_SERIAL,
        // PW_KEY_NODE_DESCRIPTION, PW_KEY_NODE_NICK, PW_KEY_NODE_NAME, PW_KEY_PRIORITY_SESSION) and spa/utils/keys.h
        // (SPA_KEY_API_LIBCAMERA_LOCATION "front", "back" or "external" since 0.3.64; SPA_KEY_API_LIBCAMERA_ROTATION
        // "0", "90", "180" or "270" by 1.2.0, absent before).
        if (type != PW.TypeInterfaceNode || PW.Lookup(props, "media.class") != "Video/Source")
            return;
        string? api = PW.Lookup(props, "device.api");
        if (PW.Lookup(props, "media.role") != "Camera" && api is not ("v4l2" or "libcamera"))
            return; // A screen cast or another program's video, not a camera.

        string serial = PW.Lookup(props, "object.serial") ?? id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string name = PW.Lookup(props, "node.description") ?? PW.Lookup(props, "node.nick") ?? PW.Lookup(props, "node.name") ?? serial;
        _ = int.TryParse(PW.Lookup(props, "priority.session"), out int priority);
        CameraPosition position = PW.Lookup(props, "api.libcamera.location") switch
        {
            "front" => CameraPosition.Front,
            "back" => CameraPosition.Back,
            "external" => CameraPosition.External,
            _ => CameraPosition.Unknown,
        };
        _ = int.TryParse(PW.Lookup(props, "api.libcamera.rotation"), out int rotation);

        var node = new Node(id, serial, name, priority, position, ((rotation % 360) + 360) % 360);
        // bind(void *object, uint32_t id, const char *type, uint32_t version, size_t user_data_size)
        var bind = (delegate* unmanaged<nint, uint, byte*, uint, nuint, nint>)PW.Method(_registry, PW.RegistryBind, out nint registryData);
        fixed (byte* nodeType = "PipeWire:Interface:Node\0"u8)
            node.Proxy = bind(registryData, id, nodeType, PW.VersionNode, 0);
        if (node.Proxy == 0)
            return;
        node.Hook = PW.NewHook();
        node.Handle = GCHandle.Alloc(node);
        var addListener = (delegate* unmanaged<nint, void*, void*, void*, int>)PW.Method(node.Proxy, PW.NodeAddListener, out nint nodeData);
        addListener(nodeData, node.Hook, s_nodeEvents, (void*)GCHandle.ToIntPtr(node.Handle));
        // enum_params(void *object, int seq, uint32_t id, uint32_t start, uint32_t num, const struct spa_pod *filter)
        var enumParams = (delegate* unmanaged<nint, int, uint, uint, uint, void*, int>)PW.Method(node.Proxy, PW.NodeEnumParams, out nodeData);
        enumParams(nodeData, 0, SpaPod.ParamEnumFormat, 0, uint.MaxValue, null);
        node.Sync = Sync();
        _nodes[id] = node;
    }

    [UnmanagedCallersOnly]
    private static void OnGlobalRemove(void* data, uint id)
    {
        try
        {
            From(data)?.RemoveNode(id);
        }
        catch (Exception)
        {
            // Nothing may unwind into PipeWire.
        }
    }

    private void RemoveNode(uint id)
    {
        if (!_nodes.Remove(id, out Node? node))
            return;
        foreach (PipeWireStream stream in _streams.ToArray())
        {
            if (stream.NodeId == id)
                stream.Fail(CameraFailure.Disconnected);
        }

        Destroy(node);
        Changed?.Invoke();
    }

    private static void Destroy(Node node)
    {
        if (node.Proxy != 0)
            PW.ProxyDestroy(node.Proxy);
        node.Proxy = 0;
        if (node.Hook != null)
            NativeMemory.Free(node.Hook);
        node.Hook = null;
        if (node.Handle.IsAllocated)
            node.Handle.Free();
    }

    [UnmanagedCallersOnly]
    private static void OnNodeParam(void* data, int seq, uint id, uint index, uint next, byte* param)
    {
        try
        {
            if (id == SpaPod.ParamEnumFormat && data != null && GCHandle.FromIntPtr((nint)data).Target is Node node)
                SpaPod.ReadEnumFormat(param, node.Formats);
        }
        catch (Exception)
        {
            // A format that cannot be read is left out.
        }
    }

    [UnmanagedCallersOnly]
    private static void OnCoreDone(void* data, uint id, int seq)
    {
        try
        {
            From(data)?.Done(id, seq);
        }
        catch (Exception)
        {
            // Nothing may unwind into PipeWire.
        }
    }

    private void Done(uint id, int seq)
    {
        if (id != PW.IdCore)
            return;
        bool changed = false;
        if (seq == _initialSync)
            _initialDone = true;
        foreach (Node node in _nodes.Values)
        {
            if (!node.Ready && node.Sync == seq)
            {
                node.Ready = true;
                changed = true;
            }
        }

        PW.ThreadLoopSignal(_loop, 0);
        if (changed && _initialDone)
            Changed?.Invoke();
    }

    [UnmanagedCallersOnly]
    private static void OnCoreError(void* data, uint id, int seq, int res, byte* message)
    {
        try
        {
            if (From(data) is { } cameras && id == PW.IdCore)
                cameras.Lost();
        }
        catch (Exception)
        {
            // Nothing may unwind into PipeWire.
        }
    }

    /// <summary>The connection to PipeWire broke: every stream fails and the list empties.</summary>
    private void Lost()
    {
        _broken = true;
        foreach (PipeWireStream stream in _streams.ToArray())
            stream.Fail(CameraFailure.Other);
        foreach (Node node in _nodes.Values)
            Destroy(node);
        _nodes.Clear();
        PW.ThreadLoopSignal(_loop, 0);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        PW.ThreadLoopLock(_loop);
        foreach (Node node in _nodes.Values)
            Destroy(node);
        _nodes.Clear();
        PW.CoreDisconnect(_core);
        PW.ThreadLoopUnlock(_loop);
        PW.ThreadLoopStop(_loop);
        PW.ContextDestroy(_context);
        PW.ThreadLoopDestroy(_loop);
        NativeMemory.Free(_coreHook);
        NativeMemory.Free(_registryHook);
        _self.Free();
    }
}

/// <summary>
/// One camera through a <c>pw_stream</c>. An NV12 frame is published as the stream's own mapped buffer, given back to
/// the stream when the window releases it; a YUY2 frame is converted into NV12 memory of the frame's own and its
/// buffer given back at once. The stream is torn down once stopped and every frame is released.
/// </summary>
internal sealed unsafe class PipeWireStream : IDisposable, ICameraFrameOwner
{
    private const int Pool = 3;

    private static void* s_events;

    private readonly PipeWireCameras _cameras;
    private readonly bool _mirrored;
    private readonly int _rotation;
    private readonly FrameMailbox _mailbox;
    private readonly ICameraStreamListener _listener;
    private readonly CameraFrame[] _frames = new CameraFrame[Pool];
    private readonly int[] _inUse = new int[Pool];
    private readonly nint[] _converted = new nint[Pool];
    private readonly nuint[] _convertedCapacity = new nuint[Pool];
    private readonly void* _hook;
    private GCHandle _self;
    private nint _stream;
    private int _outstanding;
    private int _stopped;
    private int _failed;
    private int _tornDown;
    private bool _streaming;
    private uint _videoFormat;
    private int _width, _height;
    private VideoColorimetry _colorimetry;

    public PipeWireStream(PipeWireCameras cameras, PipeWireNode node, CameraDevice device, CameraFormat format, double frameRate,
        FrameMailbox mailbox, ICameraStreamListener listener)
    {
        _cameras = cameras;
        NodeId = node.Id;
        _mirrored = device.Position == CameraPosition.Front;
        _rotation = device.Rotation;
        _mailbox = mailbox;
        _listener = listener;
        for (int i = 0; i < Pool; i++)
            _frames[i] = new CameraFrame(this);
        _self = GCHandle.Alloc(this);
        _hook = PW.NewHook();
        EnsureEvents();

        // Keys: pipewire/keys.h 0.3.64, PW_KEY_MEDIA_TYPE, PW_KEY_MEDIA_CATEGORY, PW_KEY_MEDIA_ROLE and
        // PW_KEY_TARGET_OBJECT (a node's object.serial or node.name); pw_properties_new_string parses this syntax.
        byte* properties = RuntimeLibrary.Utf8(
            $"{{ media.type = Video media.category = Capture media.role = Camera target.object = \"{node.Serial}\" }}");
        nint props = PW.PropertiesNewString(properties);
        NativeMemory.Free(properties);
        fixed (byte* name = "Fuju camera\0"u8)
            _stream = PW.StreamNew(cameras.Core, name, props);
        if (_stream == 0)
            return;
        PW.StreamAddListener(_stream, _hook, s_events, (void*)GCHandle.ToIntPtr(_self));

        uint videoFormat = format.PixelFormat == CameraPixelFormat.Yuy2 ? SpaPod.VideoFormatYuy2 : SpaPod.VideoFormatNv12;
        byte* pod = stackalloc byte[256];
        SpaPod.WriteFormat(new Span<byte>(pod, 256), videoFormat, format.Width, format.Height, frameRate);
        byte** parameters = stackalloc byte*[1];
        parameters[0] = pod;
        PW.StreamConnect(_stream, PW.DirectionInput, PW.IdAny,
            PW.StreamFlagAutoconnect | PW.StreamFlagMapBuffers | PW.StreamFlagDontReconnect, parameters, 1);
    }

    public uint NodeId { get; }

    /// <summary>Whether PipeWire made the stream.</summary>
    public bool IsCreated => _stream != 0;

    private static void EnsureEvents()
    {
        if (s_events != null)
            return;
        var events = (nint*)NativeMemory.AllocZeroed(PW.StreamEventsSlots * 8);
        *(uint*)events = PW.VersionStreamEvents;
        // state_changed(void *data, enum pw_stream_state old, enum pw_stream_state state, const char *error)
        events[PW.StreamEventStateChanged] = (nint)(delegate* unmanaged<void*, int, int, byte*, void>)&OnStateChanged;
        // param_changed(void *data, uint32_t id, const struct spa_pod *param)
        events[PW.StreamEventParamChanged] = (nint)(delegate* unmanaged<void*, uint, byte*, void>)&OnParamChanged;
        // process(void *data)
        events[PW.StreamEventProcess] = (nint)(delegate* unmanaged<void*, void>)&OnProcess;
        s_events = events;
    }

    private static PipeWireStream? From(void* data) => data == null ? null : GCHandle.FromIntPtr((nint)data).Target as PipeWireStream;

    [UnmanagedCallersOnly]
    private static void OnStateChanged(void* data, int old, int state, byte* error)
    {
        try
        {
            if (From(data) is not { } stream)
                return;
            if (state == PW.StateStreaming)
                stream._streaming = true;
            else if (state == PW.StateError)
            {
                string text = RuntimeLibrary.String(error) ?? "";
                stream.Fail(text.Contains("busy", StringComparison.OrdinalIgnoreCase) ? CameraFailure.InUse
                    : text.Contains("denied", StringComparison.OrdinalIgnoreCase) || text.Contains("permission", StringComparison.OrdinalIgnoreCase) ? CameraFailure.Denied
                    : CameraFailure.Other);
            }
            else if (state == PW.StateUnconnected && stream._streaming)
                stream.Fail(CameraFailure.Disconnected);
        }
        catch (Exception)
        {
            // Nothing may unwind into PipeWire.
        }
    }

    [UnmanagedCallersOnly]
    private static void OnParamChanged(void* data, uint id, byte* param)
    {
        try
        {
            if (id == SpaPod.ParamFormat && From(data) is { } stream && SpaPod.ReadFormat(param, out uint format, out int width, out int height))
            {
                stream._videoFormat = format;
                stream._width = width;
                stream._height = height;
                stream._colorimetry = VideoColorimetry.Default(height);
            }
        }
        catch (Exception)
        {
            // Nothing may unwind into PipeWire.
        }
    }

    [UnmanagedCallersOnly]
    private static void OnProcess(void* data)
    {
        try
        {
            From(data)?.Process();
        }
        catch (Exception)
        {
            // A frame that cannot be delivered is dropped.
        }
    }

    /// <summary>On the loop thread: takes the newest buffer, gives back the older ones, and publishes it.</summary>
    private void Process()
    {
        nint newest = 0;
        for (nint buffer; (buffer = PW.StreamDequeueBuffer(_stream)) != 0;)
        {
            if (newest != 0)
                PW.StreamQueueBuffer(_stream, newest);
            newest = buffer;
        }

        if (newest == 0)
            return;
        if (Volatile.Read(ref _stopped) != 0 || _width == 0 || !Deliver(newest))
            PW.StreamQueueBuffer(_stream, newest);
    }

    private bool Deliver(nint pwBuffer)
    {
        // The layouts of pw_buffer, spa_buffer, spa_data and spa_chunk: see PW's offsets.
        byte* spaBuffer = *(byte**)pwBuffer;
        uint dataCount = *(uint*)(spaBuffer + PW.BufferNDatas);
        byte* datas = *(byte**)(spaBuffer + PW.BufferDatas);
        if (dataCount == 0 || datas == null)
            return false;
        byte* data0 = *(byte**)(datas + PW.DataData);
        byte* chunk0 = *(byte**)(datas + PW.DataChunk);
        if (data0 == null || chunk0 == null || (*(int*)(chunk0 + PW.ChunkFlags) & PW.ChunkFlagCorrupted) != 0) // Unmapped, or corrupted.
            return false;
        int slot = Rent();
        if (slot < 0)
            return false; // Every frame is held by the window: this one is dropped.

        CameraFrame frame = _frames[slot];
        frame.Width = _width;
        frame.Height = _height;
        frame.Rotation = _rotation;
        frame.Mirrored = _mirrored;
        frame.Colorimetry = _colorimetry;
        frame.Memory = CameraFrameMemory.Nv12;
        byte* plane0 = data0 + *(uint*)(chunk0 + PW.ChunkOffset);
        int stride0 = *(int*)(chunk0 + PW.ChunkStride);
        if (_videoFormat == SpaPod.VideoFormatNv12)
        {
            if (stride0 <= 0)
                stride0 = _width;
            frame.Plane0 = (nint)plane0;
            frame.Stride0 = stride0;
            byte* data1 = dataCount >= 2 ? *(byte**)(datas + PW.DataSize + PW.DataData) : null;
            byte* chunk1 = dataCount >= 2 ? *(byte**)(datas + PW.DataSize + PW.DataChunk) : null;
            if (data1 != null && chunk1 != null)
            {
                frame.Plane1 = (nint)(data1 + *(uint*)(chunk1 + PW.ChunkOffset));
                frame.Stride1 = *(int*)(chunk1 + PW.ChunkStride) > 0 ? *(int*)(chunk1 + PW.ChunkStride) : stride0;
            }
            else
            {
                frame.Plane1 = (nint)(plane0 + (stride0 * _height));
                frame.Stride1 = stride0;
            }

            frame.Token = pwBuffer; // Held: given back to the stream on release.
        }
        else
        {
            if (stride0 <= 0)
                stride0 = _width * 2;
            int lumaStride = (_width + 1) & ~1;
            int chromaRows = (_height + 1) / 2;
            _converted[slot] = NativeBuffer.Ensure(_converted[slot], ref _convertedCapacity[slot], (nuint)(lumaStride * (_height + chromaRows)));
            byte* luma = (byte*)_converted[slot];
            byte* chroma = luma + (lumaStride * _height);
            PixelConversion.Yuy2ToNv12(new ReadOnlySpan<byte>(plane0, stride0 * _height), stride0, _width, _height,
                new Span<byte>(luma, lumaStride * _height), lumaStride, new Span<byte>(chroma, lumaStride * chromaRows), lumaStride);
            PW.StreamQueueBuffer(_stream, pwBuffer);
            frame.Plane0 = (nint)luma;
            frame.Stride0 = lumaStride;
            frame.Plane1 = (nint)chroma;
            frame.Stride1 = lumaStride;
        }

        _mailbox.Publish(frame);
        return true;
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
        nint buffer = frame.Token;
        frame.Token = 0;
        if (buffer != 0)
        {
            _cameras.Lock(); // Recursive: a frame replaced in the mailbox on the loop thread is released under it already.
            if (_stream != 0 && Volatile.Read(ref _tornDown) == 0)
                PW.StreamQueueBuffer(_stream, buffer);
            _cameras.Unlock();
        }

        Volatile.Write(ref _inUse[Array.IndexOf(_frames, frame)], 0);
        if (Interlocked.Decrement(ref _outstanding) == 0 && Volatile.Read(ref _stopped) != 0)
            ThreadPool.UnsafeQueueUserWorkItem(static stream => stream.TearDown(), this, preferLocal: false);
    }

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba) => false; // Every frame has CPU memory.

    /// <summary>Reports a failure once, unless stopped; under the loop's lock or on its thread.</summary>
    internal void Fail(CameraFailure failure)
    {
        if (Interlocked.Exchange(ref _failed, 1) == 0 && Volatile.Read(ref _stopped) == 0)
            _listener.OnFailed(failure);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
            return;
        ThreadPool.UnsafeQueueUserWorkItem(static stream => stream.Stop(), this, preferLocal: false);
    }

    private void Stop()
    {
        _mailbox.Close();
        _cameras.Lock();
        if (_stream != 0)
            PW.StreamSetActive(_stream, 0);
        _cameras.Unlock();
        if (Volatile.Read(ref _outstanding) == 0)
            TearDown();
    }

    /// <summary>Disconnects and destroys the stream, whose buffers no frame shows any longer.</summary>
    private void TearDown()
    {
        if (Interlocked.Exchange(ref _tornDown, 1) != 0)
            return;
        _cameras.Lock();
        _cameras.Forget(this);
        if (_stream != 0)
        {
            PW.StreamDisconnect(_stream);
            PW.StreamDestroy(_stream);
            _stream = 0;
        }

        _cameras.Unlock();
        NativeMemory.Free(_hook);
        _self.Free();
        for (int i = 0; i < Pool; i++)
            NativeBuffer.Free(ref _converted[i], ref _convertedCapacity[i]);
    }
}
