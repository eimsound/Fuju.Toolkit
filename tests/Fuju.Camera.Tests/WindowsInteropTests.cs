using Fuju.Graphics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fuju.Camera.Windows;

namespace Fuju.Camera.Tests;

/// <summary>
/// The Media Foundation, Direct3D 11 and configuration manager interop of the Windows backend, checked against the
/// Windows SDK headers of Microsoft.Windows.SDK.CPP 10.0.28000.3231: the method lists of the C vtable structs, the GUIDs
/// in the form the headers define them, the struct layouts and the constants. Each literal here is copied from the
/// header named beside it.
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

    // mfobjects.h: IMFSampleVtbl
    private static readonly string[] IMFSampleVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetItem", "GetItemType", "CompareItem", "Compare", "GetUINT32",
        "GetUINT64", "GetDouble", "GetGUID", "GetStringLength", "GetString", "GetAllocatedString", "GetBlobSize",
        "GetBlob", "GetAllocatedBlob", "GetUnknown", "SetItem", "DeleteItem", "DeleteAllItems", "SetUINT32",
        "SetUINT64", "SetDouble", "SetGUID", "SetString", "SetBlob", "SetUnknown", "LockStore", "UnlockStore",
        "GetCount", "GetItemByIndex", "CopyAllItems", "GetSampleFlags", "SetSampleFlags", "GetSampleTime",
        "SetSampleTime", "GetSampleDuration", "SetSampleDuration", "GetBufferCount", "GetBufferByIndex",
        "ConvertToContiguousBuffer", "AddBuffer", "RemoveBufferByIndex", "RemoveAllBuffers", "GetTotalLength",
        "CopyToBuffer"
    ];

    // mfobjects.h: IMFMediaEventVtbl
    private static readonly string[] IMFMediaEventVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetItem", "GetItemType", "CompareItem", "Compare", "GetUINT32",
        "GetUINT64", "GetDouble", "GetGUID", "GetStringLength", "GetString", "GetAllocatedString", "GetBlobSize",
        "GetBlob", "GetAllocatedBlob", "GetUnknown", "SetItem", "DeleteItem", "DeleteAllItems", "SetUINT32",
        "SetUINT64", "SetDouble", "SetGUID", "SetString", "SetBlob", "SetUnknown", "LockStore", "UnlockStore",
        "GetCount", "GetItemByIndex", "CopyAllItems", "GetType", "GetExtendedType", "GetStatus", "GetValue"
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
    private static readonly string[] IMFSourceReaderExVtbl =
    [
        "QueryInterface", "AddRef", "Release", "GetStreamSelection", "SetStreamSelection", "GetNativeMediaType",
        "GetCurrentMediaType", "SetCurrentMediaType", "SetCurrentPosition", "ReadSample", "Flush",
        "GetServiceForStream", "GetPresentationAttribute", "SetNativeMediaType", "AddTransformForStream",
        "RemoveAllTransformsForStream", "GetTransformForStream"
    ];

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

    private static int Slot(string[] vtable, string method)
    {
        int index = Array.IndexOf(vtable, method);
        Assert.IsGreaterThanOrEqualTo(0, index, method);
        Assert.AreEqual(index, Array.LastIndexOf(vtable, method), method);
        return index;
    }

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

        // The interfaces that derive from IMFAttributes begin with its methods, in its order.
        foreach (string[] derived in (string[][])[IMFSampleVtbl, IMFMediaEventVtbl])
            CollectionAssert.AreEqual(IMFAttributesVtbl, derived[..IMFAttributesVtbl.Length]);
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
        CollectionAssert.AreEqual(IMFSourceReaderVtbl, IMFSourceReaderExVtbl[..IMFSourceReaderVtbl.Length]);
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
    public void InterfaceIdsAreTheHeaders()
    {
        // MIDL_INTERFACE("...") of each interface.
        Assert.AreEqual(new Guid("00000000-0000-0000-C000-000000000046"), Guids.IUnknown); // Unknwn.h
        Assert.AreEqual(new Guid("deec8d99-fa1d-4d82-84c2-2c8969944867"), Guids.IMFSourceReaderCallback); // mfreadwrite.h
        Assert.AreEqual(new Guid("7b981cf0-560e-4116-9875-b099895f23d7"), Guids.IMFSourceReaderEx); // mfreadwrite.h
        Assert.AreEqual(new Guid("e7174cfa-1c9e-48b1-8866-626226bfc258"), Guids.IMFDXGIBuffer); // mfobjects.h
        Assert.AreEqual(new Guid("7DC9D5F9-9ED9-44ec-9BBF-0600BB589FBB"), Guids.IMF2DBuffer); // mfobjects.h
        Assert.AreEqual(new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"), Guids.ID3D11Texture2D); // d3d11.h
        Assert.AreEqual(new Guid("035f3ab4-482e-4e50-b41f-8a7f8bd8960b"), Guids.IDXGIResource); // dxgi.h
        Assert.AreEqual(new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"), Guids.IDXGIDevice); // dxgi.h
        Assert.AreEqual(new Guid(0x9d8e1289, 0xd7b3, 0x465f, 0x81, 0x26, 0x25, 0x0e, 0x34, 0x9a, 0xf8, 0x5d), Guids.IDXGIKeyedMutex); // dxgi.h: DEFINE_GUID(IID_IDXGIKeyedMutex
        Assert.AreEqual(new Guid("9B7E4E00-342C-4106-A19F-4F2704F689F0"), Guids.ID3D10Multithread); // d3d10.h
    }

    [TestMethod]
    public void AttributeAndCategoryGuidsAreTheHeaders()
    {
        // The numbers of each EXTERN_GUID, DEFINE_GUID, STATIC_KSCATEGORY_* and DEFINE_DEVPROPKEY.
        Assert.AreEqual(new Guid(0xc60ac5fe, 0x252a, 0x478f, 0xa0, 0xef, 0xbc, 0x8f, 0xa5, 0xf7, 0xca, 0xd3), Guids.SourceType); // mfidl.h
        Assert.AreEqual(new Guid(0x8ac3587a, 0x4ae7, 0x42d8, 0x99, 0xe0, 0x0a, 0x60, 0x13, 0xee, 0xf9, 0x0f), Guids.SourceTypeVideoCapture); // mfidl.h
        Assert.AreEqual(new Guid(0x60d0e559, 0x52f8, 0x4fa2, 0xbb, 0xce, 0xac, 0xdb, 0x34, 0xa8, 0xec, 0x1), Guids.FriendlyName); // mfidl.h
        Assert.AreEqual(new Guid(0x58f0aad8, 0x22bf, 0x4f8a, 0xbb, 0x3d, 0xd2, 0xc4, 0x97, 0x8c, 0x6e, 0x2f), Guids.SymbolicLink); // mfidl.h
        Assert.AreEqual(new Guid(0x1e3dbeac, 0xbb43, 0x4c35, 0xb5, 0x07, 0xcd, 0x64, 0x44, 0x64, 0xc9, 0x65), Guids.AsyncCallback); // mfreadwrite.h
        Assert.AreEqual(new Guid(0xec822da2, 0xe1e9, 0x4b29, 0xa0, 0xd8, 0x56, 0x3c, 0x71, 0x9f, 0x52, 0x69), Guids.D3DManager); // mfreadwrite.h
        Assert.AreEqual(new Guid(0xa634a91c, 0x822b, 0x41b9, 0xa4, 0x94, 0x4d, 0xe4, 0x64, 0x36, 0x12, 0xb0), Guids.HardwareTransforms); // mfreadwrite.h
        Assert.AreEqual(new Guid(0xf81da2c, 0xb537, 0x4672, 0xa8, 0xb2, 0xa6, 0x81, 0xb1, 0x73, 0x7, 0xa3), Guids.AdvancedVideoProcessing); // mfreadwrite.h
        Assert.AreEqual(new Guid(0x48eba18e, 0xf8c9, 0x4687, 0xbf, 0x11, 0x0a, 0x74, 0xc9, 0xf9, 0x6a, 0x8f), Guids.MajorType); // mfapi.h
        Assert.AreEqual(new Guid(0xf7e34c9a, 0x42e8, 0x4714, 0xb7, 0x4b, 0xcb, 0x29, 0xd7, 0x2c, 0x35, 0xe5), Guids.Subtype); // mfapi.h
        Assert.AreEqual(new Guid(0x1652c33d, 0xd6b2, 0x4012, 0xb8, 0x34, 0x72, 0x03, 0x08, 0x49, 0xa3, 0x7d), Guids.FrameSize); // mfapi.h
        Assert.AreEqual(new Guid(0xc459a2e8, 0x3d2c, 0x4e44, 0xb1, 0x32, 0xfe, 0xe5, 0x15, 0x6c, 0x7b, 0xb0), Guids.FrameRate); // mfapi.h
        Assert.AreEqual(new Guid(0xd2e7558c, 0xdc1f, 0x403f, 0x9a, 0x72, 0xd2, 0x8b, 0xb1, 0xeb, 0x3b, 0x5e), Guids.FrameRateMin); // mfapi.h
        Assert.AreEqual(new Guid(0x3e23d450, 0x2c75, 0x4d25, 0xa0, 0x0e, 0xb9, 0x16, 0x70, 0xd1, 0x23, 0x27), Guids.YuvMatrix); // mfapi.h
        Assert.AreEqual(new Guid(0xc21b8ee5, 0xb956, 0x4071, 0x8d, 0xaf, 0x32, 0x5e, 0xdf, 0x5c, 0xab, 0x11), Guids.VideoNominalRange); // mfapi.h
        Assert.AreEqual(new Guid(0xe3371d41, 0xb4cf, 0x4a05, 0xbd, 0x4e, 0x20, 0xb8, 0x8b, 0xb2, 0xc4, 0xd6), Guids.FrameRateMax); // mfapi.h
        Assert.AreEqual(new Guid(0x644b4e48, 0x1e02, 0x4516, 0xb0, 0xeb, 0xc0, 0x1c, 0xa9, 0xd4, 0x9a, 0xc6), Guids.DefaultStride); // mfapi.h
        Assert.AreEqual(new Guid(0x73646976, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71), Guids.MediaTypeVideo); // mfapi.h
        Assert.AreEqual(new Guid(0xe5323777, 0xf976, 0x4f5b, 0x9b, 0x55, 0xb9, 0x46, 0x99, 0xc4, 0x6e, 0x44), Guids.VideoCameraInterface); // ks.h
        Assert.AreEqual(new Guid(0x65E8773D, 0x8F56, 0x11D0, 0xA3, 0xB9, 0x00, 0xA0, 0xC9, 0x22, 0x31, 0x96), Guids.CaptureInterface); // ks.h
        Assert.AreEqual(new Guid(0x78c34fc8, 0x104a, 0x4aca, 0x9e, 0xa4, 0x52, 0x4d, 0x52, 0x99, 0x6e, 0x57), Guids.InstanceIdKey); // devpkey.h
        Assert.AreEqual(256u, WinConstants.DevPKeyDeviceInstanceIdPid); // devpkey.h
        Assert.AreEqual(new Guid(0x540b947e, 0x8b40, 0x45bc, 0xa8, 0xa2, 0x6a, 0x0b, 0x89, 0x4c, 0xbd, 0xa2), Guids.PhysicalLocationKey); // devpkey.h
        Assert.AreEqual(9u, WinConstants.DevPKeyDevicePhysicalDeviceLocationPid); // devpkey.h
    }

    [TestMethod]
    public void VideoSubtypesAreTheHeaders()
    {
        // mfapi.h: DEFINE_MEDIATYPE_GUID(name, format) is DEFINE_GUID(name, format, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71).
        Guid Subtype(uint format) => new(format, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);
        uint Fcc(string code) => code[0] | ((uint)code[1] << 8) | ((uint)code[2] << 16) | ((uint)code[3] << 24); // mfapi.h: FCC(ch4)

        Same(Fcc("NV12"), Guids.Nv12);
        Same(Fcc("YUY2"), Guids.Yuy2);
        Same(Fcc("MJPG"), Guids.Mjpg);
        Assert.AreEqual(22u, Guids.Rgb32); // d3d9types.h: D3DFMT_X8R8G8B8
        Assert.AreEqual(21u, Guids.Argb32); // d3d9types.h: D3DFMT_A8R8G8B8
        foreach (uint format in (uint[])[Guids.Nv12, Guids.Yuy2, Guids.Mjpg, Guids.Rgb32, Guids.Argb32])
            Assert.AreEqual(Subtype(format), Guids.Video(format));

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
    public void ConstantsAreTheHeaders()
    {
        Same((0x0002u << 16) | 0x0070u, WinConstants.MfVersion); // mfapi.h: MF_SDK_VERSION, MF_API_VERSION
        Assert.AreEqual(0x1u, WinConstants.MfStartupLite); // mfapi.h: MFSTARTUP_NOSOCKET
        Assert.AreEqual(0xfffffffcu, WinConstants.SourceReaderFirstVideoStream); // mfreadwrite.h
        Assert.AreEqual(0x1u, WinConstants.SourceReaderFlagError); // mfreadwrite.h
        Assert.AreEqual(0x2u, WinConstants.SourceReaderFlagEndOfStream); // mfreadwrite.h
        Assert.AreEqual(800u, WinConstants.EventVideoCaptureDeviceRemoved); // mfobjects.h
        Assert.AreEqual(801u, WinConstants.EventVideoCaptureDevicePreempted); // mfobjects.h

        Same(0x80004002u, unchecked((uint)WinConstants.ENoInterface)); // winerror.h
        Same(0x80070005u, unchecked((uint)WinConstants.EAccessDenied)); // winerror.h
        Same(Win32(32), WinConstants.ErrorSharingViolation); // winerror.h: ERROR_SHARING_VIOLATION
        Same(Win32(1167), WinConstants.ErrorDeviceNotConnected); // winerror.h: ERROR_DEVICE_NOT_CONNECTED
        Same(Win32(1168), WinConstants.ErrorNotFound); // winerror.h: ERROR_NOT_FOUND
        Same(0xC00D36B4u, unchecked((uint)WinConstants.MfEInvalidMediaType)); // Mferror.h
        Same(0xC00D3704u, unchecked((uint)WinConstants.MfEHwMftFailedStartStreaming)); // Mferror.h
        Same(0xC00D3EA2u, unchecked((uint)WinConstants.MfEVideoRecordingDeviceInvalidated)); // Mferror.h
        Same(0xC00D3EA3u, unchecked((uint)WinConstants.MfEVideoRecordingDevicePreempted)); // Mferror.h

        Assert.AreEqual(0, WinConstants.D3DDriverTypeUnknown); // d3dcommon.h
        Assert.AreEqual(1, WinConstants.D3DDriverTypeHardware); // d3dcommon.h
        Assert.AreEqual(0xb000, WinConstants.D3DFeatureLevel11_0); // d3dcommon.h
        Assert.AreEqual(0xb100, WinConstants.D3DFeatureLevel11_1); // d3dcommon.h
        Assert.AreEqual(7u, WinConstants.D3D11SdkVersion); // d3d11.h
        Assert.AreEqual(0x20u, WinConstants.D3D11CreateDeviceBgraSupport); // d3d11.h
        Assert.AreEqual(0x800u, WinConstants.D3D11CreateDeviceVideoSupport); // d3d11.h
        Assert.AreEqual(0u, WinConstants.D3D11UsageDefault); // d3d11.h
        Assert.AreEqual(3u, WinConstants.D3D11UsageStaging); // d3d11.h
        Assert.AreEqual(0x8u, WinConstants.D3D11BindShaderResource); // d3d11.h
        Assert.AreEqual(0x20u, WinConstants.D3D11BindRenderTarget); // d3d11.h
        Assert.AreEqual(0x20000u, WinConstants.D3D11CpuAccessRead); // d3d11.h
        Assert.AreEqual(0x2u, WinConstants.D3D11ResourceMiscShared); // d3d11.h
        Assert.AreEqual(1, WinConstants.D3D11MapRead); // d3d11.h
        Assert.AreEqual(87u, WinConstants.DxgiFormatB8G8R8A8Unorm); // dxgiformat.h
        Assert.AreEqual(103u, WinConstants.DxgiFormatNv12); // dxgiformat.h
        Assert.AreEqual(0x100u, WinConstants.D3D11ResourceMiscSharedKeyedMutex); // d3d11.h
        Assert.AreEqual(1u, WinConstants.MfVideoTransferMatrixBt709); // mfobjects.h
        Assert.AreEqual(2u, WinConstants.MfVideoTransferMatrixBt601); // mfobjects.h
        Assert.AreEqual(4u, WinConstants.MfVideoTransferMatrixBt2020_10); // mfobjects.h
        Assert.AreEqual(5u, WinConstants.MfVideoTransferMatrixBt2020_12); // mfobjects.h
        Assert.AreEqual(1u, WinConstants.MfNominalRangeNormal); // mfobjects.h: MFNominalRange_Normal = MFNominalRange_0_255

        Assert.AreEqual(0, WinConstants.CmNotifyFilterTypeDeviceInterface); // cfgmgr32.h
        Assert.AreEqual(0, WinConstants.CmNotifyActionDeviceInterfaceArrival); // cfgmgr32.h
        Assert.AreEqual(1, WinConstants.CmNotifyActionDeviceInterfaceRemoval); // cfgmgr32.h

        // ACPICA include/acpi/acbuffer.h: the panel at offset 64 + 3 = 67, three bits; front 4, back 5.
        Same(67, (WinConstants.PldPanelByte * 8) + WinConstants.PldPanelShift);
        Assert.AreEqual(4, WinConstants.PldPanelFront);
        Assert.AreEqual(5, WinConstants.PldPanelBack);

        static int Win32(int code) => unchecked((int)(0x80070000u | (uint)code)); // winerror.h: HRESULT_FROM_WIN32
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
        Assert.AreEqual(copy, MediaFoundationFrames.Classify(Nv12, 8, 3, KeyedMutex), "A slice of an array cannot be chosen by the window.");
        Assert.AreEqual(copy, MediaFoundationFrames.Classify(Nv12, 8, 0, KeyedMutex), "An array of slices.");
        Assert.AreEqual(copy, MediaFoundationFrames.Classify(87, 1, 0, KeyedMutex), "Not NV12.");
    }

    [TestMethod]
    public void SynchronisationIsTheMutexWithOneKeyOrNoneForAnUnsynchronisedTexture()
    {
        ExternalTextureSync mutex = MediaFoundationFrames.Sync(MediaFoundationFrames.Route.DirectKeyedMutex);
        Assert.AreEqual(ExternalTextureSyncKind.KeyedMutex, mutex.Kind);
        Assert.AreEqual(MediaFoundationFrames.MutexKey, mutex.AcquireKey);
        Assert.AreEqual(MediaFoundationFrames.MutexKey, mutex.ReleaseKey);
        Assert.AreEqual(MediaFoundationFrames.MutexTimeoutMilliseconds, mutex.TimeoutMilliseconds);
        Assert.AreEqual(mutex, MediaFoundationFrames.Sync(MediaFoundationFrames.Route.Copy), "The copy is made under the mutex too.");
        Assert.AreEqual(ExternalTextureSyncKind.None, MediaFoundationFrames.Sync(MediaFoundationFrames.Route.Direct).Kind);
        Assert.AreEqual(0ul, MediaFoundationFrames.MutexKey, "A texture is created released with key 0 (dxgi.h IDXGIKeyedMutex).");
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
