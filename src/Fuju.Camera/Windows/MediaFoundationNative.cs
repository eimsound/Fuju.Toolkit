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
    // Signatures from the Windows SDK headers (package Microsoft.Windows.SDK.CPP 10.0.28000.3231); the DLL of each is
    // the one its learn.microsoft.com page names.
    public static delegate* unmanaged<uint, uint, int> MFStartup; // mfapi.h: MFStartup(ULONG Version, DWORD dwFlags), mfplat.dll
    public static delegate* unmanaged<nint*, uint, int> MFCreateAttributes; // mfapi.h: (IMFAttributes**, UINT32), mfplat.dll
    public static delegate* unmanaged<nint*, int> MFCreateMediaType; // mfapi.h: (IMFMediaType**), mfplat.dll
    public static delegate* unmanaged<uint*, nint*, int> MFCreateDXGIDeviceManager; // mfapi.h: (UINT*, IMFDXGIDeviceManager**), mfplat.dll
    public static delegate* unmanaged<nint, nint*, uint*, int> MFEnumDeviceSources; // mfidl.h: (IMFAttributes*, IMFActivate***, UINT32*), mf.dll
    public static delegate* unmanaged<nint, nint*, int> MFCreateDeviceSource; // mfidl.h: (IMFAttributes*, IMFMediaSource**), mf.dll
    public static delegate* unmanaged<nint, nint, nint*, int> MFCreateSourceReaderFromMediaSource; // mfreadwrite.h: (IMFMediaSource*, IMFAttributes*, IMFSourceReader**), mfreadwrite.dll
    // d3d11.h: D3D11CreateDevice(IDXGIAdapter*, D3D_DRIVER_TYPE, HMODULE, UINT Flags, const D3D_FEATURE_LEVEL*, UINT,
    // UINT SDKVersion, ID3D11Device**, D3D_FEATURE_LEVEL*, ID3D11DeviceContext**), d3d11.dll
    public static delegate* unmanaged<nint, int, nint, uint, int*, uint, uint, nint*, int*, nint*, int> D3D11CreateDevice;
    public static delegate* unmanaged<void*, void> CoTaskMemFree; // combaseapi.h: CoTaskMemFree(LPVOID), ole32.dll
    // cfgmgr32.h: CM_Register_Notification(PCM_NOTIFY_FILTER, PVOID, PCM_NOTIFY_CALLBACK, PHCMNOTIFICATION) and
    // PCM_NOTIFY_CALLBACK: DWORD (HCMNOTIFICATION, PVOID, CM_NOTIFY_ACTION, PCM_NOTIFY_EVENT_DATA, DWORD); cfgmgr32.dll
    public static delegate* unmanaged<CmNotifyFilter*, nint, delegate* unmanaged<nint, nint, int, nint, uint, uint>, nint*, uint> CM_Register_Notification;
    public static delegate* unmanaged<char*, DevPropKey*, uint*, byte*, uint*, uint, uint> CM_Get_Device_Interface_PropertyW; // cfgmgr32.h: (LPCWSTR, const DEVPROPKEY*, DEVPROPTYPE*, PBYTE, PULONG, ULONG)
    public static delegate* unmanaged<uint*, char*, uint, uint> CM_Locate_DevNodeW; // cfgmgr32.h: (PDEVINST, DEVINSTID_W, ULONG)
    public static delegate* unmanaged<uint, DevPropKey*, uint*, byte*, uint*, uint, uint> CM_Get_DevNode_PropertyW; // cfgmgr32.h: (DEVINST, const DEVPROPKEY*, DEVPROPTYPE*, PBYTE, PULONG, ULONG)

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

/// <summary>
/// <c>CM_NOTIFY_FILTER</c> for a device interface class (cfgmgr32.h, Windows SDK 10.0.28000, outside the header's
/// 1-byte packing region): four DWORDs, then the union, whose largest member is <c>WCHAR InstanceId[MAX_DEVICE_ID_LEN]</c>
/// (200): 16 + 400 = 416 bytes.
/// </summary>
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

/// <summary><c>DEVPROPKEY</c> (devpropdef.h, Windows SDK 10.0.28000): <c>DEVPROPGUID fmtid; DEVPROPID pid</c> (ULONG).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DevPropKey
{
    public Guid FormatId;
    public uint PropertyId;
}

