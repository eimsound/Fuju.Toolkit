using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fuju.Camera.Apple;

/// <summary>
/// The system libraries the Apple backend binds to. Declarations.cs names the frameworks among them for direct binding
/// under Native AOT on macOS and iOS (<c>AppleFramework</c>); keep the two in sync.
/// </summary>
internal static class AppleLibraries
{
    public const string System = "/usr/lib/libSystem.B.dylib";
    public const string ObjC = "/usr/lib/libobjc.A.dylib";
    public const string CoreMedia = "/System/Library/Frameworks/CoreMedia.framework/CoreMedia";
    public const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    public const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary>Loaded at run time: its classes are looked up by name and nothing imports from it.</summary>
    public const string AVFoundation = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
}

/// <summary>
/// The Objective-C runtime and libSystem: classes, selectors, classes defined at run time, dispatch queues. Signatures
/// from the macOS SDK 27.2 headers: objc/runtime.h, objc/message.h, dlfcn.h, dispatch/queue.h, dispatch/object.h.
/// </summary>
internal static unsafe partial class ObjC
{
    /// <summary><c>RTLD_DEFAULT</c>, <c>((void *) -2)</c> in dlfcn.h.</summary>
    private static readonly void* RtldDefault = (void*)-2;

    /// <summary><c>RTLD_NOW</c>, 0x2 in dlfcn.h.</summary>
    internal const int RtldNow = 2;

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial nint objc_getClass(byte* name);

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial nint sel_registerName(byte* name);

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial nint objc_allocateClassPair(nint superclass, byte* name, nuint extraBytes);

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial void objc_registerClassPair(nint cls);

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial byte class_addMethod(nint cls, nint name, void* imp, byte* types);

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial byte class_addIvar(nint cls, byte* name, nuint size, byte alignment, byte* types);

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial nint class_getInstanceVariable(nint cls, byte* name);

    [LibraryImport(AppleLibraries.ObjC)]
    private static partial nint ivar_getOffset(nint ivar);

    // The ARC runtime entry points, declared in clang's ARC specification ("Runtime support",
    // https://clang.llvm.org/docs/AutomaticReferenceCounting.html), not in the SDK's public headers.
    [LibraryImport(AppleLibraries.ObjC)]
    public static partial nint objc_autoreleasePoolPush();

