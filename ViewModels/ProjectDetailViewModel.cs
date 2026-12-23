using System.Collections.ObjectModel;
using ProjectTimer.Formatting;
using ProjectTimer.Models;
using ProjectTimer.Navigation;
using ProjectTimer.Services;

namespace ProjectTimer.ViewModels;

public sealed class ProjectDetailViewModel : BaseViewModel
{
    private readonly DatabaseService _database;
    private readonly TimeTrackingService _tracking;
    private readonly INavigationService _navigation;
    private readonly IUserDialogService _dialogs;
    private readonly CsvBackupService _backup;
    private readonly PomodoroSettingsService _pomodoroSettings;
    private Project? _project;
    private ActiveTimerState? _activeTimer;
    private CancellationTokenSource? _timerCancellation;
    private int _projectId;
    private string _projectName = string.Empty;
    private string? _description;
    private string _totalDurationText = "0 min";
    private string _elapsedText = "00:00:00";
    private string _pomodoroRemainingText = string.Empty;
    private double _pomodoroProgress;
    private readonly SemaphoreSlim _forestRefreshLock = new(1, 1);
    private PomodoroForestTree? _growingTree;
    private DateTime _forestDate;
    private long _recordedForestDeadline;
    private string _forestSummary = "Heute abgeschlossen: 0";
    private bool _isLongBreakDue;
    private string _startedAtText = string.Empty;
    private string _otherTimerText = string.Empty;
    private string? _startNote;
    private string? _activeTimerNote;
    private bool _isTimerNoteSaved;
    private string? _timerNoteSaveMessage;
    private string? _timerNoteSaveError;
    private bool _isTrackingHere;
    private bool _isTrackingAnotherProject;
    private bool _isPaused;
    private bool _isObservingTimerPause;
    private bool _isArchived;
    private string _timerStatusText = "Zeiterfassung läuft";