/// <summary>
/// <c>D3D11_TEXTURE2D_DESC</c> (d3d11.h, Windows SDK 10.0.28000), with its <c>DXGI_SAMPLE_DESC SampleDesc</c>
/// (Count, Quality) written out.
/// </summary>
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

/// <summary><c>D3D11_BOX</c> (d3d11.h, Windows SDK 10.0.28000).</summary>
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

/// <summary><c>D3D11_MAPPED_SUBRESOURCE</c> (d3d11.h, Windows SDK 10.0.28000).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct MappedSubresource
{
    public void* Data;
    public uint RowPitch;
    public uint DepthPitch;
}

/// <summary>
/// The interface and attribute identifiers the backend uses, as the Windows SDK 10.0.28000 headers define them
/// (<c>MIDL_INTERFACE</c>, <c>EXTERN_GUID</c>, <c>DEFINE_GUID</c>, <c>DEFINE_DEVPROPKEY</c>, <c>STATIC_KSCATEGORY_*</c>).
/// </summary>
internal static class Guids
{
    public static readonly Guid IUnknown = new("00000000-0000-0000-c000-000000000046"); // Unknwn.h: IID_IUnknown
    public static readonly Guid IMFSourceReaderCallback = new("deec8d99-fa1d-4d82-84c2-2c8969944867"); // mfreadwrite.h: IID_IMFSourceReaderCallback
    public static readonly Guid IMFSourceReaderEx = new("7b981cf0-560e-4116-9875-b099895f23d7"); // mfreadwrite.h: IID_IMFSourceReaderEx
    public static readonly Guid IMFDXGIBuffer = new("e7174cfa-1c9e-48b1-8866-626226bfc258"); // mfobjects.h: IID_IMFDXGIBuffer
    public static readonly Guid IMF2DBuffer = new("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb"); // mfobjects.h: IID_IMF2DBuffer
    public static readonly Guid ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // d3d11.h: IID_ID3D11Texture2D
    public static readonly Guid IDXGIResource = new("035f3ab4-482e-4e50-b41f-8a7f8bd8960b"); // dxgi.h: IID_IDXGIResource
    public static readonly Guid IDXGIKeyedMutex = new("9d8e1289-d7b3-465f-8126-250e349af85d"); // dxgi.h: IID_IDXGIKeyedMutex
    public static readonly Guid IDXGIDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); // dxgi.h: IID_IDXGIDevice
    public static readonly Guid ID3D10Multithread = new("9b7e4e00-342c-4106-a19f-4f2704f689f0"); // d3d10.h: IID_ID3D10Multithread

    public static readonly Guid SourceType = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3"); // mfidl.h: MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE
    public static readonly Guid SourceTypeVideoCapture = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f"); // mfidl.h: MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID
    public static readonly Guid FriendlyName = new("60d0e559-52f8-4fa2-bbce-acdb34a8ec01"); // mfidl.h: MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME
    public static readonly Guid SymbolicLink = new("58f0aad8-22bf-4f8a-bb3d-d2c4978c6e2f"); // mfidl.h: MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK
    public static readonly Guid AsyncCallback = new("1e3dbeac-bb43-4c35-b507-cd644464c965"); // mfreadwrite.h: MF_SOURCE_READER_ASYNC_CALLBACK
    public static readonly Guid D3DManager = new("ec822da2-e1e9-4b29-a0d8-563c719f5269"); // mfreadwrite.h: MF_SOURCE_READER_D3D_MANAGER
    public static readonly Guid HardwareTransforms = new("a634a91c-822b-41b9-a494-4de4643612b0"); // mfreadwrite.h: MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS
    public static readonly Guid YuvMatrix = new("3e23d450-2c75-4d25-a00e-b91670d12327"); // mfapi.h: MF_MT_YUV_MATRIX
    public static readonly Guid VideoNominalRange = new("c21b8ee5-b956-4071-8daf-325edf5cab11"); // mfapi.h: MF_MT_VIDEO_NOMINAL_RANGE
    public static readonly Guid AdvancedVideoProcessing = new("0f81da2c-b537-4672-a8b2-a681b17307a3"); // mfreadwrite.h: MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING

    public static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"); // mfapi.h: MF_MT_MAJOR_TYPE
    public static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"); // mfapi.h: MF_MT_SUBTYPE
    public static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"); // mfapi.h: MF_MT_FRAME_SIZE
    public static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"); // mfapi.h: MF_MT_FRAME_RATE
    public static readonly Guid FrameRateMin = new("d2e7558c-dc1f-403f-9a72-d28bb1eb3b5e"); // mfapi.h: MF_MT_FRAME_RATE_RANGE_MIN
    public static readonly Guid FrameRateMax = new("e3371d41-b4cf-4a05-bd4e-20b88bb2c4d6"); // mfapi.h: MF_MT_FRAME_RATE_RANGE_MAX
    public static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"); // mfapi.h: MF_MT_DEFAULT_STRIDE
    public static readonly Guid MediaTypeVideo = new("73646976-0000-0010-8000-00aa00389b71"); // mfapi.h: MFMediaType_Video

    public static readonly Guid VideoCameraInterface = new("e5323777-f976-4f5b-9b55-b94699c46e44"); // ks.h: KSCATEGORY_VIDEO_CAMERA
    public static readonly Guid CaptureInterface = new("65e8773d-8f56-11d0-a3b9-00a0c9223196"); // ks.h: KSCATEGORY_CAPTURE
    public static readonly Guid InstanceIdKey = new("78c34fc8-104a-4aca-9ea4-524d52996e57"); // devpkey.h: DEVPKEY_Device_InstanceId, 256
    public static readonly Guid PhysicalLocationKey = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"); // devpkey.h: DEVPKEY_Device_PhysicalDeviceLocation, 9

    /// <summary>A video subtype: a four-character code (or a D3DFORMAT) in the base video GUID (mfapi.h: DEFINE_MEDIATYPE_GUID).</summary>
    public static Guid Video(uint code) => new(code, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);

    public const uint Nv12 = 0x3231564e; // mfapi.h: MFVideoFormat_NV12 = FCC('NV12')
    public const uint Yuy2 = 0x32595559; // mfapi.h: MFVideoFormat_YUY2 = FCC('YUY2')
    public const uint Mjpg = 0x47504a4d; // mfapi.h: MFVideoFormat_MJPG = FCC('MJPG')
    public const uint Rgb32 = 22; // mfapi.h: MFVideoFormat_RGB32 = D3DFMT_X8R8G8B8 (d3d9types.h: 22)
    public const uint Argb32 = 21; // mfapi.h: MFVideoFormat_ARGB32 = D3DFMT_A8R8G8B8 (d3d9types.h: 21)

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
/// The place of each method called in its interface's vtable, inherited methods first: the method's index in the C
/// vtable struct (<c>I...Vtbl</c>) of the Windows SDK 10.0.28000 header named on each group.
/// </summary>
internal static class Slots
{
    // Unknwn.h: IUnknownVtbl
    public const int QueryInterface = 0;
    public const int AddRef = 1;
    public const int Release = 2;

