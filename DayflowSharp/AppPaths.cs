using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DayflowSharp;

internal static class AppPaths
{
    private const string AppName = "DayflowSharp";

    public static string AppDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        AppName);

    public static string DataDir => Path.Combine(AppDataRoot, "data");

    public static string DbPath => Path.Combine(DataDir, "DayflowSharp.db");

    public static string ConfigPath => Path.Combine(DataDir, "config.json");

    public static void EnsureDataDir() => Directory.CreateDirectory(DataDir);

    /// <summary>
    /// If the new stable data dir is empty, try to migrate from older "bin/.../data" locations.
    /// </summary>
    public static void MigrateIfNeeded()
    {
        EnsureDataDir();

        var hasDb = File.Exists(DbPath);
        var hasConfig = File.Exists(ConfigPath);
        if (hasDb && hasConfig) return;

        var legacyDirs = EnumerateLegacyDataDirs().Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        string? bestLegacyDir = PickBestLegacyDir(legacyDirs);
        if (bestLegacyDir == null) return;

        try
        {
            var legacyDb = Path.Combine(bestLegacyDir, "DayflowSharp.db");
            var legacyConfig = Path.Combine(bestLegacyDir, "config.json");

            if (!hasDb && File.Exists(legacyDb))
            {
                File.Copy(legacyDb, DbPath, overwrite: true);
            }

            if (!hasConfig && File.Exists(legacyConfig))
            {
                File.Copy(legacyConfig, ConfigPath, overwrite: true);
            }
        }
        catch
        {
            // best-effort migration; app will still run with a fresh DB/config.
        }
    }

    private static IEnumerable<string> EnumerateLegacyDataDirs()
    {
        // Old default: app base directory "data" folder
        yield return Path.Combine(AppContext.BaseDirectory, "data");

        // Typical debug layout: ...\bin\Debug\<tfm>\ -> scan siblings for other TFMs
        string[] siblingNetDirs = Array.Empty<string>();
        try
        {
            var tfmDir = Directory.GetParent(AppContext.BaseDirectory);
            var configDir = tfmDir?.Parent; // Debug or Release
            if (configDir?.Exists == true)
            {
                siblingNetDirs = Directory.GetDirectories(configDir.FullName, "net*");
            }
        }
        catch
        {
            // ignore
        }

        foreach (var dir in siblingNetDirs)
        {
            yield return Path.Combine(dir, "data");
        }
    }

    private static string? PickBestLegacyDir(List<string> candidates)
    {
        var withDb = candidates
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Where(Directory.Exists)
            .Select(d => new
            {
                Dir = d,
                Db = Path.Combine(d, "DayflowSharp.db"),
                Config = Path.Combine(d, "config.json")
            })
            .Where(x => File.Exists(x.Db) || File.Exists(x.Config))
            .ToList();

        if (withDb.Count == 0) return null;

        // Prefer the largest DB, then newest write time.
        return withDb
            .OrderByDescending(x => SafeLength(x.Db))
            .ThenByDescending(x => SafeLastWriteUtc(x.Db))
            .Select(x => x.Dir)
            .FirstOrDefault();
    }

    private static long SafeLength(string path)
    {
        try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
        catch { return 0; }
    }

    private static DateTime SafeLastWriteUtc(string path)
    {
        try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; }
        catch { return DateTime.MinValue; }
    }
}
