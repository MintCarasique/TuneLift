using System.Text.Json;
using TuneLift.Core;

namespace TuneLift;

public sealed class AppSettings
{
    /// <summary>Код языка; пустая строка - как в системе.</summary>
    public string Language { get; set; } = "";
    public string Destination { get; set; } = "";
    public int Layout { get; set; }
    public string CustomTemplate { get; set; } = "{albumartist}/{year} - {album}/{track} {title}";
    public ConflictMode Conflict { get; set; } = ConflictMode.Skip;
    public bool CreatePlaylist { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TuneLift", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Настройки - удобство: без них программа работает как обычно.
        }
    }
}