    // mfobjects.h: IMFAttributesVtbl (IMFActivate, IMFMediaType, IMFSample and IMFMediaEvent begin with it)
    public const int AttributesGetUInt32 = 7;
    public const int AttributesGetUInt64 = 8;
    public const int AttributesGetGuid = 10;
    public const int AttributesGetAllocatedString = 13;
    public const int AttributesSetUInt32 = 21;
    public const int AttributesSetUInt64 = 22;
    public const int AttributesSetGuid = 24;
    public const int AttributesSetString = 25;
    public const int AttributesSetUnknown = 27;

    // mfobjects.h: IMFSampleVtbl, IMFMediaEventVtbl, IMFMediaBufferVtbl, IMF2DBufferVtbl, IMFDXGIBufferVtbl, IMFDXGIDeviceManagerVtbl
    public const int SampleGetBufferByIndex = 40;
    public const int MediaEventGetType = 33;
    public const int MediaEventGetStatus = 35;
    public const int MediaBufferLock = 3;
    public const int MediaBufferUnlock = 4;
    public const int Buffer2DLock2D = 3;
    public const int Buffer2DUnlock2D = 4;
    public const int DxgiBufferGetResource = 3;
    public const int DxgiBufferGetSubresourceIndex = 4;
    public const int DeviceManagerResetDevice = 7;

