using System.IO;

namespace QDeepTranslate.Services;

public static class AppDataPaths
{
    public static bool IsProtectedProgramFilesDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        string normalized = NormalizePath(path);
        string pf = NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        string pf86 = NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));

        return IsSameOrSubPath(normalized, pf) || IsSameOrSubPath(normalized, pf86);
    }

    public static string ResolveUserDataDirectory(string? explicitBaseDir = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitBaseDir))
            return explicitBaseDir;

        string appDir = AppContext.BaseDirectory;
        if (!IsProtectedProgramFilesDirectory(appDir) && IsDirectoryWritable(appDir))
            return appDir;

        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "QDeepTranslate");
        Directory.CreateDirectory(appDataDir);
        return appDataDir;
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return false;
            string probe = Path.Combine(dir, $".write_probe_{Guid.NewGuid():N}.tmp");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    private static bool IsSameOrSubPath(string candidate, string root)
    {
        if (string.IsNullOrEmpty(root)) return false;
        if (string.Equals(candidate, root, StringComparison.OrdinalIgnoreCase)) return true;
        return candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
