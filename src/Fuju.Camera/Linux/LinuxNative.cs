using System.Runtime.InteropServices;

namespace Fuju.Camera.Linux;

/// <summary>
/// The C library, opened at run time like every library of the Linux backend: the backend binds nothing at build time,
/// so an application that never runs on Linux, or a Linux system without these libraries, loads none of them.
/// </summary>
internal static unsafe class Libc
{
    public const int ORdWr = 2;
    public const int ONonBlock = 0x800;
    public const int OCloExec = 0x80000;
    public const int ProtRead = 1;
    public const int ProtWrite = 2;
    public const int MapShared = 1;
    public const short PollIn = 1;
    public const short PollErr = 8;
    public const short PollHup = 0x10;
    public const int EPerm = 1;
    public const int ENoEnt = 2;
    public const int EIntr = 4;
    public const int EIo = 5;
    public const int ENxIo = 6;
    public const int EAgain = 11;
    public const int EAcces = 13;
    public const int EBusy = 16;
    public const int ENoDev = 19;
    public const int EInval = 22;
    public const uint InCreate = 0x100;
    public const uint InDelete = 0x200;
    public const uint InAttrib = 0x4;
    public const int InCloExec = 0x80000;

    private static readonly nint s_library;
    private static readonly delegate* unmanaged<byte*, int, int> s_open;
    private static readonly delegate* unmanaged<int, int> s_close;
    private static readonly delegate* unmanaged<int, nuint, void*, int> s_ioctl;
    private static readonly delegate* unmanaged<void*, nuint, int, int, int, long, void*> s_mmap;
    private static readonly delegate* unmanaged<void*, nuint, int> s_munmap;
    private static readonly delegate* unmanaged<PollFd*, nuint, int, int> s_poll;
    private static readonly delegate* unmanaged<int, void*, nuint, nint> s_read;
    private static readonly delegate* unmanaged<int, void*, nuint, nint> s_write;
    private static readonly delegate* unmanaged<uint, int, int> s_eventfd;
    private static readonly delegate* unmanaged<int, int> s_inotifyInit1;
    private static readonly delegate* unmanaged<int, byte*, uint, int> s_inotifyAddWatch;
    private static readonly delegate* unmanaged<int*> s_errno;

    static Libc()
    {
        if (!OperatingSystem.IsLinux() || !NativeLibrary.TryLoad("libc.so.6", out s_library))
            return;
        s_open = (delegate* unmanaged<byte*, int, int>)Export("open");
        s_close = (delegate* unmanaged<int, int>)Export("close");
        s_ioctl = (delegate* unmanaged<int, nuint, void*, int>)Export("ioctl");
        s_mmap = (delegate* unmanaged<void*, nuint, int, int, int, long, void*>)Export("mmap");
        s_munmap = (delegate* unmanaged<void*, nuint, int>)Export("munmap");
        s_poll = (delegate* unmanaged<PollFd*, nuint, int, int>)Export("poll");
        s_read = (delegate* unmanaged<int, void*, nuint, nint>)Export("read");
        s_write = (delegate* unmanaged<int, void*, nuint, nint>)Export("write");
        s_eventfd = (delegate* unmanaged<uint, int, int>)Export("eventfd");
        s_inotifyInit1 = (delegate* unmanaged<int, int>)Export("inotify_init1");
        s_inotifyAddWatch = (delegate* unmanaged<int, byte*, uint, int>)Export("inotify_add_watch");
        s_errno = (delegate* unmanaged<int*>)Export("__errno_location");
    }

    private static void* Export(string name) => NativeLibrary.TryGetExport(s_library, name, out nint address) ? (void*)address : null;

    /// <summary>Whether every function the backend calls is there.</summary>
    public static bool IsAvailable =>
        s_open != null && s_close != null && s_ioctl != null && s_mmap != null && s_munmap != null && s_poll != null &&
        s_read != null && s_write != null && s_eventfd != null && s_inotifyInit1 != null && s_inotifyAddWatch != null && s_errno != null;

