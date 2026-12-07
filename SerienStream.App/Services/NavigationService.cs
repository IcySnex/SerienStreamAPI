using SerienStream.App.ViewModels;

namespace SerienStream.App.Services;

public class NavigationService
{
    private Action<ViewModelBase>? _navigate;

    public void Configure(Action<ViewModelBase> navigate) => _navigate = navigate;

    public void NavigateTo(ViewModelBase viewModel) => _navigate?.Invoke(viewModel);
}
