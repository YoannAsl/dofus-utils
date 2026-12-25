using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AtelierDofus.Screenshots;

internal static partial class HiddenDesktop
{
    private const string Mark = "ATELIER_SCREENSHOTS_HIDDEN";
    private const uint AllAccess = 0x10000000;
    private const uint CreateSuspended = 0x00000004;
    private const int UseStandardHandles = 0x00000100;
    private const uint Inherit = 0x00000001;
    private const int ExtendedLimits = 9;
    private const uint KillOnJobClose = 0x00002000;
    private const uint Finished = 0;

    public static bool IsCurrent => Environment.GetEnvironmentVariable(Mark) is not null;

    public static unsafe int? RunAgain(TimeSpan longest)
    {
        var name = $"captures-{Environment.ProcessId}";
        var station = Check(CreateWindowStation(null, 0, AllAccess, 0));
        Check(SetProcessWindowStation(station));
        Check(CreateDesktop(name, 0, 0, 0, AllAccess, 0));
        Environment.SetEnvironmentVariable(Mark, "1");

        var job = Check(CreateJobObject(0, null));
        var limits = new JobLimits { Flags = KillOnJobClose };
        Check(SetInformationJobObject(job, ExtendedLimits, &limits, sizeof(JobLimits)));

        fixed (char* desktop = $"{NameOf(station)}\\{name}")
        {
            var startup = new StartupInfo { Size = sizeof(StartupInfo), Desktop = desktop, Flags = UseStandardHandles, Output = Inherited(-11), Error = Inherited(-12) };
            Check(CreateProcess(Environment.ProcessPath, Marshal.PtrToStringUni(GetCommandLine())!.ToCharArray(), 0, 0, true, CreateSuspended, 0, null, &startup, out var child));
            Check(AssignProcessToJobObject(job, child.Process));
            ResumeThread(child.Thread);
            if (WaitForSingleObject(child.Process, (uint)longest.TotalMilliseconds) != Finished) return null;
            Check(GetExitCodeProcess(child.Process, out var code));
            return code;
        }
    }

    private static nint Inherited(int standardHandle)
    {
        var handle = GetStdHandle(standardHandle);
        SetHandleInformation(handle, Inherit, Inherit);
        return handle;
    }

    private static unsafe string NameOf(nint station)
    {
        const int name = 2;
        var buffer = stackalloc char[256];
        Check(GetUserObjectInformation(station, name, buffer, 256 * sizeof(char), out _));
        return new(buffer);
    }

    private static nint Check(nint handle) => handle != 0 ? handle : throw new Win32Exception();

    private static void Check(bool succeeded)
    {
        if (!succeeded) throw new Win32Exception();
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct StartupInfo
    {
        public int Size;
        public nint Reserved;
        public char* Desktop;
        public nint Title;
        public fixed int Placement[7];
        public int Flags;
        public int Show;
        public nint ReservedToo;
        public nint Input;
        public nint Output;
        public nint Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process;
        public nint Thread;
        public int ProcessId;
        public int ThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct JobLimits
    {
        public fixed long Times[2];
        public uint Flags;
        public fixed long Unused[15];
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowStationW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowStation(string? name, uint flags, uint access, nint security);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessWindowStation(nint station);

    [LibraryImport("user32.dll", EntryPoint = "CreateDesktopW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDesktop(string name, nint device, nint mode, uint flags, uint access, nint security);

    [LibraryImport("user32.dll", EntryPoint = "GetUserObjectInformationW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetUserObjectInformation(nint handle, int index, void* value, int size, out int needed);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateJobObject(nint security, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetInformationJobObject(nint job, int kind, void* value, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint process);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcess(string? application, [In] char[] commandLine, nint process, nint thread, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, nint environment, string? directory, StartupInfo* startup, out ProcessInfo created);

    [LibraryImport("kernel32.dll", EntryPoint = "GetCommandLineW")]
    private static partial nint GetCommandLine();

    [LibraryImport("kernel32.dll")]
    private static partial uint ResumeThread(nint thread);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(nint process, out int code);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetStdHandle(int handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetHandleInformation(nint handle, uint mask, uint flags);
}