    // mfidl.h: IMFMediaSourceVtbl
    public const int MediaSourceShutdown = 12;

    // mfreadwrite.h: IMFSourceReaderVtbl, IMFSourceReaderExVtbl, IMFSourceReaderCallbackVtbl
    public const int ReaderGetNativeMediaType = 5;
    public const int ReaderGetCurrentMediaType = 6;
    public const int ReaderSetCurrentMediaType = 7;
    public const int ReaderReadSample = 9;
    public const int ReaderExSetNativeMediaType = 13;
    public const int CallbackOnReadSample = 3;
    public const int CallbackOnFlush = 4;
    public const int CallbackOnEvent = 5;
    public const int CallbackCount = 6;

    // dxgi.h: IDXGIDeviceVtbl, IDXGIResourceVtbl
    public const int DxgiDeviceGetAdapter = 7;
    public const int DxgiResourceGetSharedHandle = 8;

    // dxgi.h: IDXGIKeyedMutexVtbl
    public const int KeyedMutexAcquireSync = 8;
    public const int KeyedMutexReleaseSync = 9;

    // d3d11.h: ID3D11Texture2DVtbl
    public const int Texture2DGetDesc = 10;

    // d3d10.h: ID3D10MultithreadVtbl
    public const int MultithreadSetMultithreadProtected = 5;

    // d3d11.h: ID3D11DeviceVtbl, ID3D11DeviceContextVtbl
    public const int DeviceCreateTexture2D = 5;
    public const int ContextMap = 14;
    public const int ContextUnmap = 15;
    public const int ContextCopySubresourceRegion = 46;
    public const int ContextCopyResource = 47;
    public const int ContextUpdateSubresource = 48;
    public const int ContextFlush = 111;
}

/// <summary>The numeric constants of the Windows SDK the backend uses, each with the header that defines it (Windows SDK 10.0.28000).</summary>
internal static class WinConstants
{
    public const uint MfVersion = 0x00020070; // mfapi.h: MF_VERSION = MF_SDK_VERSION (0x0002) << 16 | MF_API_VERSION (0x0070)
    public const uint MfStartupLite = 0x1; // mfapi.h: MFSTARTUP_LITE = MFSTARTUP_NOSOCKET

    public const uint SourceReaderFirstVideoStream = 0xfffffffc; // mfreadwrite.h: MF_SOURCE_READER_FIRST_VIDEO_STREAM
    public const uint SourceReaderFlagError = 0x1; // mfreadwrite.h: MF_SOURCE_READERF_ERROR
    public const uint SourceReaderFlagEndOfStream = 0x2; // mfreadwrite.h: MF_SOURCE_READERF_ENDOFSTREAM
    public const uint EventVideoCaptureDeviceRemoved = 800; // mfobjects.h: MEVideoCaptureDeviceRemoved
    public const uint EventVideoCaptureDevicePreempted = 801; // mfobjects.h: MEVideoCaptureDevicePreempted

    public const int ENoInterface = unchecked((int)0x80004002); // winerror.h: E_NOINTERFACE
    public const int EAccessDenied = unchecked((int)0x80070005); // winerror.h: E_ACCESSDENIED
    public const int ErrorSharingViolation = unchecked((int)0x80070020); // winerror.h: HRESULT_FROM_WIN32(ERROR_SHARING_VIOLATION = 32)
    public const int ErrorDeviceNotConnected = unchecked((int)0x8007048f); // winerror.h: HRESULT_FROM_WIN32(ERROR_DEVICE_NOT_CONNECTED = 1167)
    public const int ErrorNotFound = unchecked((int)0x80070490); // winerror.h: HRESULT_FROM_WIN32(ERROR_NOT_FOUND = 1168)
    public const int MfEInvalidMediaType = unchecked((int)0xc00d36b4); // Mferror.h: MF_E_INVALIDMEDIATYPE
    public const int MfEHwMftFailedStartStreaming = unchecked((int)0xc00d3704); // Mferror.h: MF_E_HW_MFT_FAILED_START_STREAMING
    public const int MfEVideoRecordingDeviceInvalidated = unchecked((int)0xc00d3ea2); // Mferror.h: MF_E_VIDEO_RECORDING_DEVICE_INVALIDATED
    public const int MfEVideoRecordingDevicePreempted = unchecked((int)0xc00d3ea3); // Mferror.h: MF_E_VIDEO_RECORDING_DEVICE_PREEMPTED