    [LibraryImport(AppleLibraries.ObjC)]
    public static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport(AppleLibraries.ObjC)]
    public static partial nint objc_retain(nint obj);

    [LibraryImport(AppleLibraries.ObjC)]
    public static partial void objc_release(nint obj);

    [LibraryImport(AppleLibraries.System)]
    private static partial void* dlsym(void* handle, byte* symbol);

    [LibraryImport(AppleLibraries.System)]
    private static partial void* dlopen(byte* path, int mode);

    [LibraryImport(AppleLibraries.System)]
    public static partial nint dispatch_queue_create(byte* label, nint attributes);

    [LibraryImport(AppleLibraries.System)]
    public static partial void dispatch_async_f(nint queue, void* context, delegate* unmanaged<void*, void> work);

    [LibraryImport(AppleLibraries.System)]
    public static partial void dispatch_release(nint obj);

    /// <summary>Loads a framework whose classes are looked up by name; whether it is there.</summary>
    public static bool Load(string path)
    {
        Span<byte> name = stackalloc byte[path.Length + 1];
        System.Text.Encoding.UTF8.GetBytes(path, name);
        name[^1] = 0;
        fixed (byte* p = name)
            return dlopen(p, RtldNow) != null;
    }

    /// <summary>An exported symbol of a loaded image, or null.</summary>
    public static void* Symbol(ReadOnlySpan<byte> nullTerminatedName)
    {
        fixed (byte* name = nullTerminatedName)
            return dlsym(RtldDefault, name);
    }

    /// <summary>A pointer-sized data symbol (an <c>NSString *const</c>), or zero when the system lacks it.</summary>
    public static nint PointerSymbol(ReadOnlySpan<byte> nullTerminatedName)
    {
        void* symbol = Symbol(nullTerminatedName);
        return symbol == null ? 0 : *(nint*)symbol;
    }

    public static nint Class(ReadOnlySpan<byte> nullTerminatedName)
    {
        fixed (byte* name = nullTerminatedName)
            return objc_getClass(name);
    }

    public static nint Sel(ReadOnlySpan<byte> nullTerminatedName)
    {
        fixed (byte* name = nullTerminatedName)
            return sel_registerName(name);
    }

    public static void Release(nint obj)
    {
        if (obj != 0)
            objc_release(obj);
    }

    /// <summary>
    /// Defines a subclass of <c>NSObject</c> with one pointer instance variable and methods, once per process; returns
    /// it and the variable's offset.
    /// </summary>
    public static nint DefineClass(ReadOnlySpan<byte> name, ReadOnlySpan<byte> ivar, ReadOnlySpan<(nint Selector, nint Implementation)> methods,
        ReadOnlySpan<byte> types, out nint ivarOffset)
    {
        nint existing = Class(name);
        nint cls = existing;
        if (cls == 0)
        {
            fixed (byte* n = name)
                cls = objc_allocateClassPair(Class("NSObject"u8), n, 0);
            // class_addIvar's alignment is log2 of the bytes (objc/runtime.h): 3 for a pointer.
            fixed (byte* i = ivar)
            fixed (byte* t = "^v"u8)
                class_addIvar(cls, i, (nuint)sizeof(nint), 3, t);
            fixed (byte* t = types)
            {
                foreach ((nint selector, nint implementation) in methods)
                    class_addMethod(cls, selector, (void*)implementation, t);
            }

            objc_registerClassPair(cls);
        }

        fixed (byte* i = ivar)
            ivarOffset = ivar_getOffset(class_getInstanceVariable(cls, i));
        return cls;
    }

    /// <summary>A pool scope: <c>using var pool = ObjC.Pool();</c>.</summary>
    public static PoolScope Pool() => new(objc_autoreleasePoolPush());

    public readonly ref struct PoolScope(nint pool)
    {
        public void Dispose() => objc_autoreleasePoolPop(pool);
    }

    /// <summary>An <c>NSString</c> from text, autoreleased.</summary>
    public static nint String(string text)
    {
        fixed (char* chars = text)
            return Msg.Id(Msg.Id(Msg.Id(Class("NSString"u8), Sels.Alloc), Sels.InitWithCharactersLength, (nint)chars, (nuint)text.Length), Sels.Autorelease);
    }

    /// <summary>A managed string from an <c>NSString</c>; empty for nil.</summary>
    public static string ToManaged(nint nsString)
    {
        if (nsString == 0)
            return "";
        byte* utf8 = (byte*)Msg.Id(nsString, Sels.Utf8String);
        return utf8 == null ? "" : System.Text.Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(utf8));
    }
}

/// <summary>Selectors used by more than one file.</summary>
internal static class Sels
{
    public static readonly nint Alloc = ObjC.Sel("alloc"u8);
    public static readonly nint Init = ObjC.Sel("init"u8);
    public static readonly nint Autorelease = ObjC.Sel("autorelease"u8);
    public static readonly nint InitWithCharactersLength = ObjC.Sel("initWithCharacters:length:"u8);
    public static readonly nint Utf8String = ObjC.Sel("UTF8String"u8);
    public static readonly nint Count = ObjC.Sel("count"u8);
    public static readonly nint ObjectAtIndex = ObjC.Sel("objectAtIndex:"u8);
    public static readonly nint ObjectForKey = ObjC.Sel("objectForKey:"u8);
    public static readonly nint IsEqual = ObjC.Sel("isEqual:"u8);
    public static readonly nint Code = ObjC.Sel("code"u8);
    public static readonly nint UserInfo = ObjC.Sel("userInfo"u8);
    public static readonly nint Object = ObjC.Sel("object"u8);
    public static readonly nint IntegerValue = ObjC.Sel("integerValue"u8);
}

