using System.Runtime.InteropServices;

namespace Fuju.Glass;

/// <summary>
/// Read-only macOS system preference helpers for Liquid Glass appearance.
/// </summary>
/// <remarks>
/// <para>
/// <c>NSGlassTintAmount</c> is the macOS global preference key (<c>NSGlobalDomain</c>) accessed read-only via the
/// public <c>CFPreferencesCopyValue</c> API with <c>kCFPreferencesAnyApplication</c>,
/// <c>kCFPreferencesCurrentUser</c>, and <c>kCFPreferencesAnyHost</c>. It is separate from explicit style switches
/// (<see cref="GlassMaterial.Clear"/> and <see cref="GlassMaterial.Identity"/>).
/// </para>
/// <para>
/// Mounted glass surfaces read reduced-transparency state from Fuju's cross-platform
/// <see cref="Fuju.Graphics.PaintContext.ReducesTransparency"/>,
/// <see cref="Fuju.WindowHost.ReducesTransparency"/>, and
/// <see cref="Fuju.Theming.AppTheme.ReducesTransparency"/> across Windows, macOS, and iOS.
/// <c>NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceTransparency</c> serves as the unmounted macOS fallback.
/// </para>
/// <para>
/// Symbols are loaded once via <see cref="NativeLibrary"/> and invoked through unmanaged function pointers so the
/// assembly stays Native AOT compatible and issues zero native calls on non-macOS platforms.
/// </para>
/// </remarks>
internal static unsafe partial class MacGlassPreferences
{
    private const string CoreFoundationPath = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string AppKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string ObjCPath = "/usr/lib/libobjc.A.dylib";
    private const nint CFNumberDoubleType = 13;

    private static bool s_cfInitialized;
    private static bool s_cfAvailable;
    private static void* s_anyApplication;
    private static void* s_currentUser;
    private static void* s_anyHost;
    private static delegate* unmanaged<void*, char*, nint, void*> s_cfStringCreateWithCharacters;
    private static delegate* unmanaged<void*, void*, void*, void*, void*> s_cfPreferencesCopyValue;
    private static delegate* unmanaged<void*, nuint> s_cfGetTypeID;
    private static delegate* unmanaged<nuint> s_cfNumberGetTypeID;
    private static delegate* unmanaged<void*, nint, void*, byte> s_cfNumberGetValue;
    private static delegate* unmanaged<void*, void> s_cfRelease;

    private static bool s_appKitInitialized;
    private static bool s_appKitAvailable;
    private static void* s_objcMsgSend;
    private static nint s_nsWorkspaceClass;
    private static nint s_selSharedWorkspace;
    private static nint s_selShouldReduceTransparency;

    /// <summary>
    /// Reads the <c>NSGlassTintAmount</c> real value from the macOS user/any-application/any-host preference
    /// domain via <c>CFPreferencesCopyValue</c>, clamped to <c>[0, 1]</c>, or <see langword="null"/> when absent,
    /// non-numeric, or running outside macOS.
    /// </summary>
    internal static float? TryReadTintAmount()
    {
        if (!OperatingSystem.IsMacOS() || !EnsureCoreFoundation())
            return null;

        const string KeyName = "NSGlassTintAmount";
        void* key;
        fixed (char* pKey = KeyName)
            key = s_cfStringCreateWithCharacters(null, pKey, KeyName.Length);

        if (key == null)
            return null;

        try
        {
            void* value = s_cfPreferencesCopyValue(key, s_anyApplication, s_currentUser, s_anyHost);
            if (value == null)
                return null;

            try
            {
                if (s_cfGetTypeID(value) != s_cfNumberGetTypeID())
                    return null;

                double number = 0.0;
                if (s_cfNumberGetValue(value, CFNumberDoubleType, &number) == 0 || !double.IsFinite(number))
                    return null;

                return Math.Clamp((float)number, 0f, 1f);
            }
            finally
            {
                s_cfRelease(value);
            }
        }
        finally
        {
            s_cfRelease(key);
        }
    }

