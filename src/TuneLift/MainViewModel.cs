using System.Globalization;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentAvalonia.UI.Controls;
using TuneLift.Core;

namespace TuneLift;

public sealed partial class TrackRow(Track track, int position, Action changed) : ObservableObject
{
    public Track Track => track;
    public int Position => position;
    public string Title => track.Title;
    public string Artist => track.Artist;
    public string Album => track.Album;
    public TimeSpan Duration => track.Duration;
    public string DurationText => track.Duration.TotalHours >= 1 ? track.Duration.ToString(@"h\:mm\:ss") : track.Duration.ToString(@"m\:ss");
    public string SizeText => MainViewModel.FormatSize(track.Size);
    public long Size => track.Size;

    public string? Warning =>
        track.Location is null ? L.T("TrackNotLocal")
        : track.IsProtected ? L.T("TrackProtected")
        : null;

    [ObservableProperty] private bool _isSelected = track.Location is not null;

    partial void OnIsSelectedChanged(bool value) => changed();

    public void Refresh()
    {
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(Warning));
    }
}

public sealed class PlaylistRow(Playlist playlist) : ObservableObject
{
    public Playlist Playlist => playlist;
    public string Name => Playlist.IsLibrary ? L.T("AllMusic") : Playlist.Name;
    public int Count => Playlist.Tracks.Count;
    public FASymbol Icon => Playlist.IsLibrary ? FASymbol.Library : FASymbol.List;

    public void Refresh() => OnPropertyChanged(nameof(Name));
}

