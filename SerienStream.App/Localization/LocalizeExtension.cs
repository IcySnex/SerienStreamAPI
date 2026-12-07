using Avalonia.Data;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace SerienStream.App.Localization;

public class LocalizeExtension : MarkupExtension
{
    public LocalizeExtension()
    {
    }

    public LocalizeExtension(string key) => Key = key;

    public string? Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (string.IsNullOrEmpty(Key))
            return string.Empty;

        var loc = App.Services.GetRequiredService<LocalizationService>();
        return new Binding(nameof(LocalizedBindingTarget.Value))
        {
            Mode = BindingMode.OneWay,
            Source = new LocalizedBindingTarget(Key, loc)
        };
    }

    private sealed class LocalizedBindingTarget : ObservableObject
    {
        private readonly string _key;
        private readonly LocalizationService _loc;

        private string _value = string.Empty;

        public LocalizedBindingTarget(string key, LocalizationService loc)
        {
            _key = key;
            _loc = loc;
            _loc.LanguageChanged += (_, _) => Value = _loc.Get(_key);
            Value = _loc.Get(_key);
        }

        public string Value
        {
            get => _value;
            private set => SetProperty(ref _value, value);
        }
    }
}