using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using SerienStream.App.Localization;
using SerienStream.App.Models;
using SerienStream.App.Services;

namespace SerienStream.App.ViewModels;

public partial class HistoryViewModel : ViewModelBase
{
    private readonly HistoryService _history;
    private readonly LocalizationService _localization;

    public HistoryViewModel(HistoryService history, LocalizationService localization)
    {
        _history = history;
        _localization = localization;
        _localization.LanguageChanged += (_, _) => RefreshEntries();
    }

    public ObservableCollection<HistoryEntry> Entries => _history.Entries;

    [RelayCommand]
    private void OpenFolder(HistoryEntry? entry)
    {
        if (entry is null || string.IsNullOrWhiteSpace(entry.FilePath))
            return;

        var path = File.Exists(entry.FilePath)
            ? Path.GetDirectoryName(entry.FilePath)
            : entry.FilePath;

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return;

        if (OperatingSystem.IsMacOS())
            Process.Start("open", path);
        else if (OperatingSystem.IsWindows())
            Process.Start("explorer", path);
        else
            Process.Start("xdg-open", path);
    }

    [RelayCommand]
    private void Remove(HistoryEntry? entry)
    {
        if (entry is not null)
            _history.Remove(entry);
    }

    [RelayCommand]
    private void Clear() => _history.Clear();

    private void RefreshEntries()
    {
        foreach (var entry in Entries)
        {
            entry.NotifyLocalizationChanged();
        }
    }
}