/// <summary>
/// <c>CMTime</c> of CoreMedia/CMTime.h (macOS SDK 27.2): <c>int64 value; int32 timescale; uint32 flags; int64 epoch</c>,
/// 24 bytes; the runtime encodes it <c>{?=qiIq}</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CMTime
{
    public long Value;
    public int Timescale;
    public uint Flags;
    public long Epoch;
}

/// <summary><c>CMVideoDimensions</c> of CoreMedia/CMFormatDescription.h (macOS SDK 27.2): two <c>int32_t</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CMVideoDimensions
{
    public int Width;
    public int Height;
}

/// <summary>
/// Typed <c>objc_msgSend</c>, one per C signature: arm64 passes arguments by type, never variadically (objc/message.h).
/// Each call site's types follow the method's declaration in the SDK headers and its runtime type encoding (for
/// example <c>q24@0:8@16</c> for <c>+authorizationStatusForMediaType:</c>, an <c>NSInteger</c>; <c>B</c> for <c>BOOL</c>
/// on arm64, passed as one byte). Struct returns (<c>CMTime</c>) go through <c>objc_msgSend</c> itself: arm64 has no
/// <c>_stret</c> variant.
/// </summary>
internal static unsafe class Msg
{
    private static readonly void* s_send = ObjC.Symbol("objc_msgSend"u8);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Id(nint self, nint sel) => ((delegate* unmanaged<nint, nint, nint>)s_send)(self, sel);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Id(nint self, nint sel, nint a) => ((delegate* unmanaged<nint, nint, nint, nint>)s_send)(self, sel, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Id(nint self, nint sel, nint a, nint b) => ((delegate* unmanaged<nint, nint, nint, nint, nint>)s_send)(self, sel, a, b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Id(nint self, nint sel, nint a, nint b, nint c) =>
        ((delegate* unmanaged<nint, nint, nint, nint, nint, nint>)s_send)(self, sel, a, b, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Id(nint self, nint sel, nint a, nint b, nint c, nint d) =>
        ((delegate* unmanaged<nint, nint, nint, nint, nint, nint, nint>)s_send)(self, sel, a, b, c, d);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Id(nint self, nint sel, nint a, nuint b) => ((delegate* unmanaged<nint, nint, nint, nuint, nint>)s_send)(self, sel, a, b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Id(nint self, nint sel, nint a, nint b, nuint c) =>
        ((delegate* unmanaged<nint, nint, nint, nint, nuint, nint>)s_send)(self, sel, a, b, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint IdLong(nint self, nint sel, nint a, nint b, long c) =>
        ((delegate* unmanaged<nint, nint, nint, nint, long, nint>)s_send)(self, sel, a, b, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint IdIndex(nint self, nint sel, nuint a) => ((delegate* unmanaged<nint, nint, nuint, nint>)s_send)(self, sel, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint IdUInt(nint self, nint sel, uint a) => ((delegate* unmanaged<nint, nint, uint, nint>)s_send)(self, sel, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nuint UInt(nint self, nint sel) => ((delegate* unmanaged<nint, nint, nuint>)s_send)(self, sel);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long Long(nint self, nint sel) => ((delegate* unmanaged<nint, nint, long>)s_send)(self, sel);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long Long(nint self, nint sel, nint a) => ((delegate* unmanaged<nint, nint, nint, long>)s_send)(self, sel, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Double(nint self, nint sel) => ((delegate* unmanaged<nint, nint, double>)s_send)(self, sel);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte Bool(nint self, nint sel) => ((delegate* unmanaged<nint, nint, byte>)s_send)(self, sel);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte Bool(nint self, nint sel, nint a) => ((delegate* unmanaged<nint, nint, nint, byte>)s_send)(self, sel, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Void(nint self, nint sel) => ((delegate* unmanaged<nint, nint, void>)s_send)(self, sel);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Void(nint self, nint sel, nint a) => ((delegate* unmanaged<nint, nint, nint, void>)s_send)(self, sel, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Void(nint self, nint sel, nint a, nint b) => ((delegate* unmanaged<nint, nint, nint, nint, void>)s_send)(self, sel, a, b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void VoidBool(nint self, nint sel, byte a) => ((delegate* unmanaged<nint, nint, byte, void>)s_send)(self, sel, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void VoidTime(nint self, nint sel, CMTime a) => ((delegate* unmanaged<nint, nint, CMTime, void>)s_send)(self, sel, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CMTime Time(nint self, nint sel) => ((delegate* unmanaged<nint, nint, CMTime>)s_send)(self, sel);
}

/// <summary>
/// Core Media and Core Video: sample buffers, format descriptions, pixel buffers. Signatures from the macOS SDK 27.2
/// headers CoreMedia/CMSampleBuffer.h, CoreMedia/CMFormatDescription.h, CoreVideo/CVPixelBuffer.h,
/// CoreVideo/CVPixelBufferIOSurface.h (<c>CVPixelBufferLockFlags</c> is <c>CVOptionFlags</c>, a <c>uint64_t</c>;
/// <c>CVReturn</c> an <c>int32_t</c>; <c>FourCharCode</c> a <c>uint32_t</c>).
/// </summary>
internal static unsafe partial class CoreMedia
{
    [LibraryImport(AppleLibraries.CoreMedia)]
    public static partial nint CMSampleBufferGetImageBuffer(nint sampleBuffer);

    [LibraryImport(AppleLibraries.CoreMedia)]
    public static partial CMVideoDimensions CMVideoFormatDescriptionGetDimensions(nint description);

    [LibraryImport(AppleLibraries.CoreMedia)]
    public static partial uint CMFormatDescriptionGetMediaSubType(nint description);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nint CVPixelBufferGetIOSurface(nint pixelBuffer);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nuint CVPixelBufferGetWidth(nint pixelBuffer);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nuint CVPixelBufferGetHeight(nint pixelBuffer);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nuint CVPixelBufferGetBytesPerRow(nint pixelBuffer);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nint CVPixelBufferGetBaseAddress(nint pixelBuffer);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial uint CVPixelBufferGetPixelFormatType(nint pixelBuffer);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial int CVPixelBufferLockBaseAddress(nint pixelBuffer, ulong flags);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial int CVPixelBufferUnlockBaseAddress(nint pixelBuffer, ulong flags);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nint CVPixelBufferRetain(nint pixelBuffer);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial void CVPixelBufferRelease(nint pixelBuffer);

    // CoreVideo/CVPixelBuffer.h: size_t CVPixelBufferGetBaseAddressOfPlane / GetBytesPerRowOfPlane (buffer, size_t plane).
    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nint CVPixelBufferGetBaseAddressOfPlane(nint pixelBuffer, nuint plane);

    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nuint CVPixelBufferGetBytesPerRowOfPlane(nint pixelBuffer, nuint plane);

    // CoreVideo/CVBuffer.h: CFTypeRef CVBufferCopyAttachment(buffer, key, CVAttachmentMode *): retained, macOS 12 and iOS 15
    // on; the Get form is deprecated. The mode is not wanted (NULL).
    [LibraryImport(AppleLibraries.CoreVideo)]
    public static partial nint CVBufferCopyAttachment(nint buffer, nint key, nint attachmentMode);

    // CoreFoundation/CFBase.h: Boolean CFEqual(CFTypeRef, CFTypeRef) (an unsigned char) and void CFRelease(CFTypeRef).
    [LibraryImport(AppleLibraries.CoreFoundation)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool CFEqual(nint a, nint b);

    [LibraryImport(AppleLibraries.CoreFoundation)]
    public static partial void CFRelease(nint cf);

    /// <summary><c>kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange</c>, '420v' in CoreVideo/CVPixelBuffer.h: luma 16..235, chroma 16..240.</summary>
    public const uint PixelFormat420Video = 0x34323076; // '420v'

    /// <summary><c>kCVPixelFormatType_420YpCbCr8BiPlanarFullRange</c>, '420f' in CoreVideo/CVPixelBuffer.h: luma 0..255, chroma 1..255.</summary>
    public const uint PixelFormat420Full = 0x34323066; // '420f'

    /// <summary><c>kCVPixelBufferLock_ReadOnly</c>, 0x00000001 in CoreVideo/CVPixelBuffer.h.</summary>
    public const ulong LockReadOnly = 1;
}

/// <summary>
/// Objective-C blocks made from C#: a heap block holding a <see cref="GCHandle"/>, whose invoke function is an
/// <c>[UnmanagedCallersOnly]</c> method, freed by the runtime's dispose helper when the last copy goes. The layout is
/// clang's Block ABI (https://clang.llvm.org/docs/Block-ABI-Apple.html): <c>Block_literal_1</c> with one captured
/// pointer after it, and <c>Block_descriptor_1</c> with the copy and dispose helpers and the signature. A literal is
/// made as a stack block (<c>_NSConcreteStackBlock</c>) and moved to the heap with <c>_Block_copy</c> (Block.h).
/// </summary>
internal static unsafe partial class Blocks
{
    /// <summary><c>BLOCK_HAS_COPY_DISPOSE</c>, (1 &lt;&lt; 25) in the Block ABI.</summary>
    internal const int HasCopyDispose = 1 << 25;

    /// <summary><c>BLOCK_HAS_SIGNATURE</c>, (1 &lt;&lt; 30) in the Block ABI.</summary>
    internal const int HasSignature = 1 << 30;

    /// <summary>
    /// The signature of <c>void (^)(BOOL)</c>, as clang emits it for the completion handler of
    /// <c>+requestAccessForMediaType:completionHandler:</c> (<c>v32@0:8@16@?24</c>) on arm64.
    /// </summary>
    internal static ReadOnlySpan<byte> BooleanSignature => "v12@?0B8"u8;

    /// <summary>
    /// The signature of <c>void (^)(id)</c>, as clang emits it for a notification block (it adds the class name,
    /// <c>@"NSNotification"</c>, which the runtime does not need).
    /// </summary>
    internal static ReadOnlySpan<byte> ObjectSignature => "v16@?0@8"u8;

    /// <summary><c>Block_literal_1</c> plus one captured pointer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Literal
    {
        public void* Isa;
        public int Flags;
        public int Reserved;
        public void* Invoke;
        public Descriptor* Descriptor;
        public nint Handle;
    }

    /// <summary><c>Block_descriptor_1</c> with the copy and dispose helpers and the signature.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Descriptor
    {
        public nuint Reserved;
        public nuint Size;
        public void* Copy;
        public void* Dispose;
        public byte* Signature;
    }

    [LibraryImport(AppleLibraries.System)]
    private static partial void* _Block_copy(void* block);

    [LibraryImport(AppleLibraries.System)]
    private static partial void _Block_release(void* block);

    private static Descriptor* s_boolean;
    private static Descriptor* s_object;

    /// <summary>A block <c>void (^)(BOOL)</c> calling <paramref name="callback"/>; the caller releases its reference with <see cref="Release"/>.</summary>
    public static nint WithBoolean(Action<bool> callback)
    {
        if (s_boolean == null)
            s_boolean = CreateDescriptor(BooleanSignature);
        return Create(callback, (delegate* unmanaged<Literal*, byte, void>)&InvokeBoolean, s_boolean);
    }

    /// <summary>A block <c>void (^)(id)</c> calling <paramref name="callback"/>; the caller releases its reference with <see cref="Release"/>.</summary>
    public static nint WithObject(Action<nint> callback)
    {
        if (s_object == null)
            s_object = CreateDescriptor(ObjectSignature);
        return Create(callback, (delegate* unmanaged<Literal*, nint, void>)&InvokeObject, s_object);
    }

    public static void Release(nint block) => _Block_release((void*)block);

    private static nint Create(object target, void* invoke, Descriptor* descriptor)
    {
        Literal* literal = (Literal*)NativeMemory.Alloc((nuint)sizeof(Literal));
        literal->Isa = ObjC.Symbol("_NSConcreteStackBlock"u8);
        literal->Flags = HasCopyDispose | HasSignature;
        literal->Reserved = 0;
        literal->Invoke = invoke;
        literal->Descriptor = descriptor;
        literal->Handle = GCHandle.ToIntPtr(GCHandle.Alloc(target));
        void* heap = _Block_copy(literal);
        NativeMemory.Free(literal);
        return (nint)heap;
    }

    private static Descriptor* CreateDescriptor(ReadOnlySpan<byte> signature)
    {
        var descriptor = (Descriptor*)NativeMemory.Alloc((nuint)sizeof(Descriptor));
        descriptor->Reserved = 0;
        descriptor->Size = (nuint)sizeof(Literal);
        descriptor->Copy = (delegate* unmanaged<Literal*, Literal*, void>)&Copy;
        descriptor->Dispose = (delegate* unmanaged<Literal*, void>)&Dispose;
        byte* text = (byte*)NativeMemory.Alloc((nuint)signature.Length + 1);
        signature.CopyTo(new Span<byte>(text, signature.Length));
        text[signature.Length] = 0;
        descriptor->Signature = text;
        return descriptor;
    }

    [UnmanagedCallersOnly]
    private static void Copy(Literal* destination, Literal* source)
    {
        // The runtime copied the literal byte for byte, the handle included; the heap block owns it.
    }

    [UnmanagedCallersOnly]
    private static void Dispose(Literal* block)
    {
        nint handle = block->Handle;
        block->Handle = 0;
        if (handle != 0)
            GCHandle.FromIntPtr(handle).Free();
    }

    [UnmanagedCallersOnly]
    private static void InvokeBoolean(Literal* block, byte flag)
    {
        try
        {
            if (block->Handle != 0 && GCHandle.FromIntPtr(block->Handle).Target is Action<bool> callback)
                callback(flag != 0);
        }
        catch (Exception)
        {
            // Nothing may unwind into the framework that called the block; the camera reports through its state.
        }
    }

    [UnmanagedCallersOnly]
    private static void InvokeObject(Literal* block, nint argument)
    {
        try
        {
            if (block->Handle != 0 && GCHandle.FromIntPtr(block->Handle).Target is Action<nint> callback)
                callback(argument);
        }
        catch (Exception)
        {
            // As above.
        }
    }
}

/// <summary>The AVFoundation values the backend reads, from the macOS SDK 27.2 headers.</summary>
internal static class AVError
{
    // AVFoundation/AVError.h: enum AVError.
    public const long DeviceAlreadyUsedByAnotherSession = -11804;
    public const long DeviceNotConnected = -11814;
    public const long DeviceInUseByAnotherApplication = -11815;
    public const long SessionWasInterrupted = -11818;
    public const long ApplicationIsNotAuthorizedToUseDevice = -11852;

    // AVFoundation/AVCaptureSession.h: AVCaptureSessionInterruptionReason (iOS).
    public const long InterruptionVideoDeviceInUseByAnotherClient = 3;
    public const long InterruptionVideoDeviceNotAvailableWithMultipleForegroundApps = 4;

    // AVFoundation/AVCaptureDevice.h: AVAuthorizationStatus.
    public const long AuthorizationNotDetermined = 0;
    public const long AuthorizationRestricted = 1;
    public const long AuthorizationDenied = 2;
    public const long AuthorizationAuthorized = 3;

    // AVFoundation/AVCaptureDevice.h: AVCaptureDevicePosition.
    public const long PositionUnspecified = 0;
    public const long PositionBack = 1;
    public const long PositionFront = 2;
}
