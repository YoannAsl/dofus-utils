using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AtelierDofus.Screenshots;

internal static partial class FolderIdentity
{
    private const uint ShareAll = 7;
    private const uint OpenExisting = 3;
    private const uint AllowFolders = 0x02000000;

    public static bool IsWithin(string folder, string parent)
    {
        var wanted = Of(parent);
        for (var current = new DirectoryInfo(folder); current is not null; current = current.Parent)
        {
            if (current.FullName.TrimEnd('\\').Equals(parent, StringComparison.OrdinalIgnoreCase)) return true;
            if (wanted is not null && Of(current.FullName) == wanted) return true;
        }
        return false;
    }

    private static (uint Volume, uint High, uint Low)? Of(string folder)
    {
        using var handle = CreateFile(folder, 0, ShareAll, 0, OpenExisting, AllowFolders, 0);
        return !handle.IsInvalid && GetFileInformationByHandle(handle, out var found) ? (found.Volume, found.IndexHigh, found.IndexLow) : null;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileInformation
    {
        public uint Attributes;
        public long Created;
        public long Accessed;
        public long Written;
        public uint Volume;
        public uint SizeHigh;
        public uint SizeLow;
        public uint Links;
        public uint IndexHigh;
        public uint IndexLow;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
}
