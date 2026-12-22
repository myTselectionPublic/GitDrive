using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GitDrive.Desktop;

internal sealed class StartupShortcut(string directory, string profile, string executable, bool portable = false)
{
    internal static string ProfileKey(string path) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).ToUpperInvariant())))[..24];

    internal bool Exists => File.Exists(LinkPath);
    private string LinkPath => Path.Combine(directory, $"GitDrive-{ProfileKey(profile)}.lnk");
    private string Arguments => portable ? "--background" : $"--background --data-dir \"{Path.TrimEndingDirectorySeparator(profile)}\"";
    private const string Description = "GitDrive · Start this profile in the tray";

    // null reads the current state. Only update a shortcut marked for this exact profile.
    public bool Apply(bool? enabled = null)
    {
        if (!Path.IsPathFullyQualified(directory)) throw new IOException("Windows Startup folder is unavailable.");
        var exists = File.Exists(LinkPath);
        if (!exists && enabled != true) return false;
        if (exists && File.GetAttributes(LinkPath).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The startup shortcut is a symbolic link.");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            dynamic link = shell.CreateShortcut(LinkPath);
            try
            {
                if (exists && (link.Description != Description || !string.Equals((string)link.Arguments, Arguments, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("A different shortcut occupies the GitDrive startup path.");
                if (enabled == false) { File.Delete(LinkPath); return false; }
                if (enabled == true)
                {
                    link.TargetPath = executable;
                    link.WorkingDirectory = Path.GetDirectoryName(executable);
                    link.Arguments = Arguments;
                    link.Description = Description;
                    link.Save();
                }
                return string.Equals((string)link.TargetPath, executable, StringComparison.OrdinalIgnoreCase);
            }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    internal static void SmokeTest(string directory)
    {
        Directory.CreateDirectory(directory);
        var profile = Path.Combine(directory, "Test profile é");
        var link = new StartupShortcut(directory, profile, Environment.ProcessPath!);
        var moved = new StartupShortcut(directory, profile, Path.Combine(directory, "new copy.exe"));
        if (link.Apply() || !link.Apply(true) || !link.Apply() || moved.Apply() ||
            !moved.Apply(true) || link.Apply() || !moved.Apply() || moved.Apply(false) || File.Exists(link.LinkPath))
            throw new IOException("Startup shortcut round trip failed.");
        var shared = new StartupShortcut(directory, profile, Environment.ProcessPath!, true);
        if (!shared.Apply(true) || !shared.Apply() || shared.Apply(false) || shared.Exists)
            throw new IOException("Portable shortcut round trip failed.");
    }
}
