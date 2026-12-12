using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace TuneLift.Core;

/// <summary>Читает медиатеку через COM-интерфейс установленного iTunes для Windows. Ничего в ней не меняет.</summary>
[SupportedOSPlatform("windows")]
public sealed class ItunesComSource : ILibrarySource
{
    private const int FileTrack = 1;
    private const int UserPlaylist = 2;
    private const int CallRejected = unchecked((int)0x80010001);
    private const int RetryLater = unchecked((int)0x8001010A);

    public static bool IsAvailable => Type.GetTypeFromProgID("iTunes.Application") is not null;

    public Task<MusicLibrary> LoadAsync(IProgress<LoadProgress>? progress, CancellationToken cancellationToken)
    {
        var result = new TaskCompletionSource<MusicLibrary>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                result.SetResult(Load(progress, cancellationToken));
            }
            catch (OperationCanceledException)
            {
                result.SetCanceled(cancellationToken);
            }
            catch (COMException e)
            {
                result.SetException(new LibraryLoadException(L.T("ItunesNotResponding"), e));
            }
            catch (Exception e)
            {
                result.SetException(e);
            }
        }) { IsBackground = true, Name = "iTunes COM" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    private static MusicLibrary Load(IProgress<LoadProgress>? progress, CancellationToken token)
    {
        var type = Type.GetTypeFromProgID("iTunes.Application")
            ?? throw new LibraryLoadException(L.T("ItunesNotInstalled"));

        var wasRunning = IsRunning();
        dynamic app = Activator.CreateInstance(type)!;
        try
        {
            return Read(app, progress, token);
        }
        finally
        {
            // iTunes, который запустили мы сами, за собой закрываем.
            if (!wasRunning)
            {
                try { app.Quit(); }
                catch (COMException) { }
            }
            Marshal.FinalReleaseComObject(app);
        }
    }

    private static bool IsRunning()
    {
        var processes = Process.GetProcessesByName("iTunes");
        foreach (var p in processes)
            p.Dispose();
        return processes.Length > 0;
    }

    private static MusicLibrary Read(dynamic app, IProgress<LoadProgress>? progress, CancellationToken token)
    {
        object source = Call<object>(() => app.LibraryPlaylist.Tracks, token);
        var count = Call<int>(() => ((dynamic)source).Count, token);
        var byId = new Dictionary<int, Track>(count);
        var all = new List<Track>(count);
        for (var i = 1; i <= count; i++)
        {
            var index = i;
            var track = Call(() => ReadTrack(source, index), token);
            if (track is not null && byId.TryAdd(track.Id, track))
                all.Add(track);
            if (i % 20 == 0 || i == count)
                progress?.Report(new LoadProgress(i, count));
        }

        var playlists = new List<Playlist> { new(L.T("AllMusic"), all, IsLibrary: true) };
        object lists = Call<object>(() => app.LibrarySource.Playlists, token);
        var listCount = Call<int>(() => ((dynamic)lists).Count, token);
        for (var i = 1; i <= listCount; i++)
        {
            var index = i;
            if (Call(() => ReadPlaylist(lists, index, byId, token), token) is { } playlist)
                playlists.Add(playlist);
        }
        return new MusicLibrary(playlists);
    }

    private static Track? ReadTrack(object tracks, int index)
    {
        dynamic t = ((dynamic)tracks).Item(index);
        try
        {
            if ((int)t.Kind != FileTrack || (int)t.VideoKind != 0 || (bool)t.Podcast)
                return null;
            var location = (string?)t.Location;
            return new Track
            {
                Id = (int)t.TrackDatabaseID,
                Title = (string?)t.Name ?? "",
                Artist = (string?)t.Artist ?? "",
                AlbumArtist = (string?)t.AlbumArtist ?? "",
                Album = (string?)t.Album ?? "",
                Genre = (string?)t.Genre ?? "",
                Year = (int)t.Year,
                TrackNumber = (int)t.TrackNumber,
                DiscNumber = (int)t.DiscNumber,
                DiscCount = (int)t.DiscCount,
                IsCompilation = (bool)t.Compilation,
                Duration = TimeSpan.FromSeconds((int)t.Duration),
                Size = (long)t.Size,
                Location = string.IsNullOrEmpty(location) ? null : location,
            };
        }
        finally
        {
            Marshal.ReleaseComObject(t);
        }
    }

    private static Playlist? ReadPlaylist(object lists, int index, Dictionary<int, Track> byId, CancellationToken token)
    {
        dynamic list = ((dynamic)lists).Item(index);
        // Обычные списки (0), покупки (1) и папки (4). Остальное - системные разделы: «Музыка», «Фильмы» и т. п.
        if ((int)list.Kind != UserPlaylist || (int)list.SpecialKind is not (0 or 1 or 4))
            return null;

        dynamic tracks = list.Tracks;
        var count = (int)tracks.Count;
        var content = new List<Track>(count);
        for (var i = 1; i <= count; i++)
        {
            token.ThrowIfCancellationRequested();
            dynamic t = tracks.Item(i);
            var id = (int)t.TrackDatabaseID;
            if (byId.TryGetValue(id, out var track))
                content.Add(track);
            Marshal.ReleaseComObject(t);
        }
        return content.Count > 0 ? new Playlist((string)list.Name, content) : null;
    }

    /// <summary>Пока в iTunes открыт диалог или он ещё запускается, вызовы отклоняются: ждём до 15 секунд.</summary>
    private static T Call<T>(Func<T> action, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return action();
            }
            catch (COMException e) when (e.HResult is CallRejected or RetryLater && attempt < 60)
            {
                Thread.Sleep(250);
            }
        }
    }
}
