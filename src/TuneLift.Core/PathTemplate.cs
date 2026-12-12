using System.Text;
using System.Text.RegularExpressions;

namespace TuneLift.Core;

/// <summary>Строит относительный путь по шаблону вида <c>{albumartist}/{album}/{track} {title}</c>.</summary>
public static partial class PathTemplate
{
    private const int MaxSegmentLength = 120;
    private static readonly HashSet<char> Invalid = [.. "<>:\"/\\|?*"];

    /// <param name="position">Место трека в списке, с единицы.</param>
    /// <param name="total">Длина списка: задаёт число ведущих нулей в {n}.</param>
    public static string Build(string template, Track track, int position, int total)
    {
        var segments = template.Split('/', '\\')
            .Select(s => Sanitize(Expand(s, track, position, total)))
            .ToList();
        // Если имя файла получилось пустым, не превращаем в него имя папки.
        if (segments[^1].Length == 0)
            segments[^1] = L.T("Untitled");
        return Path.Combine([.. segments.Where(s => s.Length > 0)]) + Path.GetExtension(track.Location);
    }

    private static string Expand(string segment, Track t, int position, int total) =>
        Token().Replace(segment, m =>
        {
            var value = m.Groups[1].Value.ToLowerInvariant() switch
            {
                "title" => Or(t.Title, L.T("Untitled")),
                "artist" => Or(t.Artist, L.T("UnknownArtist")),
                "albumartist" => Or(t.AlbumArtist, t.IsCompilation ? L.T("Compilations") : Or(t.Artist, L.T("UnknownArtist"))),
                "album" => Or(t.Album, L.T("UnknownAlbum")),
                "genre" => t.Genre,
                "year" => t.Year > 0 ? t.Year.ToString() : "",
                "disc" => t.DiscNumber > 0 ? t.DiscNumber.ToString() : "",
                "track" => TrackNumber(t),
                "n" => position.ToString().PadLeft(Math.Max(2, total.ToString().Length), '0'),
                _ => null,
            };
            if (value is null)
                return m.Value;
            // Вместе с пустым значением убираем и разделитель после него.
            return value.Length == 0 ? "" : value + m.Groups[2].Value;
        });

    private static string TrackNumber(Track t)
    {
        if (t.TrackNumber <= 0)
            return "";
        var number = t.TrackNumber.ToString("00");
        return t.DiscNumber > 0 && (t.DiscCount > 1 || t.DiscNumber > 1) ? $"{t.DiscNumber}-{number}" : number;
    }

    private static string Or(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    /// <summary>Делает строку допустимым именем файла или папки Windows.</summary>
    public static string Sanitize(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var c in name)
            builder.Append(char.IsControl(c) || Invalid.Contains(c) ? '_' : c);

        var length = Math.Min(builder.Length, MaxSegmentLength);
        if (length < builder.Length && char.IsHighSurrogate(builder[length - 1]))
            length--;
        // Windows отбрасывает точки и пробелы в конце имени.
        var result = builder.ToString(0, length).TrimStart().TrimEnd(' ', '.');
        return Reserved().IsMatch(result) ? "_" + result : result;
    }

    [GeneratedRegex(@"\{(\w+)\}([\s\-_.]*)")]
    private static partial Regex Token();

    [GeneratedRegex(@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Reserved();
}
