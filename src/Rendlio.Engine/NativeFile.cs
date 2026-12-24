using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Rendlio.Engine;

/// <summary>
/// Which file a path leads to, as the operating system numbers it: the volume, and the file's number
/// on that volume.
/// </summary>
/// <param name="Volume">Windows: the volume's serial number. Linux and macOS: the device.</param>
/// <param name="High">The upper half of the file's number; zero where 64 bits hold it.</param>
/// <param name="Low">The lower half: the NTFS file id, or the inode.</param>
internal readonly record struct FileKey(ulong Volume, ulong High, ulong Low);

/// <summary>
/// Two questions about a file that .NET does not answer: which one is it, and may it be replaced? The
/// one type outside <c>Rendlio.Text</c> and <c>Rendlio.Recalc</c> that FS-12 §13 lets declare a
/// P/Invoke.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which file it is, asked of the file and never of its name</b>, because a name has more spellings than a program
/// can list: <c>\\?\</c>, <c>\\.\</c>, a <c>subst</c> drive, <c>\\?\Volume{…}\</c>, a share of this
/// same machine, a short 8.3 name, a junction, a link, a bind mount.
/// </para>
/// <para>
/// <b>Nothing is read or changed.</b> For the first question Windows opens the file with no access at
/// all, which it grants however another program holds it; Linux and macOS only look the path up.
/// </para>
/// <para>
/// <b>Never throws.</b> A file system without file numbers, an old kernel or a C library without the
/// call gives no key, and <see cref="OutputPathIdentity"/> then compares the text.
/// </para>
/// </remarks>
internal static class NativeFile
{
    /// <summary>The longest path Windows takes without the <c>\\?\</c> prefix.</summary>
    private const int MaxShortPath = 260;

    private const uint NoAccess = 0;
    private const uint DeleteAccess = 0x0001_0000;
    private const uint ShareNothing = 0;
    private const uint ShareEverything = 0x7;
    private const uint OpenExisting = 3;

    /// <summary>Without it Windows does not open a directory.</summary>
    private const uint BackupSemantics = 0x0200_0000;

    /// <summary>A link itself and not what it leads to: a rename replaces the link.</summary>
    private const uint OpenLink = 0x0020_0000;

    private const int FileIdInfoClass = 18;

    private const int CurrentDirectory = -100;
    private const uint StatxInode = 0x100;

    /// <summary>The key of the file or directory a path leads to, links followed.</summary>
    /// <param name="fullPath">An absolute path.</param>
    /// <returns>The key, or null when there is no such file or the system does not say.</returns>
    internal static FileKey? KeyOf(string fullPath)
    {
        // Asked first of .NET, which keeps Windows from opening its "no disk in the drive" window.
        if (!Path.Exists(fullPath))
        {
            return null;
        }

        try
        {
            FileKey? key = OperatingSystem.IsWindows() ? ReadWindows(fullPath)
                : OperatingSystem.IsLinux() ? ReadLinux(fullPath)
                : OperatingSystem.IsMacOS() ? ReadMac(fullPath)
                : null;

            // Zero, and all ones on Windows, are how a file system says that it has no numbers. Two
            // files that both answer so are not one file.
            return key is { High: 0, Low: 0 } or { High: ulong.MaxValue, Low: ulong.MaxValue } ? null : key;
        }
        catch (Exception failure) when (failure is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Whether a rename onto a path is certain to be refused, so far as can be seen now.</summary>
    /// <param name="fullPath">An absolute path, of a file that may or may not exist.</param>
    /// <returns>
    /// True for a folder in the way and, on Windows, for a file that is read-only, that this account
    /// may not replace or that any program has open. False is no promise: a program can open the file
    /// a moment later.
    /// </returns>
    /// <remarks>
    /// Windows refuses to rename over a file that is open anywhere, whatever the program that holds it
    /// allows others to do (measured), and it needs the right to delete the file. An open that asks for
    /// that right and shares nothing fails for the same reasons. Linux and macOS do not ask the file.
    /// </remarks>
    internal static bool RefusesReplacement(string fullPath)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(fullPath);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Nothing there, which nothing needs to replace; or no answer, and the rename will say.
            return false;
        }

        if (!OperatingSystem.IsWindows())
        {
            return attributes.HasFlag(FileAttributes.Directory) && !attributes.HasFlag(FileAttributes.ReparsePoint);
        }

        if ((attributes & (FileAttributes.Directory | FileAttributes.ReadOnly)) != 0)
        {
            return true;
        }

        using SafeFileHandle handle = CreateFile(
            Extended(fullPath), DeleteAccess, ShareNothing, 0, OpenExisting, BackupSemantics | OpenLink, 0);
        return handle.IsInvalid && File.Exists(fullPath);
    }

