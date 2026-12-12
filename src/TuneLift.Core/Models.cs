namespace TuneLift.Core;

/// <summary>Трек медиатеки. <see cref="Location"/> пуст, если файла нет на диске (например, трек только в iCloud).</summary>
public sealed record Track
{
    public required int Id { get; init; }
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string AlbumArtist { get; init; } = "";
    public string Album { get; init; } = "";
    public string Genre { get; init; } = "";
    public int Year { get; init; }
    public int TrackNumber { get; init; }
    public int DiscNumber { get; init; }
    public int DiscCount { get; init; }
    public bool IsCompilation { get; init; }
    public TimeSpan Duration { get; init; }
    public long Size { get; init; }
    public string? Location { get; init; }

    /// <summary>Файл с защитой FairPlay: скопируется, но вне iTunes играть не будет.</summary>
    public bool IsProtected => string.Equals(Path.GetExtension(Location), ".m4p", StringComparison.OrdinalIgnoreCase);
}

public sealed record Playlist(string Name, IReadOnlyList<Track> Tracks, bool IsLibrary = false);

/// <summary>Первый плейлист - вся медиатека.</summary>
public sealed record MusicLibrary(IReadOnlyList<Playlist> Playlists);

public sealed record LoadProgress(int Done, int Total);

public sealed class LibraryLoadException(string message, Exception? inner = null) : Exception(message, inner);

public interface ILibrarySource
{
    Task<MusicLibrary> LoadAsync(IProgress<LoadProgress>? progress, CancellationToken cancellationToken);
}
