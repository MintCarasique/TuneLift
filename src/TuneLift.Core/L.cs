using System.Globalization;
using System.Resources;

namespace TuneLift.Core;

/// <summary>Тексты программы. Новый язык - это файл Resources/Strings.xx.resx и строка в списке языков интерфейса.</summary>
public static class L
{
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    public static ResourceManager Resources { get; } = new("TuneLift.Core.Resources.Strings", typeof(L).Assembly);

    public static CultureInfo Culture { get; private set; } = SystemCulture;

    public static event Action? Changed;

    /// <param name="language">Код языка, например "ru". Пустая строка - как в системе.</param>
    public static void SetLanguage(string language)
    {
        CultureInfo culture;
        try
        {
            culture = language.Length == 0 ? SystemCulture : CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            culture = SystemCulture;
        }
        if (culture.Equals(Culture))
            return;
        Culture = culture;
        Changed?.Invoke();
    }

    public static string T(string key) => Resources.GetString(key, Culture) ?? key;

    public static string T(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);
}