    /// <summary>The calling thread's <c>errno</c>, read right after the call that set it.</summary>
    public static int Errno => *s_errno();

    public static int Open(string path, int flags)
    {
        Span<byte> name = stackalloc byte[(path.Length * 3) + 1];
        int length = System.Text.Encoding.UTF8.GetBytes(path, name);
        name[length] = 0;
        fixed (byte* p = name)
            return s_open(p, flags);
    }

    public static int Close(int fd) => s_close(fd);

    /// <summary><c>ioctl</c>, retried while a signal interrupts it; the error number on failure, else 0.</summary>
    public static int Ioctl(int fd, nuint request, void* argument)
    {
        while (true)
        {
            if (s_ioctl(fd, request, argument) != -1)
                return 0;
            int error = Errno;
            if (error != EIntr)
                return error;
        }
    }

    public static void* Mmap(nuint length, int prot, int flags, int fd, long offset) => s_mmap(null, length, prot, flags, fd, offset);

    public static int Munmap(void* address, nuint length) => s_munmap(address, length);

    public static int Poll(PollFd* fds, int count, int timeout) => s_poll(fds, (nuint)count, timeout);

    public static nint Read(int fd, void* buffer, nuint count) => s_read(fd, buffer, count);

    public static nint Write(int fd, void* buffer, nuint count) => s_write(fd, buffer, count);

    /// <summary>An event file descriptor, close-on-exec and non-blocking: what wakes a thread waiting in poll.</summary>
    public static int EventFd() => s_eventfd(0, OCloExec | ONonBlock);

    /// <summary>Wakes the threads polling an event file descriptor.</summary>
    public static void Signal(int eventFd)
    {
        ulong one = 1;
        s_write(eventFd, &one, sizeof(ulong));
    }

    public static int InotifyInit() => s_inotifyInit1(InCloExec);

    public static int InotifyAddWatch(int fd, string path, uint mask)
    {
        Span<byte> name = stackalloc byte[(path.Length * 3) + 1];
        int length = System.Text.Encoding.UTF8.GetBytes(path, name);
        name[length] = 0;
        fixed (byte* p = name)
            return s_inotifyAddWatch(fd, p, mask);
    }

    /// <summary><c>struct pollfd</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd
    {
        public int Fd;
        public short Events;
        public short Revents;
    }
}

/// <summary>A library opened at run time and the exports looked up in it.</summary>
internal static unsafe class RuntimeLibrary
{
    /// <summary>Opens the first of <paramref name="names"/> that loads; zero for none.</summary>
    public static nint Open(params ReadOnlySpan<string> names)
    {
        if (!OperatingSystem.IsLinux())
            return 0;
        foreach (string name in names)
        {
            if (NativeLibrary.TryLoad(name, out nint handle))
                return handle;
        }

        return 0;
    }

    /// <summary>An export, or null; <paramref name="complete"/> turns false when one is missing.</summary>
    public static void* Export(nint library, string name, ref bool complete)
    {
        if (NativeLibrary.TryGetExport(library, name, out nint address))
            return (void*)address;
        complete = false;
        return null;
    }

    /// <summary>A NUL-terminated UTF-8 copy of a string in native memory, freed with <see cref="NativeMemory.Free"/>.</summary>
    public static byte* Utf8(string text)
    {
        int length = System.Text.Encoding.UTF8.GetByteCount(text);
        byte* buffer = (byte*)NativeMemory.Alloc((nuint)length + 1);
        System.Text.Encoding.UTF8.GetBytes(text, new Span<byte>(buffer, length));
        buffer[length] = 0;
        return buffer;
    }

    /// <summary>A managed string from NUL-terminated UTF-8; null for a null pointer.</summary>
    public static string? String(byte* text) =>
        text == null ? null : System.Text.Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text));
}
