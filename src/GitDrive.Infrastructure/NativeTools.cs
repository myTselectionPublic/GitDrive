using System.Diagnostics;
using System.Text.Json;
using System.Reflection;

namespace GitDrive.Infrastructure;

/// <summary>App-relative Windows tools, with PATH fallback only for unbundled development builds.</summary>
public static class NativeTools
{
    private static string RelativeExecutable(string tool) => tool switch
    {
        "git" => "git/cmd/git.exe", "gh" => "gh/bin/gh.exe", "glab" => "glab/bin/glab.exe",
        _ => throw new ArgumentException("Unknown native tool.")
    };

    public static bool HasBundle(string? appDirectory = null) =>
        (appDirectory is null && typeof(NativeTools).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(item => item.Key == "GitDrive.RequireBundledTools" && item.Value == "true")) ||
        Directory.Exists(Path.Combine(appDirectory ?? AppContext.BaseDirectory, "tools"));

    private static string BundleRoot(string? appDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(appDirectory ?? AppContext.BaseDirectory), "tools");
        SafeFileSystem.RejectReparsePoints(root);
        var manifest = Path.Combine(root, "toolchain.json");
        SafeFileSystem.RejectReparsePoints(manifest);
        try
        {
            if (new FileInfo(manifest).Length > 128_000) throw new IOException();
            using var json = JsonDocument.Parse(File.ReadAllText(manifest));
            if (json.RootElement.GetProperty("format").GetString() != "gitdrive-toolchain" ||
                json.RootElement.GetProperty("version").GetInt32() != 1 || json.RootElement.GetProperty("platform").GetString() != "win-x64") throw new IOException();
        }
        catch (Exception exception) when (exception is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        { throw new IOException("GitDrive's bundled tools are incomplete. Extract the complete Windows package again, including its tools folder."); }
        return root;
    }

    public static string Executable(string tool, string? appDirectory = null)
    {
        var relative = RelativeExecutable(tool);
        if (!HasBundle(appDirectory)) return tool;
        var path = Path.Combine(BundleRoot(appDirectory), relative.Replace('/', Path.DirectorySeparatorChar));
        SafeFileSystem.RejectReparsePoints(path);
        if (!File.Exists(path)) throw new IOException($"GitDrive's bundled {tool} is missing. Extract the complete Windows package again.");
        return path;
    }

    public static void ConfigureEnvironment(ProcessStartInfo start, string? appDirectory = null)
    {
        if (!HasBundle(appDirectory)) return;
        var root = BundleRoot(appDirectory);
        foreach (var tool in new[] { "git", "gh", "glab" }) _ = Executable(tool, appDirectory);
        var systemConfig = Path.Combine(root, "gitdrive.gitconfig");
        SafeFileSystem.RejectReparsePoints(systemConfig);
        if (!File.Exists(systemConfig)) throw new IOException("GitDrive's bundled Git configuration is missing. Extract the complete package again.");
        var directories = new[] { "git/cmd", "git/ucrt64/bin", "git/mingw64/bin", "git/usr/bin", "gh/bin", "glab/bin" }
            .Select(relative => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar))).Where(Directory.Exists);
        start.Environment.TryGetValue("PATH", out var existingPath);
        start.Environment["PATH"] = string.Join(Path.PathSeparator, directories.Append(existingPath ?? ""));
        // Avoid inherited installation paths; Git determines its relocated exec/CA paths itself.
        foreach (var variable in new[] { "GIT_EXEC_PATH", "GIT_TEMPLATE_DIR", "GIT_CONFIG_NOSYSTEM" }) start.Environment.Remove(variable);
        start.Environment["GIT_CONFIG_SYSTEM"] = systemConfig;
    }

    public static ProcessStartInfo StartInfo(string tool)
    {
        var start = new ProcessStartInfo(Executable(tool)) { UseShellExecute = false, CreateNoWindow = true };
        ConfigureEnvironment(start);
        return start;
    }
}
