namespace SlineBook.Infrastructure.Persistence;

/// <summary>Locates PostgreSQL client executables (<c>pg_dump.exe</c>, <c>pg_restore.exe</c>) on the machine.</summary>
internal static class PostgresToolsLocator
{
    public static string? Find(string executableName)
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "pgtools", executableName);
        if (File.Exists(bundled))
        {
            return bundled;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathEnv))
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var candidate = Path.Combine(dir, executableName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        foreach (var root in GetSearchRoots())
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            if (root.Contains("PostgreSQL", StringComparison.OrdinalIgnoreCase))
            {
                var versions = Directory.GetDirectories(root)
                    .OrderByDescending(d => ParseVersion(Path.GetFileName(d)));
                foreach (var versionDir in versions)
                {
                    var candidate = Path.Combine(versionDir, "bin", executableName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
            else
            {
                var direct = Path.Combine(root, "runtime", executableName);
                if (File.Exists(direct))
                {
                    return direct;
                }

                foreach (var subDir in Directory.GetDirectories(root))
                {
                    var candidate = Path.Combine(subDir, "runtime", executableName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> GetSearchRoots()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(programFiles))
        {
            yield return Path.Combine(programFiles, "PostgreSQL");
            yield return Path.Combine(programFiles, "pgAdmin 4");
        }

        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrEmpty(programFilesX86))
        {
            yield return Path.Combine(programFilesX86, "PostgreSQL");
        }
    }

    private static int ParseVersion(string? folderName) =>
        int.TryParse(folderName, out var v) ? v : 0;
}
