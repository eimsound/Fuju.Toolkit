using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Fuju.Camera.Windows;

/// <summary>
/// The Windows functions the backend calls, looked up at run time in the system's libraries (Media Foundation,
/// Direct3D 11, the configuration manager), so that a build for another system binds nothing and Native AOT needs no
/// import list.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class Native
{
    public static delegate* unmanaged<uint, uint, int> MFStartup;
    public static delegate* unmanaged<nint*, uint, int> MFCreateAttributes;
    public static delegate* unmanaged<nint*, int> MFCreateMediaType;
    public static delegate* unmanaged<uint*, nint*, int> MFCreateDXGIDeviceManager;
    public static delegate* unmanaged<nint, nint*, uint*, int> MFEnumDeviceSources;
    public static delegate* unmanaged<nint, nint*, int> MFCreateDeviceSource;
    public static delegate* unmanaged<nint, nint, nint*, int> MFCreateSourceReaderFromMediaSource;
    public static delegate* unmanaged<nint, int, nint, uint, int*, uint, uint, nint*, int*, nint*, int> D3D11CreateDevice;
    public static delegate* unmanaged<void*, void> CoTaskMemFree;
    public static delegate* unmanaged<CmNotifyFilter*, nint, delegate* unmanaged<nint, nint, int, nint, uint, uint>, nint*, uint> CM_Register_Notification;
    public static delegate* unmanaged<char*, DevPropKey*, uint*, byte*, uint*, uint, uint> CM_Get_Device_Interface_PropertyW;
    public static delegate* unmanaged<uint*, char*, uint, uint> CM_Locate_DevNodeW;
    public static delegate* unmanaged<uint, DevPropKey*, uint*, byte*, uint*, uint, uint> CM_Get_DevNode_PropertyW;

    /// <summary>Looks the functions up; whether every one is there.</summary>
    public static bool Load()
    {
        if (!NativeLibrary.TryLoad("mfplat.dll", out nint mfplat) || !NativeLibrary.TryLoad("mf.dll", out nint mf) ||
            !NativeLibrary.TryLoad("mfreadwrite.dll", out nint mfreadwrite) || !NativeLibrary.TryLoad("d3d11.dll", out nint d3d11) ||
            !NativeLibrary.TryLoad("ole32.dll", out nint ole32) || !NativeLibrary.TryLoad("cfgmgr32.dll", out nint cfgmgr32))
            return false;

        MFStartup = (delegate* unmanaged<uint, uint, int>)Export(mfplat, "MFStartup");
        MFCreateAttributes = (delegate* unmanaged<nint*, uint, int>)Export(mfplat, "MFCreateAttributes");
        MFCreateMediaType = (delegate* unmanaged<nint*, int>)Export(mfplat, "MFCreateMediaType");
        MFCreateDXGIDeviceManager = (delegate* unmanaged<uint*, nint*, int>)Export(mfplat, "MFCreateDXGIDeviceManager");
        MFEnumDeviceSources = (delegate* unmanaged<nint, nint*, uint*, int>)Export(mf, "MFEnumDeviceSources");
        MFCreateDeviceSource = (delegate* unmanaged<nint, nint*, int>)Export(mf, "MFCreateDeviceSource");
        MFCreateSourceReaderFromMediaSource = (delegate* unmanaged<nint, nint, nint*, int>)Export(mfreadwrite, "MFCreateSourceReaderFromMediaSource");
        D3D11CreateDevice = (delegate* unmanaged<nint, int, nint, uint, int*, uint, uint, nint*, int*, nint*, int>)Export(d3d11, "D3D11CreateDevice");
        CoTaskMemFree = (delegate* unmanaged<void*, void>)Export(ole32, "CoTaskMemFree");
        CM_Register_Notification = (delegate* unmanaged<CmNotifyFilter*, nint, delegate* unmanaged<nint, nint, int, nint, uint, uint>, nint*, uint>)Export(cfgmgr32, "CM_Register_Notification");
        CM_Get_Device_Interface_PropertyW = (delegate* unmanaged<char*, DevPropKey*, uint*, byte*, uint*, uint, uint>)Export(cfgmgr32, "CM_Get_Device_Interface_PropertyW");
        CM_Locate_DevNodeW = (delegate* unmanaged<uint*, char*, uint, uint>)Export(cfgmgr32, "CM_Locate_DevNodeW");
        CM_Get_DevNode_PropertyW = (delegate* unmanaged<uint, DevPropKey*, uint*, byte*, uint*, uint, uint>)Export(cfgmgr32, "CM_Get_DevNode_PropertyW");

        return MFStartup != null && MFCreateAttributes != null && MFCreateMediaType != null && MFCreateDXGIDeviceManager != null &&
            MFEnumDeviceSources != null && MFCreateDeviceSource != null && MFCreateSourceReaderFromMediaSource != null &&
            D3D11CreateDevice != null && CoTaskMemFree != null && CM_Register_Notification != null &&
            CM_Get_Device_Interface_PropertyW != null && CM_Locate_DevNodeW != null && CM_Get_DevNode_PropertyW != null;
    }

    private static void* Export(nint library, string name) =>
        NativeLibrary.TryGetExport(library, name, out nint address) ? (void*)address : null;
}