    public const int D3DDriverTypeUnknown = 0; // d3dcommon.h: D3D_DRIVER_TYPE_UNKNOWN
    public const int D3DDriverTypeHardware = 1; // d3dcommon.h: D3D_DRIVER_TYPE_HARDWARE
    public const int D3DFeatureLevel11_0 = 0xb000; // d3dcommon.h: D3D_FEATURE_LEVEL_11_0
    public const int D3DFeatureLevel11_1 = 0xb100; // d3dcommon.h: D3D_FEATURE_LEVEL_11_1
    public const uint D3D11SdkVersion = 7; // d3d11.h: D3D11_SDK_VERSION
    public const uint D3D11CreateDeviceBgraSupport = 0x20; // d3d11.h: D3D11_CREATE_DEVICE_BGRA_SUPPORT
    public const uint D3D11CreateDeviceVideoSupport = 0x800; // d3d11.h: D3D11_CREATE_DEVICE_VIDEO_SUPPORT
    public const uint D3D11UsageDefault = 0; // d3d11.h: D3D11_USAGE_DEFAULT
    public const uint D3D11UsageStaging = 3; // d3d11.h: D3D11_USAGE_STAGING
    public const uint D3D11BindShaderResource = 0x8; // d3d11.h: D3D11_BIND_SHADER_RESOURCE
    public const uint D3D11BindRenderTarget = 0x20; // d3d11.h: D3D11_BIND_RENDER_TARGET
    public const uint D3D11CpuAccessRead = 0x20000; // d3d11.h: D3D11_CPU_ACCESS_READ
    public const uint D3D11ResourceMiscShared = 0x2; // d3d11.h: D3D11_RESOURCE_MISC_SHARED
    public const uint D3D11ResourceMiscSharedKeyedMutex = 0x100; // d3d11.h: D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX
    public const uint DxgiFormatNv12 = 103; // dxgiformat.h: DXGI_FORMAT_NV12
    public const uint MfVideoTransferMatrixBt709 = 1; // mfobjects.h: MFVideoTransferMatrix_BT709
    public const uint MfVideoTransferMatrixBt601 = 2; // mfobjects.h: MFVideoTransferMatrix_BT601
    public const uint MfVideoTransferMatrixBt2020_10 = 4; // mfobjects.h: MFVideoTransferMatrix_BT2020_10
    public const uint MfVideoTransferMatrixBt2020_12 = 5; // mfobjects.h: MFVideoTransferMatrix_BT2020_12
    public const uint MfNominalRangeNormal = 1; // mfobjects.h: MFNominalRange_Normal (0_255)
    public const int D3D11MapRead = 1; // d3d11.h: D3D11_MAP_READ
    public const uint DxgiFormatB8G8R8A8Unorm = 87; // dxgiformat.h: DXGI_FORMAT_B8G8R8A8_UNORM

    public const int CmNotifyFilterTypeDeviceInterface = 0; // cfgmgr32.h: CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE
    public const int CmNotifyActionDeviceInterfaceArrival = 0; // cfgmgr32.h: CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL
    public const int CmNotifyActionDeviceInterfaceRemoval = 1; // cfgmgr32.h: CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL
    public const uint DevPKeyDeviceInstanceIdPid = 256; // devpkey.h: DEVPKEY_Device_InstanceId
    public const uint DevPKeyDevicePhysicalDeviceLocationPid = 9; // devpkey.h: DEVPKEY_Device_PhysicalDeviceLocation

    // The _PLD buffer's panel field: bits 67 to 69 (ACPICA include/acpi/acbuffer.h: ACPI_PLD_GET_PANEL on the third
    // dword, "Offset 64+3=67, Len 3"; ACPI_PLD_PANEL_FRONT 4, ACPI_PLD_PANEL_BACK 5).
    public const int PldPanelByte = 8;
    public const int PldPanelShift = 3;
    public const int PldPanelFront = 4;
    public const int PldPanelBack = 5;
}

