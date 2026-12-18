using System.Collections.ObjectModel;
using ProjectTimer.Formatting;

namespace ProjectTimer.ViewModels;

public sealed class TimeEntryGroup : ObservableCollection<TimeEntryListItemViewModel>
{
    public TimeEntryGroup(string name, IEnumerable<TimeEntryListItemViewModel> entries)
        : base(entries)
    {
        Name = name;
    }

    public string Name { get; }
    public string TotalDurationText => DurationFormatter.Format(TimeSpan.FromTicks(this.Sum(item => item.Entry.Duration.Ticks)));
}
