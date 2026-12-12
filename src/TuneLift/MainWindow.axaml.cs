using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using FluentAvalonia.UI.Controls;
using FluentAvalonia.UI.Windowing;
using TuneLift.Core;

namespace TuneLift;

public partial class MainWindow : FAAppWindow
{
    private readonly MainViewModel _model = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _model;
        _model.PickFolder = PickFolderAsync;
        _model.PickXml = PickXmlAsync;
        _model.ShowProblems = ShowProblemsAsync;
        _model.OpenFolder = path => Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path));

        ActualThemeVariantChanged += (_, _) => UpdateBackground();
        Opened += async (_, _) =>
        {
            UpdateBackground();
            await _model.StartAsync();
        };
        Closing += (_, _) =>
        {
            _model.SaveSettings();
            _model.CancelCommand.Execute(null);
        };
    }

    /// <summary>С Mica фон окна прозрачный, без неё - обычный сплошной.</summary>
    private void UpdateBackground()
    {
        if (ActualTransparencyLevel == WindowTransparencyLevel.Mica)
            Background = Brushes.Transparent;
        else
            Background = new SolidColorBrush(ActualThemeVariant == ThemeVariant.Dark ? Color.Parse("#202020") : Color.Parse("#F3F3F3"));
    }

    private async Task<string?> PickFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L.T("PickFolderTitle") });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private async Task<string?> PickXmlAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L.T("PickXmlTitle"),
            FileTypeFilter = [new FilePickerFileType(L.T("XmlFileType")) { Patterns = ["*.xml"] }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private async Task ShowProblemsAsync(IReadOnlyList<Problem> problems)
    {
        var list = new ListBox
        {
            ItemsSource = problems,
            MaxHeight = 400,
            Background = Brushes.Transparent,
            ItemTemplate = new FuncDataTemplate<Problem>((p, _) => new StackPanel
            {
                Margin = new(0, 6),
                Children =
                {
                    new TextBlock { Text = p?.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = p?.Message, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap },
                },
            }),
        };
        await new FAContentDialog
        {
            Title = L.T("NotCopied", problems.Count),
            Content = list,
            CloseButtonText = L.T("Close"),
        }.ShowAsync(this);
    }
}
