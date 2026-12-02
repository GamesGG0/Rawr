using System.ComponentModel;
using System.Globalization;

namespace Rawr.Core.Localization;

public enum AppLanguage
{
    Spanish,
    English,
}

public sealed class Loc : INotifyPropertyChanged
{
    private IReadOnlyDictionary<string, string> _strings = Strings.Spanish;

    private Loc()
    {
    }

    public static Loc Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public event Action? LanguageChanged;

    public AppLanguage Language { get; private set; } = AppLanguage.Spanish;

    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("es-ES");

    public string this[string key] => Lookup(key);

    public static string T(string key) => Instance.Lookup(key);

    public static string F(string key, params object?[] args) => string.Format(Instance.Culture, Instance.Lookup(key), args);

    public static AppLanguage SystemLanguage() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? AppLanguage.Spanish : AppLanguage.English;

    public void SetLanguage(AppLanguage language)
    {
        Language = language;
        _strings = language == AppLanguage.Spanish ? Strings.Spanish : Strings.English;
        Culture = CultureInfo.GetCultureInfo(language == AppLanguage.Spanish ? "es-ES" : "en-US");
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        LanguageChanged?.Invoke();
    }

    private string Lookup(string key) =>
        _strings.TryGetValue(key, out var value) ? value
        : Strings.English.TryGetValue(key, out var fallback) ? fallback
        : $"[{key}]";
}