    /// <summary>
    /// Reads the macOS AppKit accessibility preference
    /// <c>NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceTransparency</c> (<see langword="false"/> outside
    /// macOS) for unmounted fallback when <see cref="Fuju.Theming.AppTheme.ReducesTransparency"/> is unset.
    /// </summary>
    internal static bool ReadReducesTransparency()
    {
        if (!OperatingSystem.IsMacOS() || !EnsureAppKit())
            return false;

        nint workspace = ((delegate* unmanaged<nint, nint, nint>)s_objcMsgSend)(s_nsWorkspaceClass, s_selSharedWorkspace);
        if (workspace == 0)
            return false;

        return ((delegate* unmanaged<nint, nint, byte>)s_objcMsgSend)(workspace, s_selShouldReduceTransparency) != 0;
    }

    private static bool EnsureCoreFoundation()
    {
        if (s_cfInitialized)
            return s_cfAvailable;

        s_cfInitialized = true;
        if (!NativeLibrary.TryLoad(CoreFoundationPath, out nint cf))
            return false;

        if (!TryGetDerefSymbol(cf, "kCFPreferencesAnyApplication", out s_anyApplication) ||
            !TryGetDerefSymbol(cf, "kCFPreferencesCurrentUser", out s_currentUser) ||
            !TryGetDerefSymbol(cf, "kCFPreferencesAnyHost", out s_anyHost))
        {
            return false;
        }

        if (!NativeLibrary.TryGetExport(cf, "CFStringCreateWithCharacters", out nint createStr) ||
            !NativeLibrary.TryGetExport(cf, "CFPreferencesCopyValue", out nint copyVal) ||
            !NativeLibrary.TryGetExport(cf, "CFGetTypeID", out nint getTypeId) ||
            !NativeLibrary.TryGetExport(cf, "CFNumberGetTypeID", out nint numTypeId) ||
            !NativeLibrary.TryGetExport(cf, "CFNumberGetValue", out nint numGetVal) ||
            !NativeLibrary.TryGetExport(cf, "CFRelease", out nint release))
        {
            return false;
        }

        s_cfStringCreateWithCharacters = (delegate* unmanaged<void*, char*, nint, void*>)createStr;
        s_cfPreferencesCopyValue = (delegate* unmanaged<void*, void*, void*, void*, void*>)copyVal;
        s_cfGetTypeID = (delegate* unmanaged<void*, nuint>)getTypeId;
        s_cfNumberGetTypeID = (delegate* unmanaged<nuint>)numTypeId;
        s_cfNumberGetValue = (delegate* unmanaged<void*, nint, void*, byte>)numGetVal;
        s_cfRelease = (delegate* unmanaged<void*, void>)release;

        s_cfAvailable = true;
        return true;
    }

    private static bool EnsureAppKit()
    {
        if (s_appKitInitialized)
            return s_appKitAvailable;

        s_appKitInitialized = true;
        if (!NativeLibrary.TryLoad(AppKitPath, out _) ||
            !NativeLibrary.TryLoad(ObjCPath, out nint objc))
        {
            return false;
        }

        if (!NativeLibrary.TryGetExport(objc, "objc_getClass", out nint getClassAddr) ||
            !NativeLibrary.TryGetExport(objc, "sel_registerName", out nint selRegisterAddr) ||
            !NativeLibrary.TryGetExport(objc, "objc_msgSend", out nint msgSendAddr))
        {
            return false;
        }

        var objcGetClass = (delegate* unmanaged<byte*, nint>)getClassAddr;
        var selRegisterName = (delegate* unmanaged<byte*, nint>)selRegisterAddr;

        nint wsClass;
        fixed (byte* pName = "NSWorkspace\0"u8)
            wsClass = objcGetClass(pName);

        if (wsClass == 0)
            return false;

        nint selShared;
        fixed (byte* pSel = "sharedWorkspace\0"u8)
            selShared = selRegisterName(pSel);

        nint selReduce;
        fixed (byte* pSel = "accessibilityDisplayShouldReduceTransparency\0"u8)
            selReduce = selRegisterName(pSel);

        if (selShared == 0 || selReduce == 0)
            return false;

        s_objcMsgSend = (void*)msgSendAddr;
        s_nsWorkspaceClass = wsClass;
        s_selSharedWorkspace = selShared;
        s_selShouldReduceTransparency = selReduce;
        s_appKitAvailable = true;
        return true;
    }

    private static bool TryGetDerefSymbol(nint library, string name, out void* target)
    {
        if (NativeLibrary.TryGetExport(library, name, out nint symbolAddr) && symbolAddr != 0)
        {
            target = *(void**)symbolAddr;
            return target != null;
        }

        target = null;
        return false;
    }
}
