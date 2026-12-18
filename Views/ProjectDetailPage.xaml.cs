using System.ComponentModel;
using ProjectTimer.ViewModels;

namespace ProjectTimer.Views;

public partial class ProjectDetailPage : ContentPage, IQueryAttributable
{
    private readonly ProjectDetailViewModel _viewModel;

    public ProjectDetailPage(ProjectDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query) => _viewModel.ApplyQueryAttributes(query);

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        await _viewModel.OnAppearingAsync();
    }

    protected override void OnDisappearing()
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.OnDisappearing();
        base.OnDisappearing();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var message = e.PropertyName switch
        {
            nameof(ProjectDetailViewModel.TimerNoteSaveMessage) => _viewModel.TimerNoteSaveMessage,
            nameof(ProjectDetailViewModel.TimerNoteSaveError) => _viewModel.TimerNoteSaveError,
            _ => null
        };

        if (!string.IsNullOrWhiteSpace(message))
        {
            SemanticScreenReader.Default.Announce(message);
        }
    }
}