    public ProjectDetailViewModel(
        DatabaseService database,
        TimeTrackingService tracking,
        INavigationService navigation,
        IUserDialogService dialogs,
        CsvBackupService backup,
        PomodoroSettingsService pomodoroSettings)
    {
        _database = database;
        _tracking = tracking;
        _navigation = navigation;
        _dialogs = dialogs;
        _backup = backup;
        _pomodoroSettings = pomodoroSettings;
        StartTimerCommand = new AsyncCommand(StartTimerAsync, () => CanStartTimer);
        StartPomodoroCommand = new AsyncCommand(StartPomodoroAsync, () => CanStartTimer);
        AdvancePomodoroCommand = new AsyncCommand(AdvancePomodoroAsync, () => IsPomodoro);
        StopTimerCommand = new AsyncCommand(StopTimerAsync, () => IsTrackingHere);
        PauseTimerCommand = new AsyncCommand(PauseTimerAsync, () => IsTrackingHere && !IsPaused);
        ResumeTimerCommand = new AsyncCommand(ResumeTimerAsync, () => IsTrackingHere && IsPaused);
        SwitchProjectCommand = new AsyncCommand(OpenProjectSwitchAsync, () => CanSwitchProject);
        AddManualCommand = new AsyncCommand(AddManualAsync);
        ShowEntriesCommand = new AsyncCommand(ShowEntriesAsync);
        EditProjectCommand = new AsyncCommand(EditProjectAsync);
        DeleteProjectCommand = new AsyncCommand(DeleteProjectAsync);
        ToggleArchiveCommand = new AsyncCommand(ToggleArchiveAsync);
        SaveTimerNoteCommand = new AsyncCommand(SaveTimerNoteAsync, () => IsTrackingHere && !IsBusy);
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IsBusy))
            {
                SaveTimerNoteCommand.RaiseCanExecuteChanged();
            }
        };
    }

    public string ProjectName
    {
        get => _projectName;
        private set => SetProperty(ref _projectName, value);
    }

    public string? Description
    {
        get => _description;
        private set
        {
            if (SetProperty(ref _description, value))
            {
                OnPropertyChanged(nameof(HasDescription));
            }
        }
    }

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    public string TotalDurationText
    {
        get => _totalDurationText;
        private set => SetProperty(ref _totalDurationText, value);
    }

    public string ElapsedText
    {
        get => _elapsedText;
        private set => SetProperty(ref _elapsedText, value);
    }

    public string StartedAtText
    {
        get => _startedAtText;
        private set => SetProperty(ref _startedAtText, value);
    }

    public string OtherTimerText
    {
        get => _otherTimerText;
        private set => SetProperty(ref _otherTimerText, value);
    }

    public string? StartNote
    {
        get => _startNote;
        set => SetProperty(ref _startNote, value);
    }

    public string? ActiveTimerNote
    {
        get => _activeTimerNote;
        set
        {
            if (SetProperty(ref _activeTimerNote, value))
            {
                IsTimerNoteSaved = false;
                TimerNoteSaveMessage = null;
                TimerNoteSaveError = null;
            }
        }
    }

    public bool IsTimerNoteSaved
    {
        get => _isTimerNoteSaved;
        private set
        {
            if (SetProperty(ref _isTimerNoteSaved, value))
            {
                OnPropertyChanged(nameof(SaveTimerNoteButtonText));
            }
        }
    }

    public string SaveTimerNoteButtonText => IsTimerNoteSaved ? "✓ Kommentar gespeichert" : "Kommentar speichern";

    public string? TimerNoteSaveMessage
    {
        get => _timerNoteSaveMessage;
        private set
        {
            if (SetProperty(ref _timerNoteSaveMessage, value))
            {
                OnPropertyChanged(nameof(HasTimerNoteSaveMessage));
            }
        }
    }

    public bool HasTimerNoteSaveMessage => !string.IsNullOrWhiteSpace(TimerNoteSaveMessage);

    public string? TimerNoteSaveError
    {
        get => _timerNoteSaveError;
        private set
        {
            if (SetProperty(ref _timerNoteSaveError, value))
            {
                OnPropertyChanged(nameof(HasTimerNoteSaveError));
            }
        }
    }

    public bool HasTimerNoteSaveError => !string.IsNullOrWhiteSpace(TimerNoteSaveError);

    public bool IsTrackingHere
    {
        get => _isTrackingHere;
        private set
        {
            if (SetProperty(ref _isTrackingHere, value))
            {
                OnPropertyChanged(nameof(CanStartTimer));
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(CanSwitchProject));
                SwitchProjectCommand.RaiseCanExecuteChanged();
                StartTimerCommand.RaiseCanExecuteChanged();
                StartPomodoroCommand.RaiseCanExecuteChanged();
                StopTimerCommand.RaiseCanExecuteChanged();
                PauseTimerCommand.RaiseCanExecuteChanged();
                ResumeTimerCommand.RaiseCanExecuteChanged();
                SaveTimerNoteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsTrackingAnotherProject
    {
        get => _isTrackingAnotherProject;
        private set
        {
            if (SetProperty(ref _isTrackingAnotherProject, value))
            {
                OnPropertyChanged(nameof(CanStartTimer));
                StartTimerCommand.RaiseCanExecuteChanged();
                StartPomodoroCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsPaused
    {
        get => _isPaused;
        private set
        {
            if (SetProperty(ref _isPaused, value))
            {
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(CanSwitchProject));
                PauseTimerCommand.RaiseCanExecuteChanged();
                ResumeTimerCommand.RaiseCanExecuteChanged();
                SwitchProjectCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string TimerStatusText
    {
        get => _timerStatusText;
        private set => SetProperty(ref _timerStatusText, value);
    }

    public bool CanStartTimer => !IsTrackingHere && !IsTrackingAnotherProject;
    public bool IsRunning => IsTrackingHere && !IsPaused;
    public bool IsPomodoro => _activeTimer?.PomodoroPhase is 1 or 2;
    public bool CanSwitchProject => IsRunning || (IsTrackingHere && IsPomodoro);
    public bool IsRegularRunning => IsRunning && !IsPomodoro;
    public bool IsRegularPaused => IsPaused && !IsPomodoro;
    public string PomodoroButtonText => _activeTimer?.PomodoroPhase == 2 ? "Fokuszeit beginnen"
        : _isLongBreakDue ? $"Lange Pause beginnen ({_pomodoroSettings.LongBreakMinutes} min)" : "Pause beginnen";
    public string PomodoroPhaseText => _activeTimer?.PomodoroPhase == 2
        ? (_activeTimer.PomodoroIsLongBreak ? "Lange Pomodoro-Pause" : "Pomodoro-Pause") : "Pomodoro-Fokuszeit";
    public string PomodoroRemainingText
    {
        get => _pomodoroRemainingText;
        private set => SetProperty(ref _pomodoroRemainingText, value);
    }

    public double PomodoroProgress
    {
        get => _pomodoroProgress;
        private set => SetProperty(ref _pomodoroProgress, value);
    }

    public ObservableCollection<PomodoroForestGroup> ForestGroups { get; } = [];
    public string ForestSummary
    {
        get => _forestSummary;
        private set => SetProperty(ref _forestSummary, value);
    }

    public bool IsArchived
    {
        get => _isArchived;
        private set
        {
            if (SetProperty(ref _isArchived, value))
            {
                OnPropertyChanged(nameof(ArchiveButtonText));
            }
        }
    }
    public string ArchiveButtonText => IsArchived ? "Wiederherstellen" : "Archivieren";
    public AsyncCommand StartTimerCommand { get; }
    public AsyncCommand StartPomodoroCommand { get; }
    public AsyncCommand AdvancePomodoroCommand { get; }
    public AsyncCommand StopTimerCommand { get; }
    public AsyncCommand PauseTimerCommand { get; }
    public AsyncCommand ResumeTimerCommand { get; }
    public AsyncCommand SwitchProjectCommand { get; }
    public AsyncCommand AddManualCommand { get; }
    public AsyncCommand ShowEntriesCommand { get; }
    public AsyncCommand EditProjectCommand { get; }
    public AsyncCommand DeleteProjectCommand { get; }
    public AsyncCommand ToggleArchiveCommand { get; }
    public AsyncCommand SaveTimerNoteCommand { get; }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _projectId = QueryValue.GetInt(query, "projectId");
    }

    public async Task OnAppearingAsync()
    {
        await LoadAsync();
        StartObservingTimerPause();
        StartDisplayTimer();
    }

    public void OnDisappearing()
    {
        IsTimerNoteSaved = false;
        TimerNoteSaveMessage = null;
        TimerNoteSaveError = null;
        StopObservingTimerPause();
        _timerCancellation?.Cancel();
        _timerCancellation?.Dispose();
        _timerCancellation = null;
    }

    private Task LoadAsync() => RunBusyAsync(LoadCoreAsync);

    private async Task LoadCoreAsync()
    {
        if (_projectId <= 0)
        {
            throw new InvalidOperationException("Es wurde kein gültiges Projekt ausgewählt.");
        }

        _project = await _database.GetProjectAsync(_projectId)
            ?? throw new InvalidOperationException("Das Projekt wurde nicht gefunden.");
        ProjectName = _project.Name;
        Description = _project.Description;
        IsArchived = _project.IsArchived;
        TotalDurationText = DurationFormatter.FormatLong(await _database.GetTotalDurationAsync(_projectId));
        await RefreshActiveTimerAsync();
    }

    private async Task RefreshActiveTimerAsync()
    {
        IsTimerNoteSaved = false;
        TimerNoteSaveMessage = null;
        TimerNoteSaveError = null;
        _activeTimer = await _tracking.GetTimerForProjectAsync(_projectId);
        var runningTimer = await _tracking.GetActiveTimerAsync();
        IsTrackingHere = _activeTimer is not null;
        IsTrackingAnotherProject = runningTimer is not null && runningTimer.ProjectId != _projectId;
        IsPaused = IsTrackingHere && _activeTimer?.IsPaused == true;
        OnPropertyChanged(nameof(IsPomodoro));
        OnPropertyChanged(nameof(CanSwitchProject));
        SwitchProjectCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(IsRegularRunning));
        OnPropertyChanged(nameof(IsRegularPaused));
        OnPropertyChanged(nameof(PomodoroButtonText));
        OnPropertyChanged(nameof(PomodoroPhaseText));
        UpdatePomodoroDisplay(DateTime.UtcNow);
        AdvancePomodoroCommand.RaiseCanExecuteChanged();

        if (IsTrackingHere && _activeTimer is not null)
        {
            ActiveTimerNote = _activeTimer.Note;
            TimerStatusText = IsPaused ? "Zeiterfassung pausiert" : "Zeiterfassung läuft";
            StartedAtText = IsPaused
                ? "Die bisherige Arbeitszeit ist gespeichert."
                : $"Gestartet um {_activeTimer.StartedAtUtc.ToLocalTime():HH:mm} Uhr";
            UpdateElapsed();
        }
        else
        {
            ActiveTimerNote = null;
            ElapsedText = "00:00:00";
            StartedAtText = string.Empty;
            TimerStatusText = "Zeiterfassung läuft";
        }

        if (IsTrackingAnotherProject && runningTimer is not null)
        {
            var activeProject = await _database.GetProjectAsync(runningTimer.ProjectId);
            OtherTimerText = activeProject is null
                ? "Für ein anderes Projekt läuft bereits eine Zeiterfassung."
                : $"Für „{activeProject.Name}“ läuft bereits eine Zeiterfassung.";
        }
        else
        {
            OtherTimerText = string.Empty;
        }
        await RefreshForestAsync();
    }

    private async Task StartTimerAsync()
    {
        await RunBusyAsync(async () =>
        {
            _activeTimer = await _tracking.StartAsync(_projectId, StartNote);
            StartNote = null;
            await RefreshActiveTimerAsync();
            StartDisplayTimer();
        });
    }

    private async Task StopTimerAsync()
    {
        await RunBusyAsync(async () =>
        {
            await _tracking.StopAsync(_projectId);
            await LoadCoreAsync();
        });
    }

    private async Task StartPomodoroAsync()
    {
        await RunBusyAsync(async () =>
        {
            _activeTimer = await _tracking.StartPomodoroAsync(_projectId, StartNote);
            StartNote = null;
            await RefreshActiveTimerAsync();
            StartDisplayTimer();
        });
    }

    private async Task AdvancePomodoroAsync()
    {
        await RunBusyAsync(async () =>
        {
            await _tracking.AdvancePomodoroAsync(_projectId);
            await LoadCoreAsync();
        });
    }

    private async Task SaveTimerNoteAsync()
    {
        await RunBusyAsync(async () =>
        {
            IsTimerNoteSaved = false;
            TimerNoteSaveMessage = null;
            TimerNoteSaveError = null;
            var noteToSave = ActiveTimerNote;
            try
            {
                _activeTimer = await _tracking.UpdateNoteAsync(_projectId, noteToSave);
                if (ActiveTimerNote == noteToSave)
                {
                    ActiveTimerNote = _activeTimer.Note;
                    IsTimerNoteSaved = true;
                    TimerNoteSaveMessage = "Kommentar gespeichert.";
                }
                else
                {
                    TimerNoteSaveMessage = "Kommentar gespeichert. Neuere Änderungen sind noch nicht gespeichert.";
                }
            }
            catch (Exception exception)
            {
                TimerNoteSaveError = $"Kommentar konnte nicht gespeichert werden: {exception.Message}";
            }
        });
    }

    private async Task PauseTimerAsync()
    {
        await RunBusyAsync(async () =>
        {
            await _tracking.PauseAsync(_projectId);
            await LoadCoreAsync();
        });
    }

    private async Task ResumeTimerAsync()
    {
        await RunBusyAsync(async () =>
        {
            var runningTimer = await _tracking.GetActiveTimerAsync();
            _activeTimer = runningTimer is not null && runningTimer.ProjectId != _projectId
                ? await _tracking.SwitchAsync(runningTimer.ProjectId, _projectId)
                : await _tracking.ResumeAsync(_projectId);
            await RefreshActiveTimerAsync();
            StartDisplayTimer();
        });
    }

    private Task OpenProjectSwitchAsync()
    {
        return _navigation.GoToAsync(Navigation.Routes.ProjectSwitch, new Dictionary<string, object>
        {
            ["sourceProjectId"] = _projectId
        });
    }

    private Task AddManualAsync()
    {
        return _navigation.GoToAsync(Navigation.Routes.TimeEntryEditor, new Dictionary<string, object>
        {
            ["projectId"] = _projectId
        });
    }

    private Task ShowEntriesAsync()
    {
        return _navigation.GoToAsync(Navigation.Routes.TimeEntryList, new Dictionary<string, object>
        {
            ["projectId"] = _projectId
        });
    }

    private Task EditProjectAsync()
    {
        return _navigation.GoToAsync(Navigation.Routes.ProjectEditor, new Dictionary<string, object>
        {
            ["projectId"] = _projectId
        });
    }

    private async Task DeleteProjectAsync()
    {
        if (_project is null)
        {
            return;
        }

        var entryCount = await _database.GetTimeEntryCountAsync(_project.Id);
        var choice = await _dialogs.ChooseProjectDeletionAsync(_project.Name, entryCount);
        if (choice == ProjectDeletionChoice.Cancel)
        {
            return;
        }

        if (choice == ProjectDeletionChoice.ExportBackup)
        {
            await _backup.ExportAsync();
            var confirmed = await _dialogs.ConfirmAsync(
                "Projekt endgültig löschen",
                $"Die CSV-Sicherung wurde geöffnet. „{_project.Name}“ und {entryCount} zugehörige Zeiteinträge jetzt unwiderruflich löschen?",
                "Endgültig löschen");
            if (!confirmed)
            {
                return;
            }
        }

        await RunBusyAsync(async () =>
        {
            await _database.DeleteProjectAsync(_project);
            await _navigation.GoBackAsync();
        });
    }

    private async Task ToggleArchiveAsync()
    {
        if (_project is null)
        {
            return;
        }

        if (!IsArchived && IsTrackingHere)
        {
            await _dialogs.ShowErrorAsync("Beende oder lösche die pausierte Zeiterfassung, bevor du das Projekt archivierst.");
            return;
        }

        var action = IsArchived ? "wiederherstellen" : "archivieren";
        var confirmed = await _dialogs.ConfirmAsync(
            $"Projekt {action}",
            IsArchived
                ? $"„{_project.Name}“ wieder in der aktuellen Projektliste anzeigen?"
                : $"„{_project.Name}“ archivieren? Die erfassten Zeiten bleiben erhalten und das Projekt wird aus der Standardansicht ausgeblendet.",
            IsArchived ? "Wiederherstellen" : "Archivieren");
        if (!confirmed)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            await _database.SetProjectArchivedAsync(_project.Id, !IsArchived);
            await _navigation.GoBackAsync();
        });
    }

    private void StartDisplayTimer()
    {
        _timerCancellation?.Cancel();
        _timerCancellation?.Dispose();
        _timerCancellation = new CancellationTokenSource();
        _ = RunDisplayTimerAsync(_timerCancellation.Token);
    }

    private void StartObservingTimerPause()
    {
        if (_isObservingTimerPause)
        {
            return;
        }

        _tracking.RunningTimerPaused += OnRunningTimerPaused;
        _isObservingTimerPause = true;
    }

    private void StopObservingTimerPause()
    {
        if (!_isObservingTimerPause)
        {
            return;
        }

        _tracking.RunningTimerPaused -= OnRunningTimerPaused;
        _isObservingTimerPause = false;
    }

    private void OnRunningTimerPaused(object? sender, EventArgs e)
    {
        Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_projectId <= 0)
            {
                return;
            }

            try
            {
                await RefreshActiveTimerAsync();
            }
            catch
            {
                // The next navigation or refresh reloads the persisted timer state.
            }
        });
    }

    private async Task RunDisplayTimerAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (IsPomodoro)
                {
                    UpdatePomodoroDisplay(DateTime.UtcNow);
                }
                if (_forestDate != DateTime.Today ||
                    (_activeTimer is { PomodoroPhase: 1, IsPaused: false } timer &&
                     timer.PomodoroDeadlineUtcTicks > 0 &&
                     timer.PomodoroDeadlineUtcTicks <= DateTime.UtcNow.Ticks &&
                     timer.PomodoroDeadlineUtcTicks != _recordedForestDeadline))
                {
                    try
                    {
                        await RefreshForestAsync();
                    }
                    catch (Exception exception)
                    {
                        ErrorMessage = exception.Message;
                    }
                }
                if (IsTrackingHere && !IsPaused)
                {
                    UpdateElapsed();
                }

                await Task.Delay(1000, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The page stopped displaying the timer.
        }
    }

    private void UpdatePomodoroDisplay(DateTime nowUtc)
    {
        if (_activeTimer is not { PomodoroPhase: 1 or 2 } timer)
        {
            PomodoroProgress = 0;
            PomodoroRemainingText = string.Empty;
            return;
        }

        var minutes = timer.PomodoroPhase == 1 ? timer.PomodoroFocusMinutes
            : timer.PomodoroCurrentBreakMinutes > 0 ? timer.PomodoroCurrentBreakMinutes : timer.PomodoroBreakMinutes;
        var remaining = TimeSpan.FromTicks(timer.PomodoroDeadlineUtcTicks - nowUtc.Ticks);
        PomodoroProgress = minutes > 0 ? Math.Clamp(1 - remaining.TotalMinutes / minutes, 0, 1) : 0;
        if (_growingTree is not null)
        {
            _growingTree.Progress = PomodoroProgress;
        }
        PomodoroRemainingText = remaining <= TimeSpan.Zero
            ? "Zeit abgelaufen – bitte nächste Phase starten"
            : $"Verbleibend: {DurationFormatter.FormatTimer(remaining)}";
    }

    private async Task RefreshForestAsync()
    {
        await _forestRefreshLock.WaitAsync();
        try
        {
            var checkedAtUtc = DateTime.UtcNow;
            var today = checkedAtUtc.ToLocalTime().Date;
            var sessions = await _database.GetPomodoroSessionsAsync(checkedAtUtc);
            var todaysSessions = sessions.Where(session =>
                new DateTime(session.CompletedAtUtcTicks, DateTimeKind.Utc).ToLocalTime().Date == today)
                .OrderBy(session => session.CompletedAtUtcTicks).ToList();
            var completed = todaysSessions.Count;
            _isLongBreakDue = sessions.Count(session => session.IsPendingOn(checkedAtUtc))
                >= _pomodoroSettings.FocusPhasesBeforeLongBreak;
            OnPropertyChanged(nameof(PomodoroButtonText));
            var firstSpecies = _pomodoroSettings.ChristmasMode
                ? (int)PomodoroTreeSpecies.ChristmasLight
                : (int)PomodoroTreeSpecies.Deciduous;
            ForestGroups.Clear();
            var displayedGroups = new HashSet<string>();
            for (var index = 0; index < todaysSessions.Count; index++)
            {
                var tree = new PomodoroForestTree(1, (PomodoroTreeSpecies)(firstSpecies + index % 3));
                var groupId = todaysSessions[index].ForestGroup;
                if (string.IsNullOrEmpty(groupId))
                {
                    ForestGroups.Add(new PomodoroForestGroup([tree]));
                }
                else if (displayedGroups.Add(groupId))
                {
                    var trees = todaysSessions.Select((session, treeIndex) => (session, treeIndex))
                        .Where(item => item.session.ForestGroup == groupId)
                        .Select(item => new PomodoroForestTree(1, (PomodoroTreeSpecies)(firstSpecies + item.treeIndex % 3)))
                        .ToList();
                    ForestGroups.Add(new PomodoroForestGroup(trees));
                }
            }

            _growingTree = null;
            if (_activeTimer is { PomodoroPhase: 1, IsPaused: false } timer &&
                timer.PomodoroDeadlineUtcTicks > DateTime.UtcNow.Ticks)
            {
                _growingTree = new PomodoroForestTree(PomodoroProgress, (PomodoroTreeSpecies)(firstSpecies + completed % 3));
                ForestGroups.Add(new PomodoroForestGroup([_growingTree]));
            }
            ForestSummary = $"Heute abgeschlossen: {completed}";
            _forestDate = today;
            _recordedForestDeadline = _activeTimer is { PomodoroPhase: 1 } current &&
                current.PomodoroDeadlineUtcTicks <= checkedAtUtc.Ticks
                ? current.PomodoroDeadlineUtcTicks : 0;
        }
        finally
        {
            _forestRefreshLock.Release();
        }
    }

    private void UpdateElapsed()
    {
        if (_activeTimer is not null)
        {
            ElapsedText = DurationFormatter.FormatTimer(TimeTrackingService.GetElapsed(_activeTimer));
        }
    }
}

public sealed class PomodoroForestTree : BaseViewModel
{
    private double _progress;

    public PomodoroForestTree(double progress, PomodoroTreeSpecies species)
    {
        _progress = progress;
        Species = species;
    }

    public PomodoroTreeSpecies Species { get; }

    public double Progress
    {
        get => _progress;
        set => SetProperty(ref _progress, value);
    }
}

public sealed class PomodoroForestGroup
{
    public PomodoroForestGroup(List<PomodoroForestTree> trees) => Trees = trees;
    public List<PomodoroForestTree> Trees { get; }
    public double Width => 100 + (Math.Min(Trees.Count, 4) - 1) * 30;
    public double Height => 96 + ((Trees.Count - 1) / 4) * 38;
    public string Description => Trees.Count == 1 ? "Ein Pomodoro-Baum" : $"Baumgruppe mit {Trees.Count} Pomodoro-Bäumen";
}
