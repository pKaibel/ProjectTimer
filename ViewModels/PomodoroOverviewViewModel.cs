using System.Collections.ObjectModel;
using System.Globalization;
using ProjectTimer.Services;

namespace ProjectTimer.ViewModels;

public sealed class PomodoroOverviewViewModel : BaseViewModel
{
    private readonly DatabaseService _database;
    private OverviewPeriod _period = OverviewPeriod.Week;
    private DateTime _date = DateTime.Today;
    private string _periodText = string.Empty;
    private string _totalText = string.Empty;

    public PomodoroOverviewViewModel(DatabaseService database)
    {
        _database = database;
        ShowDayCommand = new AsyncCommand(() => SelectAsync(OverviewPeriod.Day));
        ShowWeekCommand = new AsyncCommand(() => SelectAsync(OverviewPeriod.Week));
        ShowMonthCommand = new AsyncCommand(() => SelectAsync(OverviewPeriod.Month));
        ShowYearCommand = new AsyncCommand(() => SelectAsync(OverviewPeriod.Year));
        PreviousCommand = new AsyncCommand(() => MoveAsync(-1));
        NextCommand = new AsyncCommand(() => MoveAsync(1));
    }

    public ObservableCollection<PomodoroCount> Counts { get; } = [];
    public AsyncCommand ShowDayCommand { get; }
    public AsyncCommand ShowWeekCommand { get; }
    public AsyncCommand ShowMonthCommand { get; }
    public AsyncCommand ShowYearCommand { get; }
    public AsyncCommand PreviousCommand { get; }
    public AsyncCommand NextCommand { get; }
    public string PeriodText { get => _periodText; private set => SetProperty(ref _periodText, value); }
    public string TotalText { get => _totalText; private set => SetProperty(ref _totalText, value); }

    public Task OnAppearingAsync() => LoadAsync();

    private Task SelectAsync(OverviewPeriod period)
    {
        _period = period;
        _date = DateTime.Today;
        return LoadAsync();
    }

    private Task MoveAsync(int direction)
    {
        _date = _period switch
        {
            OverviewPeriod.Day => _date.AddDays(direction),
            OverviewPeriod.Week => _date.AddDays(7 * direction),
            OverviewPeriod.Month => _date.AddMonths(direction),
            _ => _date.AddYears(direction)
        };
        return LoadAsync();
    }

    private Task LoadAsync() => RunBusyAsync(async () =>
    {
        var start = _period switch
        {
            OverviewPeriod.Day => _date.Date,
            OverviewPeriod.Week => _date.Date.AddDays(-((int)_date.DayOfWeek + 6) % 7),
            OverviewPeriod.Month => new DateTime(_date.Year, _date.Month, 1),
            _ => new DateTime(_date.Year, 1, 1)
        };
        var end = _period switch
        {
            OverviewPeriod.Day => start.AddDays(1),
            OverviewPeriod.Week => start.AddDays(7),
            OverviewPeriod.Month => start.AddMonths(1),
            _ => start.AddYears(1)
        };
        var culture = CultureInfo.CurrentCulture;
        PeriodText = _period switch
        {
            OverviewPeriod.Day => $"Tag · {start.ToString("D", culture)}",
            OverviewPeriod.Week => $"Woche · {start:d} – {end.AddDays(-1):d}",
            OverviewPeriod.Month => $"Monat · {start.ToString("MMMM yyyy", culture)}",
            _ => $"Jahr · {start:yyyy}"
        };
        var dates = (await _database.GetPomodoroSessionsAsync())
            .Select(session => new DateTime(session.CompletedAtUtcTicks, DateTimeKind.Utc).ToLocalTime())
            .Where(date => date >= start && date < end)
            .ToList();
        TotalText = dates.Count == 1 ? "1 Sitzung abgeschlossen" : $"{dates.Count} Sitzungen abgeschlossen";
        Counts.Clear();
        for (var bucket = start; bucket < end;)
        {
            var next = _period switch
            {
                OverviewPeriod.Day => bucket.AddHours(1),
                OverviewPeriod.Year => bucket.AddMonths(1),
                _ => bucket.AddDays(1)
            };
            var label = _period switch
            {
                OverviewPeriod.Day => bucket.ToString("HH:mm", culture),
                OverviewPeriod.Year => bucket.ToString("MMMM", culture),
                _ => bucket.ToString("ddd, d. MMM", culture)
            };
            Counts.Add(new PomodoroCount(label, dates.Count(date => date >= bucket && date < next)));
            bucket = next;
        }
    });
}

public sealed record PomodoroCount(string Label, int Count);
