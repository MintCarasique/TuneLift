using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TuneLift.Core;

/// <summary>Читает "iTunes Library.xml" или файл, полученный через «Файл → Медиатека → Экспорт медиатеки».</summary>
public sealed partial class ItunesXmlSource(string path) : ILibrarySource
{
    public Task<MusicLibrary> LoadAsync(IProgress<LoadProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            try
            {
                using var stream = File.OpenRead(path);
                return Parse(stream);
            }
            catch (XmlException e)
            {
                throw new LibraryLoadException(L.T("XmlInvalid"), e);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new LibraryLoadException(L.T("FileReadError", e.Message), e);
            }
        }, cancellationToken);

    public static MusicLibrary Parse(Stream stream)
    {
        // DTD в plist ссылается на сайт Apple: не загружаем его.
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        var root = XDocument.Load(reader).Root?.Element("dict");
        var top = root is null ? null : ReadDict(root);
        if (top is null || !top.TryGetValue("Tracks", out var tracksElement))
            throw new LibraryLoadException(L.T("XmlNotLibrary"));

        var tracks = new Dictionary<int, Track>();
        var ordered = new List<Track>();
        foreach (var element in tracksElement.Elements("dict"))
        {
            var d = ReadDict(element);
            if (Flag(d, "Has Video") || Flag(d, "Movie") || Flag(d, "TV Show") || Flag(d, "Podcast"))
                continue;

            var track = new Track
            {
                Id = (int)Number(d, "Track ID"),
                Title = Text(d, "Name"),
                Artist = Text(d, "Artist"),
                AlbumArtist = Text(d, "Album Artist"),
                Album = Text(d, "Album"),
                Genre = Text(d, "Genre"),
                Year = (int)Number(d, "Year"),
                TrackNumber = (int)Number(d, "Track Number"),
                DiscNumber = (int)Number(d, "Disc Number"),
                DiscCount = (int)Number(d, "Disc Count"),
                IsCompilation = Flag(d, "Compilation"),
                Duration = TimeSpan.FromMilliseconds(Number(d, "Total Time")),
                Size = Number(d, "Size"),
                Location = ToLocalPath(Text(d, "Location")),
            };
            if (tracks.TryAdd(track.Id, track))
                ordered.Add(track);
        }

        var playlists = new List<Playlist> { new(L.T("AllMusic"), ordered, IsLibrary: true) };
        if (top.TryGetValue("Playlists", out var playlistsElement))
        {
            foreach (var element in playlistsElement.Elements("dict"))
            {
                var d = ReadDict(element);
                // "Master" - вся медиатека, "Distinguished Kind" - системные списки вроде «Фильмы».
                if (Flag(d, "Master") || d.ContainsKey("Distinguished Kind") || !d.TryGetValue("Playlist Items", out var items))
                    continue;
                var content = items.Elements("dict")
                    .Select(i => tracks.GetValueOrDefault((int)Number(ReadDict(i), "Track ID")))
                    .OfType<Track>().ToList();
                if (content.Count > 0)
                    playlists.Add(new Playlist(Text(d, "Name"), content));
            }
        }
        return new MusicLibrary(playlists);
    }

    public static string? ToLocalPath(string location)
    {
        const string scheme = "file://";
        if (!location.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            return null;
        var rest = location[scheme.Length..];
        if (rest.StartsWith("localhost", StringComparison.OrdinalIgnoreCase))
            rest = rest["localhost".Length..];
        rest = Uri.UnescapeDataString(rest);
        if (DrivePath().IsMatch(rest))
            rest = rest[1..];
        return OperatingSystem.IsWindows() ? rest.Replace('/', '\\') : rest;
    }

    private static Dictionary<string, XElement> ReadDict(XElement dict)
    {
        var result = new Dictionary<string, XElement>();
        string? key = null;
        foreach (var element in dict.Elements())
        {
            if (key is null)
            {
                key = element.Value;
                continue;
            }
            result[key] = element;
            key = null;
        }
        return result;
    }

    private static string Text(Dictionary<string, XElement> d, string key) => d.TryGetValue(key, out var v) ? v.Value : "";

    private static bool Flag(Dictionary<string, XElement> d, string key) => d.TryGetValue(key, out var v) && v.Name.LocalName == "true";

    private static long Number(Dictionary<string, XElement> d, string key) =>
        d.TryGetValue(key, out var v) && long.TryParse(v.Value, CultureInfo.InvariantCulture, out var n) ? n : 0;

    [GeneratedRegex("^/[A-Za-z]:")]
    private static partial Regex DrivePath();
}
