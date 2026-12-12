using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TuneLift.Core;

namespace TuneLift.Tests;

public class PathTemplateTests
{
    private static readonly Track T = new()
    {
        Id = 1, Title = "T.N.T.", Artist = "AC/DC", Album = "High: Voltage?", TrackNumber = 3, DiscNumber = 1, DiscCount = 1, Location = @"C:\a\x.mp3",
    };

    private static string P(params string[] parts) => Path.Combine(parts);

    [Fact]
    public void SlashInTagDoesNotCreateFolder() =>
        Assert.Equal(P("AC_DC", "High_ Voltage_", "03 T.N.T.mp3"), PathTemplate.Build("{albumartist}/{album}/{track} {title}", T, 1, 1));

    [Fact]
    public void EmptyTokenTakesSeparatorWithIt() =>
        Assert.Equal("...Baby.mp3", PathTemplate.Build("{track} - {title}", T with { TrackNumber = 0, Title = "...Baby" }, 1, 1));

    [Fact]
    public void MultiDiscNumber() =>
        Assert.Equal("2-03.mp3", PathTemplate.Build("{track}", T with { DiscNumber = 2, DiscCount = 2 }, 1, 1));

    [Fact]
    public void PositionIsPadded() => Assert.Equal("0007.mp3", PathTemplate.Build("{n}", T, 7, 1326));

    [Theory]
    [InlineData("../../{title}")]
    [InlineData("C:/{title}")]
    [InlineData("/{title}")]
    public void CannotEscapeDestination(string template)
    {
        var result = PathTemplate.Build(template, T, 1, 1);
        Assert.False(Path.IsPathRooted(result));
        Assert.DoesNotContain("..", result.Split(Path.DirectorySeparatorChar));
    }

    [Theory]
    [InlineData("CON", "_CON")]
    [InlineData("nul.x", "_nul.x")]
    [InlineData("Console", "Console")]
    [InlineData("R.E.M.", "R.E.M")]
    public void Sanitizes(string input, string expected) => Assert.Equal(expected, PathTemplate.Sanitize(input));

    [Fact]
    public void EmptyFileNameIsReplaced() =>
        Assert.Equal(P("AC_DC", L.T("Untitled") + ".mp3"), PathTemplate.Build("{artist}/{genre}", T, 1, 1));
}

public class LocalizationTests
{
    [Fact]
    public void RussianHasSameKeysAndPlaceholdersAsEnglish()
    {
        var en = Read("");
        var ru = Read("ru");
        Assert.Equal(en.Keys.Order(), ru.Keys.Order());
        Assert.All(en, pair => Assert.Equal(Placeholders(pair.Value), Placeholders(ru[pair.Key])));

        static Dictionary<string, string> Read(string culture) =>
            L.Resources.GetResourceSet(CultureInfo.GetCultureInfo(culture), true, false)!
                .Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);

        static IEnumerable<string> Placeholders(string text) => Regex.Matches(text, @"\{[^}]*\}").Select(m => m.Value).Order();
    }
}

