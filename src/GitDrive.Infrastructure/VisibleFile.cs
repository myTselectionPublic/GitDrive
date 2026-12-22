using System.Runtime.InteropServices;
using GitDrive.Application;
namespace GitDrive.Infrastructure;

internal static class VisibleFile
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Information
    {
        public uint Attributes, CreatedLow, CreatedHigh, AccessLow, AccessHigh, WriteLow, WriteHigh,
            Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, out Information info);

    internal static void Check(FileStream input, string name)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (!GetFileInformationByHandle(input.SafeFileHandle, out var info))
            throw new FileIssueException(name, "Cannot verify file identity", "Check access to the original drive");
        if (info.Links > 1)
            throw new FileIssueException(name, "Multiple hard links", "Use an independent copy before syncing");
    }
}
