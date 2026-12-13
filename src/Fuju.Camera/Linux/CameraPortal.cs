using System.Runtime.InteropServices;

namespace Fuju.Camera.Linux;

/// <summary>
/// The desktop portal's camera interface (<c>org.freedesktop.portal.Camera</c>) through libdbus, opened at run time:
/// what a sandboxed application asks for access with, and receives its PipeWire remote from. Every call blocks, so
/// the backend makes them on a thread of its own.
/// </summary>
internal static unsafe class CameraPortal
{
    private const int BusSession = 0;
    private const int TypeArray = 'a';
    private const int TypeDictEntry = 'e';
    private const int TypeVariant = 'v';
    private const int TypeString = 's';
    private const int TypeUInt32 = 'u';
    private const int TypeBoolean = 'b';
    private const int TypeUnixFd = 'h';
    private const int IterSize = 128;
    private const int ErrorSize = 64;

    private static readonly delegate* unmanaged<void*, void> s_errorInit;
    private static readonly delegate* unmanaged<void*, void> s_errorFree;
    private static readonly delegate* unmanaged<int, void*, nint> s_busGetPrivate;
    private static readonly delegate* unmanaged<nint, uint, void> s_setExitOnDisconnect;
    private static readonly delegate* unmanaged<nint, void> s_connectionClose;
    private static readonly delegate* unmanaged<nint, void> s_connectionUnref;
    private static readonly delegate* unmanaged<nint, byte*> s_uniqueName;
    private static readonly delegate* unmanaged<nint, byte*, void*, void> s_addMatch;
    private static readonly delegate* unmanaged<byte*, byte*, byte*, byte*, nint> s_newMethodCall;
    private static readonly delegate* unmanaged<nint, void*, void> s_iterInitAppend;
    private static readonly delegate* unmanaged<void*, int, void*, uint> s_iterAppendBasic;
    private static readonly delegate* unmanaged<void*, int, byte*, void*, uint> s_iterOpenContainer;
    private static readonly delegate* unmanaged<void*, void*, uint> s_iterCloseContainer;
    private static readonly delegate* unmanaged<nint, nint, int, void*, nint> s_sendWithReplyAndBlock;
    private static readonly delegate* unmanaged<nint, void*, uint> s_iterInit;
    private static readonly delegate* unmanaged<void*, int> s_iterGetArgType;
    private static readonly delegate* unmanaged<void*, void*, void> s_iterGetBasic;
    private static readonly delegate* unmanaged<void*, void*, void> s_iterRecurse;
    private static readonly delegate* unmanaged<nint, void> s_messageUnref;
    private static readonly delegate* unmanaged<nint, int, uint> s_readWrite;
    private static readonly delegate* unmanaged<nint, nint> s_popMessage;
    private static readonly delegate* unmanaged<nint, byte*, byte*, uint> s_isSignal;
    private static readonly delegate* unmanaged<nint, byte*> s_getPath;
    private static readonly bool s_available;

