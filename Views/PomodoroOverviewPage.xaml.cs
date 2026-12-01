using ProjectTimer.ViewModels;

namespace ProjectTimer.Views;

public partial class PomodoroOverviewPage : ContentPage
{
    private readonly PomodoroOverviewViewModel _viewModel;

    public PomodoroOverviewPage(PomodoroOverviewViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.OnAppearingAsync();
    }
}
