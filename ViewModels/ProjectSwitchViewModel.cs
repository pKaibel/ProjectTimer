using System.Collections.ObjectModel;
using ProjectTimer.Models;
using ProjectTimer.Navigation;
using ProjectTimer.Services;

namespace ProjectTimer.ViewModels;

public sealed class ProjectSwitchViewModel : BaseViewModel
{
    private readonly DatabaseService _database;
    private readonly TimeTrackingService _tracking;
    private readonly INavigationService _navigation;
    private int _sourceProjectId;
    private string _sourceProjectName = string.Empty;
    private bool _isPomodoro;
    private bool _isUncountedBreak;

    public ProjectSwitchViewModel(DatabaseService database, TimeTrackingService tracking, INavigationService navigation)
    {
        _database = database;
        _tracking = tracking;
        _navigation = navigation;
        SelectProjectCommand = new AsyncCommand<ProjectSwitchItem>(SelectProjectAsync);
    }

    public ObservableCollection<ProjectSwitchItem> Projects { get; } = [];
    public AsyncCommand<ProjectSwitchItem> SelectProjectCommand { get; }

    public string SourceProjectName
    {
        get => _sourceProjectName;
        private set => SetProperty(ref _sourceProjectName, value);
    }

    public string SwitchDescription => _isPomodoro
        ? $"Die Pomodoro-Sitzung wird bei einem Wechsel von „{SourceProjectName}“ fortgesetzt."
        : $"„{SourceProjectName}“ wird pausiert.";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _sourceProjectId = QueryValue.GetInt(query, "sourceProjectId");
    }

    public Task OnAppearingAsync() => RunBusyAsync(LoadAsync);

    private async Task LoadAsync()
    {
        var source = await _database.GetProjectAsync(_sourceProjectId)
            ?? throw new InvalidOperationException("Das Ausgangsprojekt wurde nicht gefunden.");
        SourceProjectName = source.Name;

        var timerStates = await _tracking.GetTimerStatesAsync();
        var sourceTimer = timerStates.FirstOrDefault(timer => timer.ProjectId == _sourceProjectId);
        _isPomodoro = sourceTimer?.PomodoroPhase is 1 or 2;
        _isUncountedBreak = sourceTimer is { PomodoroPhase: 2, IsPaused: true };
        OnPropertyChanged(nameof(SwitchDescription));
        var projects = await _database.GetProjectsAsync(false);
        Projects.Clear();
        foreach (var project in projects.Where(project => project.Id != _sourceProjectId))
        {
            Projects.Add(new ProjectSwitchItem(project, timerStates.FirstOrDefault(timer => timer.ProjectId == project.Id), _isUncountedBreak));
        }
    }

    private async Task SelectProjectAsync(ProjectSwitchItem target)
    {
        await RunBusyAsync(async () =>
        {
            await _tracking.SwitchAsync(_sourceProjectId, target.Id);
            await _navigation.GoBackAsync();
            await _navigation.GoToAsync(Routes.ProjectDetail, new Dictionary<string, object>
            {
                ["projectId"] = target.Id
            });
        });
    }
}

public sealed class ProjectSwitchItem
{
    public ProjectSwitchItem(Project project, ActiveTimerState? timerState, bool isUncountedBreak)
    {
        Id = project.Id;
        Name = project.Name;
        Description = project.Description;
        IsPaused = timerState?.IsPaused == true;
        IsUncountedBreak = isUncountedBreak;
    }

    public int Id { get; }
    public string Name { get; }
    public string? Description { get; }
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool IsPaused { get; }
    private bool IsUncountedBreak { get; }
    public string ActionText => IsPaused && !IsUncountedBreak ? "Fortsetzen" : "Wechseln";
    public string StateText => IsUncountedBreak ? "Pomodoro-Pause fortsetzen"
        : IsPaused ? "Pausierte Zeiterfassung fortsetzen" : "Neue Zeiterfassung starten";
}
