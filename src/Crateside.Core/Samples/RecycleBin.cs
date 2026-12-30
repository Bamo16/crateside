using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;

namespace Crateside.Core.Samples;

/// <summary>
/// Deletes a sample to the recycle bin, never showing a dialog: one would block the drain loop
/// this runs in.
/// </summary>
public static class RecycleBin
{
    private const uint DeleteOperation = 0x0003;

    // NOCONFIRMATION | SILENT | ALLOWUNDO | NOERRORUI | NOCONFIRMMKDIR
    private const ushort SilentAndUndoable = 0x0010 | 0x0004 | 0x0040 | 0x0400 | 0x0200;

    /// <summary>
    /// Removes the file if it is there, recoverably where the platform allows; already gone is
    /// success.
    /// </summary>
    public static void Remove(string path)
    {
        if (!File.Exists(path))
            return;

        if (!OperatingSystem.IsWindows())
        {
            File.Delete(path);
            return;
        }

        if (SendToBin(path) is var code && code is not 0)
            throw new IOException($"{Path.GetFileName(path)} could not be recycled (0x{code:X}).");
    }

    /// <summary>
    /// Why <see cref="Remove"/> would delete the file for good instead, or null when it reaches the
    /// bin. The shell does that without a word, and reports success, on a drive that has no bin or
    /// has it turned off, and for a file larger than the bin.
    /// </summary>
    public static string? Refusal(string path)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        var full = Path.GetFullPath(path);

        if (
            Path.GetPathRoot(full) is not { } root
            || root.StartsWith(@"\\", StringComparison.Ordinal)
        )
            return "a network folder has no Recycle Bin";

        var volume = new StringBuilder(64);

        if (
            new DriveInfo(root).DriveType is not DriveType.Fixed
            || !GetVolumeNameForVolumeMountPoint(root, volume, volume.Capacity)
        )
            return $"the drive {root} has no Recycle Bin";

        return SettingsRefusal(volume.ToString(), root, full);
    }

    [SupportedOSPlatform("windows")]
    private static string? SettingsRefusal(string volume, string root, string full)
    {
        const string Explorer = @"Software\Microsoft\Windows\CurrentVersion";
        var guid = volume[volume.IndexOf('{')..(volume.IndexOf('}') + 1)];
        using var bin = Registry.CurrentUser.OpenSubKey(
            $@"{Explorer}\Explorer\BitBucket\Volume\{guid}"
        );

        if (bin?.GetValue("NukeOnDelete") is 1)
            return $"the Recycle Bin is turned off for {root}";

        foreach (var hive in (RegistryKey[])[Registry.CurrentUser, Registry.LocalMachine])
        {
            using var policy = hive.OpenSubKey($@"{Explorer}\Policies\Explorer");

            if (policy?.GetValue("NoRecycleFiles") is 1)
                return $"the Recycle Bin is turned off for {root}";
        }

        return
            bin?.GetValue("MaxCapacity") is int megabytes
            && File.Exists(full)
            && new FileInfo(full).Length > megabytes * 1024L * 1024L
            ? $"it is larger than the Recycle Bin of {root}"
            : null;
    }

    [DllImport(
        "kernel32.dll",
        CharSet = CharSet.Unicode,
        EntryPoint = "GetVolumeNameForVolumeMountPointW"
    )]
#pragma warning disable SYSLIB1054 // As SHFileOperation below.
    private static extern bool GetVolumeNameForVolumeMountPoint(
        string mountPoint,
        StringBuilder name,
        int length
    );
#pragma warning restore SYSLIB1054

    [SupportedOSPlatform("windows")]
    private static int SendToBin(string path)
    {
        // The shell reads the list as double-null terminated, not as one string.
        var operation = new ShellFileOperation
        {
            Function = DeleteOperation,
            From = path + '\0' + '\0',
            Flags = SilentAndUndoable,
        };

        return SHFileOperation(ref operation);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileOperation
    {
        public IntPtr Window;
        public uint Function;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string From;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? To;

        public ushort Flags;

        [MarshalAs(UnmanagedType.Bool)]
        public bool Aborted;

        public IntPtr NameMappings;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? ProgressTitle;
    }

#pragma warning disable SYSLIB1054 // LibraryImport cannot marshal this struct's string fields.
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref ShellFileOperation operation);
#pragma warning restore SYSLIB1054
}
