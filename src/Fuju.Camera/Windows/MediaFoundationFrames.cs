namespace Fuju.Camera.Windows;

/// <summary>
/// What the Media Foundation stream decides about a frame without calling the system: how a sample's texture reaches the
/// window and how the window waits for it, and the colorimetry a media type names. Apart from the stream so that it is
/// checked on any system.
/// </summary>
internal static class MediaFoundationFrames
{
    /// <summary>How a sample's NV12 texture reaches the window.</summary>
    internal enum Route : byte
    {
        /// <summary>The texture cannot be opened by another device (not shared, or a slice of an array): copied on the GPU into a shared texture of the stream's.</summary>
        Copy,

        /// <summary>The texture is shared: published as it is, which the window opens by its handle, with no synchronisation but the stream's own hold on the sample.</summary>
        Direct,

        /// <summary>The texture is shared with a keyed mutex: published as it is, and the window acquires the mutex to read it.</summary>
        DirectKeyedMutex,
    }

    /// <summary>
    /// The key every keyed mutex of the stream is acquired and released with. A texture is created released with key 0
    /// (d3d11.h and dxgi.h: <c>IDXGIKeyedMutex</c>: a texture created with <c>D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX</c>
    /// starts released with key 0), the stream takes it with 0 to write its copy and gives it back with 0, and the window
    /// acquires it with 0 and gives it back with 0: each in turn, since the stream writes a slot again only after the
    /// window gave the frame back.
    /// </summary>
    internal const ulong MutexKey = 0;

    /// <summary>
    /// How long the window waits for the mutex, in milliseconds. Ours: the stream holds the mutex for the length of one
    /// queued copy, never past a frame, and the window waits on its UI thread, so it waits about half a refresh (16 ms)
    /// at most and shows the last picture otherwise (ExternalTextureSync's documented behaviour).
    /// </summary>
    internal const int MutexTimeoutMilliseconds = 8;

    /// <summary>
    /// How a texture a sample holds reaches the window: only an NV12 texture that is the whole of its resource (a single
    /// slice, which the window cannot choose from an array) and that was created shared can be published as it is.
    /// The flags are <c>D3D11_TEXTURE2D_DESC</c>'s (d3d11.h, dxgiformat.h).
    /// </summary>
    internal static Route Classify(uint format, uint arraySize, uint subresource, uint miscFlags)
    {
        if (format != WinConstants.DxgiFormatNv12 || arraySize != 1 || subresource != 0)
            return Route.Copy;
        if ((miscFlags & WinConstants.D3D11ResourceMiscSharedKeyedMutex) != 0)
            return Route.DirectKeyedMutex;
        return (miscFlags & WinConstants.D3D11ResourceMiscShared) != 0 ? Route.Direct : Route.Copy;
    }

    /// <summary>How the window waits for a texture published by <paramref name="route"/>.</summary>
    internal static ExternalTextureSync Sync(Route route) => route == Route.Direct
        ? default
        : ExternalTextureSync.KeyedMutex(MutexKey, MutexKey, MutexTimeoutMilliseconds);

    /// <summary>
    /// The colorimetry a media type says: <c>MF_MT_YUV_MATRIX</c> (<c>MFVideoTransferMatrix</c>) and
    /// <c>MF_MT_VIDEO_NOMINAL_RANGE</c> (<c>MFNominalRange</c>, mfobjects.h). A matrix not named (or one Fuju has no name
    /// for) takes <see cref="VideoColorimetry.Default"/>'s by height; a range not named is limited, the 16 to 235 of
    /// <c>MFNominalRange_Wide</c> that video uses.
    /// </summary>
    internal static VideoColorimetry Colorimetry(uint matrix, uint nominalRange, int height)
    {
        VideoColorMatrix m = matrix switch
        {
            WinConstants.MfVideoTransferMatrixBt709 => VideoColorMatrix.Bt709,
            WinConstants.MfVideoTransferMatrixBt601 => VideoColorMatrix.Bt601,
            WinConstants.MfVideoTransferMatrixBt2020_10 or WinConstants.MfVideoTransferMatrixBt2020_12 => VideoColorMatrix.Bt2020,
            _ => VideoColorimetry.Default(height).Matrix,
        };
        return new VideoColorimetry(m, nominalRange == WinConstants.MfNominalRangeNormal ? VideoColorRange.Full : VideoColorRange.Limited);
    }
}