/// <summary><c>CM_NOTIFY_FILTER</c> for a device interface class: 416 bytes, the union sized by its instance id.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct CmNotifyFilter
{
    public uint Size;
    public uint Flags;
    public int FilterType;
    public uint Reserved;
    public Guid ClassGuid;
    public fixed byte Rest[400 - 16];
}

/// <summary><c>DEVPROPKEY</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DevPropKey
{
    public Guid FormatId;
    public uint PropertyId;
}

/// <summary><c>D3D11_TEXTURE2D_DESC</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Texture2DDesc
{
    public uint Width;
    public uint Height;
    public uint MipLevels;
    public uint ArraySize;
    public uint Format;
    public uint SampleCount;
    public uint SampleQuality;
    public uint Usage;
    public uint BindFlags;
    public uint CpuAccessFlags;
    public uint MiscFlags;
}

/// <summary><c>D3D11_BOX</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct D3D11Box
{
    public uint Left;
    public uint Top;
    public uint Front;
    public uint Right;
    public uint Bottom;
    public uint Back;
}

/// <summary><c>D3D11_MAPPED_SUBRESOURCE</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct MappedSubresource
{
    public void* Data;
    public uint RowPitch;
    public uint DepthPitch;
}

/// <summary>The interface and attribute identifiers the backend uses.</summary>
internal static class Guids
{
    public static readonly Guid IUnknown = new("00000000-0000-0000-c000-000000000046");
    public static readonly Guid IMFSourceReaderCallback = new("deec8d99-fa1d-4d82-84c2-2c8969944867");
    public static readonly Guid IMFSourceReaderEx = new("7b981cf0-560e-4116-9875-b099895f23d7");
    public static readonly Guid IMFDXGIBuffer = new("e7174cfa-1c9e-48b1-8866-626226bfc258");
    public static readonly Guid IMF2DBuffer = new("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb");
    public static readonly Guid ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    public static readonly Guid IDXGIResource = new("035f3ab4-482e-4e50-b41f-8a7f8bd8960b");
    public static readonly Guid IDXGIDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    public static readonly Guid ID3D10Multithread = new("9b7e4e00-342c-4106-a19f-4f2704f689f0");

    public static readonly Guid SourceType = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3"); // MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE
    public static readonly Guid SourceTypeVideoCapture = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f"); // ..._VIDCAP_GUID
    public static readonly Guid FriendlyName = new("60d0e559-52f8-4fa2-bbce-acdb34a8ec01"); // MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME
    public static readonly Guid SymbolicLink = new("58f0aad8-22bf-4f8a-bb3d-d2c4978c6e2f"); // ..._VIDCAP_SYMBOLIC_LINK
    public static readonly Guid AsyncCallback = new("1e3dbeac-bb43-4c35-b507-cd644464c965"); // MF_SOURCE_READER_ASYNC_CALLBACK
    public static readonly Guid D3DManager = new("ec822da2-e1e9-4b29-a0d8-563c719f5269"); // MF_SOURCE_READER_D3D_MANAGER
    public static readonly Guid HardwareTransforms = new("a634a91c-822b-41b9-a494-4de4643612b0"); // MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS
    public static readonly Guid AdvancedVideoProcessing = new("0f81da2c-b537-4672-a8b2-a681b17307a3"); // MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING

    public static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"); // MF_MT_MAJOR_TYPE
    public static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"); // MF_MT_SUBTYPE
    public static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"); // MF_MT_FRAME_SIZE
    public static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"); // MF_MT_FRAME_RATE
    public static readonly Guid FrameRateMin = new("d2e7558c-dc1f-403f-9a72-d28bb1eb3b5e"); // MF_MT_FRAME_RATE_RANGE_MIN
    public static readonly Guid FrameRateMax = new("e3371d41-b4cf-4a05-bd4e-20b88bb2c4d6"); // MF_MT_FRAME_RATE_RANGE_MAX
    public static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"); // MF_MT_DEFAULT_STRIDE
    public static readonly Guid MediaTypeVideo = new("73646976-0000-0010-8000-00aa00389b71"); // MFMediaType_Video

    public static readonly Guid VideoCameraInterface = new("e5323777-f976-4f5b-9b55-b94699c46e44"); // KSCATEGORY_VIDEO_CAMERA
    public static readonly Guid CaptureInterface = new("65e8773d-8f56-11d0-a3b9-00a0c9223196"); // KSCATEGORY_CAPTURE
    public static readonly Guid InstanceIdKey = new("78c34fc8-104a-4aca-9ea4-524d52996e57"); // DEVPKEY_Device_InstanceId, 256
    public static readonly Guid PhysicalLocationKey = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"); // DEVPKEY_Device_PhysicalDeviceLocation, 9

    /// <summary>A video subtype: a four-character code (or a D3DFORMAT) in the base video GUID.</summary>
    public static Guid Video(uint code) => new(code, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);

    public const uint Nv12 = 0x3231564e; // 'NV12'
    public const uint Yuy2 = 0x32595559; // 'YUY2'
    public const uint Mjpg = 0x47504a4d; // 'MJPG'
    public const uint Rgb32 = 22; // D3DFMT_X8R8G8B8
    public const uint Argb32 = 21; // D3DFMT_A8R8G8B8

    /// <summary>The pixel format a video subtype names, or <see cref="CameraPixelFormat.Unknown"/> for one nothing here draws.</summary>
    public static CameraPixelFormat PixelFormat(Guid subtype)
    {
        Span<byte> bytes = stackalloc byte[16];
        subtype.TryWriteBytes(bytes);
        uint code = BitConverter.ToUInt32(bytes);
        if (Video(code) != subtype)
            return CameraPixelFormat.Unknown;
        return code switch
        {
            Nv12 => CameraPixelFormat.Nv12,
            Yuy2 => CameraPixelFormat.Yuy2,
            Rgb32 or Argb32 => CameraPixelFormat.Bgra,
            Mjpg => CameraPixelFormat.Mjpeg,
            _ => CameraPixelFormat.Unknown,
        };
    }
}