    private static FileKey? ReadWindows(string path)
    {
        using SafeFileHandle handle =
            CreateFile(Extended(path), NoAccess, ShareEverything, 0, OpenExisting, BackupSemantics, 0);
        if (handle.IsInvalid)
        {
            return null;
        }

        if (GetFileInformationByHandleEx(handle, FileIdInfoClass, out FileIdInfo id, Marshal.SizeOf<FileIdInfo>()))
        {
            return new FileKey(id.Volume, id.High, id.Low);
        }

        // The 64-bit question every file system answers that does not know the 128-bit one (FAT, and
        // some shares). Two files on one volume are always answered by the same one of the two.
        return GetFileInformationByHandle(handle, out ByHandleFileInformation old)
            ? new FileKey(old.Volume, 0, ((ulong)old.IndexHigh << 32) | old.IndexLow)
            : null;
    }

    private static FileKey? ReadLinux(string path) =>
        Statx(CurrentDirectory, path, 0, StatxInode, out LinuxStatx answer) == 0
            && (answer.Mask & StatxInode) != 0
            ? new FileKey(((ulong)answer.DeviceMajor << 32) | answer.DeviceMinor, 0, answer.Inode)
            : null;

    private static FileKey? ReadMac(string path)
    {
        // One structure and two names for the call: Intel kept the plain name for the old one with
        // 32-bit inodes.
        int status = RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? StatMacIntel(path, out MacStat answer)
            : StatMac(path, out answer);

        return status == 0 ? new FileKey(answer.Device, 0, answer.Inode) : null;
    }

    /// <summary>A long path in the form Windows takes, which is what .NET does before its own calls.</summary>
    private static string Extended(string path) =>
        path.Length < MaxShortPath || path.StartsWith(@"\\?\", StringComparison.Ordinal)
            || path.StartsWith(@"\\.\", StringComparison.Ordinal)
            || path.StartsWith(@"\??\", StringComparison.Ordinal)
            ? path
            : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFile(
        string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle file, int infoClass, out FileIdInfo info, int size);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleFileInformation info);

    // statx and not stat: its structure is the same on every processor and in every C library.
    [DllImport("libc", EntryPoint = "statx", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Statx(
        int directory,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags,
        uint mask,
        out LinuxStatx answer);

    [DllImport("libc", EntryPoint = "stat", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int StatMac([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out MacStat answer);

    [DllImport("libc", EntryPoint = "stat$INODE64", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int StatMacIntel([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out MacStat answer);

    /// <summary><c>FILE_ID_INFO</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct FileIdInfo
    {
        public readonly ulong Volume;
        public readonly ulong Low;
        public readonly ulong High;
    }

    /// <summary><c>BY_HANDLE_FILE_INFORMATION</c>, the fields read here.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 52)]
    private readonly struct ByHandleFileInformation
    {
        [FieldOffset(28)]
        public readonly uint Volume;

        [FieldOffset(44)]
        public readonly uint IndexHigh;

        [FieldOffset(48)]
        public readonly uint IndexLow;
    }

    /// <summary><c>struct statx</c>, the fields read here.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private readonly struct LinuxStatx
    {
        [FieldOffset(0)]
        public readonly uint Mask;

        [FieldOffset(32)]
        public readonly ulong Inode;

        [FieldOffset(136)]
        public readonly uint DeviceMajor;

        [FieldOffset(140)]
        public readonly uint DeviceMinor;
    }

    /// <summary>macOS's <c>struct stat</c> with 64-bit inodes, the fields read here.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private readonly struct MacStat
    {
        [FieldOffset(0)]
        public readonly uint Device;

        [FieldOffset(8)]
        public readonly ulong Inode;
    }
}
