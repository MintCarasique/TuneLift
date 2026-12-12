using System.Text;

namespace TuneLift.Core;

public enum ConflictMode { Skip, Overwrite, KeepBoth }

public enum ExportStatus { Copied, Skipped, Failed }

/// <param name="PlaylistName">Имя создаваемого M3U8 или null, если он не нужен.</param>
public sealed record ExportOptions(string Destination, string Template, ConflictMode Conflict, string? PlaylistName = null);

public sealed record ExportItem(Track Track, int Position);

public sealed record ExportResult(Track Track, ExportStatus Status, string? Message = null);

public sealed record ExportProgress(int Done, int Total, long BytesDone, long BytesTotal, string Current);

public sealed record ExportReport(IReadOnlyList<ExportResult> Results, bool Cancelled, string? Error, string? PlaylistFile)
{
    public int Count(ExportStatus status) => Results.Count(r => r.Status == status);
}

public static class Exporter
{
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);
    private const string TempSuffix = ".tunelift-part";

    /// <param name="items">Что экспортировать, в порядке списка.</param>
    /// <param name="listLength">Длина исходного списка, из которого выбраны треки.</param>
    /// <param name="libraryFiles">Файлы медиатеки: их экспорт никогда не перезаписывает.</param>
    public static async Task<ExportReport> ExportAsync(
        IReadOnlyList<ExportItem> items, int listLength, ExportOptions options,
        IEnumerable<string> libraryFiles, IProgress<ExportProgress>? progress, CancellationToken token)
    {
        var root = Path.GetFullPath(options.Destination);
        Directory.CreateDirectory(root);

        var originals = new HashSet<string>(libraryFiles.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<ExportResult>(items.Count);
        var playlist = new List<(Track Track, string Path)>();
        var bytesTotal = items.Sum(i => i.Track.Size);
        long bytesDone = 0;
        var cancelled = false;
        string? error = null;

        foreach (var (track, position) in items)
        {
            if (token.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }
            progress?.Report(new ExportProgress(results.Count, items.Count, bytesDone, bytesTotal, track.Title));
            try
            {
                if (track.Location is null)
                {
                    results.Add(new(track, ExportStatus.Failed, L.T("TrackNotLocal")));
                    continue;
                }
                if (!File.Exists(track.Location))
                {
                    results.Add(new(track, ExportStatus.Failed, L.T("FileNotFound", track.Location)));
                    continue;
                }

                // Разные треки с одинаковым именем получают номер и не затирают друг друга.
                var wanted = Path.Combine(root, PathTemplate.Build(options.Template, track, position, listLength));
                var target = Unique(wanted, p => taken.Contains(p) || (options.Conflict == ConflictMode.KeepBoth && File.Exists(p)));
                taken.Add(target);

                if (originals.Contains(target))
                {
                    results.Add(new(track, ExportStatus.Failed, L.T("TargetIsLibraryFile")));
                    continue;
                }
                if (options.Conflict == ConflictMode.Skip && File.Exists(target))
                {
                    results.Add(new(track, ExportStatus.Skipped, L.T("AlreadyExists", Path.GetRelativePath(root, target))));
                    playlist.Add((track, target));
                    continue;
                }

                await CopyAsync(track.Location, target, token).ConfigureAwait(false);
                results.Add(new(track, ExportStatus.Copied));
                playlist.Add((track, target));
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                results.Add(new(track, ExportStatus.Failed, e.Message));
                if (e.HResult is DiskFull or HandleDiskFull)
                {
                    error = L.T("DiskFull");
                    break;
                }
                if (!Directory.Exists(root))
                {
                    error = L.T("DestinationLost");
                    break;
                }
            }
            finally
            {
                bytesDone += track.Size;
            }
        }

        string? playlistFile = null;
        if (!cancelled && error is null && options.PlaylistName is { } name && playlist.Count > 0)
        {
            try
            {
                playlistFile = WritePlaylist(root, name, playlist);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                error = L.T("PlaylistWriteError", e.Message);
            }
        }
        progress?.Report(new ExportProgress(results.Count, items.Count, bytesDone, bytesTotal, ""));
        return new ExportReport(results, cancelled, error, playlistFile);
    }

    private static string Unique(string path, Func<string, bool> isTaken)
    {
        if (!isTaken(path))
            return path;
        var extension = Path.GetExtension(path);
        var stem = path[..^extension.Length];
        for (var i = 2; ; i++)
        {
            var candidate = $"{stem} ({i}){extension}";
            if (!isTaken(candidate))
                return candidate;
        }
    }

    /// <summary>Пишет во временный файл рядом, чтобы при обрыве не осталось наполовину скопированного трека.</summary>
    private static async Task CopyAsync(string source, string target, CancellationToken token)
    {
        const int buffer = 1 << 20;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + TempSuffix;
        try
        {
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, buffer, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, buffer, FileOptions.Asynchronous))
            {
                await input.CopyToAsync(output, buffer, token).ConfigureAwait(false);
            }
            File.SetLastWriteTimeUtc(temp, File.GetLastWriteTimeUtc(source));
            File.Move(temp, target, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static string WritePlaylist(string root, string name, IEnumerable<(Track Track, string Path)> entries)
    {
        var text = new StringBuilder("#EXTM3U\n");
        foreach (var (t, path) in entries)
        {
            var label = $"{t.Artist} - {t.Title}".ReplaceLineEndings(" ");
            text.Append($"#EXTINF:{(int)t.Duration.TotalSeconds},{label}\n");
            text.Append(Path.GetRelativePath(root, path).Replace('\\', '/')).Append('\n');
        }
        var safe = PathTemplate.Sanitize(name);
        var file = Path.Combine(root, (safe.Length > 0 ? safe : L.T("DefaultPlaylistName")) + ".m3u8");
        File.WriteAllText(file, text.ToString(), new UTF8Encoding(false));
        return file;
    }
}