/// <summary>
/// COM calls through the vtable, one helper per method used, named by interface and method. Every pointer is an
/// interface pointer; every index is the method's place in its interface's vtable, inherited methods first.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class Com
{
    public const int NoInterface = unchecked((int)0x80004002);

    private static void** V(nint obj) => *(void***)obj;

    public static void Release(nint obj)
    {
        if (obj != 0)
            ((delegate* unmanaged<nint, uint>)V(obj)[2])(obj);
    }

    public static int QueryInterface(nint obj, Guid iid, out nint result)
    {
        nint found = 0;
        int hr = ((delegate* unmanaged<nint, Guid*, nint*, int>)V(obj)[0])(obj, &iid, &found);
        result = hr >= 0 ? found : 0;
        return hr;
    }

    // IMFAttributes (IMFActivate, IMFMediaType, IMFSample and IMFMediaEvent derive from it).
    public static int GetUInt32(nint attributes, Guid key, out uint value)
    {
        uint v = 0;
        int hr = ((delegate* unmanaged<nint, Guid*, uint*, int>)V(attributes)[7])(attributes, &key, &v);
        value = v;
        return hr;
    }

    public static int GetUInt64(nint attributes, Guid key, out ulong value)
    {
        ulong v = 0;
        int hr = ((delegate* unmanaged<nint, Guid*, ulong*, int>)V(attributes)[8])(attributes, &key, &v);
        value = v;
        return hr;
    }

    public static int GetGuid(nint attributes, Guid key, out Guid value)
    {
        Guid v = default;
        int hr = ((delegate* unmanaged<nint, Guid*, Guid*, int>)V(attributes)[10])(attributes, &key, &v);
        value = v;
        return hr;
    }

    public static string GetString(nint attributes, Guid key)
    {
        char* text = null;
        uint length = 0;
        if (((delegate* unmanaged<nint, Guid*, char**, uint*, int>)V(attributes)[13])(attributes, &key, &text, &length) < 0 || text == null)
            return "";
        string result = new(text, 0, (int)length);
        Native.CoTaskMemFree(text);
        return result;
    }

    public static int SetUInt32(nint attributes, Guid key, uint value) =>
        ((delegate* unmanaged<nint, Guid*, uint, int>)V(attributes)[21])(attributes, &key, value);

    public static int SetUInt64(nint attributes, Guid key, ulong value) =>
        ((delegate* unmanaged<nint, Guid*, ulong, int>)V(attributes)[22])(attributes, &key, value);

    public static int SetGuid(nint attributes, Guid key, Guid value) =>
        ((delegate* unmanaged<nint, Guid*, Guid*, int>)V(attributes)[24])(attributes, &key, &value);

    public static int SetString(nint attributes, Guid key, string value)
    {
        fixed (char* text = value)
            return ((delegate* unmanaged<nint, Guid*, char*, int>)V(attributes)[25])(attributes, &key, text);
    }

    public static int SetUnknown(nint attributes, Guid key, nint value) =>
        ((delegate* unmanaged<nint, Guid*, nint, int>)V(attributes)[27])(attributes, &key, value);

    // IMFMediaSource
    public static int MediaSourceShutdown(nint source) => ((delegate* unmanaged<nint, int>)V(source)[12])(source);

    // IMFSourceReader
    public static int ReaderGetNativeMediaType(nint reader, uint stream, uint index, out nint type)
    {
        nint t = 0;
        int hr = ((delegate* unmanaged<nint, uint, uint, nint*, int>)V(reader)[5])(reader, stream, index, &t);
        type = hr >= 0 ? t : 0;
        return hr;
    }

    public static int ReaderGetCurrentMediaType(nint reader, uint stream, out nint type)
    {
        nint t = 0;
        int hr = ((delegate* unmanaged<nint, uint, nint*, int>)V(reader)[6])(reader, stream, &t);
        type = hr >= 0 ? t : 0;
        return hr;
    }

    public static int ReaderSetCurrentMediaType(nint reader, uint stream, nint type) =>
        ((delegate* unmanaged<nint, uint, uint*, nint, int>)V(reader)[7])(reader, stream, null, type);

    /// <summary>Asks for the next sample; in asynchronous mode the callback receives it.</summary>
    public static int ReaderReadSampleAsync(nint reader, uint stream) =>
        ((delegate* unmanaged<nint, uint, uint, uint*, uint*, long*, nint*, int>)V(reader)[9])(reader, stream, 0, null, null, null, null);

    // IMFSourceReaderEx
    public static int ReaderSetNativeMediaType(nint readerEx, uint stream, nint type)
    {
        uint flags = 0;
        return ((delegate* unmanaged<nint, uint, nint, uint*, int>)V(readerEx)[13])(readerEx, stream, type, &flags);
    }

    // IMFSample
    public static int SampleGetBufferByIndex(nint sample, uint index, out nint buffer)
    {
        nint b = 0;
        int hr = ((delegate* unmanaged<nint, uint, nint*, int>)V(sample)[40])(sample, index, &b);
        buffer = hr >= 0 ? b : 0;
        return hr;
    }

    // IMFMediaBuffer
    public static int BufferLock(nint buffer, out byte* data)
    {
        byte* d = null;
        int hr = ((delegate* unmanaged<nint, byte**, uint*, uint*, int>)V(buffer)[3])(buffer, &d, null, null);
        data = d;
        return hr;
    }

    public static int BufferUnlock(nint buffer) => ((delegate* unmanaged<nint, int>)V(buffer)[4])(buffer);

    // IMF2DBuffer
    public static int Buffer2DLock(nint buffer, out byte* scanline0, out int pitch)
    {
        byte* s = null;
        int p = 0;
        int hr = ((delegate* unmanaged<nint, byte**, int*, int>)V(buffer)[3])(buffer, &s, &p);
        scanline0 = s;
        pitch = p;
        return hr;
    }

    public static int Buffer2DUnlock(nint buffer) => ((delegate* unmanaged<nint, int>)V(buffer)[4])(buffer);

    // IMFDXGIBuffer
    public static int DxgiBufferGetResource(nint buffer, Guid iid, out nint resource)
    {
        nint r = 0;
        int hr = ((delegate* unmanaged<nint, Guid*, nint*, int>)V(buffer)[3])(buffer, &iid, &r);
        resource = hr >= 0 ? r : 0;
        return hr;
    }

    public static int DxgiBufferGetSubresourceIndex(nint buffer, out uint index)
    {
        uint i = 0;
        int hr = ((delegate* unmanaged<nint, uint*, int>)V(buffer)[4])(buffer, &i);
        index = i;
        return hr;
    }

    // IMFMediaEvent
    public static int EventGetType(nint mediaEvent, out uint type)
    {
        uint t = 0;
        int hr = ((delegate* unmanaged<nint, uint*, int>)V(mediaEvent)[33])(mediaEvent, &t);
        type = t;
        return hr;
    }

    public static int EventGetStatus(nint mediaEvent, out int status)
    {
        int s = 0;
        int hr = ((delegate* unmanaged<nint, int*, int>)V(mediaEvent)[35])(mediaEvent, &s);
        status = s;
        return hr;
    }

    // IMFDXGIDeviceManager
    public static int ManagerResetDevice(nint manager, nint device, uint token) =>
        ((delegate* unmanaged<nint, nint, uint, int>)V(manager)[7])(manager, device, token);

    // IDXGIDevice
    public static int DxgiDeviceGetAdapter(nint device, out nint adapter)
    {
        nint a = 0;
        int hr = ((delegate* unmanaged<nint, nint*, int>)V(device)[7])(device, &a);
        adapter = hr >= 0 ? a : 0;
        return hr;
    }

    // IDXGIResource
    public static int DxgiResourceGetSharedHandle(nint resource, out nint handle)
    {
        nint h = 0;
        int hr = ((delegate* unmanaged<nint, nint*, int>)V(resource)[8])(resource, &h);
        handle = hr >= 0 ? h : 0;
        return hr;
    }

    // ID3D10Multithread
    public static void MultithreadSetProtected(nint multithread, bool on) =>
        ((delegate* unmanaged<nint, int, int>)V(multithread)[5])(multithread, on ? 1 : 0);

    // ID3D11Device
    public static int DeviceCreateTexture2D(nint device, in Texture2DDesc desc, out nint texture)
    {
        nint t = 0;
        Texture2DDesc d = desc;
        int hr = ((delegate* unmanaged<nint, Texture2DDesc*, void*, nint*, int>)V(device)[5])(device, &d, null, &t);
        texture = hr >= 0 ? t : 0;
        return hr;
    }

    // ID3D11DeviceContext
    public static int ContextMap(nint context, nint resource, out MappedSubresource mapped)
    {
        MappedSubresource m = default;
        int hr = ((delegate* unmanaged<nint, nint, uint, int, uint, MappedSubresource*, int>)V(context)[14])(context, resource, 0, 1 /* D3D11_MAP_READ */, 0, &m);
        mapped = m;
        return hr;
    }

    public static void ContextUnmap(nint context, nint resource) =>
        ((delegate* unmanaged<nint, nint, uint, void>)V(context)[15])(context, resource, 0);

    public static void ContextCopySubresourceRegion(nint context, nint destination, nint source, uint sourceSubresource, in D3D11Box box)
    {
        D3D11Box b = box;
        ((delegate* unmanaged<nint, nint, uint, uint, uint, uint, nint, uint, D3D11Box*, void>)V(context)[46])(
            context, destination, 0, 0, 0, 0, source, sourceSubresource, &b);
    }

    public static void ContextCopyResource(nint context, nint destination, nint source) =>
        ((delegate* unmanaged<nint, nint, nint, void>)V(context)[47])(context, destination, source);

    public static void ContextUpdateSubresource(nint context, nint destination, D3D11Box* box, void* data, uint rowPitch) =>
        ((delegate* unmanaged<nint, nint, uint, D3D11Box*, void*, uint, uint, void>)V(context)[48])(context, destination, 0, box, data, rowPitch, 0);

    public static void ContextFlush(nint context) => ((delegate* unmanaged<nint, void>)V(context)[111])(context);
}
