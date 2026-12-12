using Avalonia;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.ComponentModel;
using TuneLift.Core;

namespace TuneLift;

/// <summary>Текст в разметке, который меняется вместе с языком: <c>{local:Tr Search}</c>.</summary>
public sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => new Text(key).ToBinding();

    private sealed class Text(string key) : IObservable<string>
    {
        public IDisposable Subscribe(IObserver<string> observer)
        {
            void Push() => observer.OnNext(L.T(key));
            Push();
            L.Changed += Push;
            return new Subscription(() => L.Changed -= Push);
        }
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}

/// <summary>Пункт выпадающего списка с переводимым названием.</summary>
public abstract class Option(string key) : ObservableObject
{
    public string Name => L.T(key);

    public void Refresh() => OnPropertyChanged(nameof(Name));
}

/// <param name="template">null - шаблон задаёт пользователь.</param>
public sealed class LayoutOption(string key, string? template) : Option(key)
{
    public string? Template => template;
}

public sealed class ConflictOption(string key, ConflictMode mode) : Option(key)
{
    public ConflictMode Mode => mode;
}

/// <summary>Названия самих языков не переводятся: их ключей нет в ресурсах, и они показываются как есть.</summary>
public sealed class LanguageOption(string key, string code) : Option(key)
{
    public string Code => code;
}