    static CameraPortal()
    {
        nint library = RuntimeLibrary.Open("libdbus-1.so.3");
        if (library == 0)
            return;
        bool complete = true;
        s_errorInit = (delegate* unmanaged<void*, void>)RuntimeLibrary.Export(library, "dbus_error_init", ref complete);
        s_errorFree = (delegate* unmanaged<void*, void>)RuntimeLibrary.Export(library, "dbus_error_free", ref complete);
        s_busGetPrivate = (delegate* unmanaged<int, void*, nint>)RuntimeLibrary.Export(library, "dbus_bus_get_private", ref complete);
        s_setExitOnDisconnect = (delegate* unmanaged<nint, uint, void>)RuntimeLibrary.Export(library, "dbus_connection_set_exit_on_disconnect", ref complete);
        s_connectionClose = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "dbus_connection_close", ref complete);
        s_connectionUnref = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "dbus_connection_unref", ref complete);
        s_uniqueName = (delegate* unmanaged<nint, byte*>)RuntimeLibrary.Export(library, "dbus_bus_get_unique_name", ref complete);
        s_addMatch = (delegate* unmanaged<nint, byte*, void*, void>)RuntimeLibrary.Export(library, "dbus_bus_add_match", ref complete);
        s_newMethodCall = (delegate* unmanaged<byte*, byte*, byte*, byte*, nint>)RuntimeLibrary.Export(library, "dbus_message_new_method_call", ref complete);
        s_iterInitAppend = (delegate* unmanaged<nint, void*, void>)RuntimeLibrary.Export(library, "dbus_message_iter_init_append", ref complete);
        s_iterAppendBasic = (delegate* unmanaged<void*, int, void*, uint>)RuntimeLibrary.Export(library, "dbus_message_iter_append_basic", ref complete);
        s_iterOpenContainer = (delegate* unmanaged<void*, int, byte*, void*, uint>)RuntimeLibrary.Export(library, "dbus_message_iter_open_container", ref complete);
        s_iterCloseContainer = (delegate* unmanaged<void*, void*, uint>)RuntimeLibrary.Export(library, "dbus_message_iter_close_container", ref complete);
        s_sendWithReplyAndBlock = (delegate* unmanaged<nint, nint, int, void*, nint>)RuntimeLibrary.Export(library, "dbus_connection_send_with_reply_and_block", ref complete);
        s_iterInit = (delegate* unmanaged<nint, void*, uint>)RuntimeLibrary.Export(library, "dbus_message_iter_init", ref complete);
        s_iterGetArgType = (delegate* unmanaged<void*, int>)RuntimeLibrary.Export(library, "dbus_message_iter_get_arg_type", ref complete);
        s_iterGetBasic = (delegate* unmanaged<void*, void*, void>)RuntimeLibrary.Export(library, "dbus_message_iter_get_basic", ref complete);
        s_iterRecurse = (delegate* unmanaged<void*, void*, void>)RuntimeLibrary.Export(library, "dbus_message_iter_recurse", ref complete);
        s_messageUnref = (delegate* unmanaged<nint, void>)RuntimeLibrary.Export(library, "dbus_message_unref", ref complete);
        s_readWrite = (delegate* unmanaged<nint, int, uint>)RuntimeLibrary.Export(library, "dbus_connection_read_write", ref complete);
        s_popMessage = (delegate* unmanaged<nint, nint>)RuntimeLibrary.Export(library, "dbus_connection_pop_message", ref complete);
        s_isSignal = (delegate* unmanaged<nint, byte*, byte*, uint>)RuntimeLibrary.Export(library, "dbus_message_is_signal", ref complete);
        s_getPath = (delegate* unmanaged<nint, byte*>)RuntimeLibrary.Export(library, "dbus_message_get_path", ref complete);
        s_available = complete;
    }

    /// <summary>Whether the application runs in a sandbox (Flatpak or Snap), where cameras come through the portal.</summary>
    public static bool IsSandboxed => File.Exists("/.flatpak-info") || Environment.GetEnvironmentVariable("SNAP") is not null;

    /// <summary>Whether libdbus is there and the session bus has a portal with the camera interface.</summary>
    public static bool IsAvailable()
    {
        if (!s_available)
            return false;
        nint connection = Connect();
        if (connection == 0)
            return false;
        try
        {
            return IsCameraPresent(connection) is not null;
        }
        finally
        {
            Disconnect(connection);
        }
    }

    /// <summary>
    /// Asks for the camera (<c>AccessCamera</c>) and waits for the answer: 0 granted, 1 denied, 2 dismissed, -1 when
    /// there is no portal. When granted, <paramref name="remote"/> is the PipeWire remote's descriptor, else -1.
    /// </summary>
    public static int RequestAccess(out int remote)
    {
        remote = -1;
        if (!s_available)
            return -1;
        nint connection = Connect();
        if (connection == 0)
            return -1;
        try
        {
            string token = "fuju_camera_" + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string sender = (RuntimeLibrary.String(s_uniqueName(connection)) ?? "").TrimStart(':').Replace('.', '_');
            string requestPath = $"/org/freedesktop/portal/desktop/request/{sender}/{token}";

            // Subscribed before the call: the answer may come before the call returns.
            byte* rule = RuntimeLibrary.Utf8($"type='signal',interface='org.freedesktop.portal.Request',member='Response',path='{requestPath}'");
            byte* error = stackalloc byte[ErrorSize];
            s_errorInit(error);
            s_addMatch(connection, rule, error);
            s_errorFree(error);
            NativeMemory.Free(rule);

            nint reply = Call(connection, "AccessCamera", token);
            if (reply == 0)
                return -1;
            s_messageUnref(reply);

            int response = WaitForResponse(connection, requestPath);
            if (response == 0)
            {
                nint fdReply = Call(connection, "OpenPipeWireRemote", null);
                if (fdReply != 0)
                {
                    byte* iter = stackalloc byte[IterSize];
                    if (s_iterInit(fdReply, iter) != 0 && s_iterGetArgType(iter) == TypeUnixFd)
                    {
                        int fd;
                        s_iterGetBasic(iter, &fd);
                        remote = fd;
                    }

                    s_messageUnref(fdReply);
                }
            }

            return response;
        }
        finally
        {
            Disconnect(connection);
        }
    }

    private static nint Connect()
    {
        byte* error = stackalloc byte[ErrorSize];
        s_errorInit(error);
        nint connection = s_busGetPrivate(BusSession, error);
        s_errorFree(error);
        if (connection != 0)
            s_setExitOnDisconnect(connection, 0);
        return connection;
    }

    private static void Disconnect(nint connection)
    {
        s_connectionClose(connection);
        s_connectionUnref(connection);
    }

    /// <summary>The portal's <c>IsCameraPresent</c> property; null when the portal or its camera interface is missing.</summary>
    private static bool? IsCameraPresent(nint connection)
    {
        nint message;
        fixed (byte* destination = "org.freedesktop.portal.Desktop\0"u8)
        fixed (byte* path = "/org/freedesktop/portal/desktop\0"u8)
        fixed (byte* iface = "org.freedesktop.DBus.Properties\0"u8)
        fixed (byte* method = "Get\0"u8)
            message = s_newMethodCall(destination, path, iface, method);
        if (message == 0)
            return null;
        byte* iter = stackalloc byte[IterSize];
        s_iterInitAppend(message, iter);
        AppendString(iter, "org.freedesktop.portal.Camera");
        AppendString(iter, "IsCameraPresent");
        nint reply = Send(connection, message);
        if (reply == 0)
            return null;
        try
        {
            byte* variant = stackalloc byte[IterSize];
            if (s_iterInit(reply, iter) == 0 || s_iterGetArgType(iter) != TypeVariant)
                return null;
            s_iterRecurse(iter, variant);
            if (s_iterGetArgType(variant) != TypeBoolean)
                return null;
            uint value;
            s_iterGetBasic(variant, &value);
            return value != 0;
        }
        finally
        {
            s_messageUnref(reply);
        }
    }

    /// <summary>Calls a method of the camera interface with an options dictionary holding a handle token, if any.</summary>
    private static nint Call(nint connection, string method, string? handleToken)
    {
        nint message;
        byte* name = RuntimeLibrary.Utf8(method);
        fixed (byte* destination = "org.freedesktop.portal.Desktop\0"u8)
        fixed (byte* path = "/org/freedesktop/portal/desktop\0"u8)
        fixed (byte* iface = "org.freedesktop.portal.Camera\0"u8)
            message = s_newMethodCall(destination, path, iface, name);
        NativeMemory.Free(name);
        if (message == 0)
            return 0;

        byte* iter = stackalloc byte[IterSize];
        byte* dict = stackalloc byte[IterSize];
        s_iterInitAppend(message, iter);
        fixed (byte* signature = "{sv}\0"u8)
            s_iterOpenContainer(iter, TypeArray, signature, dict);
        if (handleToken is not null)
        {
            byte* entry = stackalloc byte[IterSize];
            byte* variant = stackalloc byte[IterSize];
            s_iterOpenContainer(dict, TypeDictEntry, null, entry);
            AppendString(entry, "handle_token");
            fixed (byte* signature = "s\0"u8)
                s_iterOpenContainer(entry, TypeVariant, signature, variant);
            AppendString(variant, handleToken);
            s_iterCloseContainer(entry, variant);
            s_iterCloseContainer(dict, entry);
        }

        s_iterCloseContainer(iter, dict);
        return Send(connection, message);
    }

    private static nint Send(nint connection, nint message)
    {
        byte* error = stackalloc byte[ErrorSize];
        s_errorInit(error);
        nint reply = s_sendWithReplyAndBlock(connection, message, 30_000, error);
        s_errorFree(error);
        s_messageUnref(message);
        return reply;
    }

    private static void AppendString(byte* iter, string text)
    {
        byte* value = RuntimeLibrary.Utf8(text);
        s_iterAppendBasic(iter, TypeString, &value);
        NativeMemory.Free(value);
    }

    /// <summary>Reads the bus until the request's <c>Response</c> signal comes; its response code, or 2 if the bus closes.</summary>
    private static int WaitForResponse(nint connection, string requestPath)
    {
        byte* iter = stackalloc byte[IterSize];
        while (s_readWrite(connection, -1) != 0)
        {
            for (nint message; (message = s_popMessage(connection)) != 0;)
            {
                try
                {
                    uint isResponse;
                    fixed (byte* iface = "org.freedesktop.portal.Request\0"u8)
                    fixed (byte* member = "Response\0"u8)
                        isResponse = s_isSignal(message, iface, member);
                    if (isResponse == 0 || RuntimeLibrary.String(s_getPath(message)) != requestPath)
                        continue;
                    if (s_iterInit(message, iter) == 0 || s_iterGetArgType(iter) != TypeUInt32)
                        return 2;
                    uint response;
                    s_iterGetBasic(iter, &response);
                    return (int)response;
                }
                finally
                {
                    s_messageUnref(message);
                }
            }
        }

        return 2;
    }
}
