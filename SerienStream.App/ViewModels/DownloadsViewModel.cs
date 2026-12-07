using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SerienStream.App.Localization;
using SerienStream.App.Models;
using SerienStream.App.Services;

namespace SerienStream.App.ViewModels;

public partial class DownloadsViewModel : ViewModelBase
{
    private readonly DownloadQueueService _queue;
    private readonly LocalizationService _localization;

    public DownloadsViewModel(DownloadQueueService queue, LocalizationService localization)
    {
        _queue = queue;
        _localization = localization;
        _queue.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DownloadQueueService.IsPaused) or nameof(DownloadQueueService.IsRunning))
            {
                OnPropertyChanged(nameof(IsPaused));
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(QueueStatusText));
            }
        };
        _localization.LanguageChanged += (_, _) => RefreshLocalizedJobTexts();
    }

    public ObservableCollection<DownloadJob> Jobs => _queue.Jobs;
    public bool IsPaused => _queue.IsPaused;
    public bool IsRunning => _queue.IsRunning;
    public string QueueStatusText => IsPaused
        ? _localization.Get("Downloads.QueuePaused")
        : _localization.Get("Downloads.QueueRunning");

    [RelayCommand]
    private void StartQueue() => _queue.StartQueue();

    [RelayCommand]
    private void PauseQueue() => _queue.PauseQueue();

    [RelayCommand]
    private void Cancel(DownloadJob? job)
    {
        if (job is not null)
            _queue.Cancel(job);
    }

    [RelayCommand]
    private void Retry(DownloadJob? job)
    {
        if (job is not null)
            _queue.Retry(job);
    }

    [RelayCommand]
    private void Remove(DownloadJob? job)
    {
        if (job is not null)
            _queue.Remove(job);
    }

    [RelayCommand]
    private void ClearFinished() => _queue.ClearFinished();

    private void RefreshLocalizedJobTexts()
    {
        OnPropertyChanged(nameof(QueueStatusText));
        foreach (var job in Jobs)
        {
            _localization.RefreshJobProgress(job);
            job.NotifyLocalizationChanged();
        }
    }
}