/// <summary>
/// COM calls through the vtable, one helper per method used, named by interface and method. Every pointer is an
/// interface pointer; every index is a <see cref="Slots"/> constant. Parameter types follow the method's declaration
/// in its header's C vtable struct (Windows SDK 10.0.28000).
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class Com
{
    private static void** V(nint obj) => *(void***)obj;

    public static void Release(nint obj)
    {
        if (obj != 0)
            ((delegate* unmanaged<nint, uint>)V(obj)[Slots.Release])(obj);
    }

    public static int QueryInterface(nint obj, Guid iid, out nint result)
    {
        nint found = 0;
        int hr = ((delegate* unmanaged<nint, Guid*, nint*, int>)V(obj)[Slots.QueryInterface])(obj, &iid, &found);
        result = hr >= 0 ? found : 0;
        return hr;
    }

    // IMFAttributes (IMFActivate, IMFMediaType, IMFSample and IMFMediaEvent derive from it).
    public static int GetUInt32(nint attributes, Guid key, out uint value)
    {
        uint v = 0;
        int hr = ((delegate* unmanaged<nint, Guid*, uint*, int>)V(attributes)[Slots.AttributesGetUInt32])(attributes, &key, &v);
        value = v;
        return hr;
    }

    public static int GetUInt64(nint attributes, Guid key, out ulong value)
    {
        ulong v = 0;
        int hr = ((delegate* unmanaged<nint, Guid*, ulong*, int>)V(attributes)[Slots.AttributesGetUInt64])(attributes, &key, &v);
        value = v;
        return hr;
    }

    public static int GetGuid(nint attributes, Guid key, out Guid value)
    {
        Guid v = default;
        int hr = ((delegate* unmanaged<nint, Guid*, Guid*, int>)V(attributes)[Slots.AttributesGetGuid])(attributes, &key, &v);
        value = v;
        return hr;
    }

    public static string GetString(nint attributes, Guid key)
    {
        char* text = null;
        uint length = 0;
        if (((delegate* unmanaged<nint, Guid*, char**, uint*, int>)V(attributes)[Slots.AttributesGetAllocatedString])(attributes, &key, &text, &length) < 0 || text == null)
            return "";
        string result = new(text, 0, (int)length);
        Native.CoTaskMemFree(text);
        return result;
    }

    public static int SetUInt32(nint attributes, Guid key, uint value) =>
        ((delegate* unmanaged<nint, Guid*, uint, int>)V(attributes)[Slots.AttributesSetUInt32])(attributes, &key, value);

    public static int SetUInt64(nint attributes, Guid key, ulong value) =>
        ((delegate* unmanaged<nint, Guid*, ulong, int>)V(attributes)[Slots.AttributesSetUInt64])(attributes, &key, value);

    public static int SetGuid(nint attributes, Guid key, Guid value) =>
        ((delegate* unmanaged<nint, Guid*, Guid*, int>)V(attributes)[Slots.AttributesSetGuid])(attributes, &key, &value);

    public static int SetString(nint attributes, Guid key, string value)
    {
        fixed (char* text = value)
            return ((delegate* unmanaged<nint, Guid*, char*, int>)V(attributes)[Slots.AttributesSetString])(attributes, &key, text);
    }

    public static int SetUnknown(nint attributes, Guid key, nint value) =>
        ((delegate* unmanaged<nint, Guid*, nint, int>)V(attributes)[Slots.AttributesSetUnknown])(attributes, &key, value);

    // IMFMediaSource
    public static int MediaSourceShutdown(nint source) => ((delegate* unmanaged<nint, int>)V(source)[Slots.MediaSourceShutdown])(source);

    // IMFSourceReader
    public static int ReaderGetNativeMediaType(nint reader, uint stream, uint index, out nint type)
    {
        nint t = 0;
        int hr = ((delegate* unmanaged<nint, uint, uint, nint*, int>)V(reader)[Slots.ReaderGetNativeMediaType])(reader, stream, index, &t);
        type = hr >= 0 ? t : 0;
        return hr;
    }

    public static int ReaderGetCurrentMediaType(nint reader, uint stream, out nint type)
    {
        nint t = 0;
        int hr = ((delegate* unmanaged<nint, uint, nint*, int>)V(reader)[Slots.ReaderGetCurrentMediaType])(reader, stream, &t);
        type = hr >= 0 ? t : 0;
        return hr;
    }

    public static int ReaderSetCurrentMediaType(nint reader, uint stream, nint type) =>
        ((delegate* unmanaged<nint, uint, uint*, nint, int>)V(reader)[Slots.ReaderSetCurrentMediaType])(reader, stream, null, type);

    /// <summary>Asks for the next sample; in asynchronous mode the callback receives it.</summary>
    public static int ReaderReadSampleAsync(nint reader, uint stream) =>
        ((delegate* unmanaged<nint, uint, uint, uint*, uint*, long*, nint*, int>)V(reader)[Slots.ReaderReadSample])(reader, stream, 0, null, null, null, null);

    // IMFSourceReaderEx
    public static int ReaderSetNativeMediaType(nint readerEx, uint stream, nint type)
    {
        uint flags = 0;
        return ((delegate* unmanaged<nint, uint, nint, uint*, int>)V(readerEx)[Slots.ReaderExSetNativeMediaType])(readerEx, stream, type, &flags);
    }

    // IMFSample
    public static int SampleGetBufferByIndex(nint sample, uint index, out nint buffer)
    {
        nint b = 0;
        int hr = ((delegate* unmanaged<nint, uint, nint*, int>)V(sample)[Slots.SampleGetBufferByIndex])(sample, index, &b);
        buffer = hr >= 0 ? b : 0;
        return hr;
    }

    // IMFMediaBuffer
    public static int BufferLock(nint buffer, out byte* data)
    {
        byte* d = null;
        int hr = ((delegate* unmanaged<nint, byte**, uint*, uint*, int>)V(buffer)[Slots.MediaBufferLock])(buffer, &d, null, null);
        data = d;
        return hr;
    }

    public static int BufferUnlock(nint buffer) => ((delegate* unmanaged<nint, int>)V(buffer)[Slots.MediaBufferUnlock])(buffer);

    // IMF2DBuffer
    public static int Buffer2DLock(nint buffer, out byte* scanline0, out int pitch)
    {
        byte* s = null;
        int p = 0;
        int hr = ((delegate* unmanaged<nint, byte**, int*, int>)V(buffer)[Slots.Buffer2DLock2D])(buffer, &s, &p);
        scanline0 = s;
        pitch = p;
        return hr;
    }

    public static int Buffer2DUnlock(nint buffer) => ((delegate* unmanaged<nint, int>)V(buffer)[Slots.Buffer2DUnlock2D])(buffer);

    // IMFDXGIBuffer
    public static int DxgiBufferGetResource(nint buffer, Guid iid, out nint resource)
    {
        nint r = 0;
        int hr = ((delegate* unmanaged<nint, Guid*, nint*, int>)V(buffer)[Slots.DxgiBufferGetResource])(buffer, &iid, &r);
        resource = hr >= 0 ? r : 0;
        return hr;
    }

    public static int DxgiBufferGetSubresourceIndex(nint buffer, out uint index)
    {
        uint i = 0;
        int hr = ((delegate* unmanaged<nint, uint*, int>)V(buffer)[Slots.DxgiBufferGetSubresourceIndex])(buffer, &i);
        index = i;
        return hr;
    }

    // IMFMediaEvent
    public static int EventGetType(nint mediaEvent, out uint type)
    {
        uint t = 0;
        int hr = ((delegate* unmanaged<nint, uint*, int>)V(mediaEvent)[Slots.MediaEventGetType])(mediaEvent, &t);
        type = t;
        return hr;
    }

    public static int EventGetStatus(nint mediaEvent, out int status)
    {
        int s = 0;
        int hr = ((delegate* unmanaged<nint, int*, int>)V(mediaEvent)[Slots.MediaEventGetStatus])(mediaEvent, &s);
        status = s;
        return hr;
    }

    // IMFDXGIDeviceManager
    public static int ManagerResetDevice(nint manager, nint device, uint token) =>
        ((delegate* unmanaged<nint, nint, uint, int>)V(manager)[Slots.DeviceManagerResetDevice])(manager, device, token);

    // IDXGIDevice
    public static int DxgiDeviceGetAdapter(nint device, out nint adapter)
    {
        nint a = 0;
        int hr = ((delegate* unmanaged<nint, nint*, int>)V(device)[Slots.DxgiDeviceGetAdapter])(device, &a);
        adapter = hr >= 0 ? a : 0;
        return hr;
    }

    // IDXGIResource
    public static int DxgiResourceGetSharedHandle(nint resource, out nint handle)
    {
        nint h = 0;
        int hr = ((delegate* unmanaged<nint, nint*, int>)V(resource)[Slots.DxgiResourceGetSharedHandle])(resource, &h);
        handle = hr >= 0 ? h : 0;
        return hr;
    }

    // IDXGIKeyedMutex: HRESULT AcquireSync(UINT64 Key, DWORD dwMilliseconds), HRESULT ReleaseSync(UINT64 Key) (dxgi.h).
    // S_OK is the only success that means the mutex is held: WAIT_TIMEOUT (258) and DXGI_ERROR_WAS_STILL_DRAWING are
    // success codes too (a timeout is not an error).
    public static int KeyedMutexAcquireSync(nint mutex, ulong key, uint milliseconds) =>
        ((delegate* unmanaged<nint, ulong, uint, int>)V(mutex)[Slots.KeyedMutexAcquireSync])(mutex, key, milliseconds);

    public static int KeyedMutexReleaseSync(nint mutex, ulong key) =>
        ((delegate* unmanaged<nint, ulong, int>)V(mutex)[Slots.KeyedMutexReleaseSync])(mutex, key);

    // ID3D11Texture2D: void GetDesc(D3D11_TEXTURE2D_DESC *) (d3d11.h).
    public static Texture2DDesc Texture2DGetDesc(nint texture)
    {
        Texture2DDesc desc = default;
        ((delegate* unmanaged<nint, Texture2DDesc*, void>)V(texture)[Slots.Texture2DGetDesc])(texture, &desc);
        return desc;
    }

    public static void AddRef(nint obj)
    {
        if (obj != 0)
            ((delegate* unmanaged<nint, uint>)V(obj)[Slots.AddRef])(obj);
    }

    // ID3D10Multithread
    public static void MultithreadSetProtected(nint multithread, bool on) =>
        ((delegate* unmanaged<nint, int, int>)V(multithread)[Slots.MultithreadSetMultithreadProtected])(multithread, on ? 1 : 0);

    // ID3D11Device
    public static int DeviceCreateTexture2D(nint device, in Texture2DDesc desc, out nint texture)
    {
        nint t = 0;
        Texture2DDesc d = desc;
        int hr = ((delegate* unmanaged<nint, Texture2DDesc*, void*, nint*, int>)V(device)[Slots.DeviceCreateTexture2D])(device, &d, null, &t);
        texture = hr >= 0 ? t : 0;
        return hr;
    }

    // ID3D11DeviceContext
    public static int ContextMap(nint context, nint resource, out MappedSubresource mapped)
    {
        MappedSubresource m = default;
        int hr = ((delegate* unmanaged<nint, nint, uint, int, uint, MappedSubresource*, int>)V(context)[Slots.ContextMap])(context, resource, 0, WinConstants.D3D11MapRead, 0, &m);
        mapped = m;
        return hr;
    }

    public static void ContextUnmap(nint context, nint resource) =>
        ((delegate* unmanaged<nint, nint, uint, void>)V(context)[Slots.ContextUnmap])(context, resource, 0);

    public static void ContextCopySubresourceRegion(nint context, nint destination, nint source, uint sourceSubresource, in D3D11Box box)
    {
        D3D11Box b = box;
        ((delegate* unmanaged<nint, nint, uint, uint, uint, uint, nint, uint, D3D11Box*, void>)V(context)[Slots.ContextCopySubresourceRegion])(
            context, destination, 0, 0, 0, 0, source, sourceSubresource, &b);
    }

    public static void ContextCopyResource(nint context, nint destination, nint source) =>
        ((delegate* unmanaged<nint, nint, nint, void>)V(context)[Slots.ContextCopyResource])(context, destination, source);

    public static void ContextUpdateSubresource(nint context, nint destination, D3D11Box* box, void* data, uint rowPitch) =>
        ((delegate* unmanaged<nint, nint, uint, D3D11Box*, void*, uint, uint, void>)V(context)[Slots.ContextUpdateSubresource])(context, destination, 0, box, data, rowPitch, 0);

    public static void ContextFlush(nint context) => ((delegate* unmanaged<nint, void>)V(context)[Slots.ContextFlush])(context);
}