public sealed record Problem(string Title, string Message);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly AppSettings _settings = AppSettings.Load();
    private CancellationTokenSource? _work;
    private MusicLibrary? _library;
    private List<TrackRow> _rows = [];
    private bool _bulkChange;

    public MainViewModel()
    {
        _language = Languages.FirstOrDefault(l => l.Code == _settings.Language) ?? Languages[0];
        L.SetLanguage(_language.Code);
        L.Changed += Retranslate;
        _destination = _settings.Destination;
        _layout = Layouts[Math.Clamp(_settings.Layout, 0, Layouts.Count - 1)];
        _customTemplate = _settings.CustomTemplate;
        _conflict = Conflicts.FirstOrDefault(c => c.Mode == _settings.Conflict) ?? Conflicts[0];
        _createPlaylist = _settings.CreatePlaylist;
    }

    public Func<Task<string?>> PickFolder { get; set; } = () => Task.FromResult<string?>(null);
    public Func<Task<string?>> PickXml { get; set; } = () => Task.FromResult<string?>(null);
    public Func<IReadOnlyList<Problem>, Task> ShowProblems { get; set; } = _ => Task.CompletedTask;
    public Func<string, Task> OpenFolder { get; set; } = _ => Task.CompletedTask;

    public IReadOnlyList<LanguageOption> Languages { get; } =
    [
        new("LanguageSystem", ""),
        new("English", "en"),
        new("Русский", "ru"),
    ];

    public IReadOnlyList<LayoutOption> Layouts { get; } =
    [
        new("LayoutArtistAlbum", "{albumartist}/{album}/{track} {title}"),
        new("LayoutArtistDashAlbum", "{albumartist} - {album}/{track} {title}"),
        new("LayoutArtist", "{artist}/{title}"),
        new("LayoutFlat", "{artist} - {title}"),
        new("LayoutFlatOrdered", "{n} {artist} - {title}"),
        new("LayoutCustom", null),
    ];

    public IReadOnlyList<ConflictOption> Conflicts { get; } =
    [
        new("ConflictSkip", ConflictMode.Skip),
        new("ConflictOverwrite", ConflictMode.Overwrite),
        new("ConflictKeepBoth", ConflictMode.KeepBoth),
    ];

    [ObservableProperty] private LanguageOption _language;
    [ObservableProperty] private IReadOnlyList<PlaylistRow> _playlists = [];
    [ObservableProperty] private PlaylistRow? _selectedPlaylist;
    [ObservableProperty] private DataGridCollectionView? _tracks;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _destination;
    [ObservableProperty] private LayoutOption _layout;
    [ObservableProperty] private string _customTemplate;
    [ObservableProperty] private ConflictOption _conflict;
    [ObservableProperty] private bool _createPlaylist;
    [ObservableProperty] private bool? _allSelected = false;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _pathExample = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsIdle))] private bool _isLoading;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsIdle))] private bool _isExporting;
    [ObservableProperty] private string _loadText = "";
    [ObservableProperty] private double _loadPercent;
    [ObservableProperty] private bool _loadIndeterminate;
    [ObservableProperty] private string _exportText = "";
    [ObservableProperty] private double _exportPercent;

    [ObservableProperty] private bool _infoOpen;
    [ObservableProperty] private string _infoTitle = "";
    [ObservableProperty] private string _infoText = "";
    [ObservableProperty] private FAInfoBarSeverity _infoSeverity;
    [ObservableProperty] private bool _canOpenResult;
    [ObservableProperty] private IReadOnlyList<Problem> _problems = [];

    public bool IsIdle => !IsLoading && !IsExporting;
    public bool IsCustomLayout => Layout.Template is null;
    public bool IsEmpty => !IsLoading && _library is null;
    public bool HasProblems => Problems.Count > 0;
    public string Heading => SelectedPlaylist?.Name ?? L.T("AppHeading");

    partial void OnLanguageChanged(LanguageOption value)
    {
        L.SetLanguage(value.Code);
        SaveSettings();
    }

    private void Retranslate()
    {
        foreach (var option in Languages.Concat<Option>(Layouts).Concat(Conflicts))
            option.Refresh();
        foreach (var playlist in Playlists)
            playlist.Refresh();
        foreach (var row in _rows)
            row.Refresh();
        // Итог прошлого экспорта составлен на прежнем языке.
        InfoOpen = false;
        OnPropertyChanged(nameof(Heading));
        UpdateSummary();
    }

    partial void OnProblemsChanged(IReadOnlyList<Problem> value) => OnPropertyChanged(nameof(HasProblems));

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmpty));
        RefreshCommands();
    }

    partial void OnIsExportingChanged(bool value) => RefreshCommands();

    partial void OnLayoutChanged(LayoutOption value)
    {
        OnPropertyChanged(nameof(IsCustomLayout));
        UpdateSummary();
    }

    partial void OnCustomTemplateChanged(string value) => UpdateSummary();

    partial void OnSearchChanged(string value)
    {
        Tracks?.Refresh();
        UpdateSummary();
    }

    partial void OnSelectedPlaylistChanged(PlaylistRow? value)
    {
        var source = value?.Playlist.Tracks ?? [];
        _rows = [.. source.Select((t, i) => new TrackRow(t, i + 1, UpdateSummary))];
        Tracks = new DataGridCollectionView(_rows) { Filter = Matches };
        Tracks.MoveCurrentToPosition(-1);
        OnPropertyChanged(nameof(Heading));
        UpdateSummary();
    }

    /// <summary>Флажок в шапке действует на то, что видно после поиска.</summary>
    partial void OnAllSelectedChanged(bool? value)
    {
        if (_bulkChange || value is not { } selected)
            return;
        _bulkChange = true;
        foreach (var row in _rows.Where(Matches))
            row.IsSelected = selected;
        _bulkChange = false;
        UpdateSummary();
    }

    private bool Matches(object item)
    {
        var row = (TrackRow)item;
        return Search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
            Contains(row.Title, word) || Contains(row.Artist, word) || Contains(row.Album, word) || Contains(row.Track.AlbumArtist, word));

        static bool Contains(string text, string word) =>
            CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }

    private void UpdateSummary()
    {
        if (_bulkChange)
            return;
        var selected = _rows.Where(r => r.IsSelected).ToList();
        var visible = _rows.Where(Matches).ToList();
        var visibleSelected = visible.Count(r => r.IsSelected);

        _bulkChange = true;
        AllSelected = visibleSelected == 0 ? false : visibleSelected == visible.Count ? true : null;
        _bulkChange = false;

        Summary = _rows.Count == 0 ? "" : L.T("SelectedSummary", selected.Count, _rows.Count, FormatSize(selected.Sum(r => r.Size)));
        var sample = selected.FirstOrDefault() ?? _rows.FirstOrDefault();
        PathExample = sample is null || string.IsNullOrWhiteSpace(Template)
            ? "" : L.T("PathExample", PathTemplate.Build(Template, sample.Track, sample.Position, _rows.Count));
        RefreshCommands();
    }

    private string Template => Layout.Template ?? CustomTemplate;

    private void RefreshCommands()
    {
        ExportCommand.NotifyCanExecuteChanged();
        LoadFromItunesCommand.NotifyCanExecuteChanged();
        LoadFromXmlCommand.NotifyCanExecuteChanged();
    }

    /// <summary>При запуске: берём медиатеку из iTunes, если он установлен.</summary>
    public Task StartAsync() =>
        OperatingSystem.IsWindows() && ItunesComSource.IsAvailable ? LoadFromItunesAsync() : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task LoadFromItunesAsync()
    {
        if (OperatingSystem.IsWindows())
            await LoadAsync(new ItunesComSource(), L.T("ConnectingToItunes"));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task LoadFromXmlAsync()
    {
        if (await PickXml() is { } path)
            await LoadAsync(new ItunesXmlSource(path), L.T("ReadingLibraryFile"));
    }

    private async Task LoadAsync(ILibrarySource source, string text)
    {
        InfoOpen = false;
        LoadText = text;
        LoadIndeterminate = true;
        IsLoading = true;
        using var work = _work = new CancellationTokenSource();
        try
        {
            var progress = new Progress<LoadProgress>(p =>
            {
                LoadIndeterminate = p.Done == p.Total;
                LoadPercent = 100.0 * p.Done / Math.Max(1, p.Total);
                LoadText = p.Done == p.Total ? L.T("ReadingPlaylists") : L.T("ReadingTracks", p.Done, p.Total);
            });
            _library = await source.LoadAsync(progress, work.Token);
            Playlists = [.. _library.Playlists.Select(p => new PlaylistRow(p))];
            SelectedPlaylist = Playlists[0];
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Show(FAInfoBarSeverity.Error, L.T("LibraryNotLoaded"), e.Message);
        }
        finally
        {
            _work = null;
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (await PickFolder() is { } folder)
            Destination = folder;
    }

    private bool CanExport() => IsIdle && _rows.Any(r => r.IsSelected) && !string.IsNullOrWhiteSpace(Template);

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (string.IsNullOrWhiteSpace(Destination))
            await BrowseAsync();
        if (string.IsNullOrWhiteSpace(Destination))
            return;
        if (!Path.IsPathFullyQualified(Destination))
        {
            Show(FAInfoBarSeverity.Error, L.T("ExportNotStarted"), L.T("FullPathRequired"));
            return;
        }

        SaveSettings();
        InfoOpen = false;
        ExportPercent = 0;
        ExportText = L.T("Starting");
        IsExporting = true;
        using var work = _work = new CancellationTokenSource();
        try
        {
            var items = _rows.Where(r => r.IsSelected).Select(r => new ExportItem(r.Track, r.Position)).ToList();
            var options = new ExportOptions(Destination, Template, Conflict.Mode, CreatePlaylist ? SelectedPlaylist?.Name : null);
            var total = _rows.Count;
            var originals = _library!.Playlists[0].Tracks.Select(t => t.Location).OfType<string>().ToList();
            var progress = new Progress<ExportProgress>(p =>
            {
                ExportPercent = p.BytesTotal > 0 ? 100.0 * p.BytesDone / p.BytesTotal : 0;
                ExportText = L.T("ExportProgress", p.Done, p.Total, p.Current);
            });
            var report = await Task.Run(() => Exporter.ExportAsync(items, total, options, originals, progress, work.Token));
            ShowReport(report, items.Count);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Show(FAInfoBarSeverity.Error, L.T("ExportFailed"), e.Message);
        }
        finally
        {
            _work = null;
            IsExporting = false;
        }
    }

    [RelayCommand]
    private void Cancel() => _work?.Cancel();

    [RelayCommand]
    private Task OpenResultAsync() => OpenFolder(Destination);

    [RelayCommand]
    private Task ShowProblemsAsync() => ShowProblems(Problems);

    private void ShowReport(ExportReport report, int requested)
    {
        var copied = report.Count(ExportStatus.Copied);
        var skipped = report.Count(ExportStatus.Skipped);
        var failed = report.Count(ExportStatus.Failed);

        var text = L.T("ResultCopied", copied);
        if (skipped > 0) text += L.T("ResultSkipped", skipped);
        if (failed > 0) text += L.T("ResultFailed", failed);
        if (report.Results.Count < requested) text += L.T("ResultUnprocessed", requested - report.Results.Count);
        if (report.PlaylistFile is { } file) text += L.T("ResultPlaylist", Path.GetFileName(file));
        if (report.Error is { } error) text = $"{error} {text}";

        var (severity, title) = report switch
        {
            { Error: not null } => (FAInfoBarSeverity.Error, L.T("ExportInterrupted")),
            { Cancelled: true } => (FAInfoBarSeverity.Warning, L.T("ExportCancelled")),
            _ when failed > 0 => (FAInfoBarSeverity.Warning, L.T("ExportPartial")),
            _ => (FAInfoBarSeverity.Success, L.T("ExportDone")),
        };
        Show(severity, title, text, canOpen: true,
            [.. report.Results.Where(r => r.Status != ExportStatus.Copied)
                .OrderByDescending(r => r.Status)
                .Select(r => new Problem($"{r.Track.Artist} - {r.Track.Title}", r.Message ?? ""))]);
    }

    private void Show(FAInfoBarSeverity severity, string title, string text, bool canOpen = false, IReadOnlyList<Problem>? problems = null)
    {
        InfoSeverity = severity;
        InfoTitle = title;
        InfoText = text;
        CanOpenResult = canOpen;
        Problems = problems ?? [];
        InfoOpen = true;
    }

    public void SaveSettings()
    {
        _settings.Language = Language.Code;
        _settings.Destination = Destination;
        _settings.Layout = Layouts.ToList().IndexOf(Layout);
        _settings.CustomTemplate = CustomTemplate;
        _settings.Conflict = Conflict.Mode;
        _settings.CreatePlaylist = CreatePlaylist;
        _settings.Save();
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => L.T("SizeGB", bytes / (double)(1L << 30)),
        >= 1L << 20 => L.T("SizeMB", bytes / (double)(1L << 20)),
        _ => L.T("SizeKB", bytes / 1024.0),
    };
}