public class XmlTests
{
    private const string Xml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple Computer//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict>
        <key>Tracks</key><dict>
          <key>10</key><dict><key>Track ID</key><integer>10</integer><key>Name</key><string>Песня &amp; Co</string>
            <key>Total Time</key><integer>61000</integer><key>Compilation</key><true/>
            <key>Location</key><string>file://localhost/C:/Music/A%20%2B%20B/%D0%9F.mp3</string></dict>
          <key>11</key><dict><key>Track ID</key><integer>11</integer><key>Name</key><string>Cloud</string></dict>
          <key>12</key><dict><key>Track ID</key><integer>12</integer><key>Has Video</key><true/></dict>
        </dict>
        <key>Playlists</key><array>
          <dict><key>Name</key><string>Library</string><key>Master</key><true/><key>Playlist Items</key><array><dict><key>Track ID</key><integer>10</integer></dict></array></dict>
          <dict><key>Name</key><string>Мой</string><key>Playlist Items</key><array><dict><key>Track ID</key><integer>11</integer></dict><dict><key>Track ID</key><integer>12</integer></dict><dict><key>Track ID</key><integer>10</integer></dict></array></dict>
        </array></dict></plist>
        """;

    [Fact]
    public void ParsesTracksAndPlaylists()
    {
        var library = ItunesXmlSource.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Xml)));
        Assert.Equal(2, library.Playlists.Count);
        var track = library.Playlists[0].Tracks[0];
        Assert.Equal("Песня & Co", track.Title);
        Assert.True(track.IsCompilation);
        Assert.Equal(61, track.Duration.TotalSeconds);
        Assert.Equal(@"C:\Music\A + B\П.mp3", track.Location);
        Assert.Null(library.Playlists[0].Tracks[1].Location);
        Assert.Equal([11, 10], library.Playlists[1].Tracks.Select(t => t.Id));
    }

    [Fact]
    public void RejectsOtherXml() =>
        Assert.Throws<LibraryLoadException>(() => ItunesXmlSource.Parse(new MemoryStream("<plist><dict/></plist>"u8.ToArray())));

    [Fact]
    public void ReadsUncPath() => Assert.Equal(@"\\nas\music\a.mp3", ItunesXmlSource.ToLocalPath("file://localhost//nas/music/a.mp3"));
}

public sealed class ExporterTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tunelift").FullName;
    private string Out => Path.Combine(_dir, "out");

    public void Dispose() => Directory.Delete(_dir, true);

    private Track Make(int id, string title, string content)
    {
        var path = Path.Combine(_dir, $"src{id}.mp3");
        File.WriteAllText(path, content);
        return new Track { Id = id, Title = title, Artist = "A", Location = path, Size = content.Length };
    }

    private Task<ExportReport> Run(ConflictMode mode, Track[] tracks, string? playlist = null, CancellationToken token = default) =>
        Exporter.ExportAsync([.. tracks.Select((t, i) => new ExportItem(t, i + 1))], tracks.Length,
            new ExportOptions(Out, "{artist}/{title}", mode, playlist),
            tracks.Select(t => t.Location).OfType<string>(), null, token);

    private string Read(string name) => File.ReadAllText(Path.Combine(Out, "A", name));

    [Theory]
    [InlineData(ConflictMode.Skip)]
    [InlineData(ConflictMode.Overwrite)]
    [InlineData(ConflictMode.KeepBoth)]
    public async Task SameNamesInOneRunAreBothKept(ConflictMode mode)
    {
        var report = await Run(mode, [Make(1, "X", "one"), Make(2, "x", "two")]);
        Assert.Equal(2, report.Count(ExportStatus.Copied));
        Assert.Equal("one", Read("X.mp3"));
        Assert.Equal("two", Read("x (2).mp3"));
    }

    [Fact]
    public async Task ConflictModes()
    {
        await Run(ConflictMode.Skip, [Make(1, "X", "old")]);
        var changed = Make(1, "X", "new");

        Assert.Equal(1, (await Run(ConflictMode.Skip, [changed])).Count(ExportStatus.Skipped));
        Assert.Equal("old", Read("X.mp3"));
        await Run(ConflictMode.KeepBoth, [changed]);
        Assert.Equal("old", Read("X.mp3"));
        Assert.Equal("new", Read("X (2).mp3"));
        await Run(ConflictMode.Overwrite, [changed]);
        Assert.Equal("new", Read("X.mp3"));
    }

    [Fact]
    public async Task MissingFilesAreReportedAndOthersCopied()
    {
        var gone = new Track { Id = 5, Title = "Gone", Location = Path.Combine(_dir, "no.mp3") };
        var report = await Run(ConflictMode.Skip, [new Track { Id = 4, Title = "Cloud" }, gone, Make(1, "X", "1")]);
        Assert.Equal(2, report.Count(ExportStatus.Failed));
        Assert.Equal(1, report.Count(ExportStatus.Copied));
    }

    [Fact]
    public async Task NeverOverwritesLibraryFile()
    {
        Directory.CreateDirectory(Path.Combine(Out, "A"));
        var inside = Path.Combine(Out, "A", "X.mp3");
        File.WriteAllText(inside, "library");
        var other = new Track { Id = 2, Title = "Other", Artist = "B", Location = inside };
        var report = await Run(ConflictMode.Overwrite, [Make(1, "X", "original"), other]);
        Assert.Equal(ExportStatus.Failed, report.Results[0].Status);
        Assert.Equal("library", Read("X.mp3"));
    }

    [Fact]
    public async Task WritesRelativePlaylist()
    {
        var report = await Run(ConflictMode.Skip, [Make(1, "Б", "1"), Make(2, "А", "2")], "Мой: список");
        Assert.EndsWith("Мой_ список.m3u8", report.PlaylistFile);
        Assert.Equal(["A/Б.mp3", "A/А.mp3"], File.ReadAllLines(report.PlaylistFile!).Where(l => !l.StartsWith('#')));
    }

    [Fact]
    public async Task CancelledRunCopiesNothing()
    {
        var report = await Run(ConflictMode.Skip, [Make(1, "X", "1")], token: new CancellationToken(true));
        Assert.True(report.Cancelled);
        Assert.Empty(Directory.GetFiles(Out, "*", SearchOption.AllDirectories));
    }
}
