using Fuju.Graphics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fuju.Camera.Windows;

namespace Fuju.Camera.Tests;

/// <summary>
/// The Media Foundation, Direct3D 11 and configuration manager interop of the Windows backend, checked against the
/// Windows SDK headers of Microsoft.Windows.SDK.CPP 10.0.28000.3231. The C vtables below list the methods in
/// declaration order, including inherited methods, to compute the slots used by the backend.
/// </summary>
[TestClass]
public sealed class WindowsInteropTests
{
    // Unknwn.h: IUnknownVtbl
    private static readonly string[] IUnknownVtbl =
    [
        "QueryInterface", "AddRef", "Release"
    ];

    // mfobjects.h: IMFAttributesVtbl
    private static readonly string[] IMFAttributesVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetItem", "GetItemType", "CompareItem", "Compare", "GetUINT32",
        "GetUINT64", "GetDouble", "GetGUID", "GetStringLength", "GetString", "GetAllocatedString", "GetBlobSize",
        "GetBlob", "GetAllocatedBlob", "GetUnknown", "SetItem", "DeleteItem", "DeleteAllItems", "SetUINT32",
        "SetUINT64", "SetDouble", "SetGUID", "SetString", "SetBlob", "SetUnknown", "LockStore", "UnlockStore",
        "GetCount", "GetItemByIndex", "CopyAllItems"
    ];

    // mfobjects.h: IMFSampleVtbl and IMFMediaEventVtbl
    private static readonly string[] IMFSampleVtbl =
    [
        .. IMFAttributesVtbl, "GetSampleFlags", "SetSampleFlags", "GetSampleTime", "SetSampleTime",
        "GetSampleDuration", "SetSampleDuration", "GetBufferCount", "GetBufferByIndex"
    ];

    private static readonly string[] IMFMediaEventVtbl =
    [
        .. IMFAttributesVtbl, "GetType", "GetExtendedType", "GetStatus"
    ];

    // mfobjects.h: IMFMediaBufferVtbl
    private static readonly string[] IMFMediaBufferVtbl =
    [
        "QueryInterface", "AddRef", "Release", "Lock", "Unlock", "GetCurrentLength", "SetCurrentLength",
        "GetMaxLength"
    ];

    // mfobjects.h: IMF2DBufferVtbl
    private static readonly string[] IMF2DBufferVtbl =
    [
        "QueryInterface", "AddRef", "Release", "Lock2D", "Unlock2D", "GetScanline0AndPitch", "IsContiguousFormat",
        "GetContiguousLength", "ContiguousCopyTo", "ContiguousCopyFrom"
    ];

    // mfobjects.h: IMFDXGIBufferVtbl
    private static readonly string[] IMFDXGIBufferVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetResource", "GetSubresourceIndex", "GetUnknown", "SetUnknown"
    ];

    // mfobjects.h: IMFDXGIDeviceManagerVtbl
    private static readonly string[] IMFDXGIDeviceManagerVtbl =
    [
        "QueryInterface", "AddRef", "Release", "CloseDeviceHandle", "GetVideoService", "LockDevice",
        "OpenDeviceHandle", "ResetDevice", "TestDevice", "UnlockDevice"
    ];

    // mfidl.h: IMFMediaSourceVtbl
    private static readonly string[] IMFMediaSourceVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetEvent", "BeginGetEvent", "EndGetEvent", "QueueEvent",
        "GetCharacteristics", "CreatePresentationDescriptor", "Start", "Stop", "Pause", "Shutdown"
    ];

    // mfreadwrite.h: IMFSourceReaderVtbl
    private static readonly string[] IMFSourceReaderVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetStreamSelection", "SetStreamSelection", "GetNativeMediaType",
        "GetCurrentMediaType", "SetCurrentMediaType", "SetCurrentPosition", "ReadSample", "Flush",
        "GetServiceForStream", "GetPresentationAttribute"
    ];

    // mfreadwrite.h: IMFSourceReaderExVtbl
    private static readonly string[] IMFSourceReaderExVtbl = [.. IMFSourceReaderVtbl, "SetNativeMediaType"];

    // mfreadwrite.h: IMFSourceReaderCallbackVtbl
    private static readonly string[] IMFSourceReaderCallbackVtbl =
    [
        "QueryInterface", "AddRef", "Release", "OnReadSample", "OnFlush", "OnEvent"
    ];

    // dxgi.h: IDXGIDeviceVtbl
    private static readonly string[] IDXGIDeviceVtbl =
    [
        "QueryInterface", "AddRef", "Release", "SetPrivateData", "SetPrivateDataInterface", "GetPrivateData",
        "GetParent", "GetAdapter", "CreateSurface", "QueryResourceResidency", "SetGPUThreadPriority",
        "GetGPUThreadPriority"
    ];

    // dxgi.h: IDXGIResourceVtbl
    private static readonly string[] IDXGIResourceVtbl =
    [
        "QueryInterface", "AddRef", "Release", "SetPrivateData", "SetPrivateDataInterface", "GetPrivateData",
        "GetParent", "GetDevice", "GetSharedHandle", "GetUsage", "SetEvictionPriority", "GetEvictionPriority"
    ];

    // dxgi.h: IDXGIKeyedMutexVtbl
    private static readonly string[] IDXGIKeyedMutexVtbl =
    [
        "QueryInterface", "AddRef", "Release", "SetPrivateData", "SetPrivateDataInterface", "GetPrivateData",
        "GetParent", "GetDevice", "AcquireSync", "ReleaseSync"
    ];

    // d3d11.h: ID3D11Texture2DVtbl
    private static readonly string[] ID3D11Texture2DVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetDevice", "GetPrivateData", "SetPrivateData",
        "SetPrivateDataInterface", "GetType", "SetEvictionPriority", "GetEvictionPriority", "GetDesc"
    ];

    // d3d10.h: ID3D10MultithreadVtbl
    private static readonly string[] ID3D10MultithreadVtbl =
    [
        "QueryInterface", "AddRef", "Release", "Enter", "Leave", "SetMultithreadProtected",
        "GetMultithreadProtected"
    ];

    // d3d11.h: ID3D11DeviceVtbl
    private static readonly string[] ID3D11DeviceVtbl =
    [
        "QueryInterface", "AddRef", "Release", "CreateBuffer", "CreateTexture1D", "CreateTexture2D",
        "CreateTexture3D", "CreateShaderResourceView", "CreateUnorderedAccessView", "CreateRenderTargetView",
        "CreateDepthStencilView", "CreateInputLayout", "CreateVertexShader", "CreateGeometryShader",
        "CreateGeometryShaderWithStreamOutput", "CreatePixelShader", "CreateHullShader", "CreateDomainShader",
        "CreateComputeShader", "CreateClassLinkage", "CreateBlendState", "CreateDepthStencilState",
        "CreateRasterizerState", "CreateSamplerState", "CreateQuery", "CreatePredicate", "CreateCounter",
        "CreateDeferredContext", "OpenSharedResource", "CheckFormatSupport", "CheckMultisampleQualityLevels",
        "CheckCounterInfo", "CheckCounter", "CheckFeatureSupport", "GetPrivateData", "SetPrivateData",
        "SetPrivateDataInterface", "GetFeatureLevel", "GetCreationFlags", "GetDeviceRemovedReason",
        "GetImmediateContext", "SetExceptionMode", "GetExceptionMode"
    ];

    // d3d11.h: ID3D11DeviceContextVtbl
    private static readonly string[] ID3D11DeviceContextVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetDevice", "GetPrivateData", "SetPrivateData",
        "SetPrivateDataInterface", "VSSetConstantBuffers", "PSSetShaderResources", "PSSetShader", "PSSetSamplers",
        "VSSetShader", "DrawIndexed", "Draw", "Map", "Unmap", "PSSetConstantBuffers", "IASetInputLayout",
        "IASetVertexBuffers", "IASetIndexBuffer", "DrawIndexedInstanced", "DrawInstanced", "GSSetConstantBuffers",
        "GSSetShader", "IASetPrimitiveTopology", "VSSetShaderResources", "VSSetSamplers", "Begin", "End", "GetData",
        "SetPredication", "GSSetShaderResources", "GSSetSamplers", "OMSetRenderTargets",
        "OMSetRenderTargetsAndUnorderedAccessViews", "OMSetBlendState", "OMSetDepthStencilState", "SOSetTargets",
        "DrawAuto", "DrawIndexedInstancedIndirect", "DrawInstancedIndirect", "Dispatch", "DispatchIndirect",
        "RSSetState", "RSSetViewports", "RSSetScissorRects", "CopySubresourceRegion", "CopyResource",
        "UpdateSubresource", "CopyStructureCount", "ClearRenderTargetView", "ClearUnorderedAccessViewUint",
        "ClearUnorderedAccessViewFloat", "ClearDepthStencilView", "GenerateMips", "SetResourceMinLOD",
        "GetResourceMinLOD", "ResolveSubresource", "ExecuteCommandList", "HSSetShaderResources", "HSSetShader",
        "HSSetSamplers", "HSSetConstantBuffers", "DSSetShaderResources", "DSSetShader", "DSSetSamplers",
        "DSSetConstantBuffers", "CSSetShaderResources", "CSSetUnorderedAccessViews", "CSSetShader", "CSSetSamplers",
        "CSSetConstantBuffers", "VSGetConstantBuffers", "PSGetShaderResources", "PSGetShader", "PSGetSamplers",
        "VSGetShader", "PSGetConstantBuffers", "IAGetInputLayout", "IAGetVertexBuffers", "IAGetIndexBuffer",
        "GSGetConstantBuffers", "GSGetShader", "IAGetPrimitiveTopology", "VSGetShaderResources", "VSGetSamplers",
        "GetPredication", "GSGetShaderResources", "GSGetSamplers", "OMGetRenderTargets",
        "OMGetRenderTargetsAndUnorderedAccessViews", "OMGetBlendState", "OMGetDepthStencilState", "SOGetTargets",
        "RSGetState", "RSGetViewports", "RSGetScissorRects", "HSGetShaderResources", "HSGetShader", "HSGetSamplers",
        "HSGetConstantBuffers", "DSGetShaderResources", "DSGetShader", "DSGetSamplers", "DSGetConstantBuffers",
        "CSGetShaderResources", "CSGetUnorderedAccessViews", "CSGetShader", "CSGetSamplers", "CSGetConstantBuffers",
        "ClearState", "Flush", "GetType", "GetContextFlags", "FinishCommandList"
    ];

    /// <summary>A value of ours against the header's; the message names ours.</summary>
    private static void Same(long header, long ours, [CallerArgumentExpression(nameof(ours))] string? what = null) =>
        Assert.AreEqual(header, ours, what);

    private static int Slot(string[] vtable, string method) => Array.IndexOf(vtable, method);

    [TestMethod]
    public void VtableSlotsAreTheMethodsPlacesInTheHeaders()
    {
        Same(Slot(IUnknownVtbl, "QueryInterface"), Slots.QueryInterface);
        Same(Slot(IUnknownVtbl, "AddRef"), Slots.AddRef);
        Same(Slot(IUnknownVtbl, "Release"), Slots.Release);

        Same(Slot(IMFAttributesVtbl, "GetUINT32"), Slots.AttributesGetUInt32);
        Same(Slot(IMFAttributesVtbl, "GetUINT64"), Slots.AttributesGetUInt64);
        Same(Slot(IMFAttributesVtbl, "GetGUID"), Slots.AttributesGetGuid);
        Same(Slot(IMFAttributesVtbl, "GetAllocatedString"), Slots.AttributesGetAllocatedString);
        Same(Slot(IMFAttributesVtbl, "SetUINT32"), Slots.AttributesSetUInt32);
        Same(Slot(IMFAttributesVtbl, "SetUINT64"), Slots.AttributesSetUInt64);
        Same(Slot(IMFAttributesVtbl, "SetGUID"), Slots.AttributesSetGuid);
        Same(Slot(IMFAttributesVtbl, "SetString"), Slots.AttributesSetString);
        Same(Slot(IMFAttributesVtbl, "SetUnknown"), Slots.AttributesSetUnknown);

        Same(Slot(IMFSampleVtbl, "GetBufferByIndex"), Slots.SampleGetBufferByIndex);
        Same(Slot(IMFMediaEventVtbl, "GetType"), Slots.MediaEventGetType);
        Same(Slot(IMFMediaEventVtbl, "GetStatus"), Slots.MediaEventGetStatus);
        Same(Slot(IMFMediaBufferVtbl, "Lock"), Slots.MediaBufferLock);
        Same(Slot(IMFMediaBufferVtbl, "Unlock"), Slots.MediaBufferUnlock);
        Same(Slot(IMF2DBufferVtbl, "Lock2D"), Slots.Buffer2DLock2D);
        Same(Slot(IMF2DBufferVtbl, "Unlock2D"), Slots.Buffer2DUnlock2D);
        Same(Slot(IMFDXGIBufferVtbl, "GetResource"), Slots.DxgiBufferGetResource);
        Same(Slot(IMFDXGIBufferVtbl, "GetSubresourceIndex"), Slots.DxgiBufferGetSubresourceIndex);
        Same(Slot(IMFDXGIDeviceManagerVtbl, "ResetDevice"), Slots.DeviceManagerResetDevice);
        Same(Slot(IMFMediaSourceVtbl, "Shutdown"), Slots.MediaSourceShutdown);

        Same(Slot(IMFSourceReaderVtbl, "GetNativeMediaType"), Slots.ReaderGetNativeMediaType);
        Same(Slot(IMFSourceReaderVtbl, "GetCurrentMediaType"), Slots.ReaderGetCurrentMediaType);
        Same(Slot(IMFSourceReaderVtbl, "SetCurrentMediaType"), Slots.ReaderSetCurrentMediaType);
        Same(Slot(IMFSourceReaderVtbl, "ReadSample"), Slots.ReaderReadSample);
        Same(Slot(IMFSourceReaderExVtbl, "SetNativeMediaType"), Slots.ReaderExSetNativeMediaType);

        // The callback the backend implements: its whole vtable.
        Same(IMFSourceReaderCallbackVtbl.Length, Slots.CallbackCount);
        Same(Slot(IMFSourceReaderCallbackVtbl, "OnReadSample"), Slots.CallbackOnReadSample);
        Same(Slot(IMFSourceReaderCallbackVtbl, "OnFlush"), Slots.CallbackOnFlush);
        Same(Slot(IMFSourceReaderCallbackVtbl, "OnEvent"), Slots.CallbackOnEvent);

        Same(Slot(IDXGIDeviceVtbl, "GetAdapter"), Slots.DxgiDeviceGetAdapter);
        Same(Slot(IDXGIResourceVtbl, "GetSharedHandle"), Slots.DxgiResourceGetSharedHandle);
        Same(Slot(IDXGIKeyedMutexVtbl, "AcquireSync"), Slots.KeyedMutexAcquireSync);
        Same(Slot(IDXGIKeyedMutexVtbl, "ReleaseSync"), Slots.KeyedMutexReleaseSync);
        Same(Slot(ID3D11Texture2DVtbl, "GetDesc"), Slots.Texture2DGetDesc);
        Same(Slot(ID3D10MultithreadVtbl, "SetMultithreadProtected"), Slots.MultithreadSetMultithreadProtected);
        Same(Slot(ID3D11DeviceVtbl, "CreateTexture2D"), Slots.DeviceCreateTexture2D);
        Same(Slot(ID3D11DeviceContextVtbl, "Map"), Slots.ContextMap);
        Same(Slot(ID3D11DeviceContextVtbl, "Unmap"), Slots.ContextUnmap);
        Same(Slot(ID3D11DeviceContextVtbl, "CopySubresourceRegion"), Slots.ContextCopySubresourceRegion);
        Same(Slot(ID3D11DeviceContextVtbl, "CopyResource"), Slots.ContextCopyResource);
        Same(Slot(ID3D11DeviceContextVtbl, "UpdateSubresource"), Slots.ContextUpdateSubresource);
        Same(Slot(ID3D11DeviceContextVtbl, "Flush"), Slots.ContextFlush);
    }

    [TestMethod]
    public void VideoSubtypesAreTheHeaders()
    {
        // mfapi.h: DEFINE_MEDIATYPE_GUID(name, format) is DEFINE_GUID(name, format, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71).
        Guid Subtype(uint format) => new(format, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);
        uint Fcc(string code) => code[0] | ((uint)code[1] << 8) | ((uint)code[2] << 16) | ((uint)code[3] << 24); // mfapi.h: FCC(ch4)

        Assert.AreEqual(CameraPixelFormat.Nv12, Guids.PixelFormat(Subtype(Fcc("NV12"))));
        Assert.AreEqual(CameraPixelFormat.Yuy2, Guids.PixelFormat(Subtype(Fcc("YUY2"))));
        Assert.AreEqual(CameraPixelFormat.Mjpeg, Guids.PixelFormat(Subtype(Fcc("MJPG"))));
        Assert.AreEqual(CameraPixelFormat.Bgra, Guids.PixelFormat(Subtype(22)));
        Assert.AreEqual(CameraPixelFormat.Bgra, Guids.PixelFormat(Subtype(21)));
        Assert.AreEqual(CameraPixelFormat.Unknown, Guids.PixelFormat(Guids.MediaTypeVideo));
    }

    [TestMethod]
    public void StructLayoutsAreTheHeaders()
    {
        // d3d11.h: D3D11_TEXTURE2D_DESC, eleven 32-bit fields with DXGI_SAMPLE_DESC (Count, Quality) in place.
        Assert.AreEqual(44, Unsafe.SizeOf<Texture2DDesc>());
        Assert.AreEqual(12, (int)Marshal.OffsetOf<Texture2DDesc>(nameof(Texture2DDesc.ArraySize)));
        Assert.AreEqual(16, (int)Marshal.OffsetOf<Texture2DDesc>(nameof(Texture2DDesc.Format)));
        Assert.AreEqual(20, (int)Marshal.OffsetOf<Texture2DDesc>(nameof(Texture2DDesc.SampleCount)));
        Assert.AreEqual(28, (int)Marshal.OffsetOf<Texture2DDesc>(nameof(Texture2DDesc.Usage)));
        Assert.AreEqual(40, (int)Marshal.OffsetOf<Texture2DDesc>(nameof(Texture2DDesc.MiscFlags)));

        // d3d11.h: D3D11_BOX, left, top, front, right, bottom, back.
        Assert.AreEqual(24, Unsafe.SizeOf<D3D11Box>());
        Assert.AreEqual(12, (int)Marshal.OffsetOf<D3D11Box>(nameof(D3D11Box.Right)));
        Assert.AreEqual(20, (int)Marshal.OffsetOf<D3D11Box>(nameof(D3D11Box.Back)));

        // d3d11.h: D3D11_MAPPED_SUBRESOURCE, void *pData; UINT RowPitch; UINT DepthPitch.
        Assert.AreEqual(IntPtr.Size + 8, Unsafe.SizeOf<MappedSubresource>());
        Assert.AreEqual(IntPtr.Size, (int)Marshal.OffsetOf<MappedSubresource>(nameof(MappedSubresource.RowPitch)));

        // devpropdef.h: DEVPROPKEY, GUID fmtid; ULONG pid.
        Assert.AreEqual(20, Unsafe.SizeOf<DevPropKey>());
        Assert.AreEqual(16, (int)Marshal.OffsetOf<DevPropKey>(nameof(DevPropKey.PropertyId)));

        // cfgmgr32.h: CM_NOTIFY_FILTER, four DWORDs and a union whose largest member is WCHAR[MAX_DEVICE_ID_LEN = 200].
        Assert.AreEqual(16 + (200 * 2), Unsafe.SizeOf<CmNotifyFilter>());
        Assert.AreEqual(8, (int)Marshal.OffsetOf<CmNotifyFilter>(nameof(CmNotifyFilter.FilterType)));
        Assert.AreEqual(16, (int)Marshal.OffsetOf<CmNotifyFilter>(nameof(CmNotifyFilter.ClassGuid)));
    }

    [TestMethod]
    public void OnlyAWholeSharedNv12TextureIsPublishedAsItIs()
    {
        const uint Nv12 = 103, Shared = 0x2, KeyedMutex = 0x100; // dxgiformat.h, d3d11.h
        var copy = MediaFoundationFrames.Route.Copy;
        Assert.AreEqual(MediaFoundationFrames.Route.DirectKeyedMutex, MediaFoundationFrames.Classify(Nv12, 1, 0, KeyedMutex));
        Assert.AreEqual(MediaFoundationFrames.Route.DirectKeyedMutex, MediaFoundationFrames.Classify(Nv12, 1, 0, KeyedMutex | Shared));
        Assert.AreEqual(MediaFoundationFrames.Route.Direct, MediaFoundationFrames.Classify(Nv12, 1, 0, Shared));
        Assert.AreEqual(copy, MediaFoundationFrames.Classify(Nv12, 1, 0, 0), "Not shared: copied.");
        Assert.AreEqual(copy, MediaFoundationFrames.Classify(Nv12, 1, 3, KeyedMutex), "A nonzero subresource cannot be chosen by the window.");
        Assert.AreEqual(copy, MediaFoundationFrames.Classify(Nv12, 8, 0, KeyedMutex), "An array of slices.");
        Assert.AreEqual(copy, MediaFoundationFrames.Classify(87, 1, 0, KeyedMutex), "Not NV12.");
    }

    [TestMethod]
    public void SynchronisationIsTheMutexWithOneKeyOrNoneForAnUnsynchronisedTexture()
    {
        ExternalTextureSync mutex = MediaFoundationFrames.Sync(MediaFoundationFrames.Route.DirectKeyedMutex);
        Assert.AreEqual(ExternalTextureSyncKind.KeyedMutex, mutex.Kind);
        Assert.AreEqual(0ul, mutex.AcquireKey, "A texture is created released with key 0 (dxgi.h IDXGIKeyedMutex).");
        Assert.AreEqual(MediaFoundationFrames.MutexKey, mutex.ReleaseKey);
        Assert.AreEqual(MediaFoundationFrames.MutexTimeoutMilliseconds, mutex.TimeoutMilliseconds);
        Assert.AreEqual(mutex, MediaFoundationFrames.Sync(MediaFoundationFrames.Route.Copy), "The copy is made under the mutex too.");
        Assert.AreEqual(ExternalTextureSyncKind.None, MediaFoundationFrames.Sync(MediaFoundationFrames.Route.Direct).Kind);
    }

    [TestMethod]
    public void ColorimetryIsWhatTheMediaTypeNamesElseTheDefaultByHeightInLimitedRange()
    {
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Full), MediaFoundationFrames.Colorimetry(1, 1, 480));
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt601, VideoColorRange.Limited), MediaFoundationFrames.Colorimetry(2, 2, 1080));
        Assert.AreEqual(VideoColorMatrix.Bt2020, MediaFoundationFrames.Colorimetry(4, 0, 480).Matrix);
        Assert.AreEqual(VideoColorMatrix.Bt2020, MediaFoundationFrames.Colorimetry(5, 0, 480).Matrix);
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt601, VideoColorRange.Limited), MediaFoundationFrames.Colorimetry(0, 0, 480));
        Assert.AreEqual(new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Limited), MediaFoundationFrames.Colorimetry(3, 0, 720), "SMPTE 240M: unnamed.");
    }
}
