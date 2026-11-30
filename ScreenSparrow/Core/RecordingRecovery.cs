using System.IO;

namespace ScreenSparrow.Core;

/// <summary>
/// Files retained from an interrupted recording are never deleted implicitly.
/// Only ScreenSparrow-style GUID .mp4 files in the dedicated staging directory
/// are offered for recovery/deletion. A recovery copy is not a video repair.
/// </summary>
public static class RecordingRecovery
{
    private const string StagingFolderName = ".ScreenSparrow-in-progress";

    public sealed class PendingRecording
    {
        public required string FilePath { get; init; }
        public required string DisplayName { get; init; }
        public required string Details { get; init; }
    }

    public static string StagingDirectory(string destination) =>
        Path.Combine(Path.GetFullPath(destination), StagingFolderName);

    public static IReadOnlyList<PendingRecording> FindPending(string destination)
    {
        var staging = StagingDirectory(destination);
        if (!Directory.Exists(staging) || IsReparsePoint(staging)) return [];

        return Directory.EnumerateFiles(staging, "*.mp4", SearchOption.TopDirectoryOnly)
            .Where(file => IsAppRecording(file) && !IsReparsePoint(file))
            .Select(file => new FileInfo(file))
            .OrderByDescending(info => info.LastWriteTimeUtc)
            .Select(info => new PendingRecording
            {
                FilePath = info.FullName,
                DisplayName = $"Unfinished recording — {info.LastWriteTime:g}",
                Details = $"{info.Length / 1024d / 1024d:0.0} MB  •  {info.Name}"
            })
            .ToArray();
    }

    public static string SaveRecoveryCopy(string destination, string sourcePath)
    {
        ValidatePendingPath(destination, sourcePath);
        var info = new FileInfo(sourcePath);
        if (!info.Exists || info.Length == 0)
            throw new IOException("The unfinished recording is empty and cannot be copied as a video.");

        var folder = Path.GetFullPath(destination);
        Directory.CreateDirectory(folder);
        var stamp = info.LastWriteTime.ToString("yyyy-MM-dd_HH-mm-ss");
        for (var i = 0; i < 1000; i++)
        {
            var name = i == 0 ? $"Recovered_{stamp}.mp4" : $"Recovered_{stamp}_{i:D3}.mp4";
            var target = Path.Combine(folder, name);
            if (File.Exists(target)) continue;
            // Copy without overwrite. The original is ALWAYS retained for further review.
            // If an error interrupts copying, keep the target for manual inspection too.
            File.Copy(sourcePath, target, overwrite: false);
            if (new FileInfo(target).Length != info.Length)
                throw new IOException("The recovery copy was incomplete. Inspect both files before deleting anything.");
            return target;
        }
        throw new IOException("Couldn't find an unused recovery filename.");
    }

    public static void DeletePending(string destination, IEnumerable<string> files)
    {
        // Validate every path before deleting any file.
        var list = files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var path in list) ValidatePendingPath(destination, path);
        foreach (var path in list) File.Delete(path);
        CleanupEmpty(destination);
    }

    public static void CleanupEmpty(string destination)
    {
        try
        {
            var staging = StagingDirectory(destination);
            if (Directory.Exists(staging) && !IsReparsePoint(staging)
                && !Directory.EnumerateFileSystemEntries(staging).Any())
                Directory.Delete(staging, recursive: false);
        }
        catch (IOException) { /* Directory is busy or contains retained files; never force-delete. */ }
        catch (UnauthorizedAccessException) { /* Permissions may have changed. */ }
    }

    private static void ValidatePendingPath(string destination, string sourcePath)
    {
        var staging = StagingDirectory(destination);
        if (!Directory.Exists(staging) || IsReparsePoint(staging))
            throw new IOException("The recovery folder is missing or has changed.");
        var full = Path.GetFullPath(sourcePath);
        if (!string.Equals(Path.GetDirectoryName(full), staging, StringComparison.OrdinalIgnoreCase)
            || !IsAppRecording(full) || !File.Exists(full) || IsReparsePoint(full))
            throw new UnauthorizedAccessException("Only ScreenSparrow unfinished recordings may be managed here.");
    }

    private static bool IsAppRecording(string path) =>
        string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase)
        && Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _);

    private static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
